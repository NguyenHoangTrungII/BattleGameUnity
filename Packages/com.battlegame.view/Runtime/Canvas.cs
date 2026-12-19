using System;
using Battle.Numerics;

namespace Battle.View
{
    /// <summary>
    /// Tấm vẽ phần mềm 960×512, màu đặc. Nhận toạ độ THẾ GIỚI (1 px lưới = <see cref="Scale"/> px tấm vẽ), khử răng cưa bằng độ
    /// phủ. Không dính tới Unity: client chỉ việc chép <see cref="Pixels"/> lên một Texture2D (RGBA32), bộ test thì ghi ra ảnh.
    /// Hàng 0 là hàng TRÊN cùng.
    /// </summary>
    public sealed class Canvas
    {
        public readonly int W, H;
        public readonly double Scale;
        /// <summary>Mỗi phần tử là một điểm ảnh, trong bộ nhớ theo thứ tự R, G, B, A.</summary>
        public readonly uint[] Pixels;
        /// <summary>Xê dịch cả thế giới (px tấm vẽ): rung hình.</summary>
        public int OffsetX, OffsetY;

        public Canvas(int w, int h, double scale)
        {
            W = w;
            H = h;
            Scale = scale;
            Pixels = new uint[w * h];
        }

        /// <summary>0xRRGGBB → điểm ảnh đặc.</summary>
        public static uint Solid(int rgb) => 0xFF000000u | (uint)((rgb & 0xFF) << 16) | (uint)(rgb & 0xFF00) | (uint)(rgb >> 16 & 0xFF);

        /// <summary>Trộn s lên d, a = 0..256.</summary>
        public static uint Mix(uint d, uint s, uint a)
        {
            uint b = 256 - a;
            uint rb = (s & 0xFF00FF) * a + (d & 0xFF00FF) * b >> 8 & 0xFF00FF;
            uint g = (s & 0xFF00) * a + (d & 0xFF00) * b >> 8 & 0xFF00;
            return 0xFF000000u | rb | g;
        }

        void Plot(int i, uint c, double a)
        {
            if (a <= 0) return;
            uint k = a >= 1 ? 256u : (uint)(a * 256 + .5);
            Pixels[i] = k >= 256 ? c : Mix(Pixels[i], c, k);
        }

        static double Cover(double v) => v <= 0 ? 0 : v >= 1 ? 1 : v;
        static int Floor(double v) => DMath.Floor(v);

        // ---------------------------------------------------------------- hình đặc
        public void Rect(double x, double y, double w, double h, int rgb, double alpha = 1)
        {
            if (w <= 0 || h <= 0 || alpha <= 0) return;
            double x0 = x * Scale + OffsetX;
            double y0 = y * Scale + OffsetY;
            double x1 = x0 + w * Scale;
            double y1 = y0 + h * Scale;
            uint c = Solid(rgb);
            int px0 = Math.Max(0, Floor(x0));
            int px1 = Math.Min(W - 1, DMath.Ceil(x1) - 1);
            int py0 = Math.Max(0, Floor(y0));
            int py1 = Math.Min(H - 1, DMath.Ceil(y1) - 1);
            for (int py = py0; py <= py1; py++)
            {
                double cy = Math.Min(py + 1, y1) - Math.Max(py, y0);
                if (cy <= 0) continue;
                for (int px = px0; px <= px1; px++)
                {
                    double cx = Math.Min(px + 1, x1) - Math.Max(px, x0);
                    if (cx > 0) Plot(py * W + px, c, alpha * cx * cy);
                }
            }
        }

        /// <summary>Viền hộp, nét nằm giữa đường biên.</summary>
        public void Frame(double x, double y, double w, double h, double line, int rgb, double alpha = 1)
        {
            double k = line / 2;
            Rect(x - k, y - k, w + line, line, rgb, alpha);
            Rect(x - k, y + h - k, w + line, line, rgb, alpha);
            Rect(x - k, y + k, line, h - line, rgb, alpha);
            Rect(x + w - k, y + k, line, h - line, rgb, alpha);
        }

        public void Disc(double x, double y, double r, int rgb, double alpha = 1) => Slice(x, y, r, 0, -2, rgb, alpha);

        /// <summary>Phần của hình tròn nằm về phía dir (±1) quá dây cung cách tâm keep·r. dir = 0: cả hình tròn.</summary>
        public void Slice(double x, double y, double r, int dir, double keep, int rgb, double alpha = 1)
        {
            double cx = x * Scale + OffsetX;
            double cy = y * Scale + OffsetY;
            double R = r * Scale;
            if (R <= 0) return;
            uint c = Solid(rgb);
            for (int py = Math.Max(0, Floor(cy - R - 1)); py <= Math.Min(H - 1, Floor(cy + R + 1)); py++)
            {
                double dy = py + .5 - cy;
                double half = (R + 1) * (R + 1) - dy * dy;
                if (half <= 0) continue;
                half = Math.Sqrt(half);
                for (int px = Math.Max(0, Floor(cx - half)); px <= Math.Min(W - 1, Floor(cx + half)); px++)
                {
                    double dx = px + .5 - cx;
                    double a = Cover(R + .5 - Math.Sqrt(dx * dx + dy * dy));
                    if (dir != 0) a *= Cover(dx * dir - keep * R + .5);
                    Plot(py * W + px, c, alpha * a);
                }
            }
        }

