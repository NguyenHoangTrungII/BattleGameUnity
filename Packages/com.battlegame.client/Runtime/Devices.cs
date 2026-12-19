using UnityEngine;
#if BATTLE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
#endif

namespace Battle.Client
{
    /// <summary>Các phím game dùng, không phụ thuộc hệ thống input nào.</summary>
    public enum GameKey
    {
        Left, Right, Jump, Down, Melee, Mobility, Smaller, Bigger, Restart, Layer, Pause, Step,
        BackKick, FrontKick, BackFoot, FrontFoot, Grab, Lock, Stance,
        BrushSmaller, BrushBigger, Help, Forge, QuickSave, QuickLoad,
        Digit1, Digit2, Digit3, Digit4, Digit5, Digit6, Digit7, Digit8, Digit9, Digit0
    }

    /// <summary>Chuột và phím. Muốn thêm tay cầm hay cảm ứng: viết một lớp nữa, phần còn lại không đổi.</summary>
    public interface IDevices
    {
        Vector2 Pointer { get; }
        /// <summary>Số nấc lăn chuột trong khung này (dương = lên).</summary>
        float Wheel { get; }
        bool Held(GameKey b);
        bool Pressed(GameKey b);
        /// <summary>0 = trái, 1 = phải, 2 = giữa.</summary>
        bool MouseDown(int button);
        bool MouseUp(int button);
        bool MouseHeld(int button);
        /// <summary>Gắn bộ nhận chuột cho các nút uGUI, đúng với hệ input đang dùng.</summary>
        void AddUiModule(GameObject eventSystem);
    }

    /// <summary>
    /// Chọn hệ input theo Project Settings ▸ Player ▸ Active Input Handling: bản mới (Input System) nếu đang bật, không thì bản cũ.
    /// </summary>
    static class Devices
    {
        public static IDevices Create()
        {
#if BATTLE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            return new InputSystemDevices();
#elif ENABLE_LEGACY_INPUT_MANAGER
            return new LegacyDevices();
#else
            Debug.LogError("Chưa có hệ input nào chạy được. Cài package 'Input System' trong Package Manager, "
                + "hoặc đổi Project Settings ▸ Player ▸ Active Input Handling sang 'Both'.");
            return new NoDevices();
#endif
        }
    }

#if BATTLE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
    sealed class InputSystemDevices : IDevices
    {
        readonly Key[][] _keys;

        public InputSystemDevices()
        {
            _keys = new Key[System.Enum.GetValues(typeof(GameKey)).Length][];
            for (int k = 0; k < _keys.Length; k++) _keys[k] = KeysOf((GameKey)k);
        }

        static Key[] KeysOf(GameKey b)
        {
            switch (b)
            {
                case GameKey.Left: return new[] { Key.A, Key.LeftArrow };
                case GameKey.Right: return new[] { Key.D, Key.RightArrow };
                case GameKey.Jump: return new[] { Key.W, Key.Space, Key.UpArrow };
                case GameKey.Down: return new[] { Key.S, Key.DownArrow };
                case GameKey.Melee: return new[] { Key.F };
                case GameKey.Mobility: return new[] { Key.LeftShift, Key.RightShift };
                case GameKey.Smaller: return new[] { Key.Q };
                case GameKey.Bigger: return new[] { Key.E };
                case GameKey.BackKick: return new[] { Key.Q };
                case GameKey.FrontKick: return new[] { Key.E };
                case GameKey.BackFoot: return new[] { Key.Z };
                case GameKey.FrontFoot: return new[] { Key.C };
                case GameKey.Grab: return new[] { Key.G };
                case GameKey.Lock: return new[] { Key.X };
                case GameKey.Stance: return new[] { Key.Tab };
                case GameKey.Restart: return new[] { Key.R, Key.Enter };
                case GameKey.Layer: return new[] { Key.V };
                case GameKey.Pause: return new[] { Key.P };
                case GameKey.Step: return new[] { Key.N };
                case GameKey.BrushSmaller: return new[] { Key.LeftBracket };
                case GameKey.BrushBigger: return new[] { Key.RightBracket };
                case GameKey.Help: return new[] { Key.F1, Key.H };
                case GameKey.Forge: return new[] { Key.B };
                case GameKey.QuickSave: return new[] { Key.F5 };
                case GameKey.QuickLoad: return new[] { Key.F9 };
                default: return new[] { Key.Digit1 + (b - GameKey.Digit1) };    // Digit1…Digit9, Digit0 nằm liền nhau
            }
        }

        public Vector2 Pointer => Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(-1, -1);

        public float Wheel
        {
            get
            {
                if (Mouse.current == null) return 0;
                float y = Mouse.current.scroll.ReadValue().y;
                return y > 0 ? 1 : y < 0 ? -1 : 0;
            }
        }

