using System;
using System.Collections.Generic;
using System.Text;
using Battle.Bosses;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.View;
using UnityEngine;
using UnityEngine.UI;

namespace Battle.Client
{
    /// <summary>
    /// Dải menu dưới khung hình: chọn chế độ, nhân vật, đối thủ, sân… Mỗi nút là một dòng trong <see cref="Build"/>: chữ lấy từ một
    /// hàm (nên luôn đúng với trạng thái hiện tại), bấm trái = tới, bấm phải = lùi.
    /// </summary>
    sealed class MenuBar
    {
        sealed class Entry
        {
            public MatchMode? Only;
            public float Width;
            public Func<string> Text;
            public Func<bool> On;
            public Action<int> Click;
            public Text Label;
            public Image Back;
            public GameObject Node;
        }

        readonly BattleGame _game;
        readonly BattleView _view;
        readonly Fonts _fonts;
        readonly PlayerController _player;
        readonly RectTransform _bar;
        readonly List<Entry> _entries = new List<Entry>();
        readonly RectTransform _help;
        readonly Text _helpText;
        MatchMode? _shown;
        string _helpFor;

        MatchSetup Setup => _game.Match.Setup;

        public MenuBar(BattleGame game, BattleView view, Stage stage, Fonts fonts, PlayerController player)
        {
            _game = game;
            _view = view;
            _fonts = fonts;
            _player = player;
            _bar = stage.MenuLayer;
            RectTransform back = Ui.Box(_bar, "Nền menu", 0x12141f, 1);
            Ui.Stretch(back);
            Build();

            _help = Ui.Box(stage.HelpLayer, "Bảng hướng dẫn", 0x0a0c18, .93);
            Ui.Place(_help, 60, 66, BattleView.Width - 120, BattleView.Height - 110);
            _helpText = Ui.Label(_help, "Chữ", fonts.Body, 12, TextAnchor.UpperLeft, 0xe9eaf4);
            _helpText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _helpText.supportRichText = true;
            _helpText.lineSpacing = 1.05f;
            Ui.Stretch(_helpText.rectTransform);
            _helpText.rectTransform.offsetMin = new Vector2(16, 12);
            _helpText.rectTransform.offsetMax = new Vector2(-16, -12);
            _help.gameObject.SetActive(false);
            Refresh();
        }

