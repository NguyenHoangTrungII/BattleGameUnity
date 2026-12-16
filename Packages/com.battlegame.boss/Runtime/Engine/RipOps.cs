using System;
using System.Collections.Generic;
using Battle.Matter;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>
    /// Chọn các ô để giật khỏi địa hình. Lấy trọn từng đường: khối nằm ngang thì trọn cột qua cả bề dày tấm, khối đứng thì trọn hàng qua
    /// bề ngang trụ. Nhờ vậy không để lại "răng" kẹt khối ở trên hay dưới.
    /// </summary>
    sealed class RipOps
    {
        readonly CellGrid _g;
        readonly List<int> _cells = new List<int>();
        byte _mat;
        bool _columns;
        internal RipOps(CellGrid g) { _g = g; }

        /// <summary>Các ô tìm được (danh sách dùng lại), null nếu không đủ.</summary>
        public List<int> Find(double cx, double cy, byte mat, double most, in RipShape shape)
        {
            int best = -1;
            double bestD = 1e9;
            for (int y = Math.Max(6, DMath.Round(cy - shape.R)); y <= Math.Min(GH - 14, DMath.Round(cy + shape.R)); y++)
                for (int x = Math.Max(5, DMath.Round(cx - shape.R)); x <= Math.Min(GW - 6, DMath.Round(cx + shape.R)); x++)
                {
                    int i = y * GW + x;
                    if (_g.Mat[i] != mat || _g.Dyn[i] != 0 || _g.Pocc[i] != 0) continue;
                    double d = DMath.Hypot(x - cx, y - cy);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = i;
                    }
                }
            if (best < 0) return null;
            Lines(mat, best % GW, best / GW, most, shape);
            return _cells.Count < shape.Min ? null : _cells;
        }

        // u: hướng lan từng đường, v: dọc theo đường
        bool Ok(int u, int v)
        {
            int x = _columns ? u : v, y = _columns ? v : u;
            if (x < 5 || x >= GW - 5 || y < 5 || y >= GH - 14) return false;
            int i = y * GW + x;
            return _g.Mat[i] == _mat && _g.Dyn[i] == 0 && _g.Pocc[i] == 0;
        }

        bool Line(int u, int lo, int hi, int seed, double half, out int a, out int b)
        {
            a = b = 0;
            int s = lo;
            while (s <= hi && !Ok(u, s)) s++;
            if (s > hi) return false;
            a = b = s;
            while (b - a < 64 && Ok(u, a - 1)) a--;
            while (b - a < 64 && Ok(u, b + 1)) b++;
            if (b - a + 1 > 2 * half + 1)
            {
                a = (int)Math.Max(a, seed - half);
                b = (int)Math.Min(b, seed + half);
            }
            return true;
        }

        void Lines(byte mat, int bx, int by, double most, in RipShape shape)
        {
            _cells.Clear();
            _mat = mat;
            _columns = shape.Wx >= shape.Wy;
            double half = _columns ? shape.Wy : shape.Wx;
            double spread = _columns ? shape.Wx : shape.Wy;
            int u0 = _columns ? bx : by, v0 = _columns ? by : bx;
            if (!Line(u0, v0, v0, v0, half, out int a, out int b)) return;
            Take(u0, a, b);
            int n = b - a + 1, ra = a, rb = b, la = a, lb = b;
            bool right = true, left = true;
            for (int k = 1; k <= spread && (right || left); k++)
            {
                if (right) right = Grow(u0 + k, ref ra, ref rb, ref n);
                if (left) left = Grow(u0 - k, ref la, ref lb, ref n);
            }

            // đường kế phải chạm đường trước; làm vượt số ô cho phép thì dừng phía đó
            bool Grow(int u, ref int pa, ref int pb, ref int count)
            {
                if (!Line(u, pa, pb, v0, half, out int x, out int y) || count + y - x + 1 > most) return false;
                Take(u, x, y);
                count += y - x + 1;
                pa = x;
                pb = y;
                return true;
            }
        }

        void Take(int u, int a, int b)
        {
            for (int v = a; v <= b; v++) _cells.Add(_columns ? v * GW + u : u * GW + v);
        }
    }
}