        public void Triangle(double ax, double ay, double bx, double by, double cx, double cy, int rgb, double alpha = 1)
        {
            ax = ax * Scale + OffsetX;
            ay = ay * Scale + OffsetY;
            bx = bx * Scale + OffsetX;
            by = by * Scale + OffsetY;
            cx = cx * Scale + OffsetX;
            cy = cy * Scale + OffsetY;
            uint c = Solid(rgb);
            if ((bx - ax) * (cy - ay) - (by - ay) * (cx - ax) < 0)
            {
                (bx, cx) = (cx, bx);
                (by, cy) = (cy, by);
            }
            for (int py = Math.Max(0,
                Floor(Math.Min(ay, Math.Min(by, cy)) - 1)); py <= Math.Min(H - 1, Floor(Math.Max(ay, Math.Max(by, cy)) + 1)); py++)
                for (int px = Math.Max(0,
                    Floor(Math.Min(ax, Math.Min(bx, cx)) - 1)); px <= Math.Min(W - 1, Floor(Math.Max(ax, Math.Max(bx, cx)) + 1)); px++)
                    Plot(py * W + px, c, alpha * Cover(Math.Min(Side(ax, ay, bx, by, px + .5, py + .5),
                        Math.Min(Side(bx, by, cx, cy, px + .5, py + .5), Side(cx, cy, ax, ay, px + .5, py + .5))) + .5));
        }

        static double Side(double ax, double ay, double bx, double by, double x, double y)
        {
            double dx = bx - ax;
            double dy = by - ay;
            double l = Math.Sqrt(dx * dx + dy * dy);
            return l == 0 ? 0 : ((y - ay) * dx - (x - ax) * dy) / l;
        }

        // ---------------------------------------------------------------- ảnh điểm
        /// <summary>
        /// Ảnh điểm w × h ô (ô bằng 0 = trong suốt), mỗi ô rộng <paramref name="cell"/> px lưới. Điểm chốt (pivX, pivY) đặt ở (x,
        /// y), ảnh xoay quanh đó; flip = −1 thì lật ngang. Mỗi điểm ảnh lấy đúng màu của ô nằm dưới nó, không làm nhoè.
        /// </summary>
        /// <param name="tint">Màu phủ lên cả hình (chớp trắng khi trúng đòn), đậm nhạt theo <paramref name="tintAlpha"/>.</param>
        public void Sprite(uint[] image, int w, int h, double pivX, double pivY, double x, double y, double angle, int flip, double cell,
            int tint = 0xffffff, double tintAlpha = 0)
        {
            double size = cell * Scale;
            double cs = Math.Cos(angle);
            double sn = Math.Sin(angle);
            double cx = x * Scale + OffsetX;
            double cy = y * Scale + OffsetY;
            double left = (flip > 0 ? -pivX : pivX - w) * size;
            double right = left + w * size;
            double top = -pivY * size;
            double bottom = top + h * size;
            double x0 = Math.Min(left * cs, right * cs) + Math.Min(-top * sn, -bottom * sn);
            double x1 = Math.Max(left * cs, right * cs) + Math.Max(-top * sn, -bottom * sn);
            double y0 = Math.Min(left * sn, right * sn) + Math.Min(top * cs, bottom * cs);
            double y1 = Math.Max(left * sn, right * sn) + Math.Max(top * cs, bottom * cs);
            int from = Math.Max(0, Floor(cx + x0));
            int to = Math.Min(W - 1, Floor(cx + x1));
            uint wash = Solid(tint), k = (uint)(Cover(tintAlpha) * 256);
            for (int py = Math.Max(0, Floor(cy + y0)); py <= Math.Min(H - 1, Floor(cy + y1)); py++)
                for (int px = from; px <= to; px++)
                {
                    double dx = px + .5 - cx, dy = py + .5 - cy;
                    double u = (dx * cs + dy * sn) / size * flip + pivX;
                    double v = (dy * cs - dx * sn) / size + pivY;
                    if (u < 0 || v < 0 || u >= w || v >= h) continue;
                    uint c = image[(int)v * w + (int)u];
                    if (c != 0) Pixels[py * W + px] = k == 0 ? c : Mix(c, wash, k);
                }
        }

        // ---------------------------------------------------------------- nét
        /// <summary>Nét mảnh hơn 1 px tấm vẽ thì giữ bề rộng 1 px và làm mờ đi cho tương xứng.</summary>
        static double Half(double line, ref double alpha)
        {
            if (line < 1)
            {
                alpha *= line;
                line = 1;
            }
            return line / 2;
        }