        // ---------------------------------------------------------------- danh sách nút
        void Build()
        {
            Add(null, 46, () => "Tự do", () => Setup.Mode == MatchMode.Duel, _ => Enter(MatchMode.Duel));
            Add(null, 66, () => "Đánh boss", () => Setup.Mode == MatchMode.Boss, _ => Enter(MatchMode.Boss));
            Add(null, 44, () => "4 bot", () => Setup.Mode == MatchMode.BotArena, _ => Enter(MatchMode.BotArena));
            Add(null, 58, () => "Sandbox", () => Setup.Mode == MatchMode.Sandbox, _ => Enter(MatchMode.Sandbox));

            Add(MatchMode.Duel, 94, () => "Bạn: " + NameOf(Setup.Player), null,
                d => _player.SwapTo(IndexOf(Next(Fighters(), Setup.Player, d))));
            Add(MatchMode.Duel, 100, () => "Gặp: " + FoeName(), null, d => { NextFoe(d); Restart(); });
            Add(MatchMode.Duel, 188, () => "Sân: " + ArenaName(Setup.Arena), null, d => {
                Setup.Arena = Next(Arenas(true), Setup.Arena, d);
                Restart();
            });
            Add(MatchMode.Duel, 82, () => "Mana nhanh", () => _player.FastMana, _ => _player.FastMana = !_player.FastMana);

            Add(MatchMode.Boss, 168, () => "Boss: " + Boss.Name, null, d => { NextBoss(d); Restart(); });
            Add(MatchMode.Boss, 76, () => Difficulty.Label, () => Difficulty != Boss.Difficulties[0], d => {
                NextDifficulty(d);
                Restart();
            });
            Add(MatchMode.Boss, 84, () => (Setup.PilotBoss ? "Bot: " : "Bạn: ") + NameOf(Setup.Player), null,
                d => _player.SwapTo(IndexOf(Next(Fighters(), Setup.Player, d))));
            Add(MatchMode.Boss, 58, () => "Lái boss", () => Setup.PilotBoss, _ => { Setup.PilotBoss = !Setup.PilotBoss; Restart(); });
            Add(MatchMode.Boss, 78, () => "Mana nhanh", () => _player.FastMana, _ => _player.FastMana = !_player.FastMana);

            for (int k = 0; k < 4; k++)
            {
                int n = k;
                Add(MatchMode.BotArena, 68,
                    () => (Setup.Teams ? (n < 2 ? "A" : "B") + (n % 2 + 1) : "B" + (n + 1)) + ": " + NameOf(Setup.Fighters[n]), null, d => {
                        Setup.Fighters[n] = Next(Fighters(), Setup.Fighters[n], d);
                        _game.Match.ClearScore();
                        Restart();
                    });
            }
            Add(MatchMode.BotArena, 62, () => Setup.Teams ? "2 v 2" : "Hỗn chiến", () => Setup.Teams, _ => {
                Setup.Teams = !Setup.Teams;
                _game.Match.ClearScore();
                Restart();
            });
            Add(MatchMode.BotArena, 148, () => "Sân: " + ArenaName(Setup.BotArena), null, d => {
                Setup.BotArena = Next(Arenas(false), Setup.BotArena, d);
                Restart();
            });
            Add(MatchMode.BotArena, 34, () => _game.Loop.Speed + "×", null,
                d => _game.Loop.Speed = _game.Loop.Speed >= 4 ? 1 : _game.Loop.Speed * 2);

            Add(MatchMode.Sandbox, 184, () => "Cảnh: " + ArenaName(Setup.Scene), null, d => {
                Setup.Scene = Next(Scenes(), Setup.Scene, d);
                Restart();
            });
            Add(MatchMode.Sandbox, 132, () => "Tô: " + Tools[_player.ToolIndex].Name, null,
                d => _player.ToolIndex = (_player.ToolIndex + d + Tools.Length) % Tools.Length);
            Add(MatchMode.Sandbox, 68, () => "Trọng lực", () => Switches.Gravity, _ => _game.Match.Sandbox.Flip(Sandbox.Switch.Gravity));
            Add(MatchMode.Sandbox, 46, () => "Nhiệt", () => Switches.Heat, _ => _game.Match.Sandbox.Flip(Sandbox.Switch.Heat));
            Add(MatchMode.Sandbox, 62, () => "Chịu lực", () => Switches.Structure, _ => _game.Match.Sandbox.Flip(Sandbox.Switch.Structure));
            Add(MatchMode.Sandbox, 116, () => "Đấu trên cảnh này", null, _ => { _game.Match.Sandbox.UseAsArena(); Enter(MatchMode.Duel); });

            Add(null, 48, () => _game.Loop.Paused ? "Chạy" : "Dừng", () => _game.Loop.Paused, _ => _game.Loop.Paused = !_game.Loop.Paused);
            foreach (MatchMode mode in new[] { MatchMode.Duel, MatchMode.Boss, MatchMode.BotArena })
                Add(mode, 94, () => "Xem: " + LayerLabel(), () => _view.Layer != ViewLayer.Normal, _ => _view.NextLayer());
            foreach (MatchMode mode in new[] { MatchMode.Duel, MatchMode.Boss }) Add(mode, 56, () => "Ván mới", null, _ => Restart());
            Add(null, 26, () => "?", () => _player.HelpOpen, _ => _player.HelpOpen = !_player.HelpOpen);
        }

        void Add(MatchMode? only, float width, Func<string> text, Func<bool> on, Action<int> click)
        {
            var e = new Entry { Only = only, Width = width, Text = text, On = on, Click = click };
            RectTransform t = Ui.Box(_bar, "Nút", 0x262a44, 1);
            e.Node = t.gameObject;
            e.Back = t.GetComponent<Image>();
            e.Back.raycastTarget = true;
            e.Label = Ui.Label(t, "Chữ", _fonts.Body, 11, TextAnchor.MiddleCenter, 0xe9eaf4);
            Ui.Stretch(e.Label.rectTransform);
            t.gameObject.AddComponent<MenuClick>().Clicked = click;
            _entries.Add(e);
        }

