using System;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using static Battle.Matter.GridSpec;

namespace Battle.View
{
    /// <summary>Lớp xem: bình thường, hoặc phơi ra một đại lượng của mô phỏng.</summary>
    public enum ViewLayer { Normal = 0, Load = 1, Heat = 2, Tiles = 3, Wind = 4 }

    /// <summary>Nền trời đêm và tàn tích, vẽ một lần rồi dùng mãi.</summary>
    static class Backdrop
    {
        public static uint[] Draw(int w, int h)
        {
            var c = new Canvas(w, h, w / 960.0);
            int[] stop = { 0x141733, 0x2a2350, 0x4a3560 };
            for (int y = 0; y < h; y++)
            {
                double t = (y + .5) / h;
                int a = t < .6 ? stop[0] : stop[1];
                int b = t < .6 ? stop[1] : stop[2];
                t = t < .6 ? t / .6 : (t - .6) / .4;
                int Mix(int shift) => (int)((a >> shift & 255) + ((b >> shift & 255) - (a >> shift & 255)) * t + .5);
                uint line = Canvas.Solid(Mix(16) << 16 | Mix(8) << 8 | Mix(0));
                for (int x = 0; x < w; x++) c.Pixels[y * w + x] = line;
            }
            c.Disc(760, 120, 34, 0xffecc8, .85);
            c.Disc(760, 120, 62, 0xffecc8, .12);
            void Ruin(double x, double rw, double rh, int rgb)
            {
                c.Rect(x, 428 - rh, rw, rh, rgb);
                c.Disc(x + rw / 2, 428 - rh, rw / 2, rgb);
            }
            Ruin(60, 90, 230, 0x1f2243);
            Ruin(250, 70, 170, 0x1f2243);
            Ruin(560, 80, 200, 0x1f2243);
            Ruin(820, 100, 250, 0x1f2243);
            Ruin(150, 60, 120, 0x282b52);
            Ruin(420, 90, 140, 0x282b52);
            Ruin(700, 60, 150, 0x282b52);
            return c.Pixels;
        }
    }

    /// <summary>
    /// Vẽ lưới pixel. Màu từng ô được giữ lại trong <c>_base</c>; mỗi khung chỉ tính lại các mảng 16×16 đang thức hoặc được đánh dấu
    /// Repaint, rồi đổ cả lưới lên tấm vẽ.
    /// </summary>
    sealed class TerrainPainter
    {
        readonly MatterWorld _m;
        readonly CellGrid _g;
        readonly MaterialTable _t;
        readonly uint[] _base = new uint[N], _bg;
        readonly byte[] _noise = new byte[N];
        /// <summary>[chất × 512 + (biến thể ? 256 : 0) + nhiễu] → màu, tính sẵn từ PaintRule để vòng lặp từng ô chỉ còn tra bảng.</summary>
        readonly uint[] _shade;
        readonly string[] _pattern;
        int _frame;
        ViewLayer _layer = (ViewLayer)(-1);

        public TerrainPainter(MatterWorld m, int canvasW, int canvasH)
        {
            _m = m;
            _g = m.Cells;
            _t = m.Table;
            _bg = Backdrop.Draw(canvasW, canvasH);
            new Random(7).NextBytes(_noise);
            _shade = new uint[_t.Count * 512];
            _pattern = new string[_t.Count];
            for (int k = 0; k < _t.Count; k++) Prepare(_t.Defs[k], k);
        }

