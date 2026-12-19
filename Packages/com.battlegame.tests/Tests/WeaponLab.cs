using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Battle.Ecs;
using Battle.Model;
using Battle.Numerics;
using Battle.State;
using Battle.Weapons;

namespace Battle.Tests
{
    /// <summary>
    /// Thế giới mẫu để chạy vũ khí MỘT MÌNH: sàn đất, ô vật chất lấy ra trả vào được, mảnh vụn bay rồi đậu lại thành ô, và vài người đứng
    /// yên chịu đòn. Giống hệt WorldCore.World.memory của bản JS và tools/golden-recorder/record-weapons.js.
    /// </summary>
    public sealed class WeaponLab : IWeaponHost
    {
        public const int W = 200, H = 100, Floor = 80;
        public const double Dt = 1.0 / 60;

        public sealed class Person
        {
            public Entity Id;
            public int Team;
            public double X, Y, Hard = 1.3;
            public double Wide = 9, High = 18;
            /// <summary>Số lần bị đánh, và cách trả lời từng lần (mặc định: luôn trúng).</summary>
            public int Hits;
            public Func<int, bool> Lands = n => true;
            public WeaponHit? Last;
            public readonly List<HitKind> Kinds = new List<HitKind>();
            public bool Alive => Team >= 0;
        }

        struct Debris
        {
            public double X, Y, Vx, Vy;
            public byte Mat;
        }

        public readonly byte[] Grid = new byte[W * H];
        public readonly SimRandom Rng;
        public readonly List<Person> People = new List<Person>();
        public readonly List<string> Notes = new List<string>();
        public readonly WeaponWorld Weapons;
        readonly List<Debris> _debris = new List<Debris>();
        readonly MaterialTable _table;

        public WeaponLab(WeaponCatalog catalog, int seed = 1)
        {
            _table = catalog.Model.Materials;
            Rng = new SimRandom(seed);
            Fill(0, Floor, W - 1, Floor + 1, Mat.Dirt);
            Fill(0, Floor + 2, W - 1, H - 2, Mat.Stone);
            Fill(0, H - 1, W - 1, H - 1, Mat.Bed);
            Weapons = new WeaponWorld(catalog, this);
        }

        public WeaponCatalog Catalog => Weapons.Catalog;
        public int Flying => _debris.Count;

        public Person Stand(double x, int team)
        {
            var p = new Person { Id = new Entity(People.Count + 1, 1), Team = team, X = x, Y = Floor - 18 };
            People.Add(p);
            return p;
        }

        public void Fill(int x0, int y0, int x1, int y1, byte mat)
        {
            for (int y = Math.Max(0, y0); y <= Math.Min(H - 1, y1); y++)
                for (int x = Math.Max(0, x0); x <= Math.Min(W - 1, x1); x++) Grid[y * W + x] = mat;
        }

        /// <summary>Số ô của một chất: trong lưới và đang bay.</summary>
        public int Count(byte mat) => Array.FindAll(Grid, m => m == mat).Length + _debris.FindAll(d => d.Mat == mat).Count;

        /// <summary>Tổng một chất tính bằng ô vi, kể cả trên vũ khí: không bao giờ được đổi.</summary>
        public int Micro(byte mat) => Count(mat) * Catalog.Rules.PerCell + Weapons.MicroCells(mat);

        // ---------------------------------------------------------------- mỗi khung
        public void Step()
        {
            Weapons.Step(Dt);
            StepDebris();
        }

        /// <summary>Mảnh vụn rơi; chạm chỗ rắn thì đậu vào ô trống gần nhất phía trên.</summary>
        void StepDebris()
        {
            for (int k = 0, n = _debris.Count; n > 0; n--)
            {
                Debris d = _debris[k];
                d.Vy = Math.Min(d.Vy + Gravity * Dt, 260);
                d.Vx *= .99;
                double nx = DMath.Clamp(d.X + d.Vx * Dt, .5, W - .5);
                double ny = d.Y + d.Vy * Dt;
                if (IsSolid(nx, ny))
                {
                    int x = DMath.Floor(d.X);
                    int y = DMath.Floor(Math.Min(d.Y, H - 1));
                    while (y > 0 && IsSolid(x, y)) y--;
                    if (Put(x, y, d.Mat))
                    {
                        _debris.RemoveAt(k);
                        continue;
                    }
                    d.Y = y - 1;
                    d.Vy = 0;
                }
                else
                {
                    d.X = nx;
                    d.Y = ny;
                }
                _debris[k++] = d;
            }
        }

        public void Settle()
        {
            for (int n = 0; n < 600 && _debris.Count > 0; n++) StepDebris();
        }

