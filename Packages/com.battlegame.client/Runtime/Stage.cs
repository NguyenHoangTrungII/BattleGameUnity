using System;
using Battle.Matter;
using Battle.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Battle.Client
{
    /// <summary>
    /// Khung hình: một uGUI Canvas chứa tấm ảnh trận đấu 960×512, lớp HUD đè lên trên và dải menu 28 px ở dưới (tổng 960×540, vừa
    /// khít 1080p ở cỡ ×2). Đổi toạ độ chuột trên màn hình sang toạ độ pixel của thế giới.
    /// </summary>
    sealed class Stage : IDisposable
    {
        public const int MenuHeight = 28;
        public const int Width = BattleView.Width, Height = BattleView.Height + MenuHeight;

        public readonly RectTransform HudLayer, MenuLayer, PanelLayer, HelpLayer;
        readonly UnityEngine.Canvas _canvas;
        readonly CanvasScaler _scaler;
        readonly RectTransform _world;
        readonly Texture2D _texture;
        Vector2Int _screen;

        public Stage(Transform owner, BattleView view, IDevices devices)
        {
            var root = new GameObject("Battle UI", typeof(UnityEngine.Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(owner, false);
            _canvas = root.GetComponent<UnityEngine.Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _scaler = root.GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

            RectTransform back = Ui.Box(root.transform, "Nền", 0x05060d, 1);    // phần thừa quanh khung hình
            Ui.Stretch(back);
            RectTransform frame = Ui.Node(root.transform, "Khung 960×540");
            frame.sizeDelta = new Vector2(Width, Height);

            _texture = new Texture2D(BattleView.Width, BattleView.Height, TextureFormat.RGBA32, false)
            {
                name = "Battle Canvas",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            _world = Ui.Node(frame, "Trận đấu");
            Ui.Place(_world, 0, 0, BattleView.Width, BattleView.Height);
            var image = _world.gameObject.AddComponent<RawImage>();
            image.texture = _texture;
            image.uvRect = new UnityEngine.Rect(0, 1, 1, -1);    // engine ghi hàng trên trước, texture của Unity bắt đầu từ hàng dưới
            image.raycastTarget = false;

            HudLayer = Ui.Node(frame, "HUD");
            Ui.Place(HudLayer, 0, 0, BattleView.Width, BattleView.Height);
            HudLayer.gameObject.AddComponent<UnityEngine.Canvas>();     // canvas riêng: HUD đổi mỗi khung không bắt menu dựng lại
            MenuLayer = Ui.Node(frame, "Menu");
            Ui.Place(MenuLayer, 0, BattleView.Height, Width, MenuHeight);
            PanelLayer = Ui.Node(frame, "Bảng");
            Ui.Place(PanelLayer, 0, 0, BattleView.Width, BattleView.Height);
            HelpLayer = Ui.Node(frame, "Hướng dẫn");
            Ui.Place(HelpLayer, 0, 0, BattleView.Width, BattleView.Height);

            if (EventSystem.current == null && UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem));
                events.transform.SetParent(owner, false);
                devices.AddUiModule(events);
            }
            // không có camera nào thì Unity hiện dòng "No cameras rendering"
            if (Camera.main == null && UnityEngine.Object.FindAnyObjectByType<Camera>() == null)
            {
                var camera = new GameObject("Camera nền", typeof(Camera)).GetComponent<Camera>();
                camera.transform.SetParent(owner, false);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.cullingMask = 0;
                camera.orthographic = true;
            }
            Layout();
        }

        /// <summary>Chọn cỡ phóng to: ưu tiên bội của nửa pixel để hình sắc, lệch quá nhiều thì phóng vừa khít.</summary>
        public void Layout()
        {
            var now = new Vector2Int(Screen.width, Screen.height);
            if (now == _screen || now.x <= 0 || now.y <= 0) return;
            _screen = now;
            float fit = Mathf.Min(now.x / (float)Width, now.y / (float)Height);
            float sharp = Mathf.Floor(fit * 2) / 2;
            bool crisp = sharp >= 1 && sharp >= fit * .85f;
            _scaler.scaleFactor = crisp ? sharp : fit;
            _texture.filterMode = crisp ? FilterMode.Point : FilterMode.Bilinear;
        }

        public void Show(View.Canvas canvas)
        {
            _texture.SetPixelData(canvas.Pixels, 0);
            _texture.Apply(false);
        }

        /// <summary>Chuột đang ở ô nào của thế giới; false nếu ngoài tấm ảnh trận đấu (đang ở menu hoặc ngoài khung).</summary>
        public bool ToWorld(Vector2 screenPoint, out double x, out double y)
        {
            x = y = 0;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_world, screenPoint, null, out Vector2 local)) return false;
            UnityEngine.Rect r = _world.rect;
            double u = (local.x - r.xMin) / r.width;
            double v = (r.yMax - local.y) / r.height;
            x = Math.Max(0, Math.Min(GridSpec.GW - .001, u * GridSpec.GW));
            y = Math.Max(0, Math.Min(GridSpec.GH - .001, v * GridSpec.GH));
            return u >= 0 && u < 1 && v >= 0 && v < 1;
        }

        public void Dispose()
        {
            if (_texture != null) UnityEngine.Object.Destroy(_texture);
        }
    }

    /// <summary>Vài hàm dựng uGUI bằng mã. Toạ độ tính từ góc trên-trái như phần vẽ của engine.</summary>
    static class Ui
    {
        public static Color Rgb(int rgb, double alpha = 1) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)(alpha * 255 + .5));

        public static RectTransform Node(Transform parent, string name)
        {
            var t = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent, false);
            return t;
        }

        public static RectTransform Box(Transform parent, string name, int rgb, double alpha)
        {
            RectTransform t = Node(parent, name);
            var image = t.gameObject.AddComponent<Image>();
            image.color = Rgb(rgb, alpha);
            image.raycastTarget = false;
            return t;
        }

        public static Text Label(Transform parent, string name, Font font, int size, TextAnchor align, int rgb)
        {
            RectTransform t = Node(parent, name);
            var text = t.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = align;
            text.color = Rgb(rgb);
            text.raycastTarget = false;
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        public static void Stretch(RectTransform t)
        {
            t.anchorMin = Vector2.zero;
            t.anchorMax = Vector2.one;
            t.offsetMin = t.offsetMax = Vector2.zero;
        }

        public static void Place(RectTransform t, float x, float y, float w, float h)
        {
            t.anchorMin = t.anchorMax = t.pivot = new Vector2(0, 1);
            t.anchoredPosition = new Vector2(x, -y);
            t.sizeDelta = new Vector2(w, h);
        }
    }
}
