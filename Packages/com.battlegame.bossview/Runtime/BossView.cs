using System;
using System.Globalization;
using Battle.Actors;
using Battle.Bosses;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Modes;
using Battle.Modules;
using Battle.View;

namespace Battle.BossView
{
    /// <summary>
    /// Phần hiển thị của module Boss, ghép vào BattleView: khớp chi, thân và đòn của từng boss, thẻ máu boss, tay và thẻ của
    /// người lái boss.
    /// </summary>
    public sealed class BossOverlay : IViewExtension
    {
        const int Ink = 0xe9eaf4, Panel = 0x0a0c18, Red = 0xff6b6b, Muted = 0x9ca1c0, Dark = 0x12141f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly string[] Keys = { "Trái", "Phải", "F", "Shift" };
        readonly BossWorld _w;
        readonly ActorWorld _a;

        readonly BossPainter[] _painters =
        {
            new SpiderPainter(), new CentipedePainter(), new ToadPainter(), new WalkerPainter(), new TitanPainter(),
            new BladeSwarmPainter(), new HornetSwarmPainter(), new FurnacePainter()
        };

        public BossOverlay(Engine engine)
        {
            _w = engine.World.Resource<BossWorld>();
            _a = _w.Elements.Actors;
        }

        /// <summary>Engine đủ boss thì cần bản view này.</summary>
        public static BattleView CreateView(Engine engine) => new BattleView(engine, new BossOverlay(engine));

        /// <summary>Boss này đã có hình riêng chưa. Chưa có thì nó hiện ra là một khối bầu dục cùng các chi của nó.</summary>
        public bool HasPicture(string boss) => PainterOf(boss) != null;

        BossPainter PainterOf(string boss)
        {
            foreach (BossPainter p in _painters)
                if (p.Id == boss) return p;
            return null;
        }

        // ---------------------------------------------------------------- thân boss
        public bool DrawActor(Pen g, Entity e, int frame)
        {
            if (!_w.IsBoss(e)) return false;
            BossState b = _w.Of(e);
            foreach (Leg l in b.Legs)                                   // khớp gối và chỗ bám của chân
            {
                if (!l.Alive) continue;
                g.Rect(Math.Round(l.KneeX) - 1, Math.Round(l.KneeY) - 1, 2, 2, l.Fertile ? l.Def.KneeFertileRgb : l.Def.KneeRgb);
                g.Rect(l.FootX - 1, l.FootY - 1, 2, 2, l.Def.FootRgb);
            }
            BossPainter p = PainterOf(b.Def.Id);
            if (p == null)
            {
                ref Body q = ref _a.Bodies.Get(e);
                g.Ellipse(q.Cx, q.Cy, q.W * .5, q.H * .5, b.Def.Character.Color);
            }
            else
            {
                p.Aim(g, _w, e, frame);
                p.Below();
                p.Body();
                g.Reset();
            }
            BossMove m = b.Move;
            if (m == null) return true;
            // vòng báo đòn
            if (m.Sub == 0 && m.Ring > 0) g.Circle(m.X, m.Y, m.Ring + Math.Sin(frame * .4) * 2, 1, b.Def.Look.Tell, .75, 2, 2);
            p?.Move(m);
            g.Reset();
            return true;
        }

        // ---------------------------------------------------------------- tay người lái
        public void DrawOver(Pen g, int frame, bool pointerInside)
        {
            for (int n = 0; n < _w.Pilots.Count; n++)
            {
                Entity e = _w.Pilots[n];
                if (!_a.IsAlive(e)) continue;
                BossState b = _w.Of(e);
                ref Body p = ref _a.Bodies.Get(e);
                BossPilot q = _w.Pilots.Get(e);
                int rgb = b.Def.Character.Color;
                int glow = b.Def.Character.Accent;
                bool busy = b.Move != null && b.Move.Button >= 0 || q.Primary || q.Secondary;
                double hx = b.Hand.X + .5, hy = b.Hand.Y + .5;
                g.Circle(p.Cx, p.Cy, b.Def.PilotReach, .6, glow, .16, 3, 3);
                g.Circle(hx, hy, b.Hand.R, busy ? 1.05 : .7, glow, busy ? .85 : .5);
                if (busy) g.Line(p.Cx, p.Cy, hx, hy, .9, rgb, .5);
                if (!_a.IsAlive(b.Lock)) continue;
                ref Body f = ref _a.Bodies.Get(b.Lock);                 // đang khoá ai
                g.Frame(f.X - 1.5, f.Y - 1.5, f.W + 3, f.H + 3, .8, glow, .9);
            }
        }