        public bool Held(GameKey b)
        {
            if (Keyboard.current == null) return false;
            foreach (Key k in _keys[(int)b])
                if (Keyboard.current[k].isPressed) return true;
            return false;
        }

        public bool Pressed(GameKey b)
        {
            if (Keyboard.current == null) return false;
            foreach (Key k in _keys[(int)b])
                if (Keyboard.current[k].wasPressedThisFrame) return true;
            return false;
        }

        static ButtonControl Button(int button) =>
            button == 0 ? Mouse.current.leftButton : button == 1 ? Mouse.current.rightButton : Mouse.current.middleButton;
        public bool MouseDown(int button) => Mouse.current != null && Button(button).wasPressedThisFrame;
        public bool MouseUp(int button) => Mouse.current != null && Button(button).wasReleasedThisFrame;
        public bool MouseHeld(int button) => Mouse.current != null && Button(button).isPressed;
        public void AddUiModule(GameObject eventSystem) => eventSystem.AddComponent<InputSystemUIInputModule>();
    }
#elif ENABLE_LEGACY_INPUT_MANAGER
    sealed class LegacyDevices : IDevices
    {
        readonly KeyCode[][] _keys;

        public LegacyDevices()
        {
            _keys = new KeyCode[System.Enum.GetValues(typeof(GameKey)).Length][];
            for (int k = 0; k < _keys.Length; k++) _keys[k] = KeysOf((GameKey)k);
        }

        static KeyCode[] KeysOf(GameKey b)
        {
            switch (b)
            {
                case GameKey.Left: return new[] { KeyCode.A, KeyCode.LeftArrow };
                case GameKey.Right: return new[] { KeyCode.D, KeyCode.RightArrow };
                case GameKey.Jump: return new[] { KeyCode.W, KeyCode.Space, KeyCode.UpArrow };
                case GameKey.Down: return new[] { KeyCode.S, KeyCode.DownArrow };
                case GameKey.Melee: return new[] { KeyCode.F };
                case GameKey.Mobility: return new[] { KeyCode.LeftShift, KeyCode.RightShift };
                case GameKey.Smaller: return new[] { KeyCode.Q };
                case GameKey.Bigger: return new[] { KeyCode.E };
                case GameKey.BackKick: return new[] { KeyCode.Q };
                case GameKey.FrontKick: return new[] { KeyCode.E };
                case GameKey.BackFoot: return new[] { KeyCode.Z };
                case GameKey.FrontFoot: return new[] { KeyCode.C };
                case GameKey.Grab: return new[] { KeyCode.G };
                case GameKey.Lock: return new[] { KeyCode.X };
                case GameKey.Stance: return new[] { KeyCode.Tab };
                case GameKey.Restart: return new[] { KeyCode.R, KeyCode.Return };
                case GameKey.Layer: return new[] { KeyCode.V };
                case GameKey.Pause: return new[] { KeyCode.P };
                case GameKey.Step: return new[] { KeyCode.N };
                case GameKey.BrushSmaller: return new[] { KeyCode.LeftBracket };
                case GameKey.BrushBigger: return new[] { KeyCode.RightBracket };
                case GameKey.Help: return new[] { KeyCode.F1, KeyCode.H };
                case GameKey.Forge: return new[] { KeyCode.B };
                case GameKey.QuickSave: return new[] { KeyCode.F5 };
                case GameKey.QuickLoad: return new[] { KeyCode.F9 };
                case GameKey.Digit0: return new[] { KeyCode.Alpha0 };
                default: return new[] { KeyCode.Alpha1 + (b - GameKey.Digit1) };
            }
        }

        public Vector2 Pointer => Input.mousePosition;
        public float Wheel => Input.mouseScrollDelta.y > 0 ? 1 : Input.mouseScrollDelta.y < 0 ? -1 : 0;

        public bool Held(GameKey b)
        {
            foreach (KeyCode k in _keys[(int)b])
                if (Input.GetKey(k)) return true;
            return false;
        }

        public bool Pressed(GameKey b)
        {
            foreach (KeyCode k in _keys[(int)b])
                if (Input.GetKeyDown(k)) return true;
            return false;
        }

        public bool MouseDown(int button) => Input.GetMouseButtonDown(button);
        public bool MouseUp(int button) => Input.GetMouseButtonUp(button);
        public bool MouseHeld(int button) => Input.GetMouseButton(button);
        public void AddUiModule(GameObject eventSystem) => eventSystem.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
    }
#else
    sealed class NoDevices : IDevices
    {
        public Vector2 Pointer => new Vector2(-1, -1);
        public float Wheel => 0;
        public bool Held(GameKey b) => false;
        public bool Pressed(GameKey b) => false;
        public bool MouseDown(int button) => false;
        public bool MouseUp(int button) => false;
        public bool MouseHeld(int button) => false;
        public void AddUiModule(GameObject eventSystem) { }
    }
#endif
}
