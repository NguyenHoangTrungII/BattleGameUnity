using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using Battle.State;
using static Battle.Matter.GridSpec;

namespace Battle.Embody
{
    /// <summary>
    /// Thế giới pixel dưới mắt của cơ thể: chỗ nào rắn, mặt đất ở đâu và trơn tới đâu, bốc được gì, trả lại thế nào.
    /// <para>Vật chất được bảo toàn: mỗi ô đã bốc khỏi lưới ghi vào <see cref="Held"/> và chỉ trả về đúng ngần ấy ô. Máu, mồ hôi, vụn áo
    /// là hình ảnh, không thành vật chất.</para>
    /// </summary>
    sealed class PixelBodyHost : IBodyHost
    {
        const int SparkGold = 0xffd27a;
        readonly EmbodyWorld _w;
        readonly MatterWorld _m;
        readonly CellGrid _g;
        readonly GroundDef[] _ground;
        readonly bool[] _movable;
        readonly SimRandom _fx = new SimRandom(1);
        readonly EventQueue<BodyBitFx> _bits;
        readonly EventQueue<BodySparkFx> _sparks;
        readonly EventQueue<BodySlashFx> _slashes;
        readonly EventQueue<BodyNoteFx> _notes;
        readonly List<int> _queue = new List<int>();
        readonly HashSet<int> _seen = new HashSet<int>();
        readonly List<int> _taken = new List<int>();

        /// <summary>Số ô của từng chất đang ở ngoài lưới vì có bàn tay đã bốc.</summary>
        public readonly int[] Held;

        public PixelBodyHost(EmbodyWorld w, World world)
        {
            _w = w;
            _m = w.Actors.Matter;
            _g = _m.Cells;
            _ground = w.Def.Body.Ground;
            MaterialTable table = _m.Table;
            Held = new int[table.Count];
            _movable = new bool[table.Count];
            for (int m = 0; m < _movable.Length; m++)
            {
                var kind = (MaterialKind)table.Kind[m];
                _movable[m] = kind == MaterialKind.Solid || kind == MaterialKind.Powder || kind == MaterialKind.Liquid;
            }
            _bits = world.Events<BodyBitFx>();
            _sparks = world.Events<BodySparkFx>();
            _slashes = world.Events<BodySlashFx>();
            _notes = world.Events<BodyNoteFx>();
        }

        public void Clear() => Array.Clear(Held, 0, Held.Length);

        internal void Sync(StateSync s)
        {
            for (int m = 0; m < Held.Length; m++) s.I32(ref Held[m], "held" + m);
        }

        public double Random() => _m.Random.Next();
        public double FxRandom() => _fx.Next();

        // ---------------------------------------------------------------- nhìn
        static byte At(byte[] mat, int x, int y) => x < 0 || x >= GW || y < 0 || y >= GH ? Mat.Bed : mat[y * GW + x];

        bool Solid(int x, int y)
        {
            if (x < 0 || x >= GW || y >= GH) return true;
            if (y < 0) return false;
            int i = y * GW + x;
            return _g.Dyn[i] != 0 || _m.Table.Blocks[_g.Mat[i]] && (_m.Rules.JsParity || !_g.IsDebris(x, y));
        }

        public bool IsSolid(double x, double y) => Solid(DMath.Floor(x), DMath.Floor(y));
        public bool IsWater(double x, double y) => At(_g.Mat, DMath.Floor(x), DMath.Floor(y)) == Mat.Water;

        public CellSample Cell(double x, double y)
        {
            int ix = DMath.Floor(x), iy = DMath.Floor(y);
            byte m = At(_g.Mat, ix, iy);
            return new CellSample { Solid = Solid(ix, iy), Mat = m, Mu = _ground[m].Friction, Sink = _ground[m].Sink };
        }

        /// <summary>
        /// Mặt nền gần <paramref name="yHint"/> nhất: đang ở trong đất thì trồi lên (tối đa 18 ô), đang ở trên không thì dò
        /// xuống. Bản JS dò từ 18 ô phía trên xuống nên lấy nhầm trần thấp làm nền: đứng dưới trần thấp hơn 25 ô là kẹt, có khi
        /// lọt xuống dưới sàn.
        /// </summary>
        int Surface(int x, double yHint)
        {
            x = DMath.Clamp(x, 0, GW - 1);
            int top = Math.Max(0, DMath.Floor(yHint - 18)), y = top;
            if (!_m.Rules.JsParity)
            {
                y = DMath.Clamp(DMath.Floor(yHint), 0, GH - 1);
                while (y > top && Solid(x, y) && Solid(x, y - 1)) y--;
            }
            while (y < GH - 1 && !Solid(x, y)) y++;
            return y;
        }

        public double SurfaceY(double x, double yHint) => Surface(DMath.Floor(x), yHint);

        public GroundSample Ground(double x, double yHint)
        {
            int ix = DMath.Clamp(DMath.Floor(x), 2, GW - 3);
            int sy = Surface(ix, yHint);
            byte m = At(_g.Mat, ix, sy);
            for (int dy = 1; dy <= 2; dy++)                             // màng nước hay dung nham trên mặt đất
            {
                byte film = At(_g.Mat, ix, sy - dy);
                if (film != Mat.Water && film != Mat.Lava) continue;
                m = film;
                break;
            }
            int left = Surface(ix - 2, sy - 8);
            int right = Surface(ix + 2, sy - 8);
            bool stepLeft = Math.Abs(left - sy) > 4;
            bool stepRight = Math.Abs(right - sy) > 4;
            double run = 4, rise = right - left;
            if (stepLeft && stepRight) rise = 0;
            else if (stepLeft || stepRight)
            {
                run = 2;
                rise = stepLeft ? right - sy : sy - left;
            }
            double inv = 1 / DMath.Hypot(run, rise);
            return new GroundSample
            {
                SurfaceY = sy,
                Nx = rise * inv,
                Ny = -run * inv,
                Mat = m,
                Mu = _ground[m].Friction,
                Sink = _ground[m].Sink,
                Solid = Solid(ix, sy)
            };
        }

