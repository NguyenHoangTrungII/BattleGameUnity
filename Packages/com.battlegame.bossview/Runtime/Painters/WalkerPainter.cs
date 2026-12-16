using System;
using System.Collections.Generic;
using Battle.Bosses;

namespace Battle.BossView
{
    /// <summary>Cự Hành Cổ Cơ: bốn cây chân máy vươn quá mép trên màn hình, khối gầm bụng, và cổng Lõi dưới gầm.</summary>
    sealed class WalkerPainter : BossPainter
    {
        const int Jade = 0x5ef2c8, Amber = 0xffd27a, Orange = 0xff9d57, Trim = 0x2c4f63;

        public WalkerPainter() : base("cu-hanh-co-co") { }
        WalkerMemory S => (WalkerMemory)B.Own;
        WalkerNumbers N => (WalkerNumbers)B.Numbers;

        public override void Below()
        {
            double jx = Jitter(3) * S.Shudder;
            double jy = Jitter(2.5) * S.Shudder;
            RoofWarnings(S.Falls, 0xcfd2ea);
            for (int k = 0; k < S.Legs.Length; k++)
                if (WalkerMemory.Shapes[k].Back) Pillar(k, jx, jy);     // hai chân sau nằm sau gầm
            Hull(Cx + jx, Cy + jy);
            for (int k = 0; k < S.Legs.Length; k++)
                if (!WalkerMemory.Shapes[k].Back) Pillar(k, jx, jy);
            RiderRings(S.Riders, Jade);
        }

        void Hull(double x, double y)
        {
            double[] hull = { x - 138, y - 55, x + 138, y - 55, x + 122, y - 2, x + 58, y + 16, x - 58, y + 16, x - 122, y - 2 };
            Shape(0x0d1822, 1, hull);
            Outline(1.4, Trim, 1, hull);
            G.Rect(Math.Round(x - 96), Math.Round(y - 6), 24, 2, Open ? Orange : Jade, .75);
            G.Rect(Math.Round(x + 72), Math.Round(y - 6), 24, 2, Open ? Orange : Jade, .75);
            if (!Open) G.Rect(Math.Round(x - 32), Math.Round(y + 20), 64, 2, 0x9ff5e2);    // bệ đứng sát Lõi
        }

        void Pillar(int index, double jx, double jy)
        {
            WalkerMemory.Pillar l = S.Legs[index];
            PillarShape s = WalkerMemory.Shapes[index];
            double hx = l.HipX + jx;
            double hy = l.HipY + jy;
            double kx = l.KneeX + jx;
            double ky = l.KneeY + jy;
            double fx = l.FootX + jx;
            double fy = l.FootY + jy;
            double ax = Lerp(kx, fx, .78);
            double ay = Lerp(ky, fy, .78);
            int body = l.Flash > 0 ? 0xffffff : l.Broken ? 0x2c2938 : s.Back ? 0x1c3140 : 0x0f1d28;
            int trim = s.Back ? 0x355c70 : Trim;
            int glow = l.Broken ? 0x47363e : l.Heat > 110 ? Orange : s.Back ? 0x48c9a8 : Jade;
            Tube(hx, hy - 34, kx, ky, s.WideTop * 1.25, s.WideTop * .92, body, trim);
            if (!l.Broken)
                G.Line(Lerp(hx, kx, .28), Lerp(hy - 34, ky, .28), Lerp(hx, kx, .62), Lerp(hy - 34, ky, .62), s.Back ? 1.2 : 1.7, glow);
            Tube(kx, ky, ax, ay, s.WideLow * 1.05, s.WideLow * .72, body, trim);
            Tube(ax, ay, fx, fy, s.WideLow * .65, 3.2, body, trim);
            double sway = Wave(.07, index) * 3.5;                       // dây cáp thõng dọc chân: đường leo
            int side = s.Bend;
            G.Begin().Move(Lerp(hx, kx, .55) + side * 6, Lerp(hy, ky, .55))
                .Curve(kx + side * (14 + sway), ky - 6, Lerp(kx, fx, .35) + side * 6, Lerp(ky, fy, .35));
            G.Move(Lerp(kx, fx, .42) - side * 5, Lerp(ky, fy, .42)).Curve(ax - side * (11 + sway * .8), ay - 4, ax - side * 3, ay + 4)
                .Stroke(.95, s.Back ? 0x243c4d : 0x0a141c);
            Knee(l, kx, ky, s.Back ? 9.5 : 11.5, body, trim, glow, index);
        }

