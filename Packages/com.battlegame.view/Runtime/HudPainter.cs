using System;
using System.Collections.Generic;
using System.Globalization;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using static Battle.Matter.GridSpec;

namespace Battle.View
{
    /// <summary>
    /// Dựng nội dung HUD của từng chế độ: thanh máu, mana, tài nguyên riêng, hồi chiêu, thẻ đối thủ, số sát thương, biểu ngữ.
    /// </summary>
    sealed class HudPainter
    {
        const int Ink = 0xe9eaf4, Panel = 0x0a0c18, Mana = 0x8f9cff, Teal = 0x3fd6c3, Red = 0xff6b6b, Muted = 0x9ca1c0;
        const double W = 960, H = 512;
        readonly ElementsWorld _e;
        readonly ActorWorld _a;
        readonly Match _match;
        readonly FxState _fx;
        readonly KitOverlay[] _kits;
        readonly ViewExtension[] _extra;
        readonly List<Entity> _foes = new List<Entity>();
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public HudPainter(ElementsWorld e, Match match, FxState fx, KitOverlay[] kits, ViewExtension[] extra)
        {
            _extra = extra;
            _e = e;
            _a = e.Actors;
            _match = match;
            _fx = fx;
            _kits = kits;
        }

        public void Draw(Hud hud, BattleView v, double scale)
        {
            foreach (Popup p in _fx.Popups)
            {
                double alpha = Math.Min(1, FxState.PopupLeft(p) * 3);
                hud.Text(p.X * scale + 1, p.Y * scale + 1, "−" + p.Value, 15, 0x12141f, HudFont.Title, 0, alpha, true);
                hud.Text(p.X * scale, p.Y * scale, "−" + p.Value, 15, p.Rgb, HudFont.Title, 0, alpha, true);
            }
            string keys = "";
            foreach (ViewExtension x in _extra) keys += x.DrawHud(hud, v);
            switch (_match.Setup.Mode)
            {
                case MatchMode.Duel:
                case MatchMode.Boss:
                    Duel(hud, v, keys);
                    break;
                case MatchMode.BotArena: Arena(hud, v); break;
                default: SandboxLines(hud, v); break;
            }
            if (!_match.Fighting && _match.Banner != "")
            {
                hud.Rect(0, 190, W, 110, Panel, .55);
                hud.Text(W / 2, 232, _match.Banner.ToUpperInvariant(), 44, Ink, HudFont.Title, 0, 1, true);
                hud.Text(W / 2, 272,
                    _match.Setup.Mode == MatchMode.BotArena && !_match.Setup.Loop ? "Nhấn R để chạy ván mới" : "Ván mới sắp bắt đầu", 16,
                    Muted, HudFont.Body, 0, 1, true);
            }
        }

        double Hp(Entity p)
        {
            ref Vitals v = ref _a.Vitals.Get(p);
            return v.MaxHp > 0 ? v.Hp / v.MaxHp : 0;
        }

        double ManaOf(Entity p)
        {
            ref Energy n = ref _a.Energies.Get(p);
            return n.MaxMana > 0 ? n.Mana / n.MaxMana : 0;
        }

        void Gauge(Hud hud, Entity p, double x, double y, double w)
        {
            KitOverlay k = _kits[(int)_a.ElementOf(p)];
            if (k == null || !_e.HandPool.Has(p)) return;
            double s = k.Gauge(p, out int rgb);
            if (s >= 0) hud.Bar(x, y, w, 2, s, rgb);
        }

        string Performance(BattleView v)
        {
            int awake = 0;
            foreach (byte t in _e.Matter.Cells.Awake)
                if (t != 0) awake++;
            return v.SimulationMs.ToString("F2", Inv) + " ms/khung   ·   vùng " + awake + "/" + TW * TH + "   ·   hạt "
                + _e.Matter.Grains.Count + "   ·   khối " + _e.Matter.Chunks.Pool.Count + "   ·   đạn " + _e.ShotPool.Count;
        }

        // ---------------------------------------------------------------- đấu tay đôi
        void Duel(Hud hud, BattleView v, string keys)
        {
            Entity p = _match.Player;
            if (!p.IsNone && _e.HandPool.Has(p)) Mine(hud, v, p);
            else
                foreach (ViewExtension x in _extra) keys += x.DrawPilot(hud, v);
            _foes.Clear();
            for (int n = 0; n < _a.Characters.Count; n++)
                if (_a.Characters[n] != p && !Card(hud, _a.Characters[n])) _foes.Add(_a.Characters[n]);
            for (int k = 0; k < _foes.Count; k++) Foe(hud, _foes[k], _foes.Count, k);
            int r = p.IsNone || !_e.HandPool.Has(p) ? 11 : (int)_e.HandPool.Get(p).R;
            if (keys == "")
                keys = "A D: chạy · W: nhảy · Chuột trái/phải · F: cận thân · Shift: lướt · 1–5: đổi hệ · Q E / lăn chuột: cỡ tay (" + r
                    + " px) · R: ván mới · V: lớp xem";
            string layer = v.Layer == ViewLayer.Normal ? "" : " · Lớp xem: " + BattleView.LayerName(v.Layer);
            hud.Label(12, H - 30, keys + " · " + v.SimulationMs.ToString("F1", Inv) + " ms" + layer, 12, Teal);
        }

