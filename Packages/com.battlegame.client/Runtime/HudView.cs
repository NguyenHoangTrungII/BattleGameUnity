using System.Collections.Generic;
using Battle.View;
using UnityEngine;
using UnityEngine.UI;

namespace Battle.Client
{
    /// <summary>
    /// Hiện danh sách hộp và chữ mà engine dựng mỗi khung. Giữ sẵn một kho Image/Text và chỉ ghi lại thứ đã đổi, nên không tạo rác
    /// và không dựng lại canvas khi HUD đứng yên.
    /// </summary>
    sealed class HudView : ITextMeter
    {
        /// <summary>Hai phông đều chừa khoảng trống phía trên chữ hoa; kéo lên chừng này (phần của cỡ chữ) thì chữ nằm giữa hộp.</summary>
        const float HeadRoom = .12f;

        readonly Fonts _fonts;
        readonly RectTransform _boxLayer, _textLayer;
        readonly List<Image> _boxes = new List<Image>();
        readonly List<Text> _texts = new List<Text>();
        readonly TextGenerator _generator = new TextGenerator();

        public HudView(RectTransform layer, Fonts fonts)
        {
            _fonts = fonts;
            _boxLayer = Ui.Node(layer, "Hộp");
            Ui.Stretch(_boxLayer);
            _textLayer = Ui.Node(layer, "Chữ");
            Ui.Stretch(_textLayer);
        }

        public double Width(string text, HudFont font, double size)
        {
            var s = new TextGenerationSettings
            {
                font = _fonts.Of(font),
                fontSize = Mathf.RoundToInt((float)size),
                color = Color.white,
                scaleFactor = 1,
                lineSpacing = 1,
                textAnchor = TextAnchor.UpperLeft,
                horizontalOverflow = HorizontalWrapMode.Overflow,
                verticalOverflow = VerticalWrapMode.Overflow,
                generationExtents = Vector2.zero,
                pivot = Vector2.zero
            };
            return _generator.GetPreferredWidth(text, s);
        }

        public void Show(Hud hud)
        {
            for (int k = 0; k < hud.Rects.Count; k++)
            {
                HudRect r = hud.Rects[k];
                if (k == _boxes.Count) _boxes.Add(Ui.Box(_boxLayer, "Hộp " + k, 0, 1).GetComponent<Image>());
                Image box = _boxes[k];
                if (!box.enabled) box.enabled = true;
                Ui.Place(box.rectTransform, (float)r.X, (float)r.Y, (float)r.W, (float)r.H);
                box.color = Ui.Rgb(r.Rgb, r.Alpha);
            }
            for (int k = hud.Rects.Count; k < _boxes.Count; k++)
                if (_boxes[k].enabled) _boxes[k].enabled = false;

            for (int k = 0; k < hud.Texts.Count; k++)
            {
                HudText t = hud.Texts[k];
                if (k == _texts.Count) _texts.Add(Ui.Label(_textLayer, "Chữ " + k, _fonts.Body, 12, TextAnchor.UpperLeft, 0xffffff));
                Text label = _texts[k];
                if (!label.enabled) label.enabled = true;
                Font font = _fonts.Of(t.Font);
                if (label.font != font) label.font = font;
                int size = Mathf.RoundToInt((float)t.Size);
                if (label.fontSize != size) label.fontSize = size;
                TextAnchor anchor =
                    t.Middle ? (t.Align < 0 ? TextAnchor.MiddleLeft : t.Align > 0 ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter)
                    : t.Align < 0 ? TextAnchor.UpperLeft
                    : t.Align > 0 ? TextAnchor.UpperRight
                    : TextAnchor.UpperCenter;
                if (label.alignment != anchor) label.alignment = anchor;
                if (label.text != t.Text) label.text = t.Text;
                label.color = Ui.Rgb(t.Rgb, t.Alpha);
                RectTransform at = label.rectTransform;
                at.anchorMin = at.anchorMax = new Vector2(0, 1);
                at.pivot = new Vector2((t.Align + 1) * .5f, t.Middle ? .5f : 1);
                at.sizeDelta = new Vector2(400, 20);
                at.anchoredPosition = new Vector2((float)t.X, (t.Middle ? 0 : HeadRoom * size) - (float)t.Y);
            }
            for (int k = hud.Texts.Count; k < _texts.Count; k++)
                if (_texts[k].enabled) _texts[k].enabled = false;
        }
    }
}