        void Prepare(MaterialDef d, int k)
        {
            PaintRule p = d.Paint
                ?? new PaintRule { Rgb = new double[] { d.Color >> 16 & 255, d.Color >> 8 & 255, d.Color & 255 }, Shift = 4, Bias = -8 };
            _pattern[k] = p.Pattern;
            for (int alt = 0; alt < 2; alt++) for (int n = 0; n < 256; n++)
                {
                    double v = p.Shift < 0 ? 0 : (n >> p.Shift) + p.Bias;
                    double r, g, b;
                    double[] rgb = alt == 1 && p.Alt != null ? p.Alt : p.Rgb;
                    if (alt == 1 && p.Pattern == "grainwood") v -= 20;
                    r = rgb[0] + v * p.Gain[0];
                    g = rgb[1] + v * p.Gain[1];
                    b = rgb[2] + v * p.Gain[2];
                    if (p.Pattern == "lava") g += n >> 2;
                    else if (p.Pattern == "fire") g += n >> 1;
                    if (alt == 1)
                    {
                        int up = p.Pattern == "rivets" ? 50 : p.Pattern == "specks" ? 30 : 0;
                        r += up;
                        g += up;
                        b += up;
                    }
                    _shade[k * 512 + alt * 256 + n] = Pack(r, g, b, p.Alpha + (p.AlphaShift >= 0 ? n >> p.AlphaShift : 0));
                }
        }

        static uint Pack(double r, double g, double b, int a) => (uint)a << 24 | (uint)Byte(b) << 16 | (uint)Byte(g) << 8 | (uint)Byte(r);
        static int Byte(double v) => v <= 0 ? 0 : v >= 255 ? 255 : (int)v;

        uint Shade(byte m, int x, int y, int n)
        {
            bool alt = false;
            int at = n;
            switch (_pattern[m])
            {
                case "": break;
                case "grainwood": alt = x % 4 == 0; break;
                case "rivets": alt = x % 6 == 0 && y % 6 == 0; break;
                case "specks": alt = (n & 15) == 0; break;
                case "leaves": alt = (x * 5 + y * 3 + n & 7) == 0; break;
                case "lava": at = n + _frame * 3 & 255; break;
                case "fire": at = n + _frame * 9 & 255; break;
            }
            return _shade[m * 512 + (alt ? 256 : 0) + at];
        }

        uint ColorOf(byte m, int x, int y, int n, int heat, int stress, double fatigue, bool lit)
        {
            uint c = Shade(m, x, y, n);
            byte kind = _t.Kind[m];
            bool solid = kind == 2;
            bool glow = heat > 60 && (solid || m == Mat.Bed || kind == 3);
            if (_layer == ViewLayer.Normal || _layer > ViewLayer.Heat)
            {
                if (!lit && !glow && !(solid && (stress >= 128 || fatigue > 0))) return c;
            }
            double r = c & 255, g = c >> 8 & 255, b = c >> 16 & 255;
            int a = (int)(c >> 24);
            if (_layer == ViewLayer.Load)                               // xanh = nhẹ, đỏ = sắp quá tải, nhấp nháy = đang mỏi
            {
                if (solid)
                {
                    double t = stress / 255.0;
                    if (t < .5)
                    {
                        r = 60 + 360 * t;
                        g = 200;
                        b = 120 - 200 * t;
                    }
                    else
                    {
                        r = 240;
                        g = 200 - 300 * (t - .5);
                        b = 20;
                    }
                    if (fatigue > 0)
                    {
                        double f = fatigue / 255 * (.5 + .5 * Math.Sin(_frame * .5));
                        r += (255 - r) * f;
                        g *= 1 - f;
                        b += 200 * f;
                    }
                    if (lit)
                    {
                        r += 20;
                        g += 20;
                        b += 20;
                    }
                }
                else if (m == Mat.Bed)
                {
                    r = 40;
                    g = 44;
                    b = 64;
                }
                else
                {
                    r = r * .3 + 20;
                    g = g * .3 + 20;
                    b = b * .3 + 30;
                    a = Math.Min(a, 160);
                }
                return Pack(r, g, b, a);
            }
            if (_layer == ViewLayer.Heat)
            {
                double t = heat / 255.0;
                return Pack(r * .28 + 255 * Math.Min(1, t * 1.4), g * .28 + 220 * t * t, b * .28 + 60 * t * t * t, a);
            }
            if (lit)
            {
                r += 26;
                g += 26;
                b += 26;
            }
            if (solid && stress >= 128 && ((x * 7 + y * 13 + (n >> 3)) % 9 == 0 || (n & 31) < (stress - 128) / 127.0 * 6))
            {
                r *= .45;
                g *= .45;
                b *= .45;
            }                                                           // vết nứt
            if (solid && fatigue > 0)
            {
                double f = fatigue / 255 * (.55 + .45 * Math.Sin(_frame * .45));
                r += 110 * f;
                g -= 20 * f;
                b -= 30 * f;
            }
            if (glow)
            {
                double t = (heat - 60) / 195.0;
                r += 170 * t;
                g += 45 * t;
                b -= 50 * t;
            }
            return Pack(r, g, b, a);
        }

