using System;
using System.Collections.Generic;
using Battle.Bosses;
using Battle.Numerics;
using static Battle.Matter.GridSpec;
using Squad = Battle.Bosses.HornetSwarmMove.Squad;

namespace Battle.BossView
{
    /// <summary>Đàn Giác Phong: Hạch Chúa, từng con ong (màu theo tình trạng), và nét khung của khối hình đang tụ.</summary>
    sealed class HornetSwarmPainter : BossPainter
    {
        const int Cyan = 0x5ce1e6, Gold = 0xffd86b, Blazing = 0xfff2b2, Red = 0xff6b6b;

        public HornetSwarmPainter() : base("dan-giac-phong") { }
        HornetSwarmMemory S => (HornetSwarmMemory)B.Own;

        public override void Below()
        {
            if (S.Forming && B.Move != null) Wires(B.Move, (HornetSwarmMove)B.Move.Memory);
            foreach (Hornet h in S.Hornets)
            {
                double a = Math.Atan2(h.Vy, h.Vx);
                double ux = Math.Cos(a);
                double uy = Math.Sin(a);
                int rgb = h.Fire > 0 ? 0xff6a1e : h.Wet > 0 ? 0x4aa6ff : h.Vine > 0 ? 0x63c978 : h.Assigned ? 0xffe07a : Cyan;
                Shape(rgb, 1, h.X + ux * 2.4, h.Y + uy * 2.4, h.X - ux * 1.8 - uy * 1.5, h.Y - uy * 1.8 + ux * 1.5,
                    h.X - ux * 1.8 + uy * 1.5, h.Y - uy * 1.8 - ux * 1.5);
                if (h.Assigned && h.Fire <= 0 && h.Wet <= 0) G.Rect(Math.Round(h.X), Math.Round(h.Y), 1, 1, 0xffffff);
            }
        }

        // ---------------------------------------------------------------- nét khung của khối hình
        void Wires(BossMove m, HornetSwarmMove mem)
        {
            bool live = m.Sub > 0;                                      // đã phóng đi: khung sáng rực
            switch (m.Def.Id)
            {
                case "swordDrop":
                    if (m.Sub < 2) Wire(HornetShape.Sword(mem.X, mem.Y), live ? Blazing : Gold, live ? .95 : .25 + mem.Lock * .65);
                    else if (mem.Reach <= 0) Wire(HornetShape.Sword(mem.X, mem.Y), Cyan, .6);
                    else Blades(mem);
                    break;
                case "prismDrill":
                    Wire(HornetShape.Drill(B.Cx, B.Cy, mem.Angle, mem.Form.Count), live ? Blazing : Cyan,
                        live ? .95 : .45 + Clamp(m.T / .28, 0, 1) * .5);
                    break;
                case "hexSaw":
                    Wire(HornetShape.Saw(mem.X, mem.Y, mem.Angle, mem.Angle2), live ? Gold : Cyan,
                        live ? .9 : .35 + Clamp(m.T / .34, 0, 1) * .6);
                    break;
                case "prismClap":
                    if (mem.Form.Count >= 6)
                        Wire(HornetShape.Plate(mem.X - mem.Gap, mem.Y), live ? Blazing : Gold, live ? .95 : .35 + mem.Lock * .55);
                    if (mem.Right.Count >= 6)
                        Wire(HornetShape.Plate(mem.X + mem.Gap, mem.Y), live ? Blazing : Gold, live ? .95 : .35 + mem.Lock * .55);
                    break;
                case "swarmHarass":
                    foreach (Squad q in mem.Squads)
                        if (q.Hornets.Count > 0) Dart(q);
                    break;
            }
        }

        void Wire(HornetShape s, int rgb, double alpha)
        {
            G.Begin();
            foreach ((double x0, double y0, double x1, double y1) in s.Edges) G.Dash(x0, y0, x1, y1);
            G.Stroke(1.05, rgb, alpha);
        }

