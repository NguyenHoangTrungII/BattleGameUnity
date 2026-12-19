using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Battle.Anatomy;
using Battle.Model;
using Battle.Numerics;
using Battle.State;

namespace Battle.Tests
{
    /// <summary>
    /// Thế giới mẫu để chạy cơ thể MỘT MÌNH, không có game: một lưới ô đứng yên, biết đâu là đất, đâu là nước, và bốc đất được. Giống hệt
    /// thế giới trong tools/golden-recorder/body-lab.js.
    /// </summary>
    public sealed class BodyLab : IBodyHost
    {
        public const int W = 480, H = 256;
        public const double Dt = 1.0 / 60;

        public readonly byte[] Grid = new byte[W * H];
        public readonly BodyDef Def;
        public readonly BodyWorld World;
        public readonly SimRandom Rng;
        public readonly List<string> Notes = new List<string>();
        /// <summary>Số ô đã bốc, số hạt đã trả, số lần tung phép bằng lòng bàn tay.</summary>
        public int Taken, Given, Casts;

        public BodyLab(BodyDef def, int seed = 1)
        {
            Def = def;
            Rng = new SimRandom(seed);
            World = new BodyWorld(def, this);
        }

        public void Fill(int x0, int y0, int x1, int y1, byte mat)
        {
            for (int y = Math.Max(0, y0); y <= Math.Min(H - 1, y1); y++)
                for (int x = Math.Max(0, x0); x <= Math.Min(W - 1, x1); x++) Grid[y * W + x] = mat;
        }

        public LivingBody Spawn(string build, double x, int face = 1)
        {
            LivingBody b = World.Create(9001 + World.Bodies.Count, build, x, SurfaceY(x, 40) - 18.2, face);
            World.Bodies.Add(b);
            return b;
        }

        /// <summary>Một khung của cả thế giới; <paramref name="inputs"/> theo thứ tự các thân.</summary>
        public void Step(params BodyInput[] inputs)
        {
            World.Frame++;
            World.StepWorld(Dt);
            for (int k = 0; k < World.Bodies.Count; k++)
                if (World.Bodies[k].Alive) World.Step(World.Bodies[k], k < inputs.Length ? inputs[k] : BodyInput.Idle, Dt);
        }

        // ---------------------------------------------------------------- cổng ra thế giới
        static int Cell(double v) => DMath.Floor(v);
        byte At(int x, int y) => x < 0 || x >= W || y < 0 || y >= H ? Mat.Bed : Grid[y * W + x];
        static bool Hard(byte m) => m != Mat.Empty && m != Mat.Water;

        public double Random() => Rng.Next();
        public double FxRandom() => .5;

        public bool IsSolid(double x, double y)
        {
            int ix = Cell(x), iy = Cell(y);
            return ix < 0 || ix >= W || iy >= H || iy >= 0 && Hard(Grid[iy * W + ix]);
        }

        CellSample IBodyHost.Cell(double x, double y)
        {
            byte m = At(Cell(x), Cell(y));
            return new CellSample { Solid = IsSolid(x, y), Mat = m, Mu = Def.Ground[m].Friction, Sink = Def.Ground[m].Sink };
        }

        public double SurfaceY(double x, double yHint)
        {
            int ix = DMath.Clamp(Cell(x), 0, W - 1);
            int y = Math.Max(0, Cell(yHint - 18));
            while (y < H - 1 && !IsSolid(ix, y)) y++;
            return y;
        }

        public GroundSample Ground(double x, double yHint)
        {
            int ix = DMath.Clamp(Cell(x), 2, W - 3);
            int sy = (int)SurfaceY(ix, yHint);
            byte m = At(ix, sy);
            if (At(ix, sy - 1) == Mat.Water || At(ix, sy - 2) == Mat.Water) m = Mat.Water;
            double left = SurfaceY(ix - 2, sy - 8);
            double right = SurfaceY(ix + 2, sy - 8);
            double dx = 4;
            double dy = right - left;
            bool jumpLeft = Math.Abs(left - sy) > 4;
            bool jumpRight = Math.Abs(right - sy) > 4;
            if (jumpLeft && jumpRight) dy = 0;
            else if (jumpLeft || jumpRight)
            {
                dx = 2;
                dy = jumpLeft ? right - sy : sy - left;
            }
            double inv = 1 / DMath.Hypot(dx, dy);
            return new GroundSample
            {
                SurfaceY = sy,
                Nx = dy * inv,
                Ny = -dx * inv,
                Mat = m,
                Mu = Def.Ground[m].Friction,
                Sink = Def.Ground[m].Sink,
                Solid = IsSolid(ix, sy)
            };
        }

