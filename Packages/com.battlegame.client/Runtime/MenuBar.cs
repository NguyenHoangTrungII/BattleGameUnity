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
        readonly ForgePanel _forge;
        readonly RectTransform _bar;
        readonly List<Entry> _entries = new List<Entry>();
        readonly RectTransform _help;
        readonly Text _helpText;
        MatchMode? _shown;
        string _helpFor;

        MatchSetup Setup => _game.Match.Setup;

        public MenuBar(BattleGame game, BattleView view, Stage stage, Fonts fonts, PlayerController player, ForgePanel forge)
        {
            _game = game;
            _view = view;
            _fonts = fonts;
            _player = player;
            _forge = forge;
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
            Add(null, 40, () => "Tự do", () => Setup.Mode == MatchMode.Duel, _ => Enter(MatchMode.Duel));
            Add(null, 64, () => "Đánh boss", () => Setup.Mode == MatchMode.Boss, _ => Enter(MatchMode.Boss));
            Add(null, 40, () => "4 bot", () => Setup.Mode == MatchMode.BotArena, _ => Enter(MatchMode.BotArena));
            Add(null, 56, () => "Sandbox", () => Setup.Mode == MatchMode.Sandbox, _ => Enter(MatchMode.Sandbox));

            Add(MatchMode.Duel, 72, () => "Bạn: " + NameOf(Setup.Player), null,
                d => _player.SwapTo(IndexOf(Next(Fighters(), Setup.Player, d))));
            Add(MatchMode.Duel, 76, () => "Gặp: " + FoeName(), null, d => { NextFoe(d); Restart(); });
            Add(MatchMode.Duel, 156, () => "Sân: " + ArenaName(Setup.Arena), null, d => {
                Setup.Arena = Next(Arenas(true), Setup.Arena, d);
                Restart();
            });
            Add(MatchMode.Duel, 74, () => "Mana nhanh", () => _player.FastMana, _ => _player.FastMana = !_player.FastMana);

            Add(MatchMode.Boss, 118, () => Boss.Name, null, d => { NextBoss(d); Restart(); });
            Add(MatchMode.Boss, 78, () => Difficulty.Label, () => Difficulty != Boss.Difficulties[0], d => {
                NextDifficulty(d);
                Restart();
            });
            Add(MatchMode.Boss, 68, () => (Setup.PilotBoss ? "Bot: " : "Bạn: ") + NameOf(Setup.Player), null,
                d => _player.SwapTo(IndexOf(Next(Fighters(), Setup.Player, d))));
            Add(MatchMode.Boss, 52, () => "Lái boss", () => Setup.PilotBoss, _ => { Setup.PilotBoss = !Setup.PilotBoss; Restart(); });
            Add(MatchMode.Boss, 72, () => "Mana nhanh", () => _player.FastMana, _ => _player.FastMana = !_player.FastMana);

            for (int k = 0; k < 4; k++)
            {
                int n = k;
                Add(MatchMode.BotArena, 63,
                    () => (Setup.Teams ? (n < 2 ? "A" : "B") + (n % 2 + 1) : "B" + (n + 1)) + ": " + NameOf(Setup.Fighters[n]), null, d => {
                        Setup.Fighters[n] = Next(Fighters(), Setup.Fighters[n], d);
                        _game.Match.ClearScore();
                        Restart();
                    });
            }
            Add(MatchMode.BotArena, 60, () => Setup.Teams ? "2 v 2" : "Hỗn chiến", () => Setup.Teams, _ => {
                Setup.Teams = !Setup.Teams;
                _game.Match.ClearScore();
                Restart();
            });
            Add(MatchMode.BotArena, 126, () => ArenaName(Setup.BotArena), null, d => {
                Setup.BotArena = Next(Arenas(false), Setup.BotArena, d);
                Restart();
            });
            Add(MatchMode.BotArena, 30, () => _game.Loop.Speed + "×", null,
                d => _game.Loop.Speed = _game.Loop.Speed >= 4 ? 1 : _game.Loop.Speed * 2);

            Add(MatchMode.Sandbox, 176, () => "Cảnh: " + ArenaName(Setup.Scene), null, d => {
                Setup.Scene = Next(Scenes(), Setup.Scene, d);
                Restart();
            });
            Add(MatchMode.Sandbox, 124, () => "Tô: " + Tools[_player.ToolIndex].Name, null,
                d => _player.ToolIndex = (_player.ToolIndex + d + Tools.Length) % Tools.Length);
            Add(MatchMode.Sandbox, 60, () => "Trọng lực", () => Switches.Gravity, _ => _game.Match.Sandbox.Flip(Sandbox.Switch.Gravity));
            Add(MatchMode.Sandbox, 40, () => "Nhiệt", () => Switches.Heat, _ => _game.Match.Sandbox.Flip(Sandbox.Switch.Heat));
            Add(MatchMode.Sandbox, 54, () => "Chịu lực", () => Switches.Structure, _ => _game.Match.Sandbox.Flip(Sandbox.Switch.Structure));
            Add(MatchMode.Sandbox, 110, () => "Đấu trên cảnh này", null, _ => { _game.Match.Sandbox.UseAsArena(); Enter(MatchMode.Duel); });

            foreach (MatchMode mode in new[] { MatchMode.Duel, MatchMode.Boss })
                Add(mode, 42, () => "Lò rèn", () => _forge.Open, _ => _forge.Toggle());
            Add(null, 61, () => "Thân thật", () => _player.RealBodies, _ => _player.RealBodies = !_player.RealBodies);
            Add(null, 40, () => _game.Loop.Paused ? "Chạy" : "Dừng", () => _game.Loop.Paused, _ => _game.Loop.Paused = !_game.Loop.Paused);
            foreach (MatchMode mode in new[] { MatchMode.Duel, MatchMode.Boss, MatchMode.BotArena })
                Add(mode, 86, () => "Xem: " + LayerLabel(), () => _view.Layer != ViewLayer.Normal, _ => _view.NextLayer());
            foreach (MatchMode mode in new[] { MatchMode.Duel, MatchMode.Boss }) Add(mode, 50, () => "Ván mới", null, _ => Restart());
            Add(null, 24, () => "?", () => _player.HelpPage > 0, d => _player.TurnHelp(d));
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
            bool open = _player.HelpPage > 0;
            if (_help.gameObject.activeSelf != open) _help.gameObject.SetActive(open);
            string topic = Setup.Player + Setup.Mode + Setup.Boss + Setup.PilotBoss + _player.RealBodies + _player.HelpPage;
            if (open && _helpFor != topic)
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

        /// <summary>Cách lái thân giải phẫu, chung cho mọi nhân vật.</summary>
        const string LimbText =
            "<b>THÂN THẬT</b>  Võ sĩ có xương, cơ, máu và bốn chi. Vết thương là thật: gãy tay thì tay đó hết đánh, hết niệm; mất chân thì phải bò."
            + "\n\n<b>Hai bàn tay</b>  Chuột trái là tay trước, chuột phải là tay sau. Bấm lên đối thủ, vật rời hay gờ đá trong tầm tay thì đó là tay"
            + " thật; bấm chỗ khác là phép của hệ. Tab đổi thế: tự động › luôn tay thật › luôn phép. Lăn chuột: cỡ vùng phép."
            + "\n\n<b>Đấm, đá</b>  Bấm lên đối thủ, kéo tay ra sau rồi vung tới: càng nhanh càng đau. Q: đá chân sau · E: đá chân trước · giữ Z hoặc C:"
            + " đưa bàn chân theo con trỏ."
            + "\n\n<b>Nắm, ném</b>  Giữ G hoặc chuột giữa để bốc đất, cạy đá, túm người; vung rồi nhả là ném. X: khoá tay đang cầm · lăn chuột: xoay cổ tay."
            + "\n\n<b>Leo</b>  Bấm vào tường hay gờ đá để bám rồi kéo chuột xuống, người đu lên; tay kia với tiếp. Vẩy thật mạnh để búng đà. Nhả cả hai tay là rơi."
            + "\n\n<b>Đi đứng</b>  A D: đi · nhấn đúp: chạy nhanh · W hoặc Space: nhảy · S: thụp xuống, gồng người. Ngã thì giữ W để đứng dậy, hoặc bấm tay"
            + " xuống nền rồi kéo để bò. Chạy nhanh, đá và leo đều tốn hơi; hụt hơi thì yếu và chậm, đi chậm lại là hồi.";

        /// <summary>Vũ khí, chung cho mọi nhân vật có thân thật.</summary>
        const string WeaponText =
            "<b>VŨ KHÍ</b>  Phím B hay nút \"Lò rèn\" mở lò rèn: chọn bản vẽ, chọn chất cho từng phần, bấm Rèn là vũ khí rơi ra trước mặt. Cũng ở đó,"
            + " bật để đầu ván có sẵn vũ khí trên sân. Bot chưa biết dùng vũ khí."
            + "\n\n<b>Nhặt</b>  Đứng cạnh, chỉ vào bất kỳ chỗ nào trên vũ khí rồi giữ chuột trái (tay trước) hoặc chuột phải (tay sau): tay tự khép vào"
            + " chuôi. Bấm giữ thêm nút kia lên vũ khí đang cầm để cầm hai tay, đánh nặng hơn. X: khoá tay, khỏi phải giữ chuột."
            + "\n\n<b>Chém, đâm, nện</b>  Vũ khí đi theo chuột. Vẩy ngang là chém, đẩy thẳng mũi tới là đâm, búa và chùy thì nện. Quét càng rộng và nhanh"
            + " càng đau; rung chuột tại chỗ thì không ăn thua. Hai vũ khí quét vào nhau là đỡ đòn."
            + "\n\n<b>Ném</b>  Nhả chuột đúng lúc đang vung. Thương bay thẳng mũi, rìu và búa quay tròn. Mũi nhọn cắm được vào gỗ và đất; muốn rút thì nắm"
            + " lấy nó rồi kéo chuột ngược ra sau."
            + "\n\n<b>Chất liệu</b>  Sắt nặng và sắc, đá mẻ nhanh, gỗ nhẹ và cùn. Chém vào thứ cứng thì lưỡi mòn, cán gỗ có thể gãy đôi. Rìu chặt được gỗ và"
            + " đất. Mọi ô mẻ ra đều rơi trở lại sân."
            + "\n\n<b>Rèn từ đất đá</b>  Lấy chính những ô quanh chân bạn để rèn, sân vơi đi đúng chừng ấy. Thiếu chất thì lò rèn nói còn thiếu bao nhiêu.";

        static readonly string[] BossOverlayKeys = { "Chuột trái", "Chuột phải", "F", "Shift" };

        string HelpText()
        {
            var s = new StringBuilder();
            if (_player.HelpPage > 1) s.Append(_player.HelpPage == 2 ? LimbText : WeaponText).Append("\n");
            else if (Setup.Mode == MatchMode.Sandbox)
            {
                s.Append("<b>SANDBOX</b>\n\n");
                s.Append("Chuột trái: tô công cụ đang chọn · chuột phải: xoá · giữ yên để rót tiếp\n");
                s.Append("1–0: chọn công cụ · [ ] hoặc lăn chuột: cỡ cọ · Space: dừng/chạy · N: chạy từng khung · R: dựng lại cảnh\n\n");
                s.Append("Đặt cảnh xong bấm \"Đấu trên cảnh này\" để đấu ngay trên đó.\n");
                s.Append("B: lò rèn, thả vũ khí ra chỗ con trỏ để thử nó rơi, cắm và vỡ.\n");
            }
            else if (Setup.Mode == MatchMode.Boss) BossHelp(s);
            else
            {
                KitDef kit = _game.Model.KitOf(_game.Model.Character(Setup.Player).Element);
                s.Append("<b>").Append(kit.Name.ToUpperInvariant()).Append("</b>\n\n<b>Chuột trái</b>  ").Append(kit.PrimaryText)
                    .Append("\n\n<b>Chuột phải</b>  ").Append(kit.SecondaryText).Append("\n\n<b>F</b>  ").Append(kit.MeleeText)
                    .Append("\n\n<b>Shift</b>  ").Append(kit.MobilityText);
                s.Append("\n\n<b>Chung</b>  A D: chạy · W / Space: nhảy").Append(_player.RealBodies ? "" : " (hai nhịp)")
                    .Append(" · 1–5: đổi hệ tại chỗ · ").Append(_player.RealBodies ? "" : "Q E hoặc ").Append("lăn chuột: cỡ vùng tay");
            }
            s.Append("\nP: dừng · V: lớp xem · F5 / F9: lưu / nạp nhanh cả trận · Nút menu: bấm phải để lùi · <b>H hoặc F1: ")
                .Append(_player.HelpPage >= _player.HelpPages ? "đóng bảng này</b>"
                    : _player.HelpPage == 1 ? "trang sau, cách lái thân thật</b>"
                    : "trang sau, vũ khí</b>");
            return s.ToString();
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
