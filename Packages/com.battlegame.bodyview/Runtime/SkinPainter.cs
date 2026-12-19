using System;
using System.Collections.Generic;
using Battle.Anatomy;
using Battle.Numerics;
using Battle.View;

namespace Battle.BodyView
{
    /// <summary>
    /// Tô màu từng vi điểm ảnh của cơ thể: da thịt, vết thương hở, bỏng, ám khói, ướt, nứt. Ảnh của mỗi đoạn thân được giữ lại và
    /// chỉ tô lại khi đoạn đó đổi, hoặc khi có ô đang phập phồng (xương sắp gãy, mô đang cháy).
    /// </summary>
    sealed class SkinPainter
    {
        sealed class Skin
        {
            public uint[] Image;
            public int Version = -1, Painted;
            public bool Pulses, Strain;
        }

        const int PulseEvery = 4, MostSkins = 400;
        readonly TissueDef[] _tissues;
        readonly Dictionary<MicroGrid, Skin> _skins = new Dictionary<MicroGrid, Skin>();

        public SkinPainter(BodyDef def) { _tissues = def.Tissues; }

        public void Clear() => _skins.Clear();

        /// <param name="strain">Lớp xem tải trọng: tô theo ứng suất thay vì màu da.</param>
        /// <param name="flash">0..1: chớp trắng khi vừa trúng đòn.</param>
        public void Draw(Canvas c, MicroGrid g, int frame, bool strain, double flash)
        {
            if (g.LiveCount == 0) return;
            if (!_skins.TryGetValue(g, out Skin s))
            {
                if (_skins.Count >= MostSkins) _skins.Clear();          // thân cũ của những ván trước
                _skins.Add(g, s = new Skin { Image = new uint[g.Len] });
            }
            bool stale = s.Version != g.Version || s.Strain != strain || (s.Pulses || strain) && Math.Abs(frame - s.Painted) >= PulseEvery;
            if (stale)
            {
                s.Pulses = strain ? Strain(g, s.Image, frame) : Flesh(g, s.Image, frame);
                s.Version = g.Version;
                s.Strain = strain;
                s.Painted = frame;
            }
            c.Sprite(s.Image, g.W, g.H, g.PivX, g.PivY, g.Wx, g.Wy, g.Ang, g.Face, 1.0 / g.Dens, 0xffffff, flash);
        }

        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;

        static uint Pack(double r, double g, double b) =>
            0xFF000000u | (uint)Clamp(b, 0, 255) << 16 | (uint)Clamp(g, 0, 255) << 8 | (uint)Clamp(r, 0, 255);

        /// <summary>Màu thật. Trả về có ô nào cần tô lại đều đặn không.</summary>
        bool Flesh(MicroGrid m, uint[] image, int frame)
        {
            bool pulses = false;
            double throb = .55 + .45 * Math.Sin(frame * .45);
            for (int i = 0; i < m.Len; i++)
            {
                byte lv = m.Layer[i];
                if (lv == 0)
                {
                    image[i] = 0;
                    continue;
                }
                double r = m.R[i], g = m.G[i], b = m.B[i];
                if (m.Exposed[i] != 0) Open(lv, m.Bleed[i], ref r, ref g, ref b);
                if (m.Stress[i] >= 128 && (i % m.W * 7 + i / m.W * 13) % 7 == 0)    // nứt: lốm đốm tối
                {
                    r *= .48;
                    g *= .48;
                    b *= .48;
                }
                if (m.Fatigue[i] > 20)
                {
                    pulses = true;
                    double f = Clamp(m.Fatigue[i] / 200, 0, 1) * throb;
                    r = Clamp(r + 110 * f, 0, 255);
                    g = Clamp(g - 25 * f, 0, 255);
                    b = Clamp(b - 35 * f, 0, 255);
                }
                if (m.Wet[i] > 15)
                {
                    double k = Math.Min(1, m.Wet[i] / 220);
                    r *= 1 - k * .34;
                    g *= 1 - k * .24;
                    b = Math.Min(255, b * (1 - k * .12) + k * 28);
                }
                if (m.Soot[i] > 10)
                {
                    double k = Math.Min(1, m.Soot[i] / 220);
                    r *= 1 - k * .75;
                    g *= 1 - k * .78;
                    b *= 1 - k * .78;
                }
                if (m.Heat[i] > 80)
                {
                    double k = Clamp((m.Heat[i] - 80) / 175, 0, 1);
                    if (m.Heat[i] > 135)
                    {
                        pulses = true;
                        k *= .75 + .25 * Math.Sin(frame * .7 + i);
                    }
                    r += (255 - r) * k;
                    g += (155 - g) * k;
                    b *= 1 - k * .7;
                }
                image[i] = Pack(r, g, b);
            }
            return pulses;
        }

        /// <summary>Mặt cắt hở: thấy xương, sụn, gân, mỡ; thịt thì đỏ tươi dần sẫm lại khi ngừng chảy máu.</summary>
        void Open(byte lv, double bleed, ref double r, ref double g, ref double b)
        {
            switch (lv)
            {
                case Tissue.Bone: case Tissue.Spine: (r, g, b) = (234, 226, 204); return;
                case Tissue.Cartilage: (r, g, b) = (178, 212, 228); return;
                case Tissue.Tendon: (r, g, b) = (232, 198, 174); return;
                case Tissue.Fat: (r, g, b) = (236, 208, 112); return;
            }
            if (!_tissues[lv].Organic) return;
            double fresh = Clamp(bleed / 3.5, 0, 1);
            (r, g, b) = (142 + fresh * 56, 24 + fresh * 10, 34 + fresh * 12);
        }

        /// <summary>Ứng suất: xanh là nhẹ, vàng là nặng, đỏ là sắp gãy.</summary>
        static bool Strain(MicroGrid m, uint[] image, int frame)
        {
            for (int i = 0; i < m.Len; i++)
            {
                if (m.Layer[i] == 0)
                {
                    image[i] = 0;
                    continue;
                }
                double t = m.Stress[i] / 255.0, r, g, b;
                if (t < .5) (r, g, b) = (60 + 360 * t, 205, 120 - 200 * t);
                else (r, g, b) = (245, 205 - 310 * (t - .5), 22);
                if (m.Fatigue[i] > 0)
                {
                    double f = Clamp(m.Fatigue[i] / 200, 0, 1) * (.55 + .45 * Math.Sin(frame * .5));
                    r += (255 - r) * f;
                    g *= 1 - f;
                    b += 210 * f;
                }
                image[i] = Pack(r, g, b);
            }
            return true;
        }
    }
}
