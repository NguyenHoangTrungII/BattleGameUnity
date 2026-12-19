using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Elements;
using Battle.Embody;
using Battle.Matter;
using Battle.Model;
using Battle.View;

namespace Battle.BodyView
{
    /// <summary>
    /// Bảng nhỏ dưới thanh máu: mỗi nút chuột đang là tay thật hay phép, thế hiện tại, và lời nhắc theo việc cơ thể đang làm.
    /// Trên sân thì khoanh thứ mà lần bấm tới sẽ nắm, đấm hay bám vào.
    /// </summary>
    sealed class HandHud
    {
        const int Ink = 0xe9eaf4, Panel = 0x0a0c18, Muted = 0x9ca1c0, Gold = 0xffd27a, Red = 0xff6b6b, Teal = 0x3fd6c3, Cyan = 0x9fe8ff;

        /// <summary>Dòng nhắc phím ở đáy màn hình.</summary>
        public const string Keys =
            "Chuột: hai tay · F Shift: kit · G: nắm, ném · X: khoá tay · Q E: đá · S: thụp · DD: chạy · Tab: thế · H: hướng dẫn";

        readonly EmbodyWorld _w;
        readonly List<(string text, int rgb)> _line = new List<(string text, int rgb)>();
        public HandHud(EmbodyWorld w) { _w = w; }

        static string Word(HandReason r) => r == HandReason.Holding ? "VUNG"
            : r == HandReason.Object ? "NẮM"
            : r == HandReason.Enemy ? "ĐẤM"
            : r == HandReason.Climb ? "BÁM"
            : r == HandReason.Crawl ? "BÒ"
            : "TAY";

        // ---------------------------------------------------------------- trên sân
        /// <summary>Tia nối lòng bàn tay với vùng phép, và vòng khoanh mục tiêu của tay trước.</summary>
        public void DrawWorld(Canvas c, Entity e, in HandShare s, int glow)
        {
            Embodied m = _w.Embodied.Get(e);
            foreach (Side side in Sides.All)
                if (m.Casting[side] is Point to)
                {
                    Point palm = _w.Anatomy.Palm(m.Body, side);
                    c.Dashes(palm.X, palm.Y, to.X, to.Y, 1.5, 1.2, .5, glow, .4);
                }
            if (Target(e, s) is Point at) c.DashedCircle(at.X, at.Y, 2.8, 1.4, 1, .5, Gold, .85);
        }

        /// <summary>Chỗ lần bấm chuột trái tới sẽ tác động, khi lần bấm đó là tay thật.</summary>
        Point? Target(Entity e, in HandShare s)
        {
            HandClaim next = s.Preview.Front;
            BodyControls c = _w.Controls.Get(e);
            if (next.Owner != HandOwner.Body || next.Reason == HandReason.Mode || !c.AimInside) return null;
            HandView v = s.FrontView;
            if (v.Object != null) return new Point(v.Object.Value.Wx, v.Object.Value.Wy);
            if (!v.Enemy.IsNone && _w.Actors.Bodies.Has(v.Enemy))
            {
                Body b = _w.Actors.Bodies.Get(v.Enemy);
                return new Point(b.Cx, b.Y + b.H * .4);
            }
            return v.Grip != HandReason.None ? v.GripAt : new Point(c.AimX, c.AimY);
        }

        // ---------------------------------------------------------------- bảng
        (string text, int rgb) Label(in HandShare s, Side side, int skill)
        {
            HandClaim now = s.Hands[side].Claim, next = s.Preview[side];
            switch (now.Owner)
            {
                case HandOwner.Kit: return ("PHÉP", skill);
                case HandOwner.Body: return (now.Reason == HandReason.Holding ? "TAY THẬT, VUNG RỒI NÉM" : "TAY THẬT", Gold);
                case HandOwner.Nobody: return (now.Reason == HandReason.Arm ? "TAY HỎNG" : "—", Red);
            }
            switch (next.Owner)
            {
                case HandOwner.Body: return ("tay thật ›", 0xe8c98a);
                case HandOwner.Kit: return ("phép ›", 0xaab0d0);
                default: return (next.Reason == HandReason.Arm ? "TAY HỎNG" : "—", next.Reason == HandReason.Arm ? Red : Muted);
            }
        }

