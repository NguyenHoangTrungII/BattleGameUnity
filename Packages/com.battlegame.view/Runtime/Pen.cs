using System;
using System.Collections.Generic;
using Battle.Numerics;

namespace Battle.View
{
    /// <summary>
    /// Bút vẽ hình phức tạp lên <see cref="Canvas"/>: dựng một đường (gãy khúc, cong, elip) rồi tô kín hoặc kẻ nét. Cả đường được tính độ
    /// phủ trước rồi mới trộn màu một lần, nên chỗ các đoạn gối lên nhau không bị đậm. Có phép dời, xoay, co giãn cho hình cần nghiêng
    /// hay nén. Toạ độ thế giới như Canvas.
    /// </summary>
    public sealed class Pen
    {
        struct Knot
        {
            public double X, Y;
            public bool Move;
        }

        readonly Canvas _c;
        readonly float[] _mask;
        readonly List<Knot> _path = new List<Knot>();
        readonly List<double> _cross = new List<double>();
        double _xx = 1, _xy, _yx, _yy = 1, _dx, _dy;                    // ma trận: x' = xx·x + xy·y + dx
        bool _plain = true;
        // phần mặt nạ vừa chạm: các hàng _top.._bottom, mỗi hàng từ _from tới _to
        readonly int[] _from, _to;
        int _top, _bottom;
        // một hàng đang tô: độ phủ tăng giảm ở từng ô
        readonly double[] _row;
        int _rowFrom, _rowTo;

        public Pen(Canvas c)
        {
            _c = c;
            _mask = new float[c.W * c.H];
            _from = new int[c.H];
            _to = new int[c.H];
            _row = new double[c.W + 2];
            _bottom = c.H - 1;
            Clean();
        }

        /// <summary>Tấm đang vẽ, cho những thứ bút không có (ảnh điểm).</summary>
        public Canvas Canvas => _c;

        // ---------------------------------------------------------------- phép biến đổi
        public void Reset()
        {
            _xx = _yy = 1;
            _xy = _yx = _dx = _dy = 0;
            _plain = true;
        }

        /// <summary>Xoay và co giãn quanh điểm (x, y).</summary>
        public void Around(double x, double y, double angle, double scaleX = 1, double scaleY = 1)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            _xx = c * scaleX;
            _xy = -s * scaleY;
            _yx = s * scaleX;
            _yy = c * scaleY;
            _dx = x - _xx * x - _xy * y;
            _dy = y - _yx * x - _yy * y;
            _plain = angle == 0 && scaleX == 1 && scaleY == 1;
        }

        // ---------------------------------------------------------------- hình vẽ ngay
        public void Rect(double x, double y, double w, double h, int rgb, double alpha = 1)
        {
            if (_plain) _c.Rect(x, y, w, h, rgb, alpha);
            else Begin().Move(x, y).To(x + w, y).To(x + w, y + h).To(x, y + h).Fill(rgb, alpha);
        }

        public void Frame(double x, double y, double w, double h, double line, int rgb, double alpha = 1) =>
            Begin().Move(x, y).To(x + w, y).To(x + w, y + h).To(x, y + h).To(x, y).Stroke(line, rgb, alpha);

        public void Disc(double x, double y, double r, int rgb, double alpha = 1)
        {
            if (_plain) _c.Disc(x, y, r, rgb, alpha); else Ellipse(x, y, r, r, rgb, alpha);
        }

        public void Circle(double x, double y, double r, double line, int rgb, double alpha = 1, double on = 0, double off = 0)
        {
            if (_plain && on == 0) _c.Circle(x, y, r, line, rgb, alpha);
            else Begin().Oval(x, y, r, r).Stroke(line, rgb, alpha, on, off);
        }

        /// <param name="tilt">Nghiêng bao nhiêu radian, theo chiều kim đồng hồ trên màn hình.</param>
        public void Ellipse(double x, double y, double rx, double ry, int rgb, double alpha = 1, double tilt = 0) => Begin()
            .Oval(x, y, rx, ry, tilt).Fill(rgb, alpha);

        public void Line(double ax, double ay, double bx, double by, double line, int rgb, double alpha = 1, double on = 0,
            double off = 0) =>
            Begin().Move(ax, ay).To(bx, by).Stroke(line, rgb, alpha, on, off);

        // ---------------------------------------------------------------- dựng đường
        public Pen Begin()
        {
            _path.Clear();
            return this;
        }

        public Pen Move(double x, double y)
        {
            Add(x, y, true);
            return this;
        }

        public Pen To(double x, double y)
        {
            Add(x, y, _path.Count == 0);
            return this;
        }

        /// <summary>Nhấc bút tới (x0, y0) rồi kéo tới (x1, y1).</summary>
        public Pen Dash(double x0, double y0, double x1, double y1) => Move(x0, y0).To(x1, y1);

