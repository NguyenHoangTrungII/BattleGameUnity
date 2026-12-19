using System;
using System.Collections.Generic;
using Battle.Anatomy;
using Battle.View;

namespace Battle.BodyView
{
    /// <summary>
    /// Vạch vẽ giúp người chơi thấy tay chân của mình đang làm gì: vệt vung, vòng tụ lực, chỗ đang bám và đã kéo được bao nhiêu,
    /// chỗ tay sắp chụp, tư thế thủ. Chỉ vẽ cho cơ thể do người chơi lái.
    /// </summary>
    sealed class LimbOverlay
    {
        const int Teal = 0x3fd6c3, Violet = 0xc78dff, Orange = 0xff8f55, Yellow = 0xf4d35e, Gold = 0xffd27a, Green = 0x4fd18b,
            Red = 0xff6b4a;

        const int TrailMax = 8;
        static readonly int[] Colors = { Teal, Violet, Orange, Yellow };
        static readonly double Top = -Math.PI / 2;

        struct Spot { public double X, Y, Speed; }

        readonly Dictionary<LimbTrack, List<Spot>> _trails = new Dictionary<LimbTrack, List<Spot>>();

        public void Clear() => _trails.Clear();

        static LimbTrack[] All(LivingBody b) => new[] { b.Limbs.Arms.Front, b.Limbs.Arms.Back, b.Limbs.Legs.Front, b.Limbs.Legs.Back };

        /// <summary>Nhớ đầu chi vừa ở đâu. Gọi sau mỗi khung mô phỏng.</summary>
        public void Remember(LivingBody b)
        {
            foreach (LimbTrack l in All(b))
            {
                if (!_trails.TryGetValue(l, out List<Spot> t)) _trails.Add(l, t = new List<Spot>());
                if (!l.Active || !b.Limbs.Active)
                {
                    t.Clear();
                    continue;
                }
                if (t.Count == TrailMax) t.RemoveAt(0);
                t.Add(new Spot { X = l.Wx, Y = l.Wy, Speed = l.Speed });
            }
        }

        public void Draw(Canvas c, LivingBody b)
        {
            Limbs l = b.Limbs;
            if (!b.Alive || !l.Active) return;
            LimbTrack[] all = All(b);
            for (int k = 0; k < all.Length; k++) Limb(c, l, all[k], Colors[k]);

            double x = b.X, y = b.Y + 8;
            if (l.Hop != null)
                Chevron(c, x, y, 4.5, l.Hop.Phase == HopPhase.Drop ? 1 : -1, l.Hop.Phase == HopPhase.Drop ? Yellow : Teal, .9);
            if (l.DynoTimer > 0 && l.Arms.Front.Grip == null && l.Arms.Back.Grip == null)
                Chevron(c, x, y, 5, -1, Gold, Math.Max(.25, Math.Min(.92, l.DynoTimer * 2.5)));
            if (l.Mantle != null)
            {
                c.Circle(l.Mantle.HandX, l.Mantle.HandY, 2.4, .6, Green, .92);
                c.Dashes(l.Mantle.HandX, l.Mantle.HandY, l.Mantle.StandX, l.Mantle.LedgeY, 1.5, 1.2, .6, Green, .92);
            }
            if (l.DualGuard)
            {
                double mid = b.Face > 0 ? 0 : Math.PI;
                c.Arc(x + b.Face * 3, b.Y + 6.5, 6, mid - 1.1, mid + 1.1, .9, Teal, .85);
            }
        }

        static void Chevron(Canvas c, double x, double y, double r, int down, int rgb, double alpha)
        {
            c.Line(x - r, y - r * .45 * down, x, y + r * .45 * down, .9, rgb, alpha);
            c.Line(x, y + r * .45 * down, x + r, y - r * .45 * down, .9, rgb, alpha);
        }

        void Limb(Canvas c, Limbs all, LimbTrack l, int rgb)
        {
            if (_trails.TryGetValue(l, out List<Spot> t))
                for (int k = 1; k < t.Count; k++)
                {
                    double share = (double)k / t.Count;
                    bool fast = t[k].Speed > 52;
                    c.Line(t[k - 1].X, t[k - 1].Y, t[k].X, t[k].Y, (fast ? .9 : .5) * share, fast ? Gold : rgb, share * (fast ? .8 : .4));
                }
            if (l.Charge > .2)
                c.Arc(l.Wx, l.Wy, 2 + l.Charge * 1.2, Top, Top + Math.PI * 2 * l.Charge, .8, l.Charge > .7 ? 0xff7a2f : Yellow, .9);
            if (l.Grip == null)
            {
                if (l.Touch is Surface ready)                           // đầu tay chạm đất: bấm là bám
                {
                    c.DashedCircle(ready.X, ready.Y, 1.8, 1, .8, .5, Gold, .9);
                    c.Disc(ready.X, ready.Y, .6, Gold);
                }
                if (l.Reach is Surface next) c.DashedCircle(next.X, next.Y, 1.8, 1, .8, .5, all.DynoTimer > 0 ? Gold : rgb, .88);
                return;
            }
            Grip g = l.Grip;
            int color = g.Mu < .3 ? Red : g.AutoLatched ? Gold : rgb;
            c.Circle(g.X, g.Y, 1.6, .5, color, .95);
            c.Disc(g.X, g.Y, .6, color);
            if (g.AutoLatched) return;
            bool leap = g.PullVy >= 52;                                 // kéo đủ nhanh để búng đà
            if (g.StrokeProg > .05)
                c.Arc(g.X, g.Y, 2.5, Top, Top + Math.PI * 2 * Math.Min(1, g.StrokeProg), .8,
                    leap ? 0xff9f43 : g.StrokeProg >= .7 ? Green : Yellow);
            double dx = g.LastCurX - g.X, dy = g.LastCurY - g.Y;
            if (dx * dx + dy * dy > 9) c.Dashes(g.X, g.Y, g.LastCurX, g.LastCurY, 1.2, 1.4, .4, leap ? 0xff9f43 : Gold, .55);
        }
    }
}
