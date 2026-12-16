using System;
using Battle.Bosses;

namespace Battle.BossView
{
    /// <summary>Cự Thú Cổ Thành: cả một pháo đài trên bốn chân trụ, Ấn Lõi ở đỉnh. Ngã thì nghiêng cả khối.</summary>
    sealed class TitanPainter : BossPainter
    {
        const int Amber = 0xffd27a, Orange = 0xff9d57, Moss = 0x9df57a;

        public TitanPainter() : base("cu-thu-co-thanh") { }
        TitanMemory S => (TitanMemory)B.Own;

        public override void Below()
        {
            double x = Cx + Jitter(3.5) * S.Shudder;
            double y = Cy + Jitter(2.5) * S.Shudder;
            int d = S.TurnX >= 0 ? 1 : -1;
            bool down = Open || !B.Suspended;
            RoofWarnings(S.Falls, 0xf0d3a8);
            if (down) G.Around(x, y + 12, d * .18);
            Fortress(x, y, d);
            Head(x + d * 78, y + 44, x, y, d);
            Details(x, y);
            if (!down) Ledges(x, y);
            G.Reset();
            RiderRings(S.Riders, Moss);
        }

        void Fortress(double x, double y, int d)
        {
            Shape(0x25293b, 1, x - 76, y + 54, x - 72, y + 24, x - 34, y + 12, x + 34, y + 12, x + 72, y + 24, x + 76, y + 54, x + 52,
                y + 66, x - 52, y + 66);
            G.Rect(Math.Round(x - 66), Math.Round(y + 26), 132, 26, 0x3b4159);
            G.Rect(Math.Round(x - 34), Math.Round(y + 12), 68, 16, 0x4f5675);
            for (int k = 36; k <= 68; k += 8)                           // tường răng cưa trên hai vai
            {
                G.Rect(Math.Round(x - k), Math.Round(y + 22), 5, 4, 0x5c6485);
                G.Rect(Math.Round(x + k - 5), Math.Round(y + 22), 5, 4, 0x5c6485);
            }
            Shape(0x2e3347, 1, x - d * 64, y + 36, x - d * 82, y + 52, x - d * 58, y + 58);    // đuôi
        }

        /// <summary>Đầu sừng vươn về phía trước.</summary>
        void Head(double hx, double hy, double x, double y, int d)
        {
            double[] head = { x + d * 56, y + 26, hx + d * 20, hy - 6, hx + d * 16, hy + 16, x + d * 52, y + 62 };
            Shape(0x33384f, 1, head);
            Outline(1.1, 0x6c7498, 1, head);
            Shape(0x7d85a6, 1, hx + d * 12, hy - 4, hx + d * 32, hy - 18, hx + d * 20, hy + 3);
            G.Rect(Math.Round(hx + d * 6 - 2), Math.Round(hy + 1), 4, 2.5, Open ? 0xff5e4d : Stage == 3 ? 0xff7a2f : Amber,
                .65 + .35 * Wave(.16));
        }

        /// <summary>Xích dưới bụng, khe nứt theo pha, rêu bám hai sườn.</summary>
        void Details(double x, double y)
        {
            double sway = Wave(.06) * 4;
            G.Begin();
            foreach (int at in Chains) G.Move(x + at, y + 56).Curve(x + at + sway, y + 72, x + at + sway * 1.4, y + 84);
            G.Stroke(1, 0x6c728a);
            if (Stage > 1)
                G.Begin().Move(x - 42, y + 32).To(x - 22, y + 44).To(x - 6, y + 38).Move(x + 38, y + 30).To(x + 18, y + 48)
                    .To(x + 4, y + 42)
                    .Stroke(Stage == 3 ? 1.4 : .9, Stage == 3 ? 0xff6a1e : Amber, Stage == 3 ? .65 + .35 * Wave(.25) : .45);
            foreach (int at in MossStrips) G.Rect(Math.Round(x + at), Math.Round(y + 28), 4, 22, S.MossBurn > 0 ? 0x5c463d : 0x47b863, .72);
        }

        static readonly int[] Chains = { -48, -14, 18, 50 }, MossStrips = { -58, -34, 30, 54 };

        /// <summary>Các bậc đứng được: đỉnh, hai vai, bốn gối.</summary>
        void Ledges(double x, double y)
        {
            G.Rect(Math.Round(x - 32), Math.Round(y + 12), 64, 2, 0xd8e0f5);
            G.Rect(Math.Round(x - 72), Math.Round(y + 26), 42, 2, Moss);
            G.Rect(Math.Round(x + 30), Math.Round(y + 26), 42, 2, Moss);
            foreach (Leg l in B.Legs)
                if (l.Alive) G.Rect(Math.Round(l.KneeX - 11), Math.Round(l.KneeY - 2), 22, 2, 0xf0d3a8);
        }

        public override void Body()
        {
            bool near = S.Riders.Count > 0;
            int stone = Flash ? 0xffffff : Open ? 0x7a3322 : 0x3a4059;
            G.Rect(X, Y + 3, W, H - 3, stone);
            G.Rect(X + 3, Y, W - 6, H, stone);
            int edge = Flash ? 0xffffff : S.SealFlash > 0 ? 0xfff2a8 : S.GuardFlash > 0 ? 0xcfd2ea : Open ? Amber : near ? Moss : 0x7b84a8;
            G.Frame(X + 1.5, Y + 1.5, W - 3, H - 3, Open || near ? 1.5 : 1.1, edge);
            double pulse = .55 + .45 * Wave(Open ? .5 : near ? .3 : .12);
            Shape(Open ? 0xfff4b8 : near ? Amber : 0x5ce1e6, (Open ? .95 : near ? .85 : .45) * pulse, Cx, Y + 2, Cx + 6, Cy, Cx, Y + H - 2,
                Cx - 6, Cy);
        }

        public override void Move(BossMove m)
        {
            var mem = (TitanMove)m.Memory;
            if (m.Sub != 0) return;
            switch (m.Def.Id)
            {
                case "titanStomp":
                    if (!mem.Ready) break;
                    double k = Clamp(m.T / .64, 0, 1), top = B.Cy + 40;
                    G.Rect(mem.X0 - 20, top, 40, Math.Max(10, mem.Y - top), Orange, .14 + k * .28);
                    G.Rect(mem.X0 - 22, mem.Y - 2, 44, 2, Amber, .55 + k * .45);
                    break;
                case "colossusSweep":
                    if (mem.Ready) G.Line(mem.X0, mem.Y, mem.X1, mem.Y, 1.6, Amber, .72, 4, 3);
                    break;
                case "ramBulldoze":                                     // ba mũi chỉ hướng húc
                    G.Begin();
                    for (int n = 0; n < 3; n++)
                    {
                        double x = B.Cx + mem.Dir * (88 + n * 14), y = B.Cy + 56;
                        G.Move(x - mem.Dir * 6, y - 8).To(x, y).To(x - mem.Dir * 6, y + 8);
                    }
                    G.Stroke(1.8, Orange, .8);
                    break;
                case "shakeOff":
                    double warn = Clamp(m.T / .72, 0, 1);
                    G.Circle(B.Cx, B.Cy + 16, 24 + warn * 52, 1.4, Orange, .35 + warn * .6);
                    break;
            }
        }
    }
}
