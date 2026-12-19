using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Model;
using Battle.View;
using Battle.Weapons;
using Battle.WeaponView;
using Battle.Wield;
using UnityEngine;
using UnityEngine.UI;

namespace Battle.Client
{
    /// <summary>
    /// Bảng LÒ RÈN: bày <see cref="ForgeBench"/> ra màn hình, mở bằng phím B hay nút "Lò rèn". Trận dừng lại khi bảng vừa mở và chạy tiếp
    /// khi đóng; muốn vừa rèn vừa đánh thì bấm P. Mọi luật rèn nằm ở engine, ở đây chỉ có nút và chữ.
    /// </summary>
    sealed class ForgePanel : IDisposable
    {
        const float W = 344, H = 404, X = BattleView.Width - W - 12, Y = 72, Pad = 12, Gap = 4;
        const int Plain = 0x262a44, Lit = 0x3fd6c3, Dark = 0x12141f, Ink = 0xe9eaf4, Muted = 0x9ca1c0, Gold = 0xffd27a, Red = 0xff9a9a;

        /// <summary>Một nút: chữ, hai màu và có hiện hay không đều hỏi lại mỗi khung hình nên luôn đúng với bàn rèn.</summary>
        sealed class Knob
        {
            public Func<string> Text;
            public Func<(int back, int ink)> Look;
            public Func<bool> Shown;
            public Text Label;
            public Image Back;
        }

        readonly BattleGame _game;
        readonly BattleView _view;
        readonly Fonts _fonts;
        readonly ForgeBench _bench;
        readonly WeaponPainter _painter;
        readonly RectTransform _panel;
        readonly List<Knob> _knobs = new List<Knob>();
        readonly RawImage _picture;
        readonly Text _state, _name, _facts, _message;
        readonly Text[] _slotNames = new Text[3];
        Texture2D _texture;
        Weapon _drawn;
        double _lastX = 240, _lastY = 100;                              // con trỏ ở trên sân lần cuối: chỗ rèn khi không có người chơi
        bool _resume;

        public bool Open { get; private set; }