        /// <summary>
        /// Tay giả, làm như bàn tay của cơ thể: đặt chỗ cầm vào (gx, gy), lật theo phía mặt, chạm tường, rồi tính vận tốc từ quãng vừa đi.
        /// </summary>
        public void Hold(Weapon w, Entity hand, double gx, double gy, double ang, double muscle = 1, bool two = false, int face = 1)
        {
            var by = new Wielder { Muscle = muscle, TwoHands = two };
            int flip = face < 0 ? -1 : 1;
            if (w.Holder.IsNone)
            {
                Weapons.Touch(w, hand, face);
                Weapons.Take(w);
            }
            if (w.Lodged != null) return;
            WeaponPose from = w.Pose;
            CellPoint grip = w.Front;
            w.Pin(grip.Lx, grip.Ly, gx, gy, ang);
            if (w.Flip != flip)
            {
                w.Flip = flip;
                w.Pin(grip.Lx, grip.Ly, gx, gy, w.Ang);
                Weapons.Restart(w);
            }
            Weapons.HeldPin(w, by, Dt);
            w.Vx = (w.X - from.X) / Dt;
            w.Vy = (w.Y - from.Y) / Dt;
            w.Vang = DMath.WrapAngle(w.Ang - from.Ang) / Dt;
            Weapons.HeldStep(w, by, Dt);
        }

        // ---------------------------------------------------------------- cổng ra thế giới
        public int Width => W;
        public double Gravity => 260;
        public double Random() => Rng.Next();
        public double FxRandom() => .5;

        public byte MatAt(double x, double y)
        {
            int ix = DMath.Floor(x), iy = DMath.Floor(y);
            return ix < 0 || ix >= W || iy >= H ? Mat.Bed : iy < 0 ? Mat.Empty : Grid[iy * W + ix];
        }

        public bool IsSolid(double x, double y) => _table.Blocks[MatAt(x, y)];

        public bool Take(int x, int y, out byte mat)
        {
            mat = x < 0 || x >= W || y < 0 || y >= H ? Mat.Empty : Grid[y * W + x];
            if (mat == Mat.Empty || mat == Mat.Bed) return false;
            Grid[y * W + x] = Mat.Empty;
            return true;
        }

        public bool Put(int x, int y, byte mat)
        {
            if (x < 0 || x >= W || y < 0 || y >= H || Grid[y * W + x] != Mat.Empty) return false;
            Grid[y * W + x] = mat;
            return true;
        }

        public bool Emit(double x, double y, byte mat, double vx, double vy)
        {
            _debris.Add(new Debris { X = DMath.Clamp(x, .5, W - .5), Y = DMath.Clamp(y, 0, H - 1), Vx = vx, Vy = vy, Mat = mat });
            return true;
        }

        public void Wake(double x, double y) { }

        public void Targets(Entity owner, List<WeaponTarget> into)
        {
            Person me = People.Find(p => p.Id == owner);
            foreach (Person p in People)
                if (p.Alive && (me == null || p.Team != me.Team))
                    into.Add(new WeaponTarget { Who = p.Id, X = p.X, Y = p.Y, W = p.Wide, H = p.High });
        }

        public HitAnswer Deliver(in WeaponHit hit)
        {
            Entity who = hit.Target;
            Person p = People.Find(x => x.Id == who);
            p.Last = hit;
            p.Kinds.Add(hit.Kind);
            return new HitAnswer { Hit = p.Lands(++p.Hits), Damage = hit.Damage, Hard = p.Hard };
        }

        public void Spark(double x, double y, double vx, double vy, double life, int color) { }
        public void Note(string text, double x, double y, int color) => Notes.Add(text);

        // ---------------------------------------------------------------- trạng thái để so với bản JS
        void SyncPerson(StateSync s, ref Entity e, string label)
        {
            int n = e.Id;
            s.I32(ref n, label);
            e = n == 0 ? Entity.None : new Entity(n, 1);
        }

        public void Write(StateWriter w)
        {
            Weapons.Sync(new StateSync(w), SyncPerson);
            for (int k = 0; k < People.Count; k++)
            {
                Person p = People[k];
                w.Enter("person" + k);
                w.I32(p.Hits, "hits");
                w.Bool(p.Last != null, "last");
                if (p.Last is WeaponHit h)
                {
                    w.I32((int)h.Kind, "kind");
                    w.I32(h.Weapon.Id, "weapon");
                    w.I32(h.By.Id, "by");
                    w.F64(h.X, "x");
                    w.F64(h.Y, "y");
                    w.F64(h.X0, "x0");
                    w.F64(h.Y0, "y0");
                    w.F64(h.X1, "x1");
                    w.F64(h.Y1, "y1");
                    w.F64(h.Vx, "vx");
                    w.F64(h.Vy, "vy");
                    w.F64(h.Force, "force");
                    w.F64(h.Damage, "damage");
                    w.F64(h.Stun, "stun");
                    w.Bool(h.Flying, "flying");
                }
                w.Leave();
            }
            w.I32(Rng.State, "rng");
            w.Array1(Grid, "grid");
            w.I32(_debris.Count, "debris#");
            foreach (Debris d in _debris)
            {
                w.U8(d.Mat, "debris.mat");
                w.F64(d.X, "debris.x");
                w.F64(d.Y, "debris.y");
                w.F64(d.Vx, "debris.vx");
                w.F64(d.Vy, "debris.vy");
            }
        }
    }