        public void Line(double ax, double ay, double bx, double by, double line, int rgb, double alpha = 1)
        {
            double x0 = ax * Scale + OffsetX;
            double y0 = ay * Scale + OffsetY;
            double x1 = bx * Scale + OffsetX;
            double y1 = by * Scale + OffsetY;
            double dx = x1 - x0;
            double dy = y1 - y0;
            double len = Math.Sqrt(dx * dx + dy * dy);
            double hw = Half(line * Scale, ref alpha);
            if (!(len > 0) || len > 4000) return;
            dx /= len;
            dy /= len;
            uint c = Solid(rgb);
            bool flat = Math.Abs(dx) >= Math.Abs(dy);
            double reach = (hw + 1) / (flat ? Math.Abs(dx) : Math.Abs(dy));
            double m0 = flat ? Math.Min(x0, x1) : Math.Min(y0, y1);
            double m1 = flat ? Math.Max(x0, x1) : Math.Max(y0, y1);
            double slope = flat ? dy / dx : dx / dy;
            int along = flat ? W : H, across = flat ? H : W;
            for (int p = Math.Max(0, Floor(m0 - hw - 1)); p <= Math.Min(along - 1, Floor(m1 + hw + 1)); p++)
            {
                double mid = (flat ? y0 : x0) + (p + .5 - (flat ? x0 : y0)) * slope;
                for (int q = Math.Max(0, Floor(mid - reach)); q <= Math.Min(across - 1, Floor(mid + reach)); q++)
                {
                    double ex = (flat ? p : q) + .5 - x0;
                    double ey = (flat ? q : p) + .5 - y0;
                    double t = ex * dx + ey * dy;
                    double off = Math.Abs(ex * dy - ey * dx);
                    double a = Cover(hw + .5 - off) * Cover(Math.Min(t, len - t) + .5);
                    if (a > 0) Plot((flat ? q * W + p : p * W + q), c, alpha * a);
                }
            }
        }

        /// <summary>Nét đứt: vẽ on px, bỏ off px (đơn vị thế giới).</summary>
        public void Dashes(double ax, double ay, double bx, double by, double on, double off, double line, int rgb, double alpha = 1)
        {
            double dx = bx - ax;
            double dy = by - ay;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (!(len > 0) || len > 2000) return;
            dx /= len;
            dy /= len;
            for (double s = 0; s < len; s += on + off)
            {
                double e = Math.Min(len, s + on);
                Line(ax + dx * s, ay + dy * s, ax + dx * e, ay + dy * e, line, rgb, alpha);
            }
        }

        public void Circle(double x, double y, double r, double line, int rgb, double alpha = 1) => Arc(x, y, r, 0, 7, line, rgb, alpha);

        /// <summary>Cung tròn từ góc a0 tới a1 (radian, a1 ≥ a0; từ 2π trở lên là cả vòng).</summary>
        public void Arc(double x, double y, double r, double a0, double a1, double line, int rgb, double alpha = 1)
        {
            double cx = x * Scale + OffsetX;
            double cy = y * Scale + OffsetY;
            double R = r * Scale;
            double hw = Half(line * Scale, ref alpha);
            if (!(R > 0) || alpha <= 0) return;
            uint c = Solid(rgb);
            bool full = a1 - a0 >= Math.PI * 2;
            double outer = R + hw + 1, inner = Math.Max(0, R - hw - 1);
            for (int py = Math.Max(0, Floor(cy - outer)); py <= Math.Min(H - 1, Floor(cy + outer)); py++)
            {
                double dy = py + .5 - cy, o = outer * outer - dy * dy;
                if (o <= 0) continue;
                o = Math.Sqrt(o);
                double n = inner * inner - dy * dy;
                n = n > 0 ? Math.Sqrt(n) : 0;
                for (int part = 0; part < (n > 0 ? 2 : 1); part++)      // bỏ qua ruột vòng tròn
                {
                    int from = Math.Max(0, Floor(part == 0 ? cx - o : cx + n));
                    int to = Math.Min(W - 1, Floor(part == 0 && n > 0 ? cx - n : cx + o));
                    for (int px = from; px <= to; px++)
                    {
                        double dx = px + .5 - cx;
                        double a = Cover(hw + .5 - Math.Abs(Math.Sqrt(dx * dx + dy * dy) - R));
                        if (a <= 0) continue;
                        if (!full)
                        {
                            double t = Math.Atan2(dy, dx) - a0;
                            t -= Math.Floor(t / (Math.PI * 2)) * Math.PI * 2;
                            if (t > a1 - a0) continue;
                        }
                        Plot(py * W + px, c, alpha * a);
                    }
                }
            }
        }

        /// <summary>Vòng tròn nét đứt.</summary>
        public void DashedCircle(double x, double y, double r, double on, double off, double line, int rgb, double alpha = 1)
        {
            if (!(r > 0)) return;
            double step = (on + off) / r, arc = on / r;
            for (double a = 0; a < Math.PI * 2; a += step)
            {
                double e = Math.Min(Math.PI * 2, a + arc);
                Line(x + Math.Cos(a) * r, y + Math.Sin(a) * r, x + Math.Cos(e) * r, y + Math.Sin(e) * r, line, rgb, alpha);
            }
        }
    }
}
