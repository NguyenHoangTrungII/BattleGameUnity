using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.State;
using static Battle.Numerics.DMath;

namespace Battle.Weapons
{
    /// <summary>Rời tay đang bay hoặc rơi · nằm yên · đang có người cầm · đang cắm vào địa hình.</summary>
    public enum WeaponState : byte { Free, Rest, Held, Lodged }

    /// <summary>Vũ khí đặt ở đâu, nghiêng bao nhiêu. Flip = −1: lật dọc theo thân, để rìu cầm quay trái vẫn bổ lưỡi xuống.</summary>
    public struct WeaponPose
    {
        public double X, Y, Ang;
        public int Flip;

        internal void Sync(StateSync s, string label)
        {
            s.F64(ref X, label + ".x");
            s.F64(ref Y, label + ".y");
            s.F64(ref Ang, label + ".ang");
            s.I32(ref Flip, label + ".flip");
        }
    }

    /// <summary>Một tư thế đã tính sẵn cos và sin, để hỏi nhiều ô vi của cùng một vũ khí nằm ở đâu trong thế giới.</summary>
    internal readonly struct Placed
    {
        readonly double _x, _y, _cs, _sn, _px, _py;
        readonly int _dens, _flip;

        public Placed(Weapon w, in WeaponPose p)
        {
            _x = p.X;
            _y = p.Y;
            _cs = Cos(p.Ang);
            _sn = Sin(p.Ang);
            _px = w.Plan.Front.Lx;
            _py = w.Plan.Front.Ly;
            _dens = w.Dens;
            _flip = p.Flip;
        }

        public void Of(double lx, double ly, out double x, out double y)
        {
            double ux = (lx - _px) / _dens;
            double uy = (ly - _py) / _dens * _flip;
            x = _x + ux * _cs - uy * _sn;
            y = _y + ux * _sn + uy * _cs;
        }
    }

    /// <summary>Một chỗ của vũ khí có thể trúng người: mũi, giữa lưỡi, mép trên, mép dưới, móc.</summary>
    public struct StrikePoint
    {
        public double Lx, Ly;
        public Role Role;
        public bool Tip, Hook;
    }

    /// <summary>Một ô vi nằm ngoài rìa, dùng để va chạm với địa hình.</summary>
    public struct RimPoint
    {
        public double Lx, Ly;
        public int Cell;
        public Role Role;
    }

    /// <summary>Đang cắm vào ô địa hình nào, sâu bao nhiêu, phải kéo mạnh tới đâu mới rút được.</summary>
    public sealed class Lodging
    {
        public int X, Y;
        public byte Mat;
        public double Depth, Resist, Loosen;
        public bool Hook;

        internal void Sync(StateSync s)
        {
            s.I32(ref X, "x");
            s.I32(ref Y, "y");
            s.U8(ref Mat, "mat");
            s.F64(ref Depth, "depth");
            s.F64(ref Resist, "resist");
            s.F64(ref Loosen, "loosen");
            s.Bool(ref Hook, "hook");
        }
    }

    /// <summary>Vụn mẻ ra chưa đủ một ô thế giới, đếm bằng ô vi, theo thứ tự chất xuất hiện.</summary>
    public sealed class Scrap
    {
        struct Heap
        {
            public byte Mat;
            public int N;
        }

        readonly List<Heap> _heaps = new List<Heap>();
        public int Kinds => _heaps.Count;
        public byte MatAt(int k) => _heaps[k].Mat;

        public int this[byte mat]
        {
            get
            {
                foreach (Heap h in _heaps)
                    if (h.Mat == mat) return h.N;
                return 0;
            }
            set
            {
                for (int k = 0; k < _heaps.Count; k++)
                    if (_heaps[k].Mat == mat)
                    {
                        _heaps[k] = new Heap { Mat = mat, N = value };
                        return;
                    }
                _heaps.Add(new Heap { Mat = mat, N = value });
            }
        }

        internal void Sync(StateSync s)
        {
            int n = s.Count(_heaps.Count, "scrap");
            if (s.Reading) _heaps.Clear();
            for (int k = 0; k < n; k++)
            {
                Heap h = s.Reading ? default : _heaps[k];
                s.U8(ref h.Mat, "scrap.mat");
                s.I32(ref h.N, "scrap.n");
                if (s.Reading) _heaps.Add(h);
            }
        }
    }

    /// <summary>
    /// Một vũ khí: lưới ô vi, mỗi ô là một chất có thật của thế giới. Nặng bao nhiêu, sắc tới đâu, trọng tâm ở đâu đều tính từ những ô còn
    /// lại, nên mẻ lưỡi thì cùn đi, gãy đầu thì nhẹ đi.
    /// </summary>
    public sealed class Weapon
    {
        public readonly int Id;
        public readonly Blueprint Plan;
        public string Name;
        /// <summary>Mảnh gãy ra từ một vũ khí khác.</summary>
        public bool Fragment;
        public readonly int W, H, Dens;
        /// <summary>Chất của từng ô vi (0 = trống), vai của nó, và độ lành còn lại 1..0.</summary>
        public readonly byte[] Mat, Parts;
        public readonly float[] Hp;
        public readonly Scrap Scrap = new Scrap();