    /// <summary>Vết vũ khí một mình: từng khung có những việc gì từ ngoài, và mã băm toàn bộ trạng thái sau khung đó.</summary>
    public sealed class WeaponTrace
    {
        struct Event
        {
            public int Op, Weapon;
            public double[] V;
        }

        readonly List<Event[]> _events = new List<Event[]>();
        readonly List<uint> _hash = new List<uint>();
        readonly int _seed;
        public readonly string Name;
        public int Frames => _hash.Count;

        public WeaponTrace(Stream gz)
        {
            byte[] raw;
            using (var z = new GZipStream(gz, CompressionMode.Decompress)) using (var ms = new MemoryStream())
            {
                z.CopyTo(ms);
                raw = ms.ToArray();
            }
            var r = new StateReader(raw);
            if (r.I32() != ('B' | 'G' << 8 | 'W' << 16 | '1' << 24)) throw new InvalidDataException("không phải vết BGW1");
            Name = r.Str();
            _seed = r.I32();
            int frames = r.I32();
            for (int f = 0; f < frames; f++)
            {
                var events = new Event[r.U8()];
                for (int k = 0; k < events.Length; k++)
                {
                    events[k] = new Event { Op = r.U8(), Weapon = r.I32(), V = new double[r.U8()] };
                    for (int q = 0; q < events[k].V.Length; q++) events[k].V[q] = r.F64();
                }
                _events.Add(events);
                _hash.Add((uint)r.I32());
            }
        }

        /// <summary>Cùng thứ tự với OPS trong record-weapons.js.</summary>
        static void Apply(WeaponLab lab, in Event e)
        {
            WeaponWorld all = lab.Weapons;
            double[] v = e.V;
            int id = e.Weapon;
            Weapon w = all.All.Find(x => x.Id == id);
            if (id != 0 && w == null) return;                           // vừa vỡ trong chính khung này
            double x = 0, y = 0;
            if (e.Op == 5 || e.Op == 6) w.ToWorld(v[0], v[1], out x, out y);
            switch (e.Op)
            {
                case 0: all.Forge(lab.Catalog.Recipes[(int)v[0]], v[1], v[2], v[3]); break;
                case 1: all.Throw(w, v[0], v[1], v[2], v[3] < 0 ? Entity.None : lab.People[(int)v[3]].Id); break;
                case 2: lab.Hold(w, lab.People[(int)v[0]].Id, v[1], v[2], v[3], v[4], v[5] != 0, (int)v[6]); break;
                case 3: all.Release(w, w.Holder, v[0] != 0); break;
                case 4: lab.Fill((int)v[0], (int)v[1], (int)v[2], (int)v[3], (byte)v[4]); break;
                case 5: all.Grind(w, x, y, v[2], v[3]); break;
                case 6: all.Bend(w, x, y, v[2], v[3]); break;
                case 7: all.Destroy(w); break;
                case 8:
                    WeaponRecipe r = lab.Catalog.Recipes[(int)v[0]];
                    all.ForgeFromWorld(r.Plan, r.Slots, v[1], v[2], (int)v[3], out _);
                    break;
                case 9:
                    lab.People[(int)v[0]].X = v[1];
                    lab.People[(int)v[0]].Y = v[2];
                    break;
                default: lab.People[(int)v[0]].Team = (int)v[1]; break;
            }
        }

        /// <summary>Phát lại. Trả về khung đầu tiên bị lệch, −1 nếu khớp hết; <paramref name="log"/> nhận trạng thái dạng chữ.</summary>
        public int Run(WeaponCatalog catalog, List<string> log = null)
        {
            var lab = new WeaponLab(catalog, _seed);
            double[] hard = { 1.3, 2.8, 3, 1.3 };
            for (int k = 0; k < 4; k++)
            {
                WeaponLab.Person p = lab.Stand(30 + k * 45, k % 2);
                p.Hard = hard[k];
                p.Lands = n => n % 5 != 3;
            }
            var writer = new StateWriter();
            for (int f = 0; f < Frames; f++)
            {
                foreach (Event e in _events[f]) Apply(lab, e);
                lab.Step();
                writer.Clear();
                lab.Write(writer);
                if (writer.Hash() == _hash[f]) continue;
                if (log != null)
                {
                    var text = new StateWriter { Log = log };
                    lab.Write(text);
                }
                return f;
            }
            return -1;
        }
    }
}
