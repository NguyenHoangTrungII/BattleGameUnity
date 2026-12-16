using System;
using Battle.Bosses;
using Battle.Matter;
using Battle.Model;

namespace Battle.BossView
{
    /// <summary>Bách Túc Cổ Xương: Hộp Sọ kéo theo chuỗi đốt xương (khối rắn thật); ở đây vẽ gân nối, hàng chân rết và cặp ngàm.</summary>
    sealed class CentipedePainter : BossPainter
    {
        const int Hot = 0xff7a2f, Amber = 0xffd27a, Orange = 0xff9d57, DryWood = 0xe6b873, Bone = 0xe8dfc8, Torn = 0xff5e4d;

        public CentipedePainter() : base("bach-tuc-co-xuong") { }
        CentipedeMemory S => (CentipedeMemory)B.Own;

        public override void Below()
        {
            ChunkOps chunks = World.Elements.Matter.Chunks;
            double x0 = Cx, y0 = Cy;
            for (int i = 0; i < S.Spine.Count; i++)
            {
                CentipedeMemory.Segment g = S.Spine[i];
                if (!chunks.Alive(g.Chunk)) continue;
                Chunk c = chunks.Get(g.Chunk);
                double x = c.Cx;
                double y = c.Cy;
                double a = Math.Atan2(y - y0, x - x0);
                double ux = Math.Cos(a);
                double uy = Math.Sin(a);
                bool wood = g.Material == Mat.Wood;
                G.Line(x0, y0, x, y, g.Tugged ? 2.4 : 2, g.Tugged ? Torn : wood ? 0xc9975b : 0xd8d0be);
                G.Disc((x0 + x) / 2, (y0 + y) / 2, 1.8, g.HotFlash > 0 || c.Hot > 100 ? Hot : Amber);
                Feet(i, x, y, ux, uy, Open ? 0x6e685d : wood ? 0xaa8450 : 0xb8b09c);
                G.Frame(c.Left - .5, c.Top - .5, c.Right - c.Left + 2, c.Bottom - c.Top + 2, .75,
                    g.Tugged ? Torn : c.Hot > 95 ? Hot : wood ? DryWood : Bone, .58);
                if (i == S.Spine.Count - 1) Pincers(x, y, ux, uy);
                x0 = x;
                y0 = y;
            }
        }

        /// <summary>Hai cặp chân mỗi đốt, ngo ngoe theo sóng chạy dọc thân.</summary>
        void Feet(int i, double x, double y, double ux, double uy, int rgb)
        {
            G.Begin();
            for (int side = -1; side <= 1; side += 2)
                for (int pair = -1; pair <= 1; pair += 2)
                {
                    double off = pair * 2.2;
                    double swing = Wave(.42, off + side - i * 1.1) * 2.8;
                    double nx = -uy * side;
                    double ny = ux * side;
                    double bx = x + ux * off + nx * 3.5;
                    double by = y + uy * off + ny * 3.5;
                    double kx = bx + nx * 4.5 + ux * swing;
                    double ky = by + ny * 4.5 + uy * swing;
                    G.Move(bx, by).To(kx, ky).To(kx + nx * 3.5 + ux * (swing - 1.5), ky + ny * 3.5 + uy * (swing - 1.5));
                }
            G.Stroke(1.05, rgb);
        }

        /// <summary>Cặp kìm ở đốt cuối.</summary>
        void Pincers(double x, double y, double ux, double uy)
        {
            G.Begin();
            for (int side = -1; side <= 1; side += 2)
            {
                double nx = -uy * side, ny = ux * side;
                G.Move(x + ux * 3 + nx * 2, y + uy * 3 + ny * 2).To(x + ux * 9 + nx * 5, y + uy * 9 + ny * 5)
                    .To(x + ux * 13 + nx * 1.5, y + uy * 13 + ny * 1.5);
            }
            G.Stroke(1.3, Orange);
        }

        public override void Body()
        {
            int d = Face;
            double spread = 2.5 + S.JawOpen * 4.5;
            G.Begin();                                                  // cặp ngàm, há rộng khi đớp
            for (int side = -1; side <= 1; side += 2)
                G.Move(Cx + d * 5, Cy + side * 3).To(Cx + d * 11, Cy + side * (4 + spread))
                    .To(Cx + d * 14, Cy + side * (1.5 + spread * .4));
            G.Stroke(1.6, Flash ? 0xffffff : Open ? 0xff6b6b : 0xf0e8d5);
            double[] skull = { Cx + d * 8, Cy, Cx + d * 2, Cy - 6.5, Cx - d * 7, Cy - 5, Cx - d * 8, Cy, Cx - d * 7, Cy + 5, Cx + d * 2,
                Cy + 6.5 };
            Shape(Flash ? 0xffffff : Open ? 0x6e2820 : 0xcfc7b4, 1, skull);
            Outline(1.2, Flash ? 0xffffff : S.GuardFlash > 0 || Open ? Amber : 0x6c6556, 1, skull);
            if (Open) G.Disc(Cx - d, Cy, 4.2, 0xfff0a8, .6 + .4 * Wave(.52));
            int eye = Open ? 0xff4757 : Orange;
            G.Rect(Math.Round(Cx + d * 2 - 1), Math.Round(Cy - 3.5), 2.5, 1.8, eye);
            G.Rect(Math.Round(Cx + d * 2 - 1), Math.Round(Cy + 1.8), 2.5, 1.8, eye);
            int count = (int)((CentipedeNumbers)B.Numbers).SegCount;
            double x = Math.Round(Cx - count * 2);
            for (int k = 0; k < count; k++)                             // mỗi vạch một đốt còn lại
            {
                bool has = k < S.Spine.Count;
                G.Rect(x + k * 4, Y - 6, 3, 2, !has ? 0xff5a5a : S.Spine[k].Material == Mat.Wood ? DryWood : Bone, has ? 1 : .35);
            }
        }

        public override void Move(BossMove m)
        {
            var mem = (CentipedeMove)m.Memory;
            if (m.Sub != 0) return;
            switch (m.Def.Id)
            {
                case "coilWheel": Arrow(B.Cx + mem.Dir * 20, B.Cx + mem.Dir * 54, B.Cy, 5, 1.4, Amber, .75); break;
                case "fangLunge":
                    if (mem.Ready) G.Line(B.Cx, B.Cy, mem.X, mem.Y, 1.2, Orange, .72, 4, 2);
                    break;
                case "ribCageTrap":
                    if (mem.Ready)
                        G.Begin().Arc(mem.X, mem.Y, mem.Radius, mem.Radius, -Math.PI * .22, Math.PI * 1.22).Stroke(1.2, Orange, .65, 3, 3);
                    break;
            }
        }
    }
}