        public bool IsWater(double x, double y) => At(Cell(x), Cell(y)) == Mat.Water;

        public bool Take(double x, double y, int maxCells, bool[] allowed, out TakenMatter taken)
        {
            taken = default;
            int at = FirstCell(Cell(x), Cell(y), allowed);
            if (at < 0) return false;
            byte m = Grid[at];
            var queue = new List<int> { at };
            var seen = new HashSet<int>(queue);
            double sx = 0, sy = 0;
            while (queue.Count > 0 && taken.Cells < maxCells)
            {
                int best = 0;
                for (int q = 1; q < queue.Count; q++)
                    if (queue[q] < queue[best]) best = q;
                int i = queue[best];
                queue.RemoveAt(best);
                foreach (int j in new[] { i - W, i - 1, i + 1, i + W })
                    if (j >= 0 && j < Grid.Length && Grid[j] == m && seen.Add(j)) queue.Add(j);
                Grid[i] = Mat.Empty;
                taken.Cells++;
                sx += i % W + .5;
                sy += i / W + .5;
            }
            Taken += taken.Cells;
            taken.Mat = m;
            taken.X = sx / taken.Cells;
            taken.Y = sy / taken.Cells;
            taken.Color = 0x8d90a8;
            return true;
        }

        int FirstCell(int cx, int cy, bool[] allowed)
        {
            for (int r = 0; r <= 2; r++)
                for (int y = cy - r; y <= cy + r; y++)
                    for (int x = cx - r; x <= cx + r; x++)
                        if (x >= 4 && x < W - 4 && y >= 1 && y < H - 1 && allowed[Grid[y * W + x]]) return y * W + x;
            return -1;
        }

        public void GiveBack(byte mat, double x, double y, double vx, double vy) => Given++;

        public void Splash(Spray kind, double x, double y, double vx, double vy)
        {
            if (kind == Spray.Gravel) Given++;
        }

        public void Debris(double x, double y, byte r, byte g, byte b, double vx, double vy, int dens) { }
        public void Spark(double x, double y, double vx, double vy, double life, int color) { }
        public void Slash(double x0, double y0, double x1, double y1, bool blocked) { }
        public void Note(string text, double x, double y, int color) => Notes.Add(text);
        public void Cast(LivingBody body, in PalmCast cast) => Casts++;

        public void Write(StateWriter w)
        {
            World.Sync(new StateSync(w));
            w.I32(Taken, "taken");
            w.I32(Given, "given");
            w.I32(Casts, "casts");
        }
    }

    /// <summary>Vết một mình: thế giới đầu trận, ý của từng thân, đòn từ ngoài, và mã băm toàn bộ trạng thái sau mỗi khung.</summary>
    public sealed class BodyTrace
    {
        struct Event
        {
            public int Op, Body;
            public double[] V;
        }

        struct Birth
        {
            public int Id, Face;
            public string Build;
            public double X, Y;
        }

        readonly List<Event[]> _events = new List<Event[]>();
        readonly List<BodyInput?[]> _inputs = new List<BodyInput?[]>();
        readonly List<uint> _hash = new List<uint>();
        readonly byte[] _grid = new byte[BodyLab.W * BodyLab.H];
        readonly Birth[] _births;
        readonly int _seed;
        public readonly string Name;
        public int Frames => _hash.Count;

        public BodyTrace(Stream gz)
        {
            byte[] raw;
            using (var z = new GZipStream(gz, CompressionMode.Decompress)) using (var ms = new MemoryStream())
            {
                z.CopyTo(ms);
                raw = ms.ToArray();
            }
            var r = new StateReader(raw);
            if (r.I32() != ('B' | 'G' << 8 | 'L' << 16 | '1' << 24)) throw new InvalidDataException("không phải vết BGL1");
            Name = r.Str();
            _seed = r.I32();
            r.Array1(_grid);
            _births = new Birth[r.I32()];
            for (int k = 0; k < _births.Length; k++)
                _births[k] = new Birth { Id = r.I32(), Build = r.Str(), X = r.F64(), Y = r.F64(), Face = r.I32() };
            int frames = r.I32();
            for (int f = 0; f < frames; f++)
            {
                var events = new Event[r.U8()];
                for (int k = 0; k < events.Length; k++)
                {
                    events[k] = new Event { Op = r.U8(), Body = r.U8(), V = new double[r.U8()] };
                    for (int q = 0; q < events[k].V.Length; q++) events[k].V[q] = r.F64();
                }
                _events.Add(events);
                _inputs.Add(Array.ConvertAll(_births, _ => ReadInput(r)));
                _hash.Add((uint)r.I32());
            }
        }

