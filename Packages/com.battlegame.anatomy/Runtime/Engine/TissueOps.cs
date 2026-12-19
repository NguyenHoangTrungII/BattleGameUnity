using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Từng ô mô: còn chịu được bao nhiêu, vỡ thì văng gì ra, chỗ nào là vết thương hở.</summary>
    sealed class TissueOps
    {
        readonly BodyWorld _w;
        readonly TissueDef[] _def;
        int[] _queue = new int[1024];

        public TissueOps(BodyWorld w)
        {
            _w = w;
            _def = w.Def.Tissues;
        }

        // ------------------------------------------------------------------------------------------------ sức bền
        /// <summary>Sức chịu nén còn lại: nóng và mỏi thì yếu đi.</summary>
        public double Cap(MicroGrid g, int i)
        {
            TissueDef t = _def[g.Layer[i]];
            return t.Cap == 0
                ? 0
                : Max(2, t.Cap * (1 - t.HeatWeakness * (g.Heat[i] / 255.0)) * (1 - 0.55 * Clamp(g.Fatigue[i] / 200.0, 0, 1)));
        }

        /// <summary>Sức chịu kéo còn lại.</summary>
        public double Tension(MicroGrid g, int i)
        {
            TissueDef t = _def[g.Layer[i]];
            if (t.Tension == 0) return 0;
            return Max(1.5, t.Tension * (1 - t.HeatWeakness * (g.Heat[i] / 255.0)) * (1 - 0.55 * Clamp(g.Fatigue[i] / 200.0, 0, 1)));
        }

        /// <summary>Nước thấm vào ô nặng thêm bao nhiêu.</summary>
        public double WaterWeight(byte layer, float wet) => wet / 255.0 * _def[layer].Soak;

        /// <summary>Cân lại nước thấm sau khi độ ướt của lưới đổi.</summary>
        public void WeighWater(MicroGrid g)
        {
            double sum = 0;
            for (int i = 0; i < g.Len; i++)
                if (g.Wet[i] > 0 && g.Layer[i] != 0) sum += WaterWeight(g.Layer[i], g.Wet[i]);
            g.WetWeight = sum;
            g.LiveWeight = g.DryWeight + sum;
        }

        // ------------------------------------------------------------------------------------------------ vết thương
        /// <summary>
        /// Loang không khí từ ngoài mép lưới vào mọi chỗ trống thông ra ngoài. Hốc kín bên trong thân thì không có không khí.
        /// </summary>
        public void FloodAir(MicroGrid g)
        {
            System.Array.Clear(g.ExtAir, 0, g.Len);
            if (_queue.Length < g.Len) _queue = new int[g.Len];
            int tail = 0, w = g.W, h = g.H;
            for (int x = 0; x < w; x++)
            {
                Air(g, x, ref tail);
                Air(g, (h - 1) * w + x, ref tail);
            }
            for (int y = 1; y < h - 1; y++)
            {
                Air(g, y * w, ref tail);
                Air(g, y * w + w - 1, ref tail);
            }
            for (int head = 0; head < tail; head++)
            {
                int i = _queue[head], x = i % w, y = i / w;
                if (x > 0) Air(g, i - 1, ref tail);
                if (x < w - 1) Air(g, i + 1, ref tail);
                if (y > 0) Air(g, i - w, ref tail);
                if (y < h - 1) Air(g, i + w, ref tail);
            }
            g.AirDirty = false;
        }

        void Air(MicroGrid g, int i, ref int tail)
        {
            if (g.Layer[i] != 0 || g.ExtAir[i] != 0) return;
            g.ExtAir[i] = 1;
            _queue[tail++] = i;
        }

        /// <summary>Ô này có phải vết thương hở không: là mặt cắt của chi cụt, hoặc kề một ô đã MẤT và thông ra ngoài không khí.</summary>
        public bool IsOpenWound(MicroGrid g, int x, int y)
        {
            int w = g.W, i = y * w + x;
            if (g.StumpOpen[i] != 0) return true;
            if (g.AirDirty) FloodAir(g);
            byte[] orig = (g as BodyPart)?.OrigLayer;
            return x > 0 && Breached(g, orig, i - 1) || x < w - 1 && Breached(g, orig, i + 1)
                || y > 0 && Breached(g, orig, i - w) || y < g.H - 1 && Breached(g, orig, i + w);
        }

        static bool Breached(MicroGrid g, byte[] orig, int i) => g.Layer[i] == 0 && g.ExtAir[i] == 1 && (orig == null || orig[i] != 0);

        /// <summary>Ô (x, y) vừa mất: các ô quanh nó lộ ra và chảy máu.</summary>
        void OpenAround(MicroGrid g, int x, int y, double bleed)
        {
            int w = g.W, i = y * w + x;
            if (x > 0) Expose(g, i - 1, bleed);
            if (x < w - 1) Expose(g, i + 1, bleed);
            if (y > 0) Expose(g, i - w, bleed);
            if (y < g.H - 1) Expose(g, i + w, bleed);
        }

        void Expose(MicroGrid g, int i, double bleed)
        {
            byte lv = g.Layer[i];
            if (!_def[lv].Organic) return;
            g.Exposed[i] = 1;
            if (!_def[lv].Bleeds && lv != Tissue.Tendon) return;
            double mul = lv == Tissue.Skin ? 0.30 : lv == Tissue.Tendon ? 0.40 : 1.0;
            g.Bleed[i] = (float)Max(g.Bleed[i], bleed * mul);
            g.Awake = true;
        }

        /// <summary>Làm ô lộ ra và chảy máu ít nhất ở mức <paramref name="bleed"/> (nếu là mô có máu).</summary>
        public void Wound(MicroGrid g, int i, double bleed)
        {
            TissueDef t = _def[g.Layer[i]];
            if (!t.Organic) return;
            g.Exposed[i] = 1;
            if (t.Bleeds) g.Bleed[i] = (float)Max(g.Bleed[i], bleed);
        }

        // ------------------------------------------------------------------------------------------------ vỡ một ô
        /// <summary>
        /// Một ô mô vỡ hoặc cháy rụi. Vết thương kín (da còn nguyên) thì không văng gì ra ngoài. <paramref name="bleed"/> = 0: gãy kín.
        /// </summary>
        public void Break(MicroGrid g, int x, int y, double vx, double vy, double bleed, bool melted = false)
        {
            int i = y * g.W + x;
            byte lv = g.Layer[i];
            if (lv == Tissue.Empty) return;
            TissueDef t = _def[lv];
            byte r = g.R[i], gr = g.G[i], b = g.B[i];
            bool charred = melted || g.Soot[i] > 140 || g.Heat[i] >= t.IgniteAt;
            Clear(g, i);
            g.LiveCount = System.Math.Max(0, g.LiveCount - 1);
            if (lv == Tissue.Stone) g.LiveStone = System.Math.Max(0, g.LiveStone - 1);
            g.Version++;
            FloodAir(g);

            bool open = g.ExtAir[i] == 1;
            if (open && bleed > 0) OpenAround(g, x, y, bleed);
            IBodyHost host = _w.Host;
            Point at = g.ToWorld(x, y);
            if (melted && t.Melts)
            {
                host.Splash(Spray.Oil, at.X, at.Y, vx * .25 + (host.Random() - .5) * 24, 6 + host.Random() * 14);
                if (host.Random() < .35) host.Splash(Spray.Fire, at.X, at.Y, (host.Random() - .5) * 18, -18 - host.Random() * 12);
                return;
            }
            if (!open) return;
            if (charred) Tone(ref r, ref gr, ref b);
            else Flesh(lv, ref r, ref gr, ref b);
            double dvx = vx * .38 + (host.Random() - .5) * 38;
            double dvy = vy * .28 - 14 - host.Random() * 22;
            if (lv == Tissue.Stone && host.Random() < 1.0 / (g.Dens * g.Dens)) host.Splash(Spray.Gravel, at.X, at.Y, dvx, dvy);
            else host.Debris(at.X, at.Y, r, gr, b, dvx, dvy, g.Dens);
            if (!t.Bleeds || charred || bleed <= 0) return;
            if (host.Random() < (lv == Tissue.Skin ? .10 : .26))
                host.Splash(Spray.Blood, at.X, at.Y, vx * .32 + (host.Random() - .5) * 36, vy * .26 - 10 - host.Random() * 20);
        }

        static void Clear(MicroGrid g, int i)
        {
            g.Layer[i] = Tissue.Empty;
            g.Load[i] = g.Fatigue[i] = g.Heat[i] = g.Wet[i] = g.Bleed[i] = 0;
            g.Stress[i] = g.Exposed[i] = g.StumpOpen[i] = 0;
        }

        static void Tone(ref byte r, ref byte g, ref byte b)
        {
            r = (byte)(r * 0.34);
            g = (byte)(g * 0.32);
            b = (byte)(b * 0.34);
        }

        /// <summary>Màu mẩu vụn của mô bên trong (da, vải giữ màu đang có).</summary>
        static void Flesh(byte lv, ref byte r, ref byte g, ref byte b)
        {
            (r, g, b) = lv switch
            {
                Tissue.Bone => ((byte)236, (byte)228, (byte)208),
                Tissue.Spine => ((byte)236, (byte)228, (byte)208),
                Tissue.Cartilage => ((byte)192, (byte)218, (byte)232),
                Tissue.Tendon => ((byte)232, (byte)198, (byte)174),
                Tissue.Fat => ((byte)238, (byte)212, (byte)134),
                Tissue.Flesh => ((byte)172, (byte)34, (byte)44),
                Tissue.Heart => ((byte)172, (byte)34, (byte)44),
                Tissue.Brain => ((byte)172, (byte)34, (byte)44),
                Tissue.Lung => ((byte)172, (byte)34, (byte)44),
                _ => (r, g, b)
            };
        }
    }
}
