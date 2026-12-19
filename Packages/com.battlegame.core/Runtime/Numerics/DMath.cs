using System;

namespace Battle.Numerics
{
    /// <summary>
    /// Toán TẤT ĐỊNH. System.Math.Sin/Cos/Atan2/Pow gọi thư viện C của từng hệ máy nên lệch nhau ở bit cuối giữa Windows, Linux,
    /// Mono và IL2CPP; sai lệch đó lớn dần thành hai trận đấu khác nhau. Ở đây dùng bản chuyển của fdlibm (Sun Microsystems, được
    /// phép dùng lại tự do), cho cùng kết quả trên mọi máy và khớp từng bit với bản JS.
    /// </summary>
    public static class DMath
    {
        public const double Pi = 3.141592653589793;
        public const double Tau = Pi * 2;

        // ---------------------------------------------------------------- tiện ích
        public static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        public static double Min(double a, double b) => a < b ? a : b;
        public static double Max(double a, double b) => a > b ? a : b;
        public static double Abs(double v) => v < 0 ? -v : v;
        public static int Sign(double v) => v > 0 ? 1 : v < 0 ? -1 : 0;
        /// <summary>Dấu của v, hoặc <paramref name="fallback"/> khi v = 0.</summary>
        public static int SignOr(double v, int fallback) => v > 0 ? 1 : v < 0 ? -1 : fallback;
        public static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>Làm tròn xuống thành số nguyên (đúng cả với số âm).</summary>
        public static int Floor(double v)
        {
            int i = (int)v;
            return v < i ? i - 1 : i;
        }

        public static int Ceil(double v)
        {
            int i = (int)v;
            return v > i ? i + 1 : i;
        }

        /// <summary>Làm tròn như Math.round của JS: .5 luôn lên trên (−2.5 → −2), khác Math.Round của C#.</summary>
        public static int Round(double v)
        {
            double r = Math.Ceiling(v);
            return (int)(r - 0.5 <= v ? r : r - 1);
        }

        public static double Sqrt(double v) => Math.Sqrt(v);            // IEEE bắt buộc làm tròn đúng: giống nhau trên mọi máy

        /// <summary>Số dự phòng khi kết quả là 0 (hoặc NaN): thường để khỏi chia cho 0.</summary>
        public static double Or(double v, double fallback) => v == 0 || double.IsNaN(v) ? fallback : v;

        /// <summary>Đưa góc về khoảng −π tới π.</summary>
        public static double WrapAngle(double a)
        {
            while (a > Pi) a -= Pi * 2;
            while (a < -Pi) a += Pi * 2;
            return a;
        }

        public static double Hypot(double x, double y)
        {
            x = Math.Abs(x);
            y = Math.Abs(y);
            double max = x > y ? x : y;
            if (max == 0) return 0;
            double n = x / max, sum = n * n, c = 0;                     // cộng bù Kahan, chia theo số lớn nhất
            n = y / max;
            double s = n * n - c, p = sum + s;
            sum = p;
            double r = Math.Sqrt(sum) * max;
            return double.IsNaN(r) && (double.IsInfinity(x) || double.IsInfinity(y)) ? double.PositiveInfinity : r;
        }

        // ---------------------------------------------------------------- fdlibm
        static int Hi(double x) => (int)(BitConverter.DoubleToInt64Bits(x) >> 32);
        static uint Lo(double x) => (uint)BitConverter.DoubleToInt64Bits(x);
        static double Make(int hi, uint lo) => BitConverter.Int64BitsToDouble((long)hi << 32 | lo);

        static double TrimLo(double x) =>
            BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(x) & unchecked((long)0xFFFFFFFF00000000UL));

        const double S1 = -1.66666666666666324348e-01, S2 = 8.33333333332248946124e-03, S3 = -1.98412698298579493134e-04,
            S4 = 2.75573137070700676789e-06, S5 = -2.50507602534068634195e-08, S6 = 1.58969099521155010221e-10;

        static double KSin(double x, double y, bool tail)
        {
            int ix = Hi(x) & 0x7fffffff;
            if (ix < 0x3e400000 && (int)x == 0) return x;
            double z = x * x;
            double v = z * x;
            double r = S2 + z * (S3 + z * (S4 + z * (S5 + z * S6)));
            return !tail ? x + v * (S1 + z * r) : x - ((z * (0.5 * y - v * r) - y) - v * S1);
        }

