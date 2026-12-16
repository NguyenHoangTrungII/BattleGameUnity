using Battle.Bosses;
using Battle.Ecs;
using Battle.Elements;
using Battle.Model;
using Battle.Modes;
using Battle.View;
using UnityEngine;

namespace Battle.Client
{
    /// <summary>
    /// Chuột và phím → lệnh cho engine. Đọc thiết bị mỗi khung HÌNH, ghi vào engine ngay trước mỗi khung MÔ PHỎNG: cú bấm rơi vào
    /// lúc khựng hình vẫn được giữ tới khung kế tiếp, không mất.
    /// </summary>
    sealed class PlayerController
    {
        const int MinRadius = 6, MaxRadius = 20;
        readonly BattleGame _game;
        readonly BattleView _view;
        readonly Stage _stage;
        readonly IDevices _devices;
        readonly HandCommands _commands;
        readonly ElementsWorld _elements;
        readonly BossWorld _bosses;

        bool _left, _right, _up, _down, _jump, _melee, _mobility, _primary, _secondary, _meleeHeld, _mobilityHeld;
        int _swap = -1, _radius = 11;
        int _painting, _lastX, _lastY;                                  // Sandbox: 0 = không tô, 1 = tô, 2 = xoá
        byte[] _quickSave;

        public bool FastMana;
        public bool HelpOpen;
        public int ToolIndex;

        public PlayerController(BattleGame game, BattleView view, Stage stage, IDevices devices)
        {
            _game = game;
            _view = view;
            _stage = stage;
            _devices = devices;
            _commands = game.Engine.World.Resource<HandCommands>();
            _elements = game.Engine.World.Resource<ElementsWorld>();
            _bosses = game.Engine.World.Resource<BossWorld>();
        }

        // ---------------------------------------------------------------- mỗi khung hình
        public void ReadDevices()
        {
            _view.PointerInside = _stage.ToWorld(_devices.Pointer, out double x, out double y);
            _view.PointerX = x;
            _view.PointerY = y;

            if (_devices.Pressed(GameKey.Help)) HelpOpen = !HelpOpen;
            if (_devices.Pressed(GameKey.Layer)) _view.NextLayer();
            if (_devices.Pressed(GameKey.QuickSave)) _quickSave = _game.Engine.Save();
            if (_devices.Pressed(GameKey.QuickLoad) && _quickSave != null)
            {
                _game.Engine.Load(_quickSave);
                _radius = 11;
            }

            if (_game.Match.Setup.Mode == MatchMode.Sandbox)
            {
                ReadSandbox();
                return;
            }
            _view.Tool = null;
            if (_devices.Pressed(GameKey.Restart)) _game.Restart();
            if (_devices.Pressed(GameKey.Pause)) _game.Loop.Paused = !_game.Loop.Paused;
            if (_game.Match.Setup.Mode != MatchMode.BotArena) ReadFighter(x, y);
        }

        void ReadFighter(double x, double y)
        {
            _left = _devices.Held(GameKey.Left);
            _right = _devices.Held(GameKey.Right);
            _up = _devices.Held(GameKey.Jump);
            _down = _devices.Held(GameKey.Down);
            _meleeHeld = _devices.Held(GameKey.Melee);
            _mobilityHeld = _devices.Held(GameKey.Mobility);
            _jump |= _devices.Pressed(GameKey.Jump);
            _melee |= _devices.Pressed(GameKey.Melee);
            _mobility |= _devices.Pressed(GameKey.Mobility);
            for (int k = 0; k < 5; k++)
                if (_devices.Pressed(GameKey.Digit1 + k)) SwapTo(k);

            int turn = (_devices.Pressed(GameKey.Bigger) ? 2 : 0) - (_devices.Pressed(GameKey.Smaller) ? 2 : 0)
                + (_view.PointerInside ? (int)_devices.Wheel : 0);
            _radius = Mathf.Clamp(_radius + turn, MinRadius, MaxRadius);

            Entity me = _game.Match.Player;
            if (me.IsNone)                                              // đang lái boss: nút giữ ghi thẳng vào BossPilot
            {
                _primary = _devices.MouseHeld(0) && (_primary || _view.PointerInside);
                _secondary = _devices.MouseHeld(1) && (_secondary || _view.PointerInside);
                return;
            }
            if (_devices.MouseDown(0) && _view.PointerInside)
            {
                _primary = true;
                _commands.Add(me, HandButton.Primary, true, x, y);
            }
            if (_devices.MouseDown(1) && _view.PointerInside)
            {
                _secondary = true;
                _commands.Add(me, HandButton.Secondary, true, x, y);
            }
            if (_primary && !_devices.MouseHeld(0))
            {
                _primary = false;
                _commands.Add(me, HandButton.Primary, false, x, y);
            }
            if (_secondary && !_devices.MouseHeld(1))
            {
                _secondary = false;
                _commands.Add(me, HandButton.Secondary, false, x, y);
            }
        }