        bool Card(Hud hud, Entity o)
        {
            foreach (ViewExtension x in _extra)
                if (x.DrawCard(hud, o, W - 16, 12)) return true;
            return false;
        }

        void Mine(Hud hud, BattleView v, Entity p)
        {
            const double x = 16, y = 12, bw = 290;
            ref Hand h = ref _e.HandPool.Get(p);
            ElementDef el = _e.Model.ElementOf(_a.ElementOf(p));
            KitOverlay kit = _kits[(int)el.Id];
            string info = kit != null ? kit.Status(p, h, v.PointerInside) : "";
            if (info == "") info = " · VÙNG TAY " + (int)h.R + " PX";
            string label = _match.NameOf(p).ToUpperInvariant() + " (" + el.Name.ToUpperInvariant() + ")" + info;
            hud.Rect(x - 3, y - 3, Math.Max(bw + 86, hud.Meter.Width(label, HudFont.Title, 14) + 6), 46, Panel, .78);
            hud.Bar(x, y, bw, 12, Hp(p), Teal);
            hud.Bar(x, y + 14, bw, 5, ManaOf(p), Mana);
            Gauge(hud, p, x, y + 20, bw);
            hud.Text(x, y + 24, label, 14, Ink);
            Badge(hud, x + bw + 6, y, "F", h.MeleeCooldown, el.Color);
            Badge(hud, x + bw + 45, y, "SHIFT", h.MobilityCooldown, el.Color);
        }

        static void Badge(Hud hud, double x, double y, string key, double wait, int rgb)
        {
            bool ready = wait <= 0;
            hud.Rect(x, y, 36, 19, ready ? rgb : 0xffffff, ready ? 1 : .15);
            hud.Text(x + 18, y + 3, ready ? key : wait.ToString("F1", Inv), 12, ready ? 0x12141f : Muted, HudFont.Title, 0);
        }

        void Foe(Hud hud, Entity o, int foes, int k)
        {
            double cw = foes == 1 ? 260 : 184;
            double x = W - 16 - (foes - k) * (cw + 8) + 8;
            double y = 12;
            bool dead = !_a.IsAlive(o);
            int color = _match.ColorOf(o);
            ref Vitals v = ref _a.Vitals.Get(o);
            if (dead) hud.Dim(.4);
            hud.Rect(x, y, cw, 42, Panel, .78);
            hud.Rect(x, y, 3, 42, color);
            hud.Rect(x + 8, y + 21, cw - 14, 9, 0xffffff, .1);
            hud.Bar(x + 8, y + 21, cw - 14, 9, Hp(o), color);
            hud.Bar(x + 8, y + 32, cw - 14, 3, ManaOf(o), Mana);
            hud.Text(x + 8, y + 4, _match.NameOf(o).ToUpperInvariant(), 13, Ink);
            hud.Text(x + cw - 6, y + 4, v.Immortal ? "−" + Math.Round(v.Taken) : dead ? "KO" : (int)Math.Ceiling(v.Hp) + " HP", 13,
                dead ? Red : color, HudFont.Title, 1);
            hud.Dim(1);
        }