        static bool Hanging(Limbs l) => l.Climbing || l.DynoTimer > 0 || l.Mantle != null || l.Arms.Front.Grip != null
            || l.Arms.Back.Grip != null;

        static bool Carrying(Grasp g, Side side) => g[side] != null && g[side].Mode != SlotMode.Reach;

        static string Hint(LivingBody b)
        {
            if (Carrying(b.Grasp, Side.Front) || Carrying(b.Grasp, Side.Back))
                return "ĐANG CẦM: vẩy chuột để vung · nhả chuột lúc đang vung là ném · X: khoá tay, khỏi phải giữ chuột";
            if (b.Limbs.ProneGripping) return "ĐANG BÒ: kéo chuột ra sau để trườn tới · W để đứng dậy";
            if (b.Down)
                return "ĐANG NẰM: giữ W để đứng dậy · bấm tay xuống nền, kéo ra sau để bò · A/D lăn · bấm xa là phép";
            if (Hanging(b.Limbs))
                return "ĐANG LEO: kéo chuột xuống để lên · nhả tay này bấm tay kia · vẩy mạnh để búng đà · bấm xa là phép";
            return "Bấm lên đối thủ, vật rời, gờ đá trong tầm tay là tay thật: kéo ra sau rồi vung · bấm chỗ khác là phép";
        }

        public void Draw(Hud hud, Entity e, in HandShare s)
        {
            const double x = 16, y = 74;                                // dưới cả thẻ của mình lẫn thẻ boss
            LivingBody b = _w.Embodied.Get(e).Body;
            ElementDef el = _w.Actors.Model.ElementOf(_w.Actors.ElementOf(e));
            (string text, int rgb) front = Label(s, Side.Front, el.Color);
            (string text, int rgb) back = Label(s, Side.Back, el.Color);
            _line.Clear();
            _line.Add(("CHUỘT TRÁI: ", Ink));
            _line.Add(front);
            _line.Add(("     CHUỘT PHẢI: ", Ink));
            _line.Add(back);
            _line.Add(("     THẾ: ", Ink));
            _line.Add((Mode(s.Mode), s.Mode == HandMode.Auto ? Teal : Cyan));
            _line.Add((" (Tab)", Muted));
            string hint = b.Alive ? Hint(b) : "";
            double w = 0;
            foreach ((string text, int rgb) p in _line) w += hud.Meter.Width(p.text, HudFont.Title, 13);
            w = Math.Max(w, hud.Meter.Width(hint, HudFont.Body, 11));
            hud.Rect(x - 3, y - 3, w + 10, 37, Panel, .78);
            double at = x;
            foreach ((string text, int rgb) p in _line)
            {
                hud.Text(at, y, p.text, 13, p.rgb);
                at += hud.Meter.Width(p.text, HudFont.Title, 13);
            }
            hud.Text(x, y + 17, hint, 11, Muted, HudFont.Body);
            Vitals(hud, b, x, y + 40);
        }

        static string Mode(HandMode m) => m == HandMode.Auto ? "TỰ ĐỘNG" : m == HandMode.Body ? "LUÔN TAY THẬT" : "LUÔN PHÉP";

        /// <summary>Máu và hơi thở của cơ thể, chỉ hiện khi đã hao.</summary>
        static void Vitals(Hud hud, LivingBody b, double x, double y)
        {
            if (b.Blood >= 99 && b.Oxygen >= 99) return;
            hud.Rect(x - 3, y - 3, 176, 17, Panel, .78);
            hud.Text(x, y - 1, "MÁU", 11, Muted);
            hud.Bar(x + 26, y + 3, 54, 6, b.Blood / 100, 0xe0455a);
            hud.Text(x + 90, y - 1, "HƠI", 11, Muted);
            hud.Bar(x + 114, y + 3, 54, 6, b.Oxygen / 100, 0x58b4ff);
        }

        public void DrawWord(Hud hud, Entity e, in HandShare s, double zoom)
        {
            if (!(Target(e, s) is Point at)) return;
            hud.Text(at.X * zoom, at.Y * zoom - 14, Word(s.Preview.Front.Reason), 11, Gold, HudFont.Title, 0, 1, true);
        }
    }
}
