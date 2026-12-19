using System;
using System.Collections.Generic;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Đòn đập: lực toả ra từ một điểm, ô gần tâm chịu trước. Mỡ đệm bớt lực, xương gánh phần nặng.</summary>
    sealed class CrushOps
    {
        readonly BodyWorld _w;
        public CrushOps(BodyWorld w) { _w = w; }

        struct Cell
        {
            public MicroGrid Grid;
            public LivingBody Body;
            public int X, Y, Order;
            /// <summary>Cách tâm bao xa, 0..1.</summary>
            public double D;
        }

        readonly List<Cell> _cells = new List<Cell>();
        readonly List<LivingBody> _hit = new List<LivingBody>(), _broken = new List<LivingBody>();
        readonly List<BodyPart> _struck = new List<BodyPart>();
        readonly List<LivingBody> _struckBody = new List<LivingBody>();
        readonly List<RigidPiece> _hitPieces = new List<RigidPiece>(), _brokenPieces = new List<RigidPiece>();
        static readonly Comparison<Cell> NearFirst = (a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.Order.CompareTo(b.Order);

        static void Once<T>(List<T> list, T item)
        {
            if (!list.Contains(item)) list.Add(item);
        }

        /// <summary>
        /// Đập vào (x, y) với vận tốc và lực cho trước, trúng các thân và mảnh rời trong hai danh sách. False = không trúng ô
        /// nào.
        /// </summary>
        public bool Run(IReadOnlyList<LivingBody> bodies, IReadOnlyList<RigidPiece> pieces, double x, double y, double vx, double vy,
            double radius, double force, string label)
        {
            Gather(bodies, pieces, x, y, radius);
            if (_cells.Count == 0) return false;
            _cells.Sort(NearFirst);
            double left = force, soaked = 0;
            int broken = 0, cracked = 0;
            foreach (Cell c in _cells)
            {
                if (left <= 8) break;
                if (c.Grid.Layer[c.Y * c.Grid.W + c.X] != 0) Press(c, vx, vy, ref left, ref soaked, ref broken, ref cracked);
            }
            Settle(x, y, vx, vy, force);
            string what = broken > 0 ? " · VỠ " + broken : cracked > 0 ? " · NỨT " + cracked : "";
            _w.Host.Note(label + what, x, y, soaked > 25 ? 0xf4d35e : 0xff9b55);
            return true;
        }

        void Gather(IReadOnlyList<LivingBody> bodies, IReadOnlyList<RigidPiece> pieces, double x, double y, double radius)
        {
            _cells.Clear();
            _hit.Clear();
            _broken.Clear();
            _struck.Clear();
            _struckBody.Clear();
            _hitPieces.Clear();
            _brokenPieces.Clear();
            foreach (LivingBody b in bodies)
            {
                if (!b.Alive || Abs(b.X - x) > radius + 14 || Abs(b.Y + 9 - y) > radius + 16) continue;
                foreach (BodyPart p in b.Parts.Order) Collect(p, b, x, y, radius);
            }
            foreach (RigidPiece r in pieces)
                if (!r.Dead && Abs(r.Wx - x) <= radius + 14 && Abs(r.Wy - y) <= radius + 14) Collect(r, null, x, y, radius);
        }

        void Collect(MicroGrid g, LivingBody b, double x, double y, double radius)
        {
            var brush = new Brush(g, x, y, radius);
            if (!brush.Touches) return;
            for (int cy = brush.Y0; cy <= brush.Y1; cy++)
                for (int cx = brush.X0; cx <= brush.X1; cx++)
                {
                    double d2 = brush.Distance2(cx, cy);
                    if (d2 > brush.R2 || g.Layer[cy * g.W + cx] == 0) continue;
                    _cells.Add(new Cell { Grid = g, Body = b, X = cx, Y = cy, Order = _cells.Count, D = Sqrt(d2) / brush.R });
                }
        }

        void Press(in Cell c, double vx, double vy, ref double left, ref double soaked, ref int broken, ref int cracked)
        {
            MicroGrid g = c.Grid;
            int i = c.Y * g.W + c.X;
            byte lv = g.Layer[i];
            TissueDef t = _w.Def.Tissues[lv];
            double cap = _w.Tissue.Cap(g, i);
            double load = left * (1 - c.D * .55);
            double ratio = load / cap;
            g.Load[i] = (float)Max(g.Load[i], load);
            int stress = Clamp(Round(ratio * 170), 0, 255);
            if (stress > g.Stress[i])
            {
                g.Stress[i] = (byte)stress;
                g.Version++;
            }
            if (c.Body != null)
            {
                Once(_hit, c.Body);
                if (!_struck.Contains((BodyPart)g))
                {
                    _struck.Add((BodyPart)g);
                    _struckBody.Add(c.Body);
                }
            }
            else Once(_hitPieces, (RigidPiece)g);
            if (t.Cushion > 0)
            {
                double soak = Min(left * .22, 16 + cap * t.Cushion);
                left -= soak;
                soaked += soak;
            }

            double tired = ((ratio - 1) * 85 + 20) * (1 - t.Flex);
            if (ratio > 1.6 || ratio > 1.0 && g.Fatigue[i] + tired >= 200)
            {
                _w.Tissue.Break(g, c.X, c.Y, vx * .5, vy * .4, 4.5);
                broken++;
                if (c.Body != null) Once(_broken, c.Body);
                else Once(_brokenPieces, (RigidPiece)g);
                left -= cap * .14;
            }
            else if (ratio > 1.0)
            {
                g.Fatigue[i] = (float)Min(200, g.Fatigue[i] + tired);
                g.Version++;
                g.Awake = true;
                if (t.Organic && _w.Tissue.IsOpenWound(g, c.X, c.Y)) _w.Tissue.Wound(g, i, 2.5);    // bầm dưới da lành thì không chảy máu
                cracked++;
                left -= cap * .20;
            }
            else left -= cap * .08;
        }

        void Settle(double x, double y, double vx, double vy, double force)
        {
            double speed = Or(Hypot(vx, vy), 1);
            double twist = Clamp(force * 1.1, 80, 620);
            for (int k = 0; k < _struck.Count; k++)
            {
                _w.Skeleton.ApplyImpact(_struckBody[k], _struck[k].Id, x, y, vx / speed * twist, vy / speed * twist);
                if (_struck[k].Id == PartId.Head && force >= 40) _w.Reflex.OnHeadImpact(_struckBody[k], force, vx / speed);
            }
            foreach (LivingBody b in _hit)
            {
                double mass = Max(0.35, b.Locomotion.MassRatio);
                double push = Clamp(force * .12, 16, 75) / mass;
                double dvx = Sign(Or(vx, 1)) * push;
                b.Vx += dvx;
                b.Vy = Min(b.Vy, -Clamp(force * .06, 8, 34) / mass);
                _w.Reflex.OnImpulse(b, dvx);
                if (_broken.Contains(b)) _w.Connectivity.Solve(b, new Point(vx * .6, vy * .45 - 16));
                else _w.Skeleton.SyncJoints(b);
            }
            foreach (RigidPiece r in _hitPieces)
            {
                if (r.Dead) continue;
                r.Vx += vx * .4 + (_w.Host.Random() - .5) * 16;
                r.Vy += vy * .28 - 22;
                r.Vang += (_w.Host.Random() - .5) * 10;
                if (_brokenPieces.Contains(r)) _w.Connectivity.SolvePiece(r, new Point(vx * .5, vy * .4 - 14));
            }
        }
    }

    /// <summary>Vùng tròn trong toạ độ của một lưới: các ô cần xét và khoảng cách tới tâm.</summary>
    readonly struct Brush
    {
        public readonly bool Touches;
        public readonly int X0, X1, Y0, Y1;
        public readonly double R, R2;
        readonly double _lx, _ly;

        public Brush(MicroGrid g, double wx, double wy, double radius)
        {
            this = default;
            if (g.LiveCount == 0) return;
            LocalPoint at = g.ToLocal(wx, wy);
            _lx = at.Lx;
            _ly = at.Ly;
            R = radius * g.Dens;
            R2 = R * R;
            Touches = _lx >= -R && _lx < g.W + R && _ly >= -R && _ly < g.H + R;
            X0 = Math.Max(0, Floor(_lx - R));
            X1 = Math.Min(g.W - 1, Ceil(_lx + R));
            Y0 = Math.Max(0, Floor(_ly - R));
            Y1 = Math.Min(g.H - 1, Ceil(_ly + R));
        }

        public double Distance2(int x, int y) => (x - _lx) * (x - _lx) + (y - _ly) * (y - _ly);
    }
}
