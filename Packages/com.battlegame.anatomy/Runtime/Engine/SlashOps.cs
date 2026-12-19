using System.Collections.Generic;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Một nhát chém: đoạn thẳng, lực, và cách nó chọn phần thân.</summary>
    public struct Slash
    {
        public double X0, Y0, X1, Y1, Force;
        /// <summary>Chém xuyên mọi thứ trên đường đi. Bình thường lưỡi chỉ cắt MỘT chi: chi đầu tiên nó chạm.</summary>
        public bool Cleave;
        /// <summary>Chỉ nhắm chi gần người xem, thân giữa, hay chi phía sau. Auto = cái nào che ngoài thì trúng trước.</summary>
        public DepthLayer Layer;
    }

    public struct SlashResult
    {
        public bool Hit;
        /// <summary>Số ô bị cắt, số ô chỉ nứt.</summary>
        public int Cut, Cracked;
        /// <summary>Mô đã chặn lưỡi, null = đi hết đường.</summary>
        public TissueDef Blocker;
    }

    /// <summary>
    /// Lưỡi đi từng bước nhỏ dọc đường chém, mỗi ô mô nó cắt ăn bớt lực. Gặp mô cứng hơn lực còn lại thì dừng ở đó. Cắt qua khớp thì đứt
    /// luôn các mối nối, chi rơi ra.
    /// </summary>
    sealed class SlashOps
    {
        readonly BodyWorld _w;
        public SlashOps(BodyWorld w) { _w = w; }

        struct Target
        {
            public MicroGrid Grid;
            /// <summary>null = mảnh rời.</summary>
            public Victim Victim;
            public int Chain;
        }

        /// <summary>Một cơ thể nằm trên đường chém.</summary>
        sealed class Victim
        {
            public LivingBody Body;
            /// <summary>Chuỗi khớp đầu tiên lưỡi chạm vào; các bước sau chỉ cắt tiếp chuỗi đó. −2 = chưa chạm gì.</summary>
            public int Lock = NoLock;
            public int Parts;
            public bool Hit, Broken;
        }

        /// <summary>Trung bình chỗ lưỡi chạm trên một đoạn thân, để tính mô-men.</summary>
        sealed class Impact
        {
            public LivingBody Body;
            public PartId Part;
            public double X, Y;
            public int N;
        }

        const int NoLock = -2, TrunkChain = -1;
        readonly List<Target> _targets = new List<Target>();
        readonly List<Victim> _victims = new List<Victim>(), _hit = new List<Victim>();
        readonly List<Impact> _impacts = new List<Impact>();
        readonly List<RigidPiece> _cutPieces = new List<RigidPiece>();
        readonly HashSet<int> _visited = new HashSet<int>();

        Slash _s;
        double _ux, _uy, _force, _stopX, _stopY, _lastX, _lastY;
        SlashResult _result;

        static int ChainOf(LivingBody b, PartId part) => b.Skeleton.Joints.Of(part) is Joint j ? (int)j.Def.Chain : TrunkChain;

        static DepthLayer LayerOf(PartId part)
        {
            if (part == PartId.Cloak) return DepthLayer.Back;
            Side? side = Sides.Of(part);
            return side == null ? DepthLayer.Core : side == Side.Front ? DepthLayer.Front : DepthLayer.Back;
        }

        public SlashResult Run(IReadOnlyList<LivingBody> bodies, in Slash slash)
        {
            _s = slash;
            _result = default;
            _force = slash.Force;
            double dx = slash.X1 - slash.X0;
            double dy = slash.Y1 - slash.Y0;
            double length = Or(Hypot(dx, dy), 1);
            _ux = dx / length;
            _uy = dy / length;
            _stopX = slash.X1;
            _stopY = slash.Y1;
            Gather(bodies);
            if (_targets.Count > 0)
            {
                Sweep(length);
                if (_force > 16) CutSeams();
            }
            _w.Host.Slash(slash.X0, slash.Y0, _stopX, _stopY, _result.Blocker != null);
            if (_targets.Count > 0) Settle();
            return _result;
        }

        // ------------------------------------------------------------------------------------------------ tìm mục tiêu
        void Gather(IReadOnlyList<LivingBody> bodies)
        {
            _targets.Clear();
            _victims.Clear();
            _hit.Clear();
            _impacts.Clear();
            _cutPieces.Clear();
            _visited.Clear();
            double minX = Min(_s.X0, _s.X1) - 14;
            double maxX = Max(_s.X0, _s.X1) + 14;
            double minY = Min(_s.Y0, _s.Y1) - 14;
            double maxY = Max(_s.Y0, _s.Y1) + 14;
            foreach (LivingBody b in bodies)
            {
                if (!b.Alive || b.X + 14 < minX || b.X - 14 > maxX || b.Y + 22 < minY || b.Y - 6 > maxY) continue;
                var v = new Victim { Body = b };
                _victims.Add(v);
                for (int k = b.Parts.Order.Length - 1; k >= 0; k--)     // từ ngoài vào trong: chi phía trước đỡ lưỡi trước
                {
                    BodyPart p = b.Parts.Order[k];
                    if (p.LiveCount == 0 || _s.Layer != DepthLayer.Auto && LayerOf(p.Id) != _s.Layer) continue;
                    _targets.Add(new Target { Grid = p, Victim = v, Chain = ChainOf(b, p.Id) });
                }
            }
            foreach (RigidPiece r in _w.Pieces)
                if (!r.Dead && r.LiveCount > 0 && r.Wx + 12 >= minX && r.Wx - 12 <= maxX && r.Wy + 12 >= minY && r.Wy - 12 <= maxY)
                    _targets.Add(new Target { Grid = r });
        }

        // ------------------------------------------------------------------------------------------------ lưỡi đi qua mô
        void Sweep(double length)
        {
            int dens = _targets[0].Grid.Dens;
            int steps = System.Math.Max(2, Ceil(length * dens * 1.8));
            double width = Max(0.36, 1.15 / dens);
            for (int s = 0; s <= steps; s++)
            {
                double x = Lerp(_s.X0, _s.X1, (double)s / steps);
                double y = Lerp(_s.Y0, _s.Y1, (double)s / steps);
                for (int edge = 0; edge < 3; edge++)                    // sống lưỡi rồi hai mép
                {
                    double off = edge == 0 ? 0 : edge == 1 ? -width : width;
                    if (!Touch(x - _uy * off, y + _ux * off, edge == 0)) return;
                }
            }
        }

        /// <summary>Lưỡi chạm điểm (x, y). False = lưỡi dừng hẳn.</summary>
        bool Touch(double x, double y, bool spine)
        {
            for (int k = 0; k < _targets.Count; k++)
            {
                Target t = _targets[k];
                MicroGrid g = t.Grid;
                if (t.Victim != null && !_s.Cleave && t.Victim.Lock != NoLock && t.Victim.Lock != t.Chain) continue;
                LocalPoint at = g.ToLocal(x, y);
                int ix = Round(at.Lx), iy = Round(at.Ly);
                if (ix < 0 || ix >= g.W || iy < 0 || iy >= g.H || g.Layer[iy * g.W + ix] == Tissue.Empty) continue;
                if (t.Victim != null)
                {
                    if (t.Victim.Lock == NoLock) t.Victim.Lock = t.Chain;
                    t.Victim.Parts |= 1 << ((BodyPart)g).Idx;
                }
                if (_visited.Add(k << 16 | iy * g.W + ix) && !Bite(t, ix, iy, x, y, spine)) return false;
                if (!_s.Cleave) return true;
            }
            return true;
        }

        bool Bite(in Target t, int ix, int iy, double x, double y, bool spine)
        {
            MicroGrid g = t.Grid;
            int i = iy * g.W + ix;
            byte lv = g.Layer[i];
            TissueDef def = _w.Def.Tissues[lv];
            double cap = _w.Tissue.Cap(g, i), ratio = _force / cap;
            _result.Hit = true;
            _lastX = x;
            _lastY = y;
            if (t.Victim != null) Remember(t.Victim, ((BodyPart)g).Id, x, y);
            g.Load[i] = (float)Max(g.Load[i], _force);
            int stress = Clamp(Round(ratio * 170), 0, 255);
            if (stress > g.Stress[i])
            {
                g.Stress[i] = (byte)stress;
                g.Version++;
            }

            double tired = ((ratio - 1) * 95 + 24) * (1 - def.Flex);
            if (ratio > 1.6 || ratio > 1.0 && g.Fatigue[i] + tired >= 200)
            {
                _w.Tissue.Break(g, ix, iy, _ux * Min(110, _force * .3), _uy * Min(90, _force * .25), 5.0);
                _result.Cut++;
                if (t.Victim != null) t.Victim.Broken = true;
                else if (!_cutPieces.Contains((RigidPiece)g)) _cutPieces.Add((RigidPiece)g);
                _force -= cap * (spine ? .24 : .05);
                return _force > 12 || Stop(x, y);
            }
            _result.Blocker = def;
            if (ratio <= 1.0)
            {
                Sparks(x, y, 6, 45, 55, 50, 24, 40, .30, lv == Tissue.Stone ? 0xffd27a : 0xd6f5ff);
                return Stop(x, y);
            }
            g.Fatigue[i] = (float)Min(200, g.Fatigue[i] + tired);
            g.Version++;
            g.Awake = true;
            if (lv == Tissue.Skin || def.Organic && _w.Tissue.IsOpenWound(g, ix, iy)) _w.Tissue.Wound(g, i, lv == Tissue.Skin ? 1.5 : 3.5);
            _result.Cracked++;
            Sparks(x, y, 4, 35, 45, 40, 20, 35, .26, lv == Tissue.Stone ? 0xf0d3a8 : 0xffffff);
            _force *= spine ? .42 : .75;
            return _force >= cap * .75 || Stop(x, y);
        }

        bool Stop(double x, double y)
        {
            _stopX = x;
            _stopY = y;
            return false;
        }

        void Remember(Victim v, PartId part, double x, double y)
        {
            MarkHit(v);
            Impact at = null;
            foreach (Impact i in _impacts)
                if (i.Body == v.Body && i.Part == part) at = i;
            if (at == null) _impacts.Add(at = new Impact { Body = v.Body, Part = part });
            at.X += x;
            at.Y += y;
            at.N++;
        }

        void MarkHit(Victim v)
        {
            if (v.Hit) return;
            v.Hit = true;
            _hit.Add(v);
        }

        void Sparks(double x, double y, int count, double back, double backVar, double side, double up, double upVar, double life,
            int color)
        {
            IBodyHost host = _w.Host;
            for (int k = 0; k < count; k++)
                host.Spark(x, y, -_ux * (back + host.FxRandom() * backVar) + (host.FxRandom() - .5) * side, -up - host.FxRandom() * upVar,
                    life, color);
        }

        // ------------------------------------------------------------------------------------------------ cắt khớp
        void CutSeams()
        {
            double reach = Max(0.45, Max(0.36, 1.15 / _targets[0].Grid.Dens) * 1.15);
            foreach (Victim v in _victims)
            {
                if (_force <= 16) return;
                if (v.Lock == NoLock && !_s.Cleave) continue;
                LivingBody b = v.Body;
                Seam[] seams = b.Plan.Seams;
                for (int k = 0; k < seams.Length && _force > 16; k++)
                    if (b.SeamAlive[k] != 0 && InScope(v, seams[k]) && Crosses(b, seams[k], reach)) CutSeam(v, k);
            }
        }

        /// <summary>Không bao giờ cắt nhầm khớp của chi khác.</summary>
        bool InScope(Victim v, in Seam s)
        {
            LivingBody b = v.Body;
            BodyPart pa = b.Parts.Order[s.PartA];
            BodyPart pb = b.Parts.Order[s.PartB];
            if (pa.Layer[s.CellA] == 0 || pb.Layer[s.CellB] == 0) return false;
            if (_s.Cleave) return _s.Layer == DepthLayer.Auto || LayerOf(pb.Id) == _s.Layer;
            return ChainOf(b, pb.Id) == v.Lock && (v.Parts & (1 << s.PartA | 1 << s.PartB)) != 0;
        }

        bool Crosses(LivingBody b, in Seam s, double reach)
        {
            BodyPart pa = b.Parts.Order[s.PartA];
            BodyPart pb = b.Parts.Order[s.PartB];
            Point a = pa.ToWorld(s.CellA % pa.W, s.CellA / pa.W);
            Point c = pb.ToWorld(s.CellB % pb.W, s.CellB / pb.W);
            return Intersects(_s.X0, _s.Y0, _stopX, _stopY, a.X, a.Y, c.X, c.Y)
                || Distance((a.X + c.X) * 0.5, (a.Y + c.Y) * 0.5, _s.X0, _s.Y0, _stopX, _stopY) <= reach;
        }

        static double Turn(double ox, double oy, double x1, double y1, double x2, double y2) =>
            (x1 - ox) * (y2 - oy) - (y1 - oy) * (x2 - ox);

        static bool Intersects(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
        {
            double d1 = Turn(cx, cy, dx, dy, ax, ay);
            double d2 = Turn(cx, cy, dx, dy, bx, by);
            double d3 = Turn(ax, ay, bx, by, cx, cy);
            double d4 = Turn(ax, ay, bx, by, dx, dy);
            return (d1 > 0 && d2 < 0 || d1 < 0 && d2 > 0) && (d3 > 0 && d4 < 0 || d3 < 0 && d4 > 0);
        }

        static double Distance(double x, double y, double ax, double ay, double bx, double by)
        {
            double vx = bx - ax, vy = by - ay, l2 = vx * vx + vy * vy;
            if (l2 < 1e-9) return Hypot(x - ax, y - ay);
            double t = Clamp(((x - ax) * vx + (y - ay) * vy) / l2, 0, 1);
            return Hypot(x - (ax + t * vx), y - (ay + t * vy));
        }

        void CutSeam(Victim v, int k)
        {
            LivingBody b = v.Body;
            Seam s = b.Plan.Seams[k];
            BodyPart pa = b.Parts.Order[s.PartA];
            BodyPart pb = b.Parts.Order[s.PartB];
            double cap = Min(_w.Tissue.Cap(pa, s.CellA), _w.Tissue.Cap(pb, s.CellB)) * 0.75;
            if (_force <= cap) return;
            b.SeamAlive[k] = 0;
            _force = Max(0, _force - cap * 0.03);
            MarkHit(v);
            v.Broken = true;
            Bare(pa, s.CellA);
            Bare(pb, s.CellB);
        }

        void Bare(BodyPart p, int i)
        {
            TissueDef t = _w.Def.Tissues[p.Layer[i]];
            if (!t.Organic) return;
            _w.Tissue.Wound(p, i, 4.5);
            p.Version++;
            if (t.Bleeds) p.Awake = true;
        }

        // ------------------------------------------------------------------------------------------------ hậu quả
        void Settle()
        {
            double twist = Clamp(_s.Force * 1.15, 80, 650);
            foreach (Impact i in _impacts)
            {
                _w.Skeleton.ApplyImpact(i.Body, i.Part, i.X / i.N, i.Y / i.N, _ux * twist, _uy * twist);
                if (i.Part == PartId.Head && _s.Force >= 40) _w.Reflex.OnHeadImpact(i.Body, _s.Force, _ux);
            }
            var push = new Point(_ux * Clamp(_s.Force * .22, 24, 115), _uy * Clamp(_s.Force * .16, -80, 60) - 14);
            foreach (Victim v in _hit)
            {
                LivingBody b = v.Body;
                double mass = Max(0.35, b.Locomotion.MassRatio);
                double dvx = _ux * Clamp(_s.Force * .11, 14, 65) / mass;
                double dvy = -Clamp(_s.Force * .03, 4, 18) / mass;
                b.Vx += dvx;
                b.Vy += dvy;
                _w.Reflex.OnImpulse(b, dvx);
                if (v.Broken) _w.Connectivity.Solve(b, push);
                else _w.Skeleton.SyncJoints(b);
            }
            foreach (RigidPiece r in _cutPieces)
            {
                if (r.Dead) continue;
                r.Vx += _ux * Clamp(_s.Force * .09, 12, 55);
                r.Vy -= 10;
                r.Vang += (_w.Host.Random() - .5) * 6;
                _w.Connectivity.SolvePiece(r, push);
            }
            if (!_result.Hit) return;
            TissueDef block = _result.Blocker;
            string text = block == null ? "CHÉM XUYÊN" : (_result.Cracked > 0 ? "NỨT " : "BỊ CHẶN: ") + block.Name.ToUpperInvariant();
            _w.Host.Note(text, _lastX, _lastY, block != null ? 0x90f0dc : 0xff7a55);
        }
    }
}
