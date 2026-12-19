using Battle.Bosses;
using Battle.Ecs;
using Battle.Elements;
using Battle.Embody;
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

        /// <summary>Phím lái bốn chi. Hai bàn tay và nút nắm còn dùng thêm chuột, xem <see cref="ReadLimbs"/>.</summary>
        static readonly (GameKey key, BodyKey act)[] LimbKeys =
        {
            (GameKey.Left, BodyKey.Left), (GameKey.Right, BodyKey.Right), (GameKey.Jump, BodyKey.Up), (GameKey.Down, BodyKey.Down),
            (GameKey.Lock, BodyKey.Lock), (GameKey.FrontKick, BodyKey.FrontKick), (GameKey.BackKick, BodyKey.BackKick),
            (GameKey.FrontFoot, BodyKey.FrontFoot), (GameKey.BackFoot, BodyKey.BackFoot), (GameKey.Stance, BodyKey.Mode)
        };

        readonly BattleGame _game;
        readonly BattleView _view;
        readonly Stage _stage;
        readonly IDevices _devices;
        readonly ForgePanel _forge;
        readonly HandCommands _commands;
        readonly ElementsWorld _elements;
        readonly BossWorld _bosses;
        readonly EmbodyWorld _bodies;
        readonly ControlLatch _limbs = new ControlLatch();

        bool _left, _right, _up, _down, _jump, _melee, _mobility, _primary, _secondary, _meleeHeld, _mobilityHeld;
        int _swap = -1, _radius = 11;
        HandMode _stance;
        int _painting, _lastX, _lastY;                                  // Sandbox: 0 = không tô, 1 = tô, 2 = xoá
        byte[] _quickSave;

        public bool FastMana;
        /// <summary>Trang hướng dẫn đang mở; 0 = đóng.</summary>
        public int HelpPage { get; private set; }
        public int ToolIndex;

        public PlayerController(BattleGame game, BattleView view, Stage stage, IDevices devices, ForgePanel forge)
        {
            _game = game;
            _view = view;
            _stage = stage;
            _devices = devices;
            _forge = forge;
            _commands = game.Engine.World.Resource<HandCommands>();
            _elements = game.Engine.World.Resource<ElementsWorld>();
            _bosses = game.Engine.World.Resource<BossWorld>();
            _bodies = game.Engine.World.Resource<EmbodyWorld>();
        }

        /// <summary>
        /// Võ sĩ có thân giải phẫu: người chơi lái từng tay chân. Tắt thì mọi người là hộp thân 9 × 18 và hai nút chuột luôn là
        /// phép.
        /// </summary>
        public bool RealBodies
        {
            get => _bodies.Mode != AttachMode.Nobody;
            set
            {
                ReleaseAll();
                _bodies.Mode = value ? AttachMode.Everyone : AttachMode.Nobody;
            }
        }

        /// <summary>
        /// Trang 1: chiêu của hệ, boss hay sandbox. Người chơi đang lái một võ sĩ có thân thì thêm trang 2: cách lái thân thật, và trang 3:
        /// vũ khí.
        /// </summary>
        public int HelpPages => RealBodies && (Setup.Mode == MatchMode.Duel || Setup.Mode == MatchMode.Boss && !Setup.PilotBoss) ? 3 : 1;
        MatchSetup Setup => _game.Match.Setup;

        /// <summary>Lật trang hướng dẫn; qua trang cuối thì đóng lại.</summary>
        public void TurnHelp(int step) => HelpPage = (HelpPage + step + HelpPages + 1) % (HelpPages + 1);

        // ---------------------------------------------------------------- mỗi khung hình
        public void ReadDevices()
        {
            _view.PointerInside = _stage.ToWorld(_devices.Pointer, out double x, out double y) && !_forge.Covers(x, y);
            _view.PointerX = x;
            _view.PointerY = y;

            if (_devices.Pressed(GameKey.Help)) TurnHelp(1);
            if (HelpPage > HelpPages) HelpPage = HelpPages;             // vừa đổi chế độ hay tắt thân thật
            if (_devices.Pressed(GameKey.Forge)) _forge.Toggle();
            if (_devices.Pressed(GameKey.Layer)) _view.NextLayer();
            if (_devices.Pressed(GameKey.QuickSave)) _quickSave = _game.Engine.Save();
            if (_devices.Pressed(GameKey.QuickLoad) && _quickSave != null)
            {
                _game.Engine.Load(_quickSave);
                _primary = _secondary = true;                           // nút đang giữ lúc lưu mà giờ không giữ thì nhả ngay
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

            Entity me = _game.Match.Player;
            int wheel = _view.PointerInside ? (int)_devices.Wheel : 0;
            if (RealBodies && !me.IsNone)
            {
                ReadLimbs(me, x, y, wheel);
                return;
            }
            int turn = (_devices.Pressed(GameKey.Bigger) ? 2 : 0) - (_devices.Pressed(GameKey.Smaller) ? 2 : 0) + wheel;
            _radius = Mathf.Clamp(_radius + turn, MinRadius, MaxRadius);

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

        /// <summary>
        /// Có thân giải phẫu: client chỉ gom phím chuột, còn mỗi cú bấm là tay thật hay phép thì module Embody quyết. Cỡ vùng tay
        /// và thế tay nằm trong trận đấu; đọc lại đây để ván sau giữ nguyên.
        /// </summary>
        void ReadLimbs(Entity me, double x, double y, int wheel)
        {
            _primary = _secondary = false;
            if (_bodies.Shares.Has(me))
            {
                ref HandShare s = ref _bodies.Shares.Get(me);
                _radius = (int)s.Radius;
                _stance = s.Mode;
            }
            double now = Time.unscaledTimeAsDouble;
            bool inside = _view.PointerInside;
            foreach ((GameKey key, BodyKey act) k in LimbKeys) _limbs.Feed(k.act, _devices.Pressed(k.key), _devices.Held(k.key), now);
            _limbs.Feed(BodyKey.FrontHand, inside && _devices.MouseDown(0), _devices.MouseHeld(0), now);
            _limbs.Feed(BodyKey.BackHand, inside && _devices.MouseDown(1), _devices.MouseHeld(1), now);
            _limbs.Feed(BodyKey.Grab, _devices.Pressed(GameKey.Grab) || inside && _devices.MouseDown(2),
                _devices.Held(GameKey.Grab) || _devices.MouseHeld(2), now);
            _limbs.AimX = x;
            _limbs.AimY = y;
            _limbs.AimInside = inside;
            _limbs.Turn(wheel);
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
            WriteLimbs(me);
        }

        void WriteLimbs(Entity me)
        {
            if (!RealBodies)
            {
                _bodies.Controls.Remove(me);
                return;
            }
            if (!_bodies.Controls.Has(me))                              // ván mới: nút đang giữ sẵn không tính là vừa bấm
            {
                _bodies.Controls.Add(me, default);
                _limbs.Resync();
            }
            if (!_bodies.Shares.Has(me)) _bodies.Shares.Add(me, new HandShare { Radius = _radius, Mode = _stance });
            _bodies.Controls.Get(me) = _limbs.Sample();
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
            _limbs.LiftAll();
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