        // ---- đặt ở đâu
        public double X, Y, Ang, Vx, Vy, Vang;
        public int Flip = 1;
        internal WeaponPose Prev;
        public CellPoint Front;
        public CellPoint? Back;

        // ---- đang làm gì
        public WeaponState State;
        public Lodging Lodged;
        /// <summary>Ai đang cầm · ai vừa ném (không bị chính nó trúng).</summary>
        public Entity Holder, Thrower;
        /// <summary>Đã hỏng, sẽ bị dọn ở khung kế tiếp.</summary>
        public bool Dead;
        /// <summary>Đang bay sau một cú ném, chưa chạm gì.</summary>
        public bool Flying;
        /// <summary>Cú vung "ra dáng" tới đâu, 0,22..1: vung rộng hay đâm thẳng thì mạnh, rung tại chỗ thì yếu.</summary>
        public double Coherence = .22;
        internal double ThrowIgnore, SwingArc, ThrustAcc;
        internal int OriginalEdge, RestCount, HeldFrame = -9, SinceContact;
        internal bool Contact;
        /// <summary>Chỗ trọng tâm đứng khi bắt đầu đếm thời gian nằm yên.</summary>
        internal WeaponPose? RestAt;
        internal readonly List<Cooldown> Cools = new List<Cooldown>();
        /// <summary>Chỗ cho module khác gắn phần của nó vào vũ khí này (bàn tay đang cầm…). Không lưu.</summary>
        public object Handle;

        // ---- suy ra từ các ô còn lại (ShapeOps.Derive)
        public int Live { get; internal set; }
        public double MassKg { get; internal set; }
        /// <summary>Quán tính quanh trọng tâm, kg·ô².</summary>
        public double Inertia { get; internal set; }
        public CellPoint Com { get; internal set; }
        public CellPoint Tip { get; internal set; }
        public double Sharp { get; internal set; }
        public byte MainMat { get; internal set; }
        public StrikePoint[] StrikePoints { get; internal set; } = { };
        public RimPoint[] Rim { get; internal set; } = { };
        internal int EdgeLive;
        /// <summary>Tăng mỗi khi có ô mất đi hay mòn thêm: phần vẽ so số này để biết khi nào tô lại.</summary>
        public int Version { get; internal set; }

        public double Radius => Plan.Radius;
        /// <summary>Đã mất bao nhiêu phần ô so với lúc mới rèn, 0..1. Mảnh gãy thì luôn là 0.</summary>
        public double Worn => Fragment ? 0 : 1 - Live / (double)Plan.Cells.Length;

        internal Weapon(int id, Blueprint plan, int dens)
        {
            Id = id;
            Plan = plan;
            Dens = dens;
            W = plan.W;
            H = plan.H;
            Mat = new byte[W * H];
            Parts = new byte[W * H];
            Hp = new float[W * H];
            Front = plan.Front;
        }

        // ---------------------------------------------------------------- toạ độ: ô vi ↔ thế giới
        public WeaponPose Pose => new WeaponPose { X = X, Y = Y, Ang = Ang, Flip = Flip };

        public void ToWorld(double lx, double ly, out double x, out double y) => At(Pose).Of(lx, ly, out x, out y);
        internal Placed At(in WeaponPose p) => new Placed(this, p);

        public CellPoint ToLocal(double x, double y)
        {
            double dx = x - X;
            double dy = y - Y;
            double cs = Cos(-Ang);
            double sn = Sin(-Ang);
            return new CellPoint((dx * cs - dy * sn) * Dens + Plan.Front.Lx, (dx * sn + dy * cs) * Dens * Flip + Plan.Front.Ly);
        }

        /// <summary>Đặt ô vi (lx, ly) đúng vào (x, y), nghiêng một góc.</summary>
        public void Pin(double lx, double ly, double x, double y, double ang)
        {
            Ang = WrapAngle(ang);
            double ux = (lx - Plan.Front.Lx) / Dens;
            double uy = (ly - Plan.Front.Ly) / Dens * Flip;
            double cs = Cos(Ang), sn = Sin(Ang);
            X = x - (ux * cs - uy * sn);
            Y = y - (ux * sn + uy * cs);
        }

        public void Centre(out double x, out double y) => ToWorld(Com.Lx, Com.Ly, out x, out y);

        internal void MoveCentre(double cx, double cy)
        {
            Centre(out double x, out double y);
            X += cx - x;
            Y += cy - y;
        }

        internal void PutAt(in WeaponPose p)
        {
            X = p.X;
            Y = p.Y;
            Ang = p.Ang;
        }

        // ---------------------------------------------------------------- ô vi
        internal int Index(int x, int y) => y * W + x;

        /// <summary>Ô vi chứa điểm này; −1 nếu ở ngoài lưới.</summary>
        internal int CellAt(double lx, double ly)
        {
            int x = Floor(lx), y = Floor(ly);
            return x >= 0 && y >= 0 && x < W && y < H ? y * W + x : -1;
        }

