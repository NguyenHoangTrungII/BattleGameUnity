using System;
using System.Collections.Generic;

namespace Battle.View
{
    public enum HudFont { Title, Body, Strong }

    /// <summary>Đo bề rộng chữ: chỉ bên có phông thật (Unity) mới đo đúng, nên phần vẽ HUD hỏi qua cổng này.</summary>
    public interface ITextMeter { double Width(string text, HudFont font, double size); }

    /// <summary>Ước lượng khi không có phông (kiểm thử).</summary>
    public sealed class RoughTextMeter : ITextMeter
    {
        public double Width(string text, HudFont font, double size) => text.Length * size * (font == HudFont.Title ? .42 : .54);
    }

    public struct HudRect
    {
        public double X, Y, W, H, Alpha;
        public int Rgb;
    }

    /// <summary>Align: −1 trái, 0 giữa, 1 phải. Y là mép trên của chữ, trừ khi Middle.</summary>
    public struct HudText
    {
        public double X, Y, Size, Alpha;
        public int Rgb, Align;
        public bool Middle;
        public HudFont Font;
        public string Text;
    }

    /// <summary>
    /// Bảng vẽ của HUD: danh sách hộp và chữ của MỘT khung, toạ độ 960×512. Client nào cũng hiện được (uGUI, UI Toolkit, ảnh kiểm
    /// thử) vì không có kiểu Unity nào ở đây. Mọi hộp nằm dưới mọi chữ.
    /// </summary>
    public sealed class Hud
    {
        public readonly List<HudRect> Rects = new List<HudRect>();
        public readonly List<HudText> Texts = new List<HudText>();
        public ITextMeter Meter = new RoughTextMeter();
        double _dim = 1;

        public void Clear()
        {
            Rects.Clear();
            Texts.Clear();
            _dim = 1;
        }

        /// <summary>Làm mờ mọi thứ vẽ sau đó (thẻ của người đã gục).</summary>
        public void Dim(double alpha) => _dim = alpha;

        public void Rect(double x, double y, double w, double h, int rgb, double alpha = 1)
        {
            if (w > 0 && h > 0 && alpha > 0) Rects.Add(new HudRect { X = x, Y = y, W = w, H = h, Rgb = rgb, Alpha = alpha * _dim });
        }

        public void Text(double x, double y, string text, double size, int rgb, HudFont font = HudFont.Title, int align = -1,
            double alpha = 1, bool middle = false)
        {
            if (!string.IsNullOrEmpty(text) && alpha > 0)
                Texts.Add(new HudText
                {
                    X = x,
                    Y = y,
                    Text = text,
                    Size = size,
                    Rgb = rgb,
                    Font = font,
                    Align = align,
                    Alpha = alpha * _dim,
                    Middle = middle
                });
        }

        /// <summary>Một dòng chữ trên nền tối vừa khít.</summary>
        public void Label(double x, double y, string text, double size, int rgb, HudFont font = HudFont.Body)
        {
            Rect(x, y, Meter.Width(text, font, size) + 16, size + 9, 0x0a0c18, .78);
            Text(x + 8, y + 3, text, size, rgb, font);
        }

        public void Bar(double x, double y, double w, double h, double share, int rgb) =>
            Rect(x, y, w * Math.Max(0, Math.Min(1, share)), h, rgb);
    }
}
