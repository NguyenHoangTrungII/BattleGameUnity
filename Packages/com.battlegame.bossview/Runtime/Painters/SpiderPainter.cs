using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Bosses;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using static Battle.Matter.GridSpec;

namespace Battle.BossView
{
    /// <summary>Nhện Rễ Cổ Thụ: Lõi bầu dục bọc vỏ gỗ; Lõi hở thì vỏ bong, đốm sáng vàng đập nhanh.</summary>
    sealed class SpiderPainter : BossPainter
    {
        public SpiderPainter() : base("nhen-re-co-thu") { }
        SpiderMemory S => (SpiderMemory)B.Own;

        public override void Below()
        {
            foreach (SpiderMemory.Strand t in S.Strands)                // sợi tơ đang rung thì loé sáng
                if (t.Flash > 0)
                    for (int k = 0; k < t.Cells.Count; k += 2)
                        G.Rect(t.Cells[k] % GW, t.Cells[k] / GW, 1, 1, 0xf4ffe0, Math.Min(1, t.Flash * 2));
            Status cocoon = B.Def.Statuses[0].Id;
            for (int n = 0; n < A.Characters.Count; n++)
            {
                double left = A.Statuses.Get(A.Characters[n])[cocoon];
                if (left > 0) Cocoon(A.Bodies.Get(A.Characters[n]), left);
            }
            foreach (SpiderMemory.Fall f in S.Falls)                    // cột trần sắp sập: vệt bụi đậm dần
            {
                double k = 1 - Math.Max(0, f.Left) / f.Total;
                G.Rect(f.X - 6, f.Y, 13, 200, 0xd8c7a4, .1 + k * .3);
                G.Rect(f.X - 6, f.Y, 13, 2, 0xd8c7a4, .5 + k * .5);
            }
        }

        void Cocoon(in Body f, double left)
        {
            G.Ellipse(f.Cx, f.Cy, f.W * .75, f.H * .62, 0xe8f3d6, .55);
            for (int k = -2; k <= 2; k++)
                G.Line(f.Cx - f.W * .7, f.Cy + k * 3.2 - 1.5, f.Cx + f.W * .7, f.Cy + k * 3.2 + 1.5, .6, 0x9fb58a, .9);
            G.Rect(f.Cx - 6, f.Y - 5, 12 * Math.Min(1, left / 3.5), 1.5, 0xe8f3d6);    // kén còn bao lâu
        }

        public override void Body()
        {
            bool bark = !Open && B.Suspended;
            G.Ellipse(Cx, Cy, W * .54, H * .52, Flash ? 0xffffff : Open ? 0x4a7a42 : 0x254a2f);
            if (bark)                                                   // mảng vỏ cổ thụ
            {
                G.Begin().Oval(Cx, Cy, W * .58, H * .56).Stroke(2, S.BarkFlash > 0 ? 0xffe2a8 : 0x8a6a42);
                for (int k = 0; k < 6; k++)
                {
                    double a = k / 6.0 * Math.PI * 2 + .3;
                    G.Rect(Math.Round(Cx + Math.Cos(a) * W * .42) - 1, Math.Round(Cy + Math.Sin(a) * H * .4) - 1, 2, 2, 0x6b5032);
                }
            }
            else G.Begin().Oval(Cx, Cy, W * .54, H * .52).Stroke(1.1, Flash ? 0xffffff : Open ? 0xffd27a : 0x63c978);
            double pulse = .55 + .45 * Wave(Open ? .45 : .14);
            G.Disc(Cx, Cy - 1, Open ? 4.2 : 2.4, Open ? 0xffd27a : 0x9df57a, (bark ? .3 : .5) + pulse * .45);
            double eye = Cx + Face * 3.2;
            int rgb = Open ? 0xff6b6b : 0xf4e46a;
            G.Rect(Math.Round(eye - 2), Math.Round(Cy + 1), 1.5, 1.5, rgb);
            G.Rect(Math.Round(eye + .5), Math.Round(Cy + 1), 1.5, 1.5, rgb);
            G.Rect(Math.Round(eye - 3.5), Math.Round(Cy + 2.5), 1, 1, rgb);
            G.Rect(Math.Round(eye + 2.5), Math.Round(Cy + 2.5), 1, 1, rgb);
        }

        public override void Move(BossMove m)
        {
            var mem = (SpiderMove)m.Memory;
            switch (m.Def.Id)
            {
                case "weave":                                           // vệt tơ đang phóng
                    if (m.Sub == 0) G.Line(B.Cx, B.Cy, m.X, m.Y, .7, 0xd9ecb8, .5, 2, 2);
                    break;
                case "webSwing": G.Line(B.Cx, B.Cy, Lerp(B.Cx, m.X, .6), 14, .8, 0xd9ecb8, .7); break;
                case "twinSnap":
                    if (m.Sub > 0 && mem.Snap > .04 && World.Elements.Matter.Chunks.Alive(mem.Chunk))
                        Crack(World.Elements.Matter.Chunks.Get(mem.Chunk), mem.Snap);
                    break;
                case "rootSpike":
                    if (m.Sub == 0) SpikeWarning(m);
                    break;
            }
        }

        /// <summary>Vết nứt chạy giữa tảng đá đang bị bẻ.</summary>
        void Crack(in Chunk c, double snap)
        {
            double x = c.Cx, y0 = c.Top, y1 = c.Bottom + 1;
            G.Begin().Move(x, y0).To(x + Jitter(1.8), (y0 + y1) / 2 + Jitter(1.8)).To(x, y1)
                .Stroke(1.1 + snap * 1.4, snap > .55 ? 0xff5e4d : 0xffd27a, .75 + snap * .25);
        }

        /// <summary>Cột báo trước rõ dần tới lúc cọc trồi, và vết nứt trên nền.</summary>
        void SpikeWarning(BossMove m)
        {
            var n = (SpiderNumbers)B.Numbers;
            double k = Clamp(m.T / n.SpikeTell, 0, 1);
            G.Rect(m.X - 2, m.Y - n.SpikeH, 5, n.SpikeH, 0xff9d57, .22 + k * .4);
            G.Rect(m.X - 4 - k * 3, m.Y - 1, 9 + k * 6, 1, 0xffd27a, .6 + k * .4);
        }
    }
}