        /// <summary>Cong tới (x, y), bị (cx, cy) kéo về phía nó.</summary>
        public Pen Curve(double cx, double cy, double x, double y)
        {
            Knot last = _path[_path.Count - 1];
            double ax = last.X, ay = last.Y;
            Map(ref cx, ref cy);
            Map(ref x, ref y);
            for (int k = 1; k <= 10; k++)
            {
                double t = k / 10.0, u = 1 - t;
                _path.Add(new Knot { X = u * u * ax + 2 * u * t * cx + t * t * x, Y = u * u * ay + 2 * u * t * cy + t * t * y });
            }
            return this;
        }

        public Pen Oval(double x, double y, double rx, double ry, double tilt = 0) => Arc(x, y, rx, ry, 0, Math.PI * 2, tilt);

        /// <summary>Cung elip từ góc a0 tới a1 (radian, theo chiều kim đồng hồ trên màn hình).</summary>
        public Pen Arc(double x, double y, double rx, double ry, double a0, double a1, double tilt = 0)
        {
            double c = Math.Cos(tilt), s = Math.Sin(tilt);
            int n = Math.Max(6, (int)Math.Ceiling(Math.Abs(a1 - a0) * Math.Sqrt(Math.Max(rx, ry) * _c.Scale) * 1.6));
            for (int k = 0; k <= n; k++)
            {
                double a = a0 + (a1 - a0) * k / n;
                double px = Math.Cos(a) * rx;
                double py = Math.Sin(a) * ry;
                Add(x + px * c - py * s, y + px * s + py * c, k == 0);
            }
            return this;
        }

        void Map(ref double x, ref double y)
        {
            double wx = _xx * x + _xy * y + _dx;
            double wy = _yx * x + _yy * y + _dy;
            x = wx * _c.Scale + _c.OffsetX;
            y = wy * _c.Scale + _c.OffsetY;
        }

        void Add(double x, double y, bool move)
        {
            Map(ref x, ref y);
            _path.Add(new Knot { X = x, Y = y, Move = move });
        }

        // ---------------------------------------------------------------- tô và kẻ
        /// <summary>
        /// Tô kín đường (tự khép), vùng chồng nhau tính theo chẵn lẻ. Mỗi hàng điểm ảnh lấy bốn lát; mỗi lát chỉ ghi độ phủ tăng giảm ở
        /// hai đầu, cộng dồn một lượt là ra cả hàng.
        /// </summary>
        public void Fill(int rgb, double alpha = 1)
        {
            const int Sub = 4;
            if (_path.Count < 3 || alpha <= 0) return;
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (Knot k in _path)
            {
                lo = Math.Min(lo, k.Y);
                hi = Math.Max(hi, k.Y);
            }
            uint c = Canvas.Solid(rgb);
            for (int py = Math.Max(0, DMath.Floor(lo)); py <= Math.Min(_c.H - 1, DMath.Floor(hi)); py++)
            {
                _rowFrom = _c.W;
                _rowTo = -1;
                for (int s = 0; s < Sub; s++)
                {
                    Crossings(py + (s + .5) / Sub);
                    for (int k = 0; k + 1 < _cross.Count; k += 2) Span(_cross[k], _cross[k + 1], 1.0 / Sub);
                }
                double cover = 0;
                for (int x = _rowFrom; x <= _rowTo; x++)
                {
                    cover += _row[x];
                    _row[x] = 0;
                    if (cover > 1e-6) Paint(py * _c.W + x, cover, c, alpha);
                }
                if (_rowTo >= 0) _row[_rowTo + 1] = 0;
            }
        }

        void Crossings(double y)
        {
            _cross.Clear();
            int first = 0;
            for (int k = 0; k < _path.Count; k++)
            {
                if (_path[k].Move) first = k;
                bool last = k + 1 == _path.Count || _path[k + 1].Move;
                Knot a = _path[k], b = _path[last ? first : k + 1];
                if (a.Y <= y == b.Y <= y) continue;
                _cross.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
            }
            _cross.Sort();
        }

        void Span(double x0, double x1, double weight)
        {
            x0 = Math.Max(0, x0);
            x1 = Math.Min(_c.W, x1);
            if (x1 <= x0) return;
            int a = (int)x0;
            int b = Math.Min(_c.W - 1, (int)x1);
            double first = (Math.Min(a + 1, x1) - x0) * weight;         // ô đầu phủ một phần
            _row[a] += first;
            if (b == a) _row[a + 1] -= first;
            else
            {
                double last = (x1 - b) * weight;                        // ô cuối phủ một phần, giữa phủ trọn
                _row[a + 1] += weight - first;
                _row[b] -= weight - last;
                _row[b + 1] -= last;
            }
            _rowFrom = Math.Min(_rowFrom, a);
            _rowTo = Math.Max(_rowTo, b);
        }

