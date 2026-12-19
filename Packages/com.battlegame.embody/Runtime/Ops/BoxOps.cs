using Battle.Anatomy;
using Battle.Matter;
using Battle.Numerics;

namespace Battle.Embody
{
    /// <summary>
    /// Hộp thân của thế giới pixel bọc lấy cơ thể: đứng thì khoảng 9 × 18, nằm thì dẹt và rộng. Khối rơi, hạt bay, gió và mọi
    /// chiêu chỉ biết cái hộp này.
    /// </summary>
    sealed class BoxOps
    {
        static readonly double[] Nudges = { 0, -.5, .5, -1, 1, -1.5, 1.5, -2, 2, -2.5, 2.5, -3, 3 };
        readonly MatterWorld _m;
        public BoxOps(MatterWorld m) { _m = m; }

        public void Wrap(ref Embodied e, ref Body box)
        {
            LivingBody b = e.Body;
            Measure(b, ref box);
            box.Vx = b.Vx;
            box.Vy = b.Vy;
            box.Ground = b.Ground;
            if (_m.Blocked(box, box.X, box.Y)) Squeeze(ref box);
            e.X = box.X;
            e.Y = box.Y;
            e.Vx = box.Vx;
            e.Vy = box.Vy;
        }

        static void Measure(LivingBody b, ref Body box)
        {
            double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
            foreach (BodyPart p in b.Parts.Order)
            {
                if (p.Id == PartId.Cloak || p.LiveCount == 0) continue;
                double pad = p.Id == PartId.Head ? 3.2 : 1.6;
                x0 = DMath.Min(x0, p.Wx - pad);
                x1 = DMath.Max(x1, p.Wx + pad);
                y0 = DMath.Min(y0, p.Wy - pad);
                y1 = DMath.Max(y1, p.Wy + pad);
            }
            if (x0 > x1)
            {
                box.X = b.X - 4.5;
                box.Y = b.Y;
                box.W = 9;
                box.H = 18;
                return;
            }
            y1 = DMath.Max(y1, b.Y + 18 * (b.Ground ? 1 : .9));         // bàn chân chạm đất
            double w = DMath.Clamp(x1 - x0, 4, 22);
            double h = DMath.Clamp(y1 - y0, 4, 19);
            box.X = (x0 + x1) / 2 - w / 2;
            box.Y = y1 - h;
            box.W = DMath.Round(w);
            box.H = DMath.Round(h);
        }

        /// <summary>
        /// Hộp chạm ô rắn: chân lún vào bùn thì nhấc tối đa 4 ô; tay bám tường, lưng sát nền thì co hộp về phía thân và xê dịch
        /// nhẹ. Chỉ sửa hộp, không đụng cơ thể. Không tìm được chỗ lọt thì giữ nguyên.
        /// </summary>
        void Squeeze(ref Body box)
        {
            double x0 = box.X, y0 = box.Y, w0 = box.W, cx = x0 + w0 / 2;
            for (int k = 1; k <= 4; k++)
                if (!_m.Blocked(box, x0, y0 - k))
                {
                    box.Y = y0 - k;
                    return;
                }
            for (double w = w0; w >= 4; w--)
            {
                box.W = w;
                foreach (double dx in Nudges)
                    for (int k = 0; k <= 4; k++)
                    {
                        double x = cx - w / 2 + dx;
                        if (_m.Blocked(box, x, y0 - k)) continue;
                        box.X = x;
                        box.Y = y0 - k;
                        return;
                    }
            }
            box.X = x0;
            box.Y = y0;
            box.W = w0;
        }
    }
}