        /// <summary>Ô này nằm ngoài rìa: cạnh nó có chỗ trống.</summary>
        internal bool Exposed(int x, int y) => x == 0 || y == 0 || x == W - 1 || y == H - 1 || Mat[Index(x - 1, y)] == 0
            || Mat[Index(x + 1, y)] == 0 || Mat[Index(x, y - 1)] == 0 || Mat[Index(x, y + 1)] == 0;

        /// <summary>Số ô vi của chất này còn trên vũ khí, kể cả vụn.</summary>
        public int CellsOf(byte mat)
        {
            int n = Scrap[mat];
            foreach (byte m in Mat)
                if (m == mat) n++;
            return n;
        }

        // ---------------------------------------------------------------- khoảng nghỉ giữa hai lần trúng
        internal struct Cooldown
        {
            public CoolKind Kind;
            public Entity Who;
            public int Weapon;
            public double Left;
        }

        internal enum CoolKind : byte { Terrain, Body, Weapon }

        int CoolAt(CoolKind kind, Entity who, int weapon) =>
            Cools.FindIndex(c => c.Kind == kind && c.Who == who && c.Weapon == weapon);

        internal bool Cooling(CoolKind kind, Entity who = default, int weapon = 0) => CoolAt(kind, who, weapon) >= 0;

        internal void Cool(CoolKind kind, double seconds, Entity who = default, int weapon = 0)
        {
            var c = new Cooldown { Kind = kind, Who = who, Weapon = weapon, Left = seconds };
            int at = CoolAt(kind, who, weapon);
            if (at < 0) Cools.Add(c);
            else Cools[at] = c;
        }

        internal void TickCools(double dt)
        {
            for (int k = Cools.Count - 1; k >= 0; k--)
            {
                Cooldown c = Cools[k];
                if (c.Left <= dt)
                {
                    Cools.RemoveAt(k);
                    continue;
                }
                c.Left -= dt;
                Cools[k] = c;
            }
        }

        // ---------------------------------------------------------------- lưu và nạp
        /// <summary>Mọi thứ trừ phần suy ra được từ các ô.</summary>
        internal void Sync(StateSync s, EntitySync entity)
        {
            s.Str(ref Name);
            s.Bool(ref Fragment, "fragment");
            s.Array(Mat, "mat");
            s.Array(Parts, "role");
            s.Array(Hp, "hp");
            Scrap.Sync(s);
            s.F64(ref X, "x");
            s.F64(ref Y, "y");
            s.F64(ref Ang, "ang");
            s.F64(ref Vx, "vx");
            s.F64(ref Vy, "vy");
            s.F64(ref Vang, "vang");
            s.I32(ref Flip, "flip");
            Prev.Sync(s, "prev");
            s.F64(ref Front.Lx, "front.lx");
            s.F64(ref Front.Ly, "front.ly");
            CellPoint back = Back ?? default;
            bool has = Back != null;
            s.Bool(ref has, "back");
            if (has)
            {
                s.F64(ref back.Lx, "back.lx");
                s.F64(ref back.Ly, "back.ly");
            }
            Back = has ? back : (CellPoint?)null;
            int state = (int)State;
            s.I32(ref state, "state");
            State = (WeaponState)state;
            s.Maybe(ref Lodged, x => x.Sync(s), "lodged");
            entity(s, ref Holder, "holder");
            entity(s, ref Thrower, "thrower");
            s.Bool(ref Dead, "dead");
            s.Bool(ref Flying, "flying");
            s.F64(ref Coherence, "coherence");
            s.F64(ref ThrowIgnore, "throwIgnore");
            s.F64(ref SwingArc, "swingArc");
            s.F64(ref ThrustAcc, "thrustAcc");
            s.I32(ref OriginalEdge, "origEdge");
            s.I32(ref RestCount, "restN");
            s.I32(ref HeldFrame, "heldFrame");
            s.I32(ref SinceContact, "sinceContact");
            s.Bool(ref Contact, "contact");
            WeaponPose rest = RestAt ?? default;
            has = RestAt != null;
            s.Bool(ref has, "restAt");
            if (has) rest.Sync(s, "restAt");
            RestAt = has ? rest : (WeaponPose?)null;
            int cools = s.Count(Cools.Count, "cools");
            if (s.Reading) Cools.Clear();
            for (int k = 0; k < cools; k++)
            {
                Cooldown c = s.Reading ? default : Cools[k];
                int kind = (int)c.Kind;
                s.I32(ref kind, "cool.kind");
                c.Kind = (CoolKind)kind;
                entity(s, ref c.Who, "cool.who");
                s.I32(ref c.Weapon, "cool.weapon");
                s.F64(ref c.Left, "cool.left");
                if (s.Reading) Cools.Add(c);
            }
        }
    }

    /// <summary>
    /// Ghi và đọc một tham chiếu tới nhân vật trong bản chụp. Engine vũ khí không biết nhân vật lưu ra sao nên nhờ module ngoài.
    /// </summary>
    public delegate void EntitySync(StateSync s, ref Entity e, string label);
}
