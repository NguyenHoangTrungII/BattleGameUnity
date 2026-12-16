using System;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>
    /// Vùng tròn trên lưới. Duyệt ô: <c>var it = new Disc(x, y, r).Cells(); while (it.Next()) … it.I, it.X, it.Y, it.F</c>,
    /// với F = 1 ở tâm giảm dần về 0 ở rìa. Không cấp phát bộ nhớ, và đọc ô theo đúng thứ tự trên→dưới, trái→phải.
    /// </summary>
    public readonly struct Disc
    {
        public readonly double X, Y, R;

        public Disc(double x, double y, double r)
        {
            X = x;
            Y = y;
            R = r;
        }

        public bool Contains(double x, double y) => DMath.Hypot(x - X, y - Y) <= R;
        public Cursor Cells() => new Cursor(this);

        public struct Cursor
        {
            readonly double _cx, _cy, _r;
            readonly int _x0, _x1, _y1;
            public int I, X, Y;
            public double F;

            internal Cursor(in Disc d)
            {
                _cx = d.X;
                _cy = d.Y;
                _r = d.R;
                I = 0;
                F = 0;
                _x0 = Math.Max(4, DMath.Floor(d.X - d.R));
                _x1 = Math.Min(GW - 5, DMath.Ceil(d.X + d.R));
                _y1 = Math.Min(GH - 2, DMath.Ceil(d.Y + d.R));
                X = _x0 - 1;
                Y = Math.Max(1, DMath.Floor(d.Y - d.R));
            }

            public bool Next()
            {
                while (Y <= _y1)
                {
                    if (++X > _x1)
                    {
                        X = _x0 - 1;
                        Y++;
                        continue;
                    }
                    double dx = X + .5 - _cx;
                    double dy = Y + .5 - _cy;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist > _r) continue;
                    F = 1 - dist / _r;
                    I = Y * GW + X;
                    return true;
                }
                return false;
            }
        }
    }
}