        // ---------------------------------------------------------------- thẻ máu boss
        public bool DrawCard(Hud hud, Entity e, double right, double y)
        {
            if (!_w.IsBoss(e)) return false;
            if (_w.Pilots.Has(e)) return true;                          // người lái có thẻ riêng ở bên trái
            BossState b = _w.Of(e);
            BossLook look = b.Def.Look;
            ref Vitals v = ref _a.Vitals.Get(e);
            const double w = 330;
            double x = right - w;
            bool dead = !_a.IsAlive(e), open = b.Stagger > 0;
            if (dead) hud.Dim(.4);
            hud.Rect(x, y, w, 56, Panel, .84);
            hud.Rect(x, y, 4, 56, open ? look.Alert : look.Accent);
            hud.Rect(x + 10, y + 22, w - 18, 10, 0xffffff, .1);
            hud.Bar(x + 10, y + 22, w - 18, 10, v.Hp / v.MaxHp, open ? look.HpAlert : look.Hp);
            foreach (PhaseDef p in b.Def.Phases) hud.Rect(x + 10 + (w - 18) * p.Below, y + 22, 1, 10, Panel);    // vạch đổi pha
            for (int k = 0; k < b.Legs.Length; k++)                     // mỗi ô một chân
                hud.Rect(x + 10 + k * 16, y + 36, 12, 6, b.Legs[k].Alive ? b.Legs[k].Fertile ? look.PipFertile : look.Pip : 0xff5a5a,
                    b.Legs[k].Alive ? 1 : .28);
            string legs = b.Legs.Length == 0 ? "" : " · " + b.LegsAlive + "/" + b.Legs.Length + " " + b.Legs[0].Def.HudTag;
            hud.Text(x + 10, y + 4, b.Def.HudName.ToUpperInvariant() + legs, 13, Ink);
            hud.Text(x + w - 8, y + 4, dead ? "ĐÃ HẠ" : (int)Math.Ceiling(v.Hp) + "/" + v.MaxHp + " HP", 13,
                dead ? Red : open ? look.Alert : look.Ok, HudFont.Title, 1);
            // câu dài quá thì thu chữ cho vừa thẻ
            double tell = Math.Min(11, 11 * (w - 22) / Math.Max(1, hud.Meter.Width(b.Tell, HudFont.Strong, 11)));
            hud.Text(x + w - 8, y + 37, b.Tell, tell, open ? look.Alert : look.HudTell, HudFont.Strong, 1);
            double meter = _w.Meter(e);
            if (meter > 0) hud.Bar(x + 4, y + 54, w - 4, 2, meter, look.Alert);
            hud.Dim(1);
            return true;
        }

        // ---------------------------------------------------------------- thẻ người lái boss
        public string DrawPilot(Hud hud, BattleView view)
        {
            if (_w.Pilots.Count == 0) return "";
            Entity e = _w.Pilots[0];
            BossState b = _w.Of(e);
            BossDef d = b.Def;
            ref Vitals v = ref _a.Vitals.Get(e);
            const double x = 16, y = 12, w = 290;
            bool ready = b.Move == null && b.CanAct && b.Cooldown <= 0;
            string legs = b.Legs.Length == 0
                ? ""
                : " (" + b.LegsAlive + "/" + b.Legs.Length + " " + b.Legs[0].Def.Unit.ToUpperInvariant() + ")";
            string label = "BẠN · " + d.Name.ToUpperInvariant() + legs + " · VÙNG TAY " + b.Hand.R + " PX"
                + (b.Tell == "" ? "" : " · " + b.Tell);
            hud.Rect(x - 3, y - 3, Math.Max(w + 86, hud.Meter.Width(label, HudFont.Title, 14) + 6), 46, Panel, .78);
            hud.Bar(x, y, w, 12, v.Hp / v.MaxHp, 0x3fd6c3);
            hud.Bar(x, y + 14, w, 5, b.Move != null ? 0 : b.CooldownMax > 0 ? 1 - b.Cooldown / b.CooldownMax : 1, 0x8f9cff);
            if (b.Legs.Length > 0) hud.Bar(x, y + 20, w, 2, (double)b.LegsAlive / b.Legs.Length, d.Look.Accent);
            hud.Text(x, y + 24, label, 14, Ink);
            Badge(hud, d, b, x + w + 6, y, BossButton.Melee, "F", ready);
            Badge(hud, d, b, x + w + 45, y, BossButton.Mobility, "SHIFT", ready);
            string keys = d.Body.Steer;
            foreach (ControlDef c in d.Controls) keys += " · " + Keys[(int)c.Button] + ": " + c.Label;
            return keys + " · R: ván mới";
        }

        static void Badge(Hud hud, BossDef d, BossState b, double x, double y, BossButton button, string key, bool ready)
        {
            bool has = Array.Exists(d.Controls, c => c.Button == button);
            bool on = has && ready;
            hud.Rect(x, y, 36, 19, on ? d.Look.Accent : 0xffffff, on ? 1 : .15);
            hud.Text(x + 18, y + 3, !has ? "—" : on || b.Move != null || !b.CanAct ? key : Math.Max(0, b.Cooldown).ToString("F1", Inv), 12,
                on ? Dark : Muted, HudFont.Title, 0);
        }
    }
}