        /// <summary>Kẻ theo đường. on, off: nét đứt, đơn vị thế giới.</summary>
        public void Stroke(double line, int rgb, double alpha = 1, double on = 0, double off = 0)
        {
            double hw = line * _c.Scale;
            if (hw < 1)
            {
                alpha *= hw;
                hw = 1;
            }                                                           // nét mảnh hơn một điểm ảnh: giữ một điểm, làm mờ đi
            hw /= 2;
            if (alpha <= 0) return;
            double period = (on + off) * _c.Scale;
            double dash = on * _c.Scale;
            double at = 0;
            for (int k = 1; k < _path.Count; k++)
            {
                if (_path[k].Move)
                {
                    at = 0;
                    continue;
                }
                Knot a = _path[k - 1], b = _path[k];
                if (period <= 0)
                {
                    Segment(a.X, a.Y, b.X, b.Y, hw);
                    continue;
                }
                double len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                for (double s = 0; s < len;)
                {
                    double phase = at % period;
                    double run = Math.Min(len - s, phase < dash ? dash - phase : period - phase);
                    if (run < 1e-6) run = 1e-6;
                    if (phase < dash)
                        Segment(a.X + (b.X - a.X) * s / len, a.Y + (b.Y - a.Y) * s / len, a.X + (b.X - a.X) * (s + run) / len,
                            a.Y + (b.Y - a.Y) * (s + run) / len, hw);
                    s += run;
                    at += run;
                }
            }
            Blend(rgb, alpha);
        }

        /// <summary>Nét thẳng dày 2·hw, đầu tròn. Mỗi hàng chỉ xét những điểm ảnh sát đường, nên nét chéo dài vẫn rẻ.</summary>
        void Segment(double ax, double ay, double bx, double by, double hw)
        {
            double dx = bx - ax;
            double dy = by - ay;
            double l2 = dx * dx + dy * dy;
            double pad = hw + 1;
            double left = Math.Min(ax, bx) - pad;
            double right = Math.Max(ax, bx) + pad;
            bool slanted = Math.Abs(dy) > .01;
            double slope = slanted ? dx / dy : 0;
            double reach = slanted ? pad * Math.Sqrt(l2) / Math.Abs(dy) : 0;
            int y1 = Math.Min(_c.H - 1, DMath.Floor(Math.Max(ay, by) + pad));
            for (int py = Math.Max(0, DMath.Floor(Math.Min(ay, by) - pad)); py <= y1; py++)
            {
                double ey = py + .5 - ay;
                double mid = ax + ey * slope;
                int x0 = Math.Max(0, DMath.Floor(slanted ? Math.Max(left, mid - reach) : left));
                int x1 = Math.Min(_c.W - 1, DMath.Floor(slanted ? Math.Min(right, mid + reach) : right));
                for (int px = x0; px <= x1; px++)
                {
                    double ex = px + .5 - ax;
                    double t = l2 > 0 ? Math.Max(0, Math.Min(1, (ex * dx + ey * dy) / l2)) : 0;
                    double gx = ex - dx * t;
                    double gy = ey - dy * t;
                    double c = hw + .5 - Math.Sqrt(gx * gx + gy * gy);
                    if (c > 0 && c > _mask[py * _c.W + px]) Touch(px, py, (float)Math.Min(1, c));
                }
            }
        }

        // ---------------------------------------------------------------- độ phủ
        void Touch(int x, int y, float cover)
        {
            _mask[y * _c.W + x] = cover;
            if (x < _from[y]) _from[y] = x;
            if (x > _to[y]) _to[y] = x;
            if (y < _top) _top = y;
            if (y > _bottom) _bottom = y;
        }

        void Clean()
        {
            for (int y = _top; y <= _bottom; y++)
            {
                _from[y] = _c.W;                                        // hàng chưa chạm: từ > tới, vòng lặp không chạy
                _to[y] = -1;
            }
            _top = int.MaxValue;
            _bottom = -1;
        }

        void Blend(int rgb, double alpha)
        {
            uint c = Canvas.Solid(rgb);
            for (int y = _top; y <= _bottom; y++)
                for (int i = y * _c.W + _from[y]; i <= y * _c.W + _to[y]; i++)
                {
                    float m = _mask[i];
                    if (m <= 0) continue;
                    _mask[i] = 0;
                    Paint(i, m, c, alpha);
                }
            Clean();
        }

        void Paint(int i, double cover, uint c, double alpha)
        {
            double a = Math.Min(1, cover) * alpha;
            _c.Pixels[i] = a >= 1 ? c : Canvas.Mix(_c.Pixels[i], c, (uint)(a * 256 + .5));
        }
    }
}