        public ForgePanel(BattleGame game, BattleView view, RectTransform layer, Fonts fonts)
        {
            _game = game;
            _view = view;
            _fonts = fonts;
            var wield = game.Engine.World.Resource<WieldWorld>();
            _bench = new ForgeBench(wield);
            _painter = new WeaponPainter(wield.Weapons.Catalog);

            _panel = Ui.Box(layer, "Lò rèn", 0x0a0c18, .93);
            Ui.Place(_panel, X, Y, W, H);
            Say("LÒ RÈN", fonts.Title, 17, Gold, Pad, 8);
            _state = Say("", fonts.Body, 10, Muted, 76, 13);
            Add(W - 30, 8, 20, 18, () => "×", () => (Plain, Ink), _ => Toggle());

            RectTransform frame = Ui.Box(_panel, "Khung hình", 0x05060d, 1);
            Ui.Place(frame, Pad, 34, 120, 48);
            _picture = Ui.Node(frame, "Hình").gameObject.AddComponent<RawImage>();
            _picture.raycastTarget = false;
            _name = Say("", fonts.Strong, 12, Ink, 142, 34);
            _facts = Say("", fonts.Body, 10, Muted, 142, 52, 190);
            BuildChoices();
            BuildActions();
            _message = Say("", fonts.Body, 11, Ink, Pad, 346, W - 2 * Pad);
            Say("Giữ chuột lên vũ khí: nhặt · vẩy: vung · nhả lúc đang vung: ném", fonts.Body, 10, Muted, Pad, 384);
            _panel.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- dựng bảng
        void BuildChoices()
        {
            float w = (W - 2 * Pad + Gap) / _bench.Plans.Length - Gap;
            for (int k = 0; k < _bench.Plans.Length; k++)
            {
                Blueprint plan = _bench.Plans[k];
                Add(Pad + k * (w + Gap), 90, w, 20, () => plan.Name, () => Pick(_bench.Plan == plan), _ => _bench.Choose(plan));
            }
            for (int s = 0; s < _slotNames.Length; s++)
            {
                int slot = s;
                float y = 118 + s * 24, x = 106;
                _slotNames[s] = Say("", _fonts.Body, 11, Muted, Pad, y + 3);
                foreach (byte offered in _bench.Offered)
                {
                    byte mat = offered;
                    string name = _bench.MaterialOf(mat).Name;
                    float wide = 12 + 5.4f * name.Length;
                    Add(x, y, wide, 20, () => name, () => Look(slot, mat), _ => _bench.Set(slot, mat), () => Exists(slot));
                    x += wide + 3;
                }
            }
        }

        void BuildActions()
        {
            Add(Pad, 194, 72, 22, () => "Rèn", () => (Gold, Dark), _ => _bench.Make(Me, _lastX, _lastY));
            Add(Pad + 76, 194, 182, 22, () => Me.IsNone ? "Rèn từ chất quanh con trỏ" : "Rèn từ đất đá quanh chân", () => (Plain, Ink),
                _ => _bench.MakeFromGround(Me, _lastX, _lastY));
            Add(Pad + 262, 194, 58, 22, () => "Dọn", () => (Plain, Ink), _ => _bench.Clear());
            Say("RÈN NHANH", _fonts.Title, 12, Muted, Pad, 224);
            const float Wide = 77;
            for (int k = 0; k < _bench.Recipes.Length; k++)
            {
                WeaponRecipe recipe = _bench.Recipes[k];
                Add(Pad + k % 4 * (Wide + Gap), 240 + k / 4 * 24, Wide, 20, () => recipe.Name, () => (Plain, Ink),
                    _ => _bench.Make(recipe, Me, _lastX, _lastY));
            }
            Add(Pad, 318, W - 2 * Pad, 20,
                () => _bench.Supply == 0 ? "Đầu ván: sân không có vũ khí" : "Đầu ván: có sẵn " + _bench.Supply + " vũ khí trên sân",
                () => Pick(_bench.Supply > 0), step => _bench.TurnSupply(step));
        }

        Text Say(string text, Font font, int size, int rgb, float x, float y, float wrap = 0)
        {
            Text t = Ui.Label(_panel, "Chữ", font, size, TextAnchor.UpperLeft, rgb);
            t.text = text;
            if (wrap > 0) t.horizontalOverflow = HorizontalWrapMode.Wrap;
            Ui.Place(t.rectTransform, x, y, wrap > 0 ? wrap : 200, size + 6);
            return t;
        }

        void Add(float x, float y, float w, float h, Func<string> text, Func<(int back, int ink)> look, Action<int> click,
            Func<bool> shown = null)
        {
            RectTransform t = Ui.Box(_panel, "Nút", Plain, 1);
            Ui.Place(t, x, y, w, h);
            var k = new Knob { Text = text, Look = look, Shown = shown, Back = t.GetComponent<Image>() };
            k.Back.raycastTarget = true;
            k.Label = Ui.Label(t, "Chữ", _fonts.Body, 11, TextAnchor.MiddleCenter, Ink);
            Ui.Stretch(k.Label.rectTransform);
            t.gameObject.AddComponent<MenuClick>().Clicked = click;
            _knobs.Add(k);
        }

        // ---------------------------------------------------------------- trạng thái
        Entity Me => _game.Match.Player;
        bool Exists(int slot) => slot < _bench.Plan.Slots.Length;
        static (int back, int ink) Pick(bool on) => on ? (Lit, Dark) : (Plain, Ink);

        /// <summary>Đang dùng: sáng. Không hợp: mờ, nhưng vẫn bấm được để xem vì sao.</summary>
        (int back, int ink) Look(int slot, byte mat)
        {
            if (!Exists(slot)) return (Plain, Ink);
            return _bench.WhyNot(slot, mat) != null ? (0x1a1b28, 0x6b6f8c) : Pick(_bench.Slots[slot] == mat);
        }

        public void Toggle()
        {
            Open = !Open;
            if (Open)
            {
                _resume = !_game.Loop.Paused;
                _game.Loop.Paused = true;
            }
            else if (_resume) _game.Loop.Paused = false;
        }

        /// <summary>Chỗ này của thế giới đang bị bảng che: bấm vào đây là bấm nút, không phải ra chiêu.</summary>
        public bool Covers(double x, double y) =>
            Open && x * BattleView.Zoom >= X && x * BattleView.Zoom < X + W && y * BattleView.Zoom >= Y && y * BattleView.Zoom < Y + H;

        // ---------------------------------------------------------------- mỗi khung hình
        public void Refresh()
        {
            if (_view.PointerInside)
            {
                _lastX = _view.PointerX;
                _lastY = _view.PointerY;
            }
            if (_panel.gameObject.activeSelf != Open) _panel.gameObject.SetActive(Open);
            if (!Open) return;
            foreach (Knob k in _knobs)
            {
                bool shown = k.Shown == null || k.Shown();
                if (k.Back.gameObject.activeSelf != shown) k.Back.gameObject.SetActive(shown);
                if (!shown) continue;
                Write(k.Label, k.Text());
                (int back, int ink) = k.Look();
                if (k.Back.color != Ui.Rgb(back)) k.Back.color = Ui.Rgb(back);
                if (k.Label.color != Ui.Rgb(ink)) k.Label.color = Ui.Rgb(ink);
            }
            for (int s = 0; s < _slotNames.Length; s++) Write(_slotNames[s], Exists(s) ? _bench.Plan.Slots[s].Name : "");
            Write(_state, _game.Loop.Paused ? "trận đang dừng · P: chạy tiếp" : "trận đang chạy · P: dừng");
            Weapon w = _bench.Preview;
            Write(_name, w.Name);
            Write(_facts, WeaponOverlay.Describe(w) + "\nLấy từ sân cần: " + _bench.Needs());
            Write(_message, _bench.Message);
            Color tone = Ui.Rgb(_bench.Good ? Lit : Red);
            if (_message.color != tone) _message.color = tone;
            if (_drawn != w) Draw(w);
        }

        static void Write(Text at, string text)
        {
            if (at.text != text) at.text = text;
        }

        /// <summary>Hình của món sắp rèn: mỗi ô vi là một điểm ảnh, phóng to hết khung.</summary>
        void Draw(Weapon w)
        {
            _drawn = w;
            if (_texture == null || _texture.width != w.W || _texture.height != w.H)
            {
                Dispose();
                _texture = new Texture2D(w.W, w.H, TextureFormat.RGBA32, false)
                {
                    name = "Vũ khí sắp rèn",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                _picture.texture = _texture;
                _picture.uvRect = new UnityEngine.Rect(0, 1, 1, -1);    // hàng đầu của engine là hàng TRÊN
                float k = Mathf.Min(112f / w.W, 40f / w.H);
                Ui.Place(_picture.rectTransform, (120 - w.W * k) / 2, (48 - w.H * k) / 2, w.W * k, w.H * k);
            }
            var pixels = new uint[w.W * w.H];
            _painter.Paint(w, pixels);
            _texture.SetPixelData(pixels, 0);
            _texture.Apply(false);
        }

        public void Dispose()
        {
            if (_texture != null) UnityEngine.Object.Destroy(_texture);
            _texture = null;
        }
    }
}