        /// <summary>Cự Kiếm đã cắm: hai dải lưỡi quét sát đất.</summary>
        void Blades(HornetSwarmMove mem)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                double tip = Clamp(mem.X + side * (12 + mem.Reach), 10, GW - 11);
                double tail = Clamp(mem.X + side * Math.Max(4, mem.Reach - 16), 10, GW - 11);
                double y = mem.Y - 5;
                G.Line(tail, y - 4, tip, y, 1.05, Cyan, .85);
                G.Line(tail, y + 4, tip, y, 1.05, Gold, .85);
            }
        }

        void Dart(Squad q)
        {
            double a = q.Launched ? Math.Atan2(q.Vy, q.Vx) : Math.Atan2(B.FoeY - q.Y, B.FoeX - q.X);
            HornetShape.Dart(q.X, q.Y, a, out (double x, double y) tip, out (double x, double y) left, out (double x, double y) right);
            G.Begin().Dash(tip.x, tip.y, left.x, left.y).Dash(tip.x, tip.y, right.x, right.y).Stroke(1.05, Cyan, .65);
            G.Line(left.x, left.y, right.x, right.y, 1.05, Gold, .55);
        }

        // ---------------------------------------------------------------- Hạch Chúa
        public override void Body()
        {
            double guard = Math.Min(1, S.Escort / 18.0);
            if (!Open && guard > .1)                                    // vòng hộ vệ, mờ dần khi đàn rời đi tụ hình
            {
                G.Begin();
                for (int k = 0; k <= 6; k++)
                    G.To(Cx + Math.Cos(Frame * .06 + k * Math.PI / 3) * 10, Cy + Math.Sin(Frame * .06 + k * Math.PI / 3) * 10);
                G.Stroke(1.2, S.GuardFlash > 0 ? 0xffffff : Cyan, .18 + guard * .45);
            }
            double[] gem = { Cx, Cy - 7, Cx + 6.5, Cy, Cx, Cy + 7, Cx - 6.5, Cy };
            Shape(Flash ? 0xffffff : Open ? 0x7a3326 : S.FlankFlash > 0 ? 0xb8863b : 0x26465c, 1, gem);
            Outline(1.1, Flash ? 0xffffff : Open ? Red : Gold, 1, gem);
            G.Disc(Cx + Face * 1.2, Cy, Open ? 3.2 : 2.2, Open ? Red : 0xffe680, .85 + .15 * Wave(Open ? .5 : .18));
            var n = (HornetSwarmNumbers)B.Numbers;
            double most = Math.Max(1, n.MaxBees + (Stage == 3 ? 8 : 0));
            // vạch trắng: còn chừng đó con thì vỡ đàn
            Gauge(22, Y - 7, S.Fit / most, Open ? Red : S.Fit <= n.DropBees + 6 ? 0xff9d57 : Cyan, n.DropBees / most);
        }

        public override void Move(BossMove m)
        {
            var mem = (HornetSwarmMove)m.Memory;
            if (m.Sub != 0 || !mem.Ready) return;
            switch (m.Def.Id)
            {
                case "swordDrop":
                    G.Line(mem.X, mem.Y, mem.X, World.Elements.Matter.Cells.SurfaceBelow(DMath.Round(mem.X), DMath.Round(mem.Y)), 1, Gold,
                        .3 + mem.Lock * .45, 3, 3);
                    break;
                case "prismDrill":
                    G.Line(B.Cx, B.Cy, B.Cx + Math.Cos(mem.Angle) * 75, B.Cy + Math.Sin(mem.Angle) * 75, 1.2, Cyan, .7, 4, 2);
                    break;
                case "prismClap":
                    Arrow(mem.X - mem.Gap + 8, mem.X - mem.Gap + 20, mem.Y, 4, 1.1, 0xff9d57, .65);
                    Arrow(mem.X + mem.Gap - 8, mem.X + mem.Gap - 20, mem.Y, 4, 1.1, 0xff9d57, .65);
                    break;
            }
        }
    }
}