        public void Draw(Canvas c, int frame, ViewLayer layer)
        {
            _frame = frame;
            bool all = layer != _layer || layer == ViewLayer.Load || layer == ViewLayer.Heat;
            _layer = layer;
            byte[] mat = _g.Mat, kind = _t.Kind;
            for (int t = 0; t < TW * TH; t++)
            {
                if (!all && _g.Awake[t] == 0 && _g.Repaint[t] == 0) continue;
                _g.Repaint[t] = 0;
                int tx = t % TW * TS, ty = t / TW * TS;
                for (int y = ty; y < ty + TS; y++) for (int x = tx, i = y * GW + tx; x < tx + TS; x++, i++)
                    {
                        byte m = mat[i];
                        if (m == 0)
                        {
                            _base[i] = 0;
                            continue;
                        }
                        byte k = kind[m];
                        _base[i] = ColorOf(m, x, y, _noise[i], _g.Heat[i], _g.Stress[i], _g.Fatigue[i],
                            (k == 2 || k == 3) && y > 0 && mat[i - GW] == 0);
                    }
            }
            Array.Copy(_bg, c.Pixels, _bg.Length);
            int s = (int)c.Scale;
            for (int y = 0; y < GH; y++)
            {
                int row = y * GW;
                for (int x = 0; x < GW; x++)
                {
                    uint v = _base[row + x];
                    if (v != 0) Blit(c, x, y, s, v);
                }
            }
            ComponentPool<Chunk> chunks = _m.Chunks.Pool;
            for (int n = 0; n < chunks.Count; n++)
            {
                ref Chunk k = ref chunks.Get(chunks[n]);
                for (int q = 0; q < k.N; q++)
                {
                    byte m = k.Mats[q];
                    if (m == 0) continue;
                    int x = k.Xs[q] + k.Ox, y = k.Ys[q] + k.Oy;
                    if (Inside(x, y)) Blit(c, x, y, s, ColorOf(m, x, y, _noise[k.Ys[q] * GW + k.Xs[q]], k.Heats[q], 0, 0, false));
                }
            }
            GrainBuffer grains = _m.Grains;
            for (int n = 0; n < grains.Count; n++)
            {
                ref Grain g = ref grains.Items[n];
                int x = Numerics.DMath.Floor(g.X);
                int y = Numerics.DMath.Floor(g.Y);
                if (Inside(x, y)) Blit(c, x, y, s, Canvas.Solid(_t.Defs[g.Mat].Color));
            }
        }

        /// <summary>Một ô lưới = s×s điểm ảnh.</summary>
        static void Blit(Canvas c, int x, int y, int s, uint v)
        {
            int px = x * s + c.OffsetX, py = y * s + c.OffsetY, w = c.W;
            if (px < 0 || py < 0 || px + s > w || py + s > c.H) return;
            uint[] p = c.Pixels;
            uint a = v >> 24;
            for (int dy = 0; dy < s; dy++) for (int dx = 0, i = (py + dy) * w + px; dx < s; dx++, i++)
                    p[i] = a == 255
                                    ? v
                                    : Canvas.Mix(p[i], v, a + 1);
        }
    }
}