        const double C1 = 4.16666666666666019037e-02, C2 = -1.38888888888741095749e-03, C3 = 2.48015872894767294178e-05,
            C4 = -2.75573143513906633035e-07, C5 = 2.08757232129817482790e-09, C6 = -1.13596475577881948265e-11;

        static double KCos(double x, double y)
        {
            int ix = Hi(x) & 0x7fffffff;
            if (ix < 0x3e400000 && (int)x == 0) return 1;
            double z = x * x;
            double r = z * (C1 + z * (C2 + z * (C3 + z * (C4 + z * (C5 + z * C6)))));
            if (ix < 0x3FD33333) return 1 - (0.5 * z - (z * r - x * y));
            double qx = ix > 0x3fe90000 ? 0.28125 : Make(ix - 0x00200000, 0);
            double iz = 0.5 * z - qx;
            double a = 1 - qx;
            return a - (iz - (z * r - x * y));
        }

        const double InvPio2 = 6.36619772367581382433e-01, Pio2_1 = 1.57079632673412561417e+00, Pio2_1t = 6.07710050650619224932e-11,
            Pio2_2 = 6.07710050630396597660e-11, Pio2_2t = 2.02226624879595063154e-21, Pio2_3 = 2.02226624871116645580e-21,
            Pio2_3t = 8.47842766036889956997e-32;

        static readonly int[] NPio2 = { 0x3FF921FB, 0x400921FB, 0x4012D97C, 0x401921FB, 0x401F6A7A, 0x4022D97C, 0x4025FDBB, 0x402921FB,
            0x402C463A, 0x402F6A7A, 0x4031475C, 0x4032D97C, 0x40346B9C, 0x4035FDBB, 0x40378FDB, 0x403921FB, 0x403AB41B, 0x403C463A,
            0x403DD85A, 0x403F6A7A, 0x40407E4C, 0x4041475C, 0x4042106C, 0x4042D97C, 0x4043A28C, 0x40446B9C, 0x404534AC, 0x4045FDBB,
            0x4046C6CB, 0x40478FDB, 0x404858EB, 0x404921FB };

        // Đưa góc về [−π/4, π/4]. Chính xác tới |x| < 2^19·π/2 (~823 000 rad); mô phỏng không tạo góc lớn hơn.
        static int RemPio2(double x, out double y0, out double y1)
        {
            int hx = Hi(x), ix = hx & 0x7fffffff;
            if (ix <= 0x3fe921fb)
            {
                y0 = x;
                y1 = 0;
                return 0;
            }
            double z;
            if (ix < 0x4002d97c)
            {
                if (hx > 0)
                {
                    z = x - Pio2_1;
                    if (ix != 0x3ff921fb)
                    {
                        y0 = z - Pio2_1t;
                        y1 = (z - y0) - Pio2_1t;
                    }
                    else
                    {
                        z -= Pio2_2;
                        y0 = z - Pio2_2t;
                        y1 = (z - y0) - Pio2_2t;
                    }
                    return 1;
                }
                z = x + Pio2_1;
                if (ix != 0x3ff921fb)
                {
                    y0 = z + Pio2_1t;
                    y1 = (z - y0) + Pio2_1t;
                }
                else
                {
                    z += Pio2_2;
                    y0 = z + Pio2_2t;
                    y1 = (z - y0) + Pio2_2t;
                }
                return -1;
            }
            double t = Math.Abs(x);
            int n = (int)(t * InvPio2 + 0.5);
            double fn = n, r = t - fn * Pio2_1, w = fn * Pio2_1t;
            if (n < 32 && ix != NPio2[n - 1]) y0 = r - w;
            else
            {
                int j = ix >> 20;
                y0 = r - w;
                int i = j - ((Hi(y0) >> 20) & 0x7ff);
                if (i > 16)
                {
                    t = r;
                    w = fn * Pio2_2;
                    r = t - w;
                    w = fn * Pio2_2t - ((t - r) - w);
                    y0 = r - w;
                    i = j - ((Hi(y0) >> 20) & 0x7ff);
                    if (i > 49)
                    {
                        t = r;
                        w = fn * Pio2_3;
                        r = t - w;
                        w = fn * Pio2_3t - ((t - r) - w);
                        y0 = r - w;
                    }
                }
            }
            y1 = (r - y0) - w;
            if (hx < 0)
            {
                y0 = -y0;
                y1 = -y1;
                return -n;
            }
            return n;
        }

