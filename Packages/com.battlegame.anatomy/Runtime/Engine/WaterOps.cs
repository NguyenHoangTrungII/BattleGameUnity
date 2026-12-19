using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Diện tích thân đang ngập nước, và phần phổi, mỡ trong đó (hai thứ này nổi).</summary>
    struct Submersion { public double Fraction, Area, LungArea, FatArea; }

    /// <summary>Đo phần thân chìm trong nước theo đúng từng ô còn sống, để tính lực đẩy Archimedes.</summary>
    static class WaterOps
    {
        public static Submersion Measure(LivingBody b, IBodyHost host)
        {
            double cx = Floor(b.X);
            if (!b.Alive || !host.IsWater(cx, b.Y + 17) && !host.IsWater(cx, b.Y + 10) && !host.IsWater(cx - 3, b.Y + 17)
                && !host.IsWater(cx + 3, b.Y + 17))
                return default;
            int step = System.Math.Max(1, b.Plan.Dens);
            double cell = (double)(step * step) / (b.Plan.Dens * b.Plan.Dens);
            double all = 0;
            Submersion s = default;
            foreach (BodyPart p in b.Parts.Order)
            {
                if (p.Id == PartId.Cloak || p.LiveCount == 0) continue;
                GridFrame frame = p.Frame;
                for (int y = 0; y < p.H; y += step)
                    for (int x = 0; x < p.W; x += step)
                    {
                        byte tissue = p.Layer[y * p.W + x];
                        if (tissue == 0) continue;
                        all += cell;
                        Point at = frame.ToWorld(x, y);
                        if (!host.IsWater(at.X, at.Y)) continue;
                        s.Area += cell;
                        if (tissue == Tissue.Lung) s.LungArea += cell;
                        else if (tissue == Tissue.Fat) s.FatArea += cell;
                    }
            }
            s.Fraction = all > 0 ? Clamp(s.Area / all, 0, 1) : 0;
            return s;
        }
    }
}