        internal static BodyInput? ReadInput(StateReader r)
        {
            if (!r.Bool()) return null;
            var i = new BodyInput { MoveDir = r.I32(), Assist = r.F64() };
            i.Balance.LeanX = r.I32();
            i.Balance.Pitch = r.I32();
            i.Balance.RollDir = r.I32();
            int bits = r.I32();
            bool Next()
            {
                bool on = (bits & 1) != 0;
                bits >>= 1;
                return on;
            }
            i.Jump = Next();
            i.Sprint = Next();
            i.Balance.StepTrigger = Next();
            i.Balance.Brace = Next();
            i.Balance.StanceLock = Next();
            i.Balance.Manual = Next();
            i.Balance.RiseHold = Next();
            i.Balance.StayLow = Next();
            if (!r.Bool()) return i;
            i.Limbs.Enabled = true;
            i.Limbs.CursorX = r.F64();
            i.Limbs.CursorY = r.F64();
            bits = r.I32();
            i.Limbs.HoverAim = Next();
            i.Limbs.FrontArm = Next();
            i.Limbs.BackArm = Next();
            i.Limbs.FrontKick = Next();
            i.Limbs.BackKick = Next();
            i.Limbs.FrontFootAim = Next();
            i.Limbs.BackFootAim = Next();
            i.Limbs.Stomp = Next();
            i.Limbs.Grab = Next();
            i.Limbs.Lock = Next();
            i.Limbs.ElementCast = Next();
            return i;
        }

        static void Apply(BodyWorld w, in Event e)
        {
            LivingBody b = w.Bodies[e.Body];
            double[] v = e.V;
            switch (e.Op)
            {
                case 0: w.Push(b, v[0], v[1], v[2]); break;
                case 1: w.Crush(b, v[0], v[1], v[2], v[3], v[4], v[5], "ĐÒN"); break;
                case 2:
                    w.Slash(b, new Slash
                    {
                        X0 = v[0],
                        Y0 = v[1],
                        X1 = v[2],
                        Y1 = v[3],
                        Force = v[4],
                        Cleave = v[5] != 0,
                        Layer = (DepthLayer)(int)v[6]
                    });
                    break;
                case 3: w.Heat(b, v[0], v[1], v[2], v[3]); break;
                case 4: w.Wet(b, v[0], v[1], v[2], v[3]); break;
                case 5: w.CoatStone(b, v[0], v[1], v[2]); break;
                default: w.Heal(b, v[0], v[1], v[2]); break;
            }
        }

        /// <summary>
        /// Phát lại. Trả về khung đầu tiên bị lệch, −1 nếu khớp hết; <paramref name="log"/> nhận trạng thái dạng chữ của khung
        /// lệch.
        /// </summary>
        public int Run(BodyDef def, List<string> log = null, Action<BodyLab, int> onFrame = null)
        {
            var lab = new BodyLab(def, _seed);
            Array.Copy(_grid, lab.Grid, _grid.Length);
            BodyWorld w = lab.World;
            foreach (Birth b in _births) w.Bodies.Add(w.Create(b.Id, b.Build, b.X, b.Y, b.Face));
            var writer = new StateWriter();
            for (int f = 0; f < Frames; f++)
            {
                w.Frame = f + 1;
                foreach (Event e in _events[f]) Apply(w, e);
                w.StepWorld(BodyLab.Dt);
                for (int k = 0; k < w.Bodies.Count; k++)
                {
                    LivingBody b = w.Bodies[k];
                    if (!b.Alive || !(_inputs[f][k] is BodyInput input)) continue;
                    if (!input.Limbs.Enabled && input.MoveDir != 0) b.Face = input.MoveDir;
                    w.Step(b, input, BodyLab.Dt);
                }
                onFrame?.Invoke(lab, f);
                writer.Clear();
                lab.Write(writer);
                if (writer.Hash() == _hash[f]) continue;
                if (log != null) lab.Write(new StateWriter { Log = log });
                return f;
            }
            return -1;
        }
    }
}