        public static double Sin(double x)
        {
            int ix = Hi(x) & 0x7fffffff;
            if (ix <= 0x3fe921fb) return KSin(x, 0, false);
            if (ix >= 0x7ff00000) return double.NaN;
            int n = RemPio2(x, out double a, out double b);
            switch (n & 3)
            {
                case 0: return KSin(a, b, true);
                case 1: return KCos(a, b);
                case 2: return -KSin(a, b, true);
                default: return -KCos(a, b);
            }
        }

        public static double Cos(double x)
        {
            int ix = Hi(x) & 0x7fffffff;
            if (ix <= 0x3fe921fb) return KCos(x, 0);
            if (ix >= 0x7ff00000) return double.NaN;
            int n = RemPio2(x, out double a, out double b);
            switch (n & 3)
            {
                case 0: return KCos(a, b);
                case 1: return -KSin(a, b, true);
                case 2: return -KCos(a, b);
                default: return KSin(a, b, true);
            }
        }

        static readonly double[] AtanHi = { 4.63647609000806093515e-01, 7.85398163397448278999e-01, 9.82793723247329054082e-01,
            1.57079632679489655800e+00 }, AtanLo = { 2.26987774529616870924e-17, 3.06161699786838301793e-17, 1.39033110312309984516e-17,
            6.12323399573676603587e-17 };

        static readonly double[] AT = { 3.33333333333329318027e-01, -1.99999999998764832476e-01, 1.42857142725034663711e-01,
            -1.11111104054623557880e-01, 9.09088713343650656196e-02, -7.69187620504482999495e-02, 6.66107313738753120669e-02,
            -5.83357013379057348645e-02, 4.97687799461593236017e-02, -3.65315727442169155270e-02, 1.62858201153657823623e-02 };

        static double Atan(double x)
        {
            int hx = Hi(x), ix = hx & 0x7fffffff, id;
            if (ix >= 0x44100000)
            {
                if (double.IsNaN(x)) return x;
                return hx > 0 ? AtanHi[3] + AtanLo[3] : -AtanHi[3] - AtanLo[3];
            }
            if (ix < 0x3fdc0000)
            {
                if (ix < 0x3e400000) return x;
                id = -1;
            }
            else
            {
                x = Math.Abs(x);
                if (ix < 0x3ff30000)
                {
                    if (ix < 0x3fe60000)
                    {
                        id = 0;
                        x = (2 * x - 1) / (2 + x);
                    }
                    else
                    {
                        id = 1;
                        x = (x - 1) / (x + 1);
                    }
                }
                else
                {
                    if (ix < 0x40038000)
                    {
                        id = 2;
                        x = (x - 1.5) / (1 + 1.5 * x);
                    }
                    else
                    {
                        id = 3;
                        x = -1 / x;
                    }
                }
            }
            double z = x * x, w = z * z;
            double s1 = z * (AT[0] + w * (AT[2] + w * (AT[4] + w * (AT[6] + w * (AT[8] + w * AT[10])))));
            double s2 = w * (AT[1] + w * (AT[3] + w * (AT[5] + w * (AT[7] + w * AT[9]))));
            if (id < 0) return x - x * (s1 + s2);
            double r = AtanHi[id] - ((x * (s1 + s2) - AtanLo[id]) - x);
            return hx < 0 ? -r : r;
        }

        const double PiLo = 1.2246467991473531772E-16;

        public static double Atan2(double y, double x)
        {
            if (double.IsNaN(x) || double.IsNaN(y)) return double.NaN;
            int hx = Hi(x), hy = Hi(y);
            uint lx = Lo(x), ly = Lo(y);
            int ix = hx & 0x7fffffff, iy = hy & 0x7fffffff;
            if (hx == 0x3ff00000 && lx == 0) return Atan(y);
            int m = ((hy >> 31) & 1) | ((hx >> 30) & 2);
            if (((uint)iy | ly) == 0) return m == 0 || m == 1 ? y : m == 2 ? Pi : -Pi;
            if (((uint)ix | lx) == 0) return hy < 0 ? -Pi / 2 : Pi / 2;
            if (ix == 0x7ff00000)
            {
                if (iy == 0x7ff00000) return m == 0 ? Pi / 4 : m == 1 ? -Pi / 4 : m == 2 ? 3 * (Pi / 4) : -3 * (Pi / 4);
                return m == 0 ? 0 : m == 1 ? -0.0 : m == 2 ? Pi : -Pi;
            }
            if (iy == 0x7ff00000) return hy < 0 ? -Pi / 2 : Pi / 2;
            int k = (iy - ix) >> 20;
            double z;
            if (k > 60)
            {
                z = Pi / 2 + 0.5 * PiLo;
                m &= 1;
            }
            else if (hx < 0 && k < -60) z = 0;
            else z = Atan(Math.Abs(y / x));
            switch (m)
            {
                case 0: return z;
                case 1: return -z;
                case 2: return Pi - (z - PiLo);
                default: return (z - PiLo) - Pi;
            }
        }