        // ---------------------------------------------------------------- bốc và trả
        /// <summary>Múc từ ngọn đống xuống: luôn lấy ô cao nhất đang liền với chỗ đã bốc.</summary>
        public bool Take(double x, double y, int maxCells, bool[] allowed, out TakenMatter taken)
        {
            taken = default;
            int seed = Seed(DMath.Floor(x), DMath.Floor(y), allowed);
            if (seed < 0) return false;
            byte m = _g.Mat[seed];
            _queue.Clear();
            _seen.Clear();
            _taken.Clear();
            _queue.Add(seed);
            _seen.Add(seed);
            while (_queue.Count > 0 && _taken.Count < maxCells)
            {
                int best = 0;
                for (int q = 1; q < _queue.Count; q++)
                    if (_queue[q] < _queue[best]) best = q;
                int i = _queue[best];
                _queue.RemoveAt(best);
                if (_g.Dyn[i] != 0) continue;
                _taken.Add(i);
                Reach(i - GW, m);
                Reach(i - 1, m);
                Reach(i + 1, m);
                Reach(i + GW, m);
            }
            if (_taken.Count == 0) return false;
            double sx = 0, sy = 0;
            foreach (int i in _taken)
            {
                _g.Set(i, Mat.Empty);
                sx += i % GW + .5;
                sy += i / GW + .5;
            }
            Held[m] += _taken.Count;
            _g.Dirty = true;
            taken = new TakenMatter
            {
                Mat = m,
                Cells = _taken.Count,
                X = sx / _taken.Count,
                Y = sy / _taken.Count,
                Color = _m.Table.Defs[m].Color
            };
            return true;
        }

        void Reach(int i, byte m)
        {
            if (i >= 0 && i < N && _g.Mat[i] == m && _seen.Add(i)) _queue.Add(i);
        }

        int Seed(int cx, int cy, bool[] allowed)
        {
            for (int r = 0; r <= 2; r++)
                for (int y = cy - r; y <= cy + r; y++)
                    for (int x = cx - r; x <= cx + r; x++)
                    {
                        if (x < 4 || x >= GW - 4 || y < 1 || y >= GH - 1) continue;
                        int i = y * GW + x;
                        byte m = _g.Mat[i];
                        if (allowed[m] && _movable[m] && _g.Dyn[i] == 0) return i;
                    }
            return -1;
        }

        public void GiveBack(byte mat, double x, double y, double vx, double vy)
        {
            if (Held[mat] < 1)
            {
                Bit(x, y, vx, vy, 1.2, .5, _m.Table.Defs[mat].Color);
                return;
            }
            Held[mat]--;
            _m.Spawn(x, y, mat, vx, vy);
        }

        // ---------------------------------------------------------------- dấu vết
        static readonly int[] SprayColor = { 0x9e1f2a, 0x5aa2f0, 0xe6cf86, 0x8d90a8 };

        /// <summary>
        /// Lửa, khói, hơi là chất khí thật của thế giới (nó không bảo toàn khí). Vụn đá của lớp phủ là sỏi thật khi đang nợ sỏi.
        /// </summary>
        public void Splash(Spray kind, double x, double y, double vx, double vy)
        {
            switch (kind)
            {
                case Spray.Fire: _m.Spawn(x, y, Mat.Fire, vx, vy); break;
                case Spray.Smoke: _m.Spawn(x, y, Mat.Smoke, vx, vy); break;
                case Spray.Steam: _m.Spawn(x, y, Mat.Steam, vx, vy); break;
                case Spray.Gravel when Held[Mat.Gravel] >= 1: GiveBack(Mat.Gravel, x, y, vx, vy); break;
                default: Bit(x, y, vx, vy, kind == Spray.Blood ? 2.5 : 1.2, .5, SprayColor[(int)kind]); break;
            }
        }

        bool Seen => _m.Fx.Enabled;

        void Bit(double x, double y, double vx, double vy, double life, double size, int rgb)
        {
            if (Seen) _bits.Emit(new BodyBitFx { X = x, Y = y, Vx = vx, Vy = vy, Life = life, Size = size, Rgb = rgb });
        }

        public void Debris(double x, double y, byte r, byte g, byte b, double vx, double vy, int dens) =>
            Bit(x, y, vx, vy, 6, 1.0 / Math.Max(1, dens), r << 16 | g << 8 | b);

        public void Spark(double x, double y, double vx, double vy, double life, int color)
        {
            if (Seen) _sparks.Emit(new BodySparkFx { X = x, Y = y, Vx = vx, Vy = vy, Life = life, Rgb = color });
        }

        /// <summary>Chùm tia vàng toé ra khi một chi trúng đòn.</summary>
        public void HitSparks(double x, double y, int dir)
        {
            for (int k = 0; k < 6; k++) Spark(x, y, (FxRandom() - .5) * 70 + dir * 30, -15 - FxRandom() * 35, .22, SparkGold);
        }

        public void Slash(double x0, double y0, double x1, double y1, bool blocked)
        {
            if (Seen) _slashes.Emit(new BodySlashFx { X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Blocked = blocked });
        }

        public void Note(string text, double x, double y, int color)
        {
            if (Seen) _notes.Emit(new BodyNoteFx { Text = text, X = x, Y = y - 4, Rgb = color });
        }

        public void Cast(LivingBody body, in PalmCast cast) => _w.PalmBurst(body, cast);
    }
}
