using System;
using Battle.Bosses;

namespace Battle.BossView
{
    /// <summary>Cóc Hút Khí Áp: cái bọng bán trong suốt đổi màu theo thứ đang nuốt — chính nó là đồng hồ đo bụng.</summary>
    sealed class ToadPainter : BossPainter
    {
        const int Skin = 0x2a4536, Water = 0x3f9bff, Fire = 0xff6a1e, Amber = 0xffd27a, Breath = 0x9ff5e2;

        public ToadPainter() : base("coc-hut-khi-ap") { }
        ToadMemory S => (ToadMemory)B.Own;
        /// <summary>Nước lẫn lửa trong bụng: sắp nổ hơi.</summary>
        bool Boiling => S.Water >= 16 && S.Fire >= 16;
        bool Blink => (Frame & 4) != 0;

        public override void Below()
        {
            Arm tongue = B.Arms[B.Arms.Length - 1];
            foreach (Arm a in B.Arms)
                if (a.Side == 1) tongue = a;
            if (tongue.Active)                                          // phủ hồng lên cái lưỡi thật
            {
                G.Begin().Move(tongue.RootX, tongue.RootY)
                    .Curve((tongue.RootX + tongue.TipX) / 2, (tongue.RootY + tongue.TipY) / 2 - 3, tongue.TipX, tongue.TipY)
                    .Stroke(2.6, 0xff7b8a, .72);
                G.Disc(tongue.TipX, tongue.TipY, 3, 0xffb3be, .72);
            }
            if (!Open && Boiling) G.Circle(Cx, Cy + 1, 18 + Wave(.5) * 2, 1.3, Blink ? Water : 0xff7a2f, .75);
        }

        public override void Body()
        {
            int d = Face;
            double total = S.Total, swell = Math.Min(7.5, total * .075);
            if (Open) G.Around(Cx, Cy + 2, 0, 1, -1);                   // lật ngửa, phơi cái bụng mềm
            G.Ellipse(Cx - d * 10, Cy + 5, 7.5, 5.5, Flash ? 0xffffff : Skin, 1, d * .25);
            G.Ellipse(Cx - d * 2, Cy + 1, 14 + swell * .35, 10.5 + swell * .28, Flash ? 0xffffff : Open ? 0x4a5c46 : 0x365944);
            G.Begin().Oval(Cx - d * 2, Cy + 1, 14 + swell * .35, 10.5 + swell * .28)
                .Stroke(1.2, Flash ? 0xffffff : S.GuardFlash > 0 ? Amber : 0x21362a);
            Sac(Cx + d * (4 + swell * .35), Cy + 3 + (S.Stone > 50 ? 2 : 0), 8 + swell * .85, 6.5 + swell * .7, total);
            if (S.Jaw > .08 && !Open)
            {
                G.Ellipse(Cx + d * 12, Cy - 2, 4 + S.Jaw * 3.5, 2 + S.Jaw * 6.5, 0x5c1e2a);
                G.Begin().Oval(Cx + d * 12, Cy - 2, 4 + S.Jaw * 3.5, 2 + S.Jaw * 6.5).Stroke(.9, 0xff9aa8);
            }
            double ex = Cx + d * 5.5, ey = Cy - 8.5;                    // mắt lồi, con ngươi nằm ngang
            G.Disc(ex, ey, 4.2, Skin);
            G.Disc(ex + d * .8, ey, 2.4, Open ? 0xff5e4d : Boiling ? 0xffffff : Amber);
            G.Rect(Math.Round(ex + d * .5), Math.Round(ey - .6), 2.2, 1.2, 0x12141f);
            G.Rect(Math.Round(Cx - d * 7), Math.Round(Cy - 6), 2, 2, 0x4e7a5c);
            G.Rect(Math.Round(Cx - d * 11), Math.Round(Cy - 2), 2.5, 2, 0x4e7a5c);
            G.Rect(Math.Round(Cx - d * 4), Math.Round(Cy - 8), 2, 1.5, 0x4e7a5c);
            G.Reset();
            BellyGauge();
        }

        void Sac(double x, double y, double rx, double ry, double total)
        {
            int inside = Boiling
                ? Blink ? 0x6bc2ff : 0xff8a3d
                : S.Most switch { Belly.Fire => Fire, Belly.Water => Water, Belly.Stone => 0x9c866e, _ => 0x9bb58e };
            G.Ellipse(x, y, rx, ry, Flash ? 0xffffff : Open ? 0xffe8a8 : inside,
                Open ? .82 + .18 * Wave(.5) : .42 + Math.Min(.5, total / 95));
            G.Begin().Oval(x, y, rx, ry).Stroke(Open ? 1.4 : .9, Open ? 0xff6b6b : Boiling ? 0xffffff : 0xd8f0c8, .85);
        }

        /// <summary>Bụng đang có bao nhiêu nước, lửa, đá.</summary>
        void BellyGauge()
        {
            const double w = 28;
            double x = Math.Round(Cx - w / 2);
            double water = Math.Min(w, S.Water * w / 100);
            double fire = Math.Min(w - water, S.Fire * w / 100);
            double stone = Math.Min(w - water - fire, S.Stone * w / 100);
            G.Rect(x - 1, Y - 8, w + 2, 4, Night, .85);
            G.Rect(x, Y - 7, water, 2, Water);
            G.Rect(x + water, Y - 7, fire, 2, Fire);
            G.Rect(x + water + fire, Y - 7, stone, 2, 0xc09060);
        }

        public override void Move(BossMove m)
        {
            var mem = (ToadMove)m.Memory;
            if (m.Def.Id == "vacuumInhale")                             // hình nón của luồng hút
            {
                double r = ((ToadNumbers)B.Numbers).VacRange;
                double x = B.Cx + mem.Dir * 13;
                double y = B.Cy - 2;
                double to = x + mem.Dir * r;
                G.Begin().Dash(x, y, to, y - r * .46).Dash(x, y, to, y + r * .46)
                    .Stroke(1, m.Sub == 0 ? Amber : Breath, m.Sub == 0 ? .5 : .32, 4, 3);
            }
            else if (m.Def.Id == "gulletSurge" && m.Sub == 0) G.Circle(B.Cx, B.Cy, 128 - m.T * 100 % 90, 1.1, Breath, .45);
        }
    }
}