        const double PioHi = 1.57079632679489655800e+00, PioLo = 6.12323399573676603587e-17;

        static double AcosRatio(double z)
        {
            double p = z * (1.66666666666666657415e-01 + z * (-3.25565818622400915405e-01 + z * (2.01212532134862925881e-01
                + z * (-4.00555345006794114027e-02 + z * (7.91534994289814532176e-04 + z * 3.47933107596021167570e-05)))));
            double q = 1 + z * (-2.40339491173441421878e+00 + z * (2.02094576023350569471e+00 + z * (-6.88283971605453293030e-01
                + z * 7.70381505559019352791e-02)));
            return p / q;
        }

        public static double Acos(double x)
        {
            int hx = Hi(x), ix = hx & 0x7fffffff;
            if (ix >= 0x3ff00000) return x == 1 ? 0 : x == -1 ? Pi + 2 * PioLo : double.NaN;
            if (ix < 0x3fe00000)
            {
                if (ix <= 0x3c600000) return PioHi + PioLo;
                return PioHi - (x - (PioLo - x * AcosRatio(x * x)));
            }
            if (hx < 0)
            {
                double z = (1 + x) * .5;
                double s = Math.Sqrt(z);
                double w = AcosRatio(z) * s - PioLo;
                return Pi - 2 * (s + w);
            }
            else
            {
                double z = (1 - x) * .5, s = Math.Sqrt(z);
                double df = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(s) & ~0xffffffffL);
                double c = (z - df * df) / (s + df);
                double w = AcosRatio(z) * s + c;
                return 2 * (df + w);
            }
        }

        const double Ln2Hi = 6.93147180369123816490e-01, Ln2Lo = 1.90821492927058770002e-10, InvLn2 = 1.44269504088896338700e+00;

        /// <summary>e mũ x. Quá lớn thì ra vô cực, quá nhỏ thì ra 0.</summary>
        public static double Exp(double x)
        {
            if (double.IsNaN(x)) return x;
            if (x > 709) return double.PositiveInfinity;
            if (x < -708) return 0;
            if (x == 1) return Math.E;
            int size = Hi(x) & 0x7fffffff, k = 0;
            double hi = 0, lo = 0;
            if (size > 0x3FD62E42)                                      // |x| > ½ ln 2: rút về quanh 0 bằng cách bớt k·ln 2
            {
                k = size < 0x3FF0A2B2 ? (x < 0 ? -1 : 1) : (int)(InvLn2 * x + (x < 0 ? -.5 : .5));
                hi = x - k * Ln2Hi;
                lo = k * Ln2Lo;
                x = hi - lo;
            }
            else if (size < 0x3E300000) return 1 + x;
            double t = x * x;
            double c = x - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5))));
            if (k == 0) return 1 - (x * c / (c - 2) - x);
            return (1 - (lo - x * c / (2 - c) - hi)) * Make(0x3FF00000 + (k << 20), 0);
        }

        const double L1 = 5.99999999999994648725e-01, L2 = 4.28571428578550184252e-01, L3 = 3.33333329818377432918e-01,
            L4 = 2.72728123808534006489e-01, L5 = 2.30660745775561754067e-01, L6 = 2.06975017800338417784e-01;

        const double P1 = 1.66666666666666019037e-01, P2 = -2.77777777770155933842e-03, P3 = 6.61375632143793436117e-05,
            P4 = -1.65339022054652515390e-06, P5 = 4.13813679705723846039e-08;

        const double Lg2 = 6.93147180559945286227e-01, Lg2H = 6.93147182464599609375e-01, Lg2L = -1.90465429995776804525e-09,
            Cp = 9.61796693925975554329e-01, CpH = 9.61796700954437255859e-01, CpL = -7.02846165095275826516e-09;

        /// <summary>Luỹ thừa với cơ số DƯƠNG (mô phỏng không cần cơ số âm).</summary>
        public static double Pow(double x, double y)
        {
            if (!(x > 0))
            {
                if (y == 0) return 1;
                if (x == 0) return y > 0 ? 0 : double.PositiveInfinity;
                throw new ArgumentOutOfRangeException(nameof(x), "DMath.Pow chỉ nhận cơ số dương");
            }
            if (y == 0 || x == 1) return 1;
            if (y == 1) return x;
            if (y == 2) return x * x;
            if (y == 0.5) return Math.Sqrt(x);
            if (y == -1) return 1 / x;
            if (Math.Abs(y) > 2147483648.0) throw new ArgumentOutOfRangeException(nameof(y));
            double ax = x;
            int ix = Hi(ax), n = 0;
            if (ix < 0x00100000)
            {
                ax *= 9007199254740992.0;
                n -= 53;
                ix = Hi(ax);
            }
            n += (ix >> 20) - 0x3ff;
            int j = ix & 0x000fffff, k;
            ix = j | 0x3ff00000;
            if (j <= 0x3988E) k = 0;
            else if (j < 0xBB67A) k = 1;
            else
            {
                k = 0;
                n += 1;
                ix -= 0x00100000;
            }
            ax = Make(ix, Lo(ax));
            double bp = k == 0 ? 1.0 : 1.5;
            double dpH = k == 0 ? 0 : 5.84962487220764160156e-01;
            double dpL = k == 0 ? 0 : 1.35003920212974897128e-08;
            double u = ax - bp;
            double v = 1 / (ax + bp);
            double ss = u * v;
            double sH = TrimLo(ss);
            double tH = Make(((ix >> 1) | 0x20000000) + 0x00080000 + (k << 18), 0);
            double tL = ax - (tH - bp);
            double sL = v * ((u - sH * tH) - sH * tL);
            double s2 = ss * ss;
            double r = s2 * s2 * (L1 + s2 * (L2 + s2 * (L3 + s2 * (L4 + s2 * (L5 + s2 * L6)))));
            r += sL * (sH + ss);
            s2 = sH * sH;
            tH = TrimLo(3 + s2 + r);
            tL = r - ((tH - 3) - s2);
            u = sH * tH;
            v = sL * tH + tL * ss;
            double pH = TrimLo(u + v);
            double pL = v - (pH - u);
            double zH = CpH * pH;
            double zL = CpL * pH + pL * Cp + dpL;
            double t = n;
            double t1 = TrimLo(((zH + zL) + dpH) + t);
            double t2 = zL - (((t1 - t) - dpH) - zH);
            double y1 = TrimLo(y);
            pL = (y - y1) * t1 + y * t2;
            pH = y1 * t1;
            double z = pL + pH;
            j = Hi(z);
            if (j >= 0x40900000) return double.PositiveInfinity;
            if ((j & 0x7fffffff) >= 0x4090cc00) return 0;
            int i = j & 0x7fffffff;
            k = (i >> 20) - 0x3ff;
            n = 0;
            if (i > 0x3fe00000)
            {
                n = j + (0x00100000 >> (k + 1));
                k = ((n & 0x7fffffff) >> 20) - 0x3ff;
                t = Make(n & ~(0x000fffff >> k), 0);
                n = ((n & 0x000fffff) | 0x00100000) >> (20 - k);
                if (j < 0) n = -n;
                pH -= t;
            }
            t = TrimLo(pL + pH);
            u = t * Lg2H;
            v = (pL - (t - pH)) * Lg2 + t * Lg2L;
            z = u + v;
            double w = v - (z - u);
            t = z * z;
            t1 = z - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5))));
            r = (z * t1) / (t1 - 2) - (w + z * w);
            z = 1 - (r - z);
            j = Hi(z) + (n << 20);
            if ((j >> 20) <= 0)
            {
                for (; n < -1000; n += 1000) z *= 9.332636185032189e-302;
                return z * Make((1023 + n) << 20, 0);
            }                                                           // rất nhỏ (dưới ngưỡng chuẩn)
            return Make(j, Lo(z));
        }
    }
}