        /// <summary>Một đốt chân hình thang, một mép sáng để nổi khối.</summary>
        void Tube(double x0, double y0, double x1, double y1, double w0, double w1, int rgb, int trim)
        {
            double d = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            if (d < .001) d = 1;
            double nx = (y0 - y1) / d;
            double ny = (x1 - x0) / d;
            double a = w0 / 2;
            double b = w1 / 2;
            Shape(rgb, 1, x0 + nx * a, y0 + ny * a, x1 + nx * b, y1 + ny * b, x1 - nx * b, y1 - ny * b, x0 - nx * a, y0 - ny * a);
            G.Line(x0 + nx * w0 * .48, y0 + ny * w0 * .48, x1 + nx * w1 * .48, y1 + ny * w1 * .48, 1.1, trim);
        }

        void Knee(WalkerMemory.Pillar l, double x, double y, double r, int body, int trim, int glow, int index)
        {
            G.Disc(x, y, r, body);
            G.Circle(x, y, r, 1.2, trim);
            if (l.Broken)
            {
                G.Begin().Dash(x - 4, y - 4, x + 4, y + 4).Dash(x + 4, y - 4, x - 4, y + 4).Stroke(1, 0xff6b6b);
                return;
            }
            double pulse = .72 + .28 * Wave(.16, index);
            G.Disc(x, y, r * .56, glow, pulse);
            G.Disc(x, y, r * .26, 0xeafffa, pulse);
            if (l.Hp >= N.LegHp) return;                                // đã sứt mẻ thì hiện độ bền
            double bx = Math.Round(x - 10), by = Math.Round(y - r - 5);
            G.Rect(bx - 1, by - 1, 22, 3, Night, .85);
            G.Rect(bx, by, Math.Round(20 * l.Hp / N.LegHp), 1.5, l.Hp < N.LegHp * .35 ? 0xff6b6b : Jade);
        }

        public override void Body()
        {
            bool near = false;                                          // có người leo tới sát Lõi
            foreach (Rider r in S.Riders) near |= r.AtTop;
            G.Rect(X, Y, W, H, Flash ? 0xffffff : Open ? 0x4a1d26 : 0x182d3c);
            G.Frame(X + .5, Y + .5, W - 1, H - 1, Open || near ? 1.6 : 1.1,
                Flash || S.CoreFlash > 0 ? 0xffffff : S.GuardFlash > 0 ? 0xcfd2ea : Open ? Amber : Jade);
            double pulse = .6 + .4 * Wave(Open ? .48 : .18);
            double alpha = (Open ? .98 : near ? .9 : .55) * pulse;
            G.Disc(Cx, Cy + 1, Open ? 7.2 : 5.2, Open ? 0xfff4b8 : near ? Amber : Jade, alpha);
            G.Disc(Cx, Cy + 1, Open ? 3.5 : 2.2, 0xffffff, alpha);
        }

        public override void Move(BossMove m)
        {
            var mem = (WalkerMove)m.Memory;
            switch (m.Def.Id)
            {
                case "colossusStomp":                                   // cột báo chỗ giáng
                    if (m.Sub != 0 || mem.Leg < 0) break;
                    double k = Clamp(m.T / .62, 0, 1);
                    double foot = S.Legs[mem.Leg].FootY;
                    G.Rect(mem.X1 - 16, foot, 32, Math.Max(8, mem.Y1 - foot), Jade, .1 + k * .22);
                    G.Rect(mem.X1 - 20, mem.Y1 - 2, 40, 2, Amber, .55 + k * .45);
                    break;
                case "legSweep":
                    if (m.Sub == 0 && mem.Leg >= 0) G.Line(mem.X0, mem.Y0, mem.X1, mem.Y0, 1.6, Amber, .72, 4, 3);
                    break;
                case "skyBeam": Beam(m, mem); break;
                case "pistonShake":
                    if (m.Sub == 0) VentWarning(Clamp(m.T / .7, 0, 1));
                    break;
            }
        }

        void Beam(BossMove m, WalkerMove mem)
        {
            if (m.Sub == 0)
            {
                double k = Clamp(m.T / .72, 0, 1);
                G.Line(B.Cx, B.Cy + 8, mem.X0, mem.BeamY, .8 + k * 1.4, Jade, .3 + k * .6, 4, 3);
                return;
            }
            double w = Stage == 3 ? 10 : 7;
            G.Line(B.Cx, B.Cy + 8, mem.BeamX, mem.BeamY, w, Jade, .45);
            G.Line(B.Cx, B.Cy + 8, mem.BeamX, mem.BeamY, w * .42, 0xe8fff9, .95);
            G.Disc(mem.BeamX, mem.BeamY, w * .65, 0xe8fff9, .95);
        }

        /// <summary>Vòng cam phình dần quanh gầm và các gối: sắp xả khí áp.</summary>
        void VentWarning(double k)
        {
            G.Circle(B.Cx, B.Cy + 10, 18 + k * 38, 1.3, Orange, .35 + k * .6);
            foreach (WalkerMemory.Pillar l in S.Legs)
                if (!l.Broken) G.Circle(l.KneeX, l.KneeY, 12 + k * 22, 1.3, Orange, .35 + k * .6);
        }
    }
}