        // ---------------------------------------------------------------- làm mới
        public void Refresh()
        {
            if (_shown != Setup.Mode)                                   // đổi chế độ: ẩn hiện và xếp lại các nút
            {
                _shown = Setup.Mode;
                float x = 4;
                foreach (Entry e in _entries)
                {
                    bool visible = e.Only == null || e.Only == Setup.Mode;
                    e.Node.SetActive(visible);
                    if (!visible) continue;
                    Ui.Place((RectTransform)e.Node.transform, x, 3, e.Width, Stage.MenuHeight - 6);
                    x += e.Width + 4;
                }
            }
            foreach (Entry e in _entries)
            {
                if (!e.Node.activeSelf) continue;
                string text = e.Text();
                if (e.Label.text != text) e.Label.text = text;
                bool on = e.On != null && e.On();
                Color back = Ui.Rgb(on ? 0x3fd6c3 : 0x262a44);
                Color ink = Ui.Rgb(on ? 0x12141f : 0xe9eaf4);
                if (e.Back.color != back) e.Back.color = back;
                if (e.Label.color != ink) e.Label.color = ink;
            }
            if (_help.gameObject.activeSelf != _player.HelpOpen) _help.gameObject.SetActive(_player.HelpOpen);
            string topic = Setup.Player + Setup.Mode + Setup.Boss + Setup.PilotBoss;
            if (_player.HelpOpen && _helpFor != topic)
            {
                _helpFor = topic;
                _helpText.text = HelpText();
            }
        }

        /// <summary>Boss: mẹo cho hệ đang cầm rồi các ghi chú; lái boss: bốn nút của nó.</summary>
        void BossHelp(StringBuilder s)
        {
            s.Append("<b>").Append(Boss.Name.ToUpperInvariant()).Append("</b>  ").Append(Boss.Description).Append("\n");
            if (Setup.PilotBoss)
            {
                s.Append("\n<b>Đang lái boss</b>  ").Append(Boss.Body.Steer)
                    .Append(" · chuột: tay boss, chạm người thì khoá vào · Q E hoặc lăn chuột: cỡ tay\n");
                foreach (ControlDef c in Boss.Controls)
                    s.Append("\n<b>").Append(BossOverlayKeys[(int)c.Button]).Append(" — ").Append(c.Label).Append("</b>  ").Append(c.Hint);
                s.Append("\n");
                return;
            }
            if (Boss.Tips.TryGetValue(_game.Model.Character(Setup.Player).Element, out string tip))
                s.Append("\n<b>Mẹo</b>  ").Append(tip).Append("\n");
            foreach (BossNote n in Boss.Notes) s.Append("\n<b>").Append(n.Title).Append("</b>  ").Append(n.Text);
            s.Append("\n");
        }

        static readonly string[] BossOverlayKeys = { "Chuột trái", "Chuột phải", "F", "Shift" };

        string HelpText()
        {
            var s = new StringBuilder();
            if (Setup.Mode == MatchMode.Sandbox)
            {
                s.Append("<b>SANDBOX</b>\n\n");
                s.Append("Chuột trái: tô công cụ đang chọn · chuột phải: xoá · giữ yên để rót tiếp\n");
                s.Append("1–0: chọn công cụ · [ ] hoặc lăn chuột: cỡ cọ · Space: dừng/chạy · N: chạy từng khung · R: dựng lại cảnh\n\n");
                s.Append("Đặt cảnh xong bấm \"Đấu trên cảnh này\" để đấu ngay trên đó.");
            }
            else if (Setup.Mode == MatchMode.Boss) BossHelp(s);
            else
            {
                KitDef kit = _game.Model.KitOf(_game.Model.Character(Setup.Player).Element);
                s.Append("<b>").Append(kit.Name.ToUpperInvariant()).Append("</b>\n\n<b>Chuột trái</b>  ").Append(kit.PrimaryText)
                    .Append("\n\n<b>Chuột phải</b>  ").Append(kit.SecondaryText).Append("\n\n<b>F</b>  ").Append(kit.MeleeText)
                    .Append("\n\n<b>Shift</b>  ").Append(kit.MobilityText);
                s.Append("\n\n<b>Chung</b>  A D: chạy · W / Space: nhảy (hai nhịp) · 1–5: đổi hệ tại chỗ · Q E hoặc lăn chuột: cỡ vùng tay");
            }
            s.Append("\nP: dừng · V: lớp xem · F5 / F9: lưu / nạp nhanh cả trận · H hoặc F1: đóng bảng này");
            return s.Append(" · Nút menu: bấm phải để lùi").ToString();
        }

