using System.Globalization;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using Battle.View;
using Battle.Weapons;
using Battle.Wield;

namespace Battle.WeaponView
{
    /// <summary>
    /// Phần hiển thị của vũ khí, ghép vào BattleView: vũ khí nằm đất, đang bay, đang cắm và trên tay; tên món dưới con trỏ; dòng nói về món
    /// người chơi đang cầm. Cầm bằng tay sau thì vũ khí nằm sau người.
    /// </summary>
    public sealed class WeaponOverlay : ViewExtension
    {
        const int Ink = 0xe9eaf4, Muted = 0x9ca1c0, Gold = 0xffd27a, Teal = 0x9ff0e4, Panel = 0x0a0c18;
        /// <summary>Con trỏ cách vũ khí chừng này ô thì coi như đang chỉ vào nó.</summary>
        const double Near = 2.5;
        readonly WieldWorld _w;
        readonly Match _match;
        readonly MaterialDef[] _mats;
        readonly WeaponPainter _painter;

        public WeaponOverlay(Engine engine)
        {
            World w = engine.World;
            _w = w.Resource<WieldWorld>();
            _match = w.Resource<Match>();
            _mats = _w.Weapons.Catalog.Model.Materials.Defs;
            _painter = new WeaponPainter(_w.Weapons.Catalog);
        }

        /// <summary>Nặng, sắc, và đã mẻ bao nhiêu, viết gọn trên một dòng.</summary>
        public static string Describe(Weapon w)
        {
            string s = Say(w.MassKg) + " kg";
            if (w.Plan.Sharp >= .45) s += " · sắc " + Say(w.Sharp);
            if (w.Worn >= .01) s += " · mẻ " + (int)(w.Worn * 100 + .5) + "%";
            return s;
        }

        static string Say(double v) => v.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');

        // ---------------------------------------------------------------- thế giới
        public override void AfterTick(double dt, bool fresh)
        {
            if (fresh) _painter.Clear();
        }

        bool Behind(Weapon w) => !w.Holder.IsNone && _w.InHand(w.Holder, Side.Front) != w;

        public override void DrawUnder(Pen pen, int frame)
        {
            foreach (Weapon w in _w.Weapons.All)
                if (Behind(w)) _painter.Draw(pen.Canvas, w);
        }

        public override void DrawOver(Pen pen, int frame, bool pointerInside)
        {
            Canvas c = pen.Canvas;
            Entity me = _match.Player;
            bool wanted = !me.IsNone && _w.Bodies.Embodied.Has(me) && _w.Actors.IsAlive(me) && Mine(me) == null;
            foreach (Weapon w in _w.Weapons.All)
            {
                if (!Behind(w)) _painter.Draw(c, w);
                if (w.Lodged != null)
                {
                    w.ToWorld(w.Tip.Lx, w.Tip.Ly, out double tx, out double ty);
                    c.DashedCircle(tx, ty, 2.2, 1.1, .9, .4, Teal, .7);
                }
                if (!wanted || !w.Holder.IsNone || w.Fragment || w.State == WeaponState.Free) continue;
                w.Centre(out double x, out double y);                   // tay đang không: mũi tên nhỏ chỉ vào món nhặt được
                y -= 7 + .8 * System.Math.Sin(frame * .12 + w.Id);
                c.Triangle(x - 1.6, y - 2, x + 1.6, y - 2, x, y, Gold, .75);
            }
        }

        // ---------------------------------------------------------------- HUD
        Weapon Mine(Entity me)
        {
            if (me.IsNone) return null;
            return _w.InHand(me, Side.Front) ?? _w.InHand(me, Side.Back);
        }

        Weapon Pointed(double x, double y, Weapon mine)
        {
            Weapon best = null;
            double least = Near;
            foreach (Weapon w in _w.Weapons.All)
            {
                double d = w == mine || w.Dead ? least : WeaponWorld.Distance(w, x, y);
                if (d >= least) continue;
                least = d;
                best = w;
            }
            return best;
        }

        public override string DrawHud(Hud hud, BattleView view)
        {
            Entity me = _match.Player;
            Weapon mine = Mine(me);
            if (mine != null) InHand(hud, me, mine);
            if (view.PointerInside && view.Tool == null && Pointed(view.PointerX, view.PointerY, mine) is Weapon w)
            {
                w.Centre(out double x, out double y);
                string text = w.Name + "  " + Describe(w);
                double middle = x * BattleView.Zoom;
                double top = System.Math.Max(12, (y - w.Radius) * BattleView.Zoom - 30);
                double wide = hud.Meter.Width(text, HudFont.Body, 11) + 12;
                hud.Rect(middle - wide / 2, top, wide, 17, Panel, .7);
                hud.Text(middle, top + 8, text, 11, Ink, HudFont.Body, 0, 1, true);
            }
            return !me.IsNone && _w.Bodies.Embodied.Has(me) ? " · B: lò rèn" : "";
        }

        /// <summary>Dòng về món đang cầm, ngay dưới bảng hai bàn tay; chừa chỗ cho thanh máu và hơi của cơ thể khi chúng hiện ra.</summary>
        void InHand(Hud hud, Entity me, Weapon w)
        {
            LivingBody b = _w.Bodies.Embodied.Get(me).Body;
            const double X = 16;
            double y = b.Blood >= 99 && b.Oxygen >= 99 ? 114 : 134;
            bool two = _w.InHand(me, Side.Front) == w && _w.InHand(me, Side.Back) == w;
            string name = w.Name.ToUpperInvariant();
            string rest = "  " + Describe(w) + (two ? " · hai tay" : "");
            if (w.Lodged != null) rest = "  cắm trong " + _mats[w.Lodged.Mat].Name.ToLowerInvariant() + ": kéo chuột ngược ra sau để rút";
            double wide = hud.Meter.Width(name, HudFont.Title, 13);
            double all = wide + hud.Meter.Width(rest, HudFont.Body, 11);
            hud.Rect(X - 3, y - 3, all + 10, 19, Panel, .78);
            hud.Text(X, y, name, 13, Gold);
            hud.Text(X + wide, y + 1, rest, 11, w.Lodged != null ? Teal : Muted, HudFont.Body);
        }
    }
}