        // ---------------------------------------------------------------- 4 bot
        void Arena(Hud hud, BattleView v)
        {
            const double cw = 226, y = 12;
            int alive = 0;
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity p = _a.Characters[n];
                double x = 16 + n * (cw + 8), bw = cw - 14;
                bool dead = !_a.IsAlive(p);
                if (!dead) alive++;
                int color = _match.ColorOf(p);
                ElementDef el = _e.Model.ElementOf(_a.ElementOf(p));
                ref Allegiance side = ref _a.Sides.Get(p);
                if (dead) hud.Dim(.42);
                hud.Rect(x, y, cw, 56, Panel, .78);
                hud.Rect(x, y, 3, 56, color);
                hud.Rect(x + 8, y + 22, bw, 9, 0xffffff, .1);
                hud.Bar(x + 8, y + 22, bw, 9, Hp(p), color);
                hud.Bar(x + 8, y + 33, bw, 3, ManaOf(p), Mana);
                Gauge(hud, p, x + 8, y + 37, bw);
                hud.Text(x + 8, y + 4, (_match.NameOf(p) + " · " + el.Name).ToUpperInvariant(), 13, Ink);
                hud.Text(x + cw - 6, y + 4, dead ? "KO" : (int)Math.Ceiling(_a.Vitals.Get(p).Hp) + " HP · "
                    + (_match.Setup.Teams ? _match.TeamWins[side.Team & 1] : _match.Wins[side.Slot & 3]) + "W", 13, dead ? Red : color,
                    HudFont.Title, 1);
                if (_e.HandPool.Has(p))
                {
                    ref Hand h = ref _e.HandPool.Get(p);
                    Cooldown(hud, x + 8, y + 41, h.MeleeCooldown / .3, el.Color);
                    Cooldown(hud, x + 25, y + 41, h.MobilityCooldown / 1.6, el.Color);
                }
                ref StatusSet s = ref _a.Statuses.Get(p);
                if (s.Count > 0)
                {
                    StatusDef d = _e.Model.StatusOf(s.IdAt(0));
                    hud.Text(x + cw - 6, y + 41, d.Name, 11, d.Color, HudFont.Strong, 1);
                }
                hud.Dim(1);
            }
            string speed = v.Paused ? "TẠM DỪNG" : v.Speed.ToString("0.##", Inv) + "×";
            hud.Label(12, H - 30, "4 BOT (" + (_match.Setup.Teams ? "2 v 2" : "hỗn chiến") + ") · Ván "
                + (_match.Rounds + (_match.Fighting ? 1 : 0)) + " (" + (_match.RoundFrames / 60.0).ToString("F1", Inv) + " s) · Còn "
                + alive + "/4 · " + speed + "   ·   " + Performance(v), 12, Teal);
        }

        static void Cooldown(Hud hud, double x, double y, double wait, int rgb)
        {
            wait = Math.Max(0, Math.Min(1, wait));
            hud.Rect(x, y, 13, 10, 0xffffff, .14);
            hud.Rect(x, y + 10 * wait, 13, 10 - 10 * wait, wait <= 0 ? rgb : 0xffffff, wait <= 0 ? 1 : .22);
        }

        // ---------------------------------------------------------------- Sandbox
        void SandboxLines(Hud hud, BattleView v)
        {
            MatterSwitches s = _e.Matter.Switches;
            string On(bool b) => b ? "bật" : "tắt";
            hud.Label(12, 12, "SANDBOX   ·   " + (v.Paused ? "TẠM DỪNG" : "tốc độ " + v.Speed.ToString("0.##", Inv) + "×")
                + "   ·   trọng lực " + On(s.Gravity) + "   ·   nhiệt " + On(s.Heat) + "   ·   chịu lực " + On(s.Structure)
                + (v.Tool != null ? "   ·   công cụ: " + v.Tool.Name + " (" + v.Brush + " px)" : ""), 12, Teal);
            Entity d = _match.Sandbox.Dummy;
            hud.Label(12, H - 54, "mô phỏng " + Performance(v) + "   ·   pixel quá tải " + _e.Matter.Cells.Overloaded
                + (d.IsNone ? "" : "   ·   bia đã nhận " + _a.Vitals.Get(d).Taken.ToString("F1", Inv) + " sát thương"), 12, Ink);
            hud.Label(12, H - 30, Probe(v), 12, Ink);
        }

        /// <summary>Thông số của ô đang trỏ vào.</summary>
        string Probe(BattleView v)
        {
            int x = (int)v.PointerX, y = (int)v.PointerY;
            if (!v.PointerInside || !Inside(x, y))
                return "Rê chuột lên một pixel để xem thông số · trái: tô · phải: xoá · [ ]: cỡ cọ · Space: dừng";
            CellGrid g = _e.Matter.Cells;
            MaterialTable t = _e.Matter.Table;
            int i = y * GW + x;
            byte m = g.Mat[i];
            string at = "(" + x + ", " + y + ")   ·   ";
            if (g.Dyn[i] != 0) return at + "khối đang rơi";
            at += t.Defs[m].Name + "   ·   nhiệt " + g.Heat[i] + "/255";
            if (t.Kind[m] != (byte)MaterialKind.Solid) return at;
            double cap = t.Cap[m] * (1 - t.HeatWeak[m] * g.Heat[i] / 255.0);
            bool under = i + GW < N && (t.Kind[g.Mat[i + GW]] == 1 || t.Kind[g.Mat[i + GW]] == 2 || t.Kind[g.Mat[i + GW]] == 3);
            if (g.Grounded[i] == 0) at += "   ·   đang treo: kéo " + g.Hang[i].ToString("F1", Inv) + "/" + t.Tens[m].ToString("0", Inv);
            else if (under)
                at += "   ·   tải " + g.Load[i].ToString("F1", Inv) + "/" + cap.ToString("0", Inv) + " ("
                    + Math.Round(g.Load[i] / cap * 100) + "%)";
            else at += "   ·   phần nhô: " + Math.Round(g.Stress[i] / 170.0 * 100) + "% tầm vươn";
            return g.Fatigue[i] > 0 ? at + "   ·   mỏi " + Math.Round(g.Fatigue[i] / 2) + "%" : at;
        }
    }
}