        // ---------------------------------------------------------------- lựa chọn
        SandboxTool[] Tools => _game.Match.Sandbox.Tools;
        MatterSwitches Switches => _game.Engine.World.Resource<MatterWorld>().Switches;

        void Enter(MatchMode mode)
        {
            Setup.Mode = mode;
            _game.Loop.Paused = false;
            _game.Loop.Speed = 1;
            Restart();
        }

        void Restart() => _game.Restart();

        static string Next(List<string> all, string now, int step)
        {
            int k = all.IndexOf(now);
            return all[k < 0 ? 0 : (k + step + all.Count) % all.Count];
        }

        BossDef Boss => _game.Bosses.Find(Setup.Boss) ?? _game.Bosses.Bosses[0];
        DifficultyDef Difficulty => Boss.Difficulties[Boss.DifficultyIndex(Setup.Difficulty)];

        void NextBoss(int step)
        {
            BossDef[] all = _game.Bosses.Bosses;
            Setup.Boss = all[(Array.IndexOf(all, Boss) + step + all.Length) % all.Length].Id;
        }

        void NextDifficulty(int step)
        {
            DifficultyDef[] all = Boss.Difficulties;
            Setup.Difficulty = all[(Array.IndexOf(all, Difficulty) + step + all.Length) % all.Length].Id;
        }

        List<string> Fighters()
        {
            var l = new List<string>();
            foreach (CharacterDef c in _game.Model.Characters)
                if (!c.Hidden) l.Add(c.Key);
            return l;
        }

        List<string> Arenas(bool custom)
        {
            var l = new List<string>();
            foreach (ArenaDef a in _game.Model.Arenas)
                if (!a.Practice) l.Add(a.Key);
            if (custom && _game.Match.Custom != null) l.Add(Match.CustomArena);
            return l;
        }

        List<string> Scenes()
        {
            var l = new List<string>();
            foreach (ArenaDef a in _game.Model.Arenas)
                if (a.Practice) l.Add(a.Key);
            l.Add("arena");
            return l;
        }

        int IndexOf(string key) => Array.FindIndex(_game.Model.Characters, c => c.Key == key);
        string NameOf(string key) => _game.Model.Character(key).Name;

        string ArenaName(string key)
        {
            if (key == Match.CustomArena) return "cảnh Sandbox";
            string n = _game.Model.Arena(key).Name;
            int cut = n.IndexOfAny(new[] { '(', ':' });
            return cut > 0 ? n.Substring(0, cut).TrimEnd() : n;
        }

        /// <summary>Tên lớp xem đủ ngắn để vừa nút.</summary>
        string LayerLabel() =>
            _view.Layer == ViewLayer.Tiles ? "Vùng" : _view.Layer == ViewLayer.Wind ? "Gió" : BattleView.LayerName(_view.Layer);

        string FoeName() => Setup.Foe == DuelFoe.Dummy ? "bia tập" : Setup.Foe == DuelFoe.ThreeBots ? "ba bot" : NameOf(Setup.Bot);

        void NextFoe(int step)
        {
            List<string> all = Fighters();
            int n = all.Count + 2;
            int k = Setup.Foe == DuelFoe.ThreeBots ? all.Count : Setup.Foe == DuelFoe.Dummy ? all.Count + 1 : all.IndexOf(Setup.Bot);
            k = (k + step + n) % n;
            Setup.Foe = k == all.Count ? DuelFoe.ThreeBots : k == all.Count + 1 ? DuelFoe.Dummy : DuelFoe.Bot;
            if (k < all.Count) Setup.Bot = all[k];
        }
    }
}