        /// <summary>Đổi nhân vật ngay trong trận (phím 1–5 hoặc menu). Ván sau cũng dùng nhân vật này.</summary>
        public void SwapTo(int character)
        {
            CharacterDef[] all = _game.Model.Characters;
            if (character < 0 || character >= all.Length || all[character].Hidden) return;
            _game.Match.Setup.Player = all[character].Key;
            if (_game.Match.Player.IsNone) _game.Restart(); else _swap = character;    // lái boss: đổi bot đối thủ thì vào ván mới
        }

        // ---------------------------------------------------------------- ngay trước mỗi khung mô phỏng
        public void WriteInput()
        {
            Entity me = _game.Match.Player;
            if (_bosses.Pilots.Count > 0) WritePilot(_bosses.Pilots[0]);
            if (me.IsNone || !_elements.Inputs.Has(me)) return;
            _elements.Inputs.Get(me) = new PlayerInput
            {
                PointerX = _view.PointerX,
                PointerY = _view.PointerY,
                Radius = _radius,
                Left = _left,
                Right = _right,
                Up = _up,
                Jump = _jump,
                Melee = _melee,
                Mobility = _mobility,
                SwapTo = _swap,
                FastMana = FastMana
            };
            _jump = _melee = _mobility = false;                         // một cú bấm = đúng một khung
            _swap = -1;
        }

        void WritePilot(Entity boss)
        {
            ref BossPilot p = ref _bosses.Pilots.Get(boss);
            p.DirX = (_right ? 1 : 0) - (_left ? 1 : 0);
            p.DirY = (_down ? 1 : 0) - (_up ? 1 : 0);
            p.AimX = _view.PointerX;
            p.AimY = _view.PointerY;
            p.Radius = _radius;
            p.Primary = _primary;
            p.Secondary = _secondary;
            p.Melee = _meleeHeld || _melee;                             // bấm rồi nhả giữa hai khung vẫn tính là giữ một khung
            p.Mobility = _mobilityHeld || _mobility;
            _jump = _melee = _mobility = false;
        }

        /// <summary>Cửa sổ mất tiêu điểm: nhả mọi nút, kẻo nhân vật giữ chuột mãi.</summary>
        public void ReleaseAll()
        {
            Entity me = _game.Match.Player;
            if (_primary && !me.IsNone) _commands.Add(me, HandButton.Primary, false, _view.PointerX, _view.PointerY);
            if (_secondary && !me.IsNone) _commands.Add(me, HandButton.Secondary, false, _view.PointerX, _view.PointerY);
            _primary = _secondary = _left = _right = _up = _down = _meleeHeld = _mobilityHeld = false;
            _painting = 0;
        }

        // ---------------------------------------------------------------- Sandbox
        void ReadSandbox()
        {
            Sandbox sandbox = _game.Match.Sandbox;
            for (int k = 0; k < 10; k++)
                if (_devices.Pressed(GameKey.Digit1 + k) && k < sandbox.Tools.Length) ToolIndex = k;
            if (_devices.Pressed(GameKey.BrushSmaller)) _view.Brush = Mathf.Max(1, _view.Brush - 1);
            if (_devices.Pressed(GameKey.BrushBigger)) _view.Brush = Mathf.Min(24, _view.Brush + 1);
            if (_view.PointerInside) _view.Brush = Mathf.Clamp(_view.Brush + (int)_devices.Wheel, 1, 24);
            if (_devices.Pressed(GameKey.Restart)) _game.Restart();
            if (_devices.Pressed(GameKey.Pause) || _devices.Pressed(GameKey.Jump)) _game.Loop.Paused = !_game.Loop.Paused;
            if (_devices.Pressed(GameKey.Step))
            {
                _game.Loop.Paused = true;
                _game.Loop.Step();
            }

            SandboxTool tool = sandbox.Tools[Mathf.Clamp(ToolIndex, 0, sandbox.Tools.Length - 1)];
            int x = (int)_view.PointerX, y = (int)_view.PointerY;
            bool stamp = tool.Kind == SandboxToolKind.Weight || tool.Kind == SandboxToolKind.Dummy;    // những thứ đặt một lần mỗi cú bấm
            if (_view.PointerInside && _devices.MouseDown(1))
            {
                _painting = 2;
                _lastX = x;
                _lastY = y;
            }
            else if (_view.PointerInside && _devices.MouseDown(0))
            {
                _lastX = x;
                _lastY = y;
                if (stamp) sandbox.Queue(new BrushStroke { Tool = tool, X0 = x, Y0 = y, X1 = x, Y1 = y, Brush = _view.Brush });
                else _painting = 1;
            }
            if (!_devices.MouseHeld(0) && !_devices.MouseHeld(1)) _painting = 0;
            if (_painting != 0)
            {
                sandbox.Queue(new BrushStroke
                {
                    Tool = _painting == 2 ? sandbox.Eraser : tool,
                    X0 = _lastX,
                    Y0 = _lastY,
                    X1 = x,
                    Y1 = y,
                    Brush = _view.Brush
                });
                _lastX = x;                                             // giữ yên chuột vẫn rót tiếp
                _lastY = y;
            }
            if (_game.Loop.Paused) sandbox.Apply();

            _view.Tool = tool;
            _view.Erasing = _painting == 2;
        }
    }
}
