using System;
using Battle.Bosses;

namespace Battle.BossView
{
    /// <summary>Lò Cổ Nham Tượng: tượng lò rèn bọc vỏ đá; càng nóng càng đỏ, đỏ rực thì hiện vết nứt báo vỏ đang giòn.</summary>
    sealed class FurnacePainter : BossPainter
    {
        const int Orange = 0xff9d57, Ember = 0xff7a2f, Pale = 0xfff2a8;

        public FurnacePainter() : base("lo-co-nham-tuong") { }
        FurnaceMemory S => (FurnaceMemory)B.Own;
        FurnaceNumbers N => (FurnaceNumbers)B.Numbers;
        bool RedHot => !Open && S.Heat >= N.HotAt;

        public override void Below()
        {
            RoofWarnings(S.Falls, Orange);
            if (!RedHot) return;
            double k = Clamp((S.Heat - N.HotAt) / (N.MeltAt - N.HotAt), 0, 1);    // quầng nhiệt quanh vỏ
            G.Circle(Cx, Cy, 15 + k * 4, 1.2, k > .75 ? Pale : Ember, .25 + k * .45 + Wave(.35) * .1);
        }

        public override void Body()
        {
            int shell = Flash ? 0xffffff : Open ? 0x4a261c : RedHot ? 0x5e3428 : 0x4a4e66;
            G.Rect(X + 1, Y + 2, W - 2, H - 3, shell);
            G.Rect(X, Y + 4, W, H - 7, shell);
            G.Rect(Cx - 4, Y - 2, 8, 4, Flash ? 0xffffff : 0x35384d);    // ống khói
            int split = Open ? 3 : 0;
            int edge = Flash ? 0xffffff : S.GuardFlash > 0 ? 0xffe2a8 : RedHot ? Ember : 0x7b82a3;
            G.Frame(X + .5 - split, Y + 3.5, W / 2 - 1, H - 6, Open ? 1 : 1.6, edge);
            G.Frame(Cx + .5 + split, Y + 3.5, W / 2 - 1, H - 6, Open ? 1 : 1.6, edge);
            Door();
            if (RedHot)
                Trace(X + 2, Y + 6, X + 6, Y + 10, X + 4, Y + 15).Move(X + W - 2, Y + 7).To(X + W - 6, Y + 12).To(X + W - 3, Y + 17)
                    .Stroke(1, S.Heat >= N.MeltAt - 18 ? 0xfff4b8 : Orange);
            double eye = Cx + Face * 3.5;
            int look = Open ? 0xff5e4d : RedHot ? Pale : Orange;
            G.Rect(Math.Round(eye - 2.5), Y + 5, 2, 1.5, look);
            G.Rect(Math.Round(eye + .5), Y + 5, 2, 1.5, look);
            // vạch trắng: từ đây vỏ giòn
            Gauge(20, Y - 6, S.Heat / 255, S.Heat >= N.MeltAt - 15 ? Pale : RedHot ? 0xff6a1e : 0x8a92b2, N.HotAt / 255);
        }

        /// <summary>Cửa lò giữa ngực: sáng theo nhiệt; Lõi hở thì mở toang, mất song sắt.</summary>
        void Door()
        {
            double hot = Clamp((S.Heat - 70) / 185, 0, 1);
            double w = Open ? 10 : 6;
            double h = Open ? 11 : 8;
            double pulse = .6 + .4 * Wave(Open ? .5 : .14 + hot * .22);
            G.Rect(Math.Round(Cx - w / 2), Math.Round(Cy - h / 2 + 1), w, h,
                Open ? 0xfff4b8 : hot > .7 ? 0xffd27a : hot > .4 ? Ember : 0xb84824, Open ? .95 : (.45 + hot * .45) * pulse);
            if (Open) return;
            G.Rect(Math.Round(Cx - 3), Math.Round(Cy), 6, 1, 0x242636);
            G.Rect(Math.Round(Cx - 3), Math.Round(Cy + 3), 6, 1, 0x242636);
        }

        public override void Move(BossMove m)
        {
            if (m.Sub != 0) return;
            if (m.Def.Id == "furnaceCharge")
            {
                int d = ((FurnaceMove)m.Memory).Dir;
                Arrow(B.Cx + d * 14, B.Cx + d * 48, B.Cy, 5, 1.4, Orange, .75);
            }
            else if (m.Def.Id == "kilnDome")                            // bóng hai vách sắp mọc
            {
                double k = Clamp(m.T / N.KilnTell, 0, 1);
                for (int side = -1; side <= 1; side += 2)
                    Trace(m.X + side * 19, m.Y, m.X + side * 19, m.Y - 18, m.X + side * 12, m.Y - 34)
                        .Stroke(1.2 + k, Orange, .35 + k * .55, 2, 2);
            }
        }
    }
}
