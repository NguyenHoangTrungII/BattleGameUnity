using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Elements;
using Battle.Embody;
using Battle.Game;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;

namespace Battle.Tests
{
    /// <summary>
    /// Bàn thử thân thật trong trận: một sân đất phẳng (mặt đất ở hàng 222), một người chơi có thân, và bộ chuột phím ảo đi qua
    /// đúng lớp gom phím mà client Unity dùng.
    /// </summary>
    sealed class BodyRig
    {
        public const int Floor = 222;
        static GameContent _content;
        public static GameContent Content => _content = _content ?? TestKit.LoadGame();

        public readonly Engine Engine;
        public readonly MatterWorld Matter;
        public readonly ActorWorld Actors;
        public readonly ElementsWorld Elements;
        public readonly EmbodyWorld Bodies;
        public readonly Match Match;
        public readonly ControlLatch Keys = new ControlLatch();
        /// <summary>Đòn của kit cho khung tới: tự tắt sau một khung.</summary>
        public bool Melee, Mobility;
        /// <summary>Đổi sang nhân vật thứ mấy ở khung tới.</summary>
        public int SwapTo = -1;
        public int Frame;

        /// <param name="build">Xây thêm vào sân trước khi mọi thứ bắt đầu chạy.</param>
        public BodyRig(string character = "thach", double x = 150, Action<MatterWorld> build = null, int seed = 7)
        {
            Engine = TestKit.NewFullGame(seed, Content);
            World w = Engine.World;
            Matter = w.Resource<MatterWorld>();
            Actors = w.Resource<ActorWorld>();
            Elements = w.Resource<ElementsWorld>();
            Bodies = w.Resource<EmbodyWorld>();
            Match = w.Resource<Match>();
            Match.Setup.Mode = MatchMode.Sandbox;
            Match.Setup.Scene = "empty";
            Match.Setup.Player = character;
            Match.Start();
            build?.Invoke(Matter);
            Match.PlacePlayer(x);
            Bodies.Controls.Add(Me, default);
            Bodies.Attach(Me);
            Aim(x + 20, 205);
        }

        /// <summary>Nạp một bản lưu thì mọi thực thể được cấp số mới, nên luôn hỏi trận đấu xem ai là người chơi.</summary>
        public Entity Me => Match.Player;
        public LivingBody Body => Bodies.Embodied.Get(Me).Body;
        public HandShare Share => Bodies.Shares.Get(Me);
        public Hand Hand => Elements.HandPool.Get(Me);
        public ref Body Box => ref Actors.Bodies.Get(Me);

        /// <summary>Thêm một bia tập không chết được, quay mặt về người chơi.</summary>
        public Entity Dummy(double x)
        {
            Entity d = Actors.Spawn(Actors.Model.Character("bia"), x, -1, 1, 1, immortal: true);
            Match.StandOnGround(d);
            return d;
        }

        public void Aim(double x, double y)
        {
            Keys.AimX = x;
            Keys.AimY = y;
            Keys.AimInside = true;
        }

        public void Press(BodyKey k) => Keys.Press(k, Frame / 60.0);
        public void Lift(BodyKey k) => Keys.Lift(k);

        public void Tap(BodyKey k)
        {
            Press(k);
            Step();
            Lift(k);
            Step();
        }

        public void Step(int frames = 1)
        {
            for (int n = 0; n < frames; n++)
            {
                BodyControls c = Keys.Sample();
                Elements.Inputs.Get(Me) = new PlayerInput
                {
                    PointerX = Keys.AimX,
                    PointerY = Keys.AimY,
                    Radius = 11,
                    Left = c.Is(BodyKey.Left),
                    Right = c.Is(BodyKey.Right),
                    Up = c.Is(BodyKey.Up),
                    Jump = (c.Pressed & BodyKey.Up) != 0,
                    Melee = Melee,
                    Mobility = Mobility,
                    SwapTo = SwapTo,
                    FastMana = true
                };
                Melee = Mobility = false;
                SwapTo = -1;
                Bodies.Controls.Get(Me) = c;
                TestKit.Run(Engine, 1);
                Frame++;
            }
        }

        /// <summary>Cho thế giới chạy, mỗi khung gọi một việc trước.</summary>
        public void Step(int frames, Action<int> before)
        {
            for (int n = 0; n < frames; n++)
            {
                before(n);
                Step();
            }
        }

        /// <summary>Số ô chất này ở khắp nơi: lưới, khối rơi, hạt bay, và trong tay các cơ thể.</summary>
        public int Count(byte mat) => TestKit.Count(Matter, mat) + Bodies.HeldCells(mat);

        /// <summary>Kit của nhân vật đã nhận nút này bao nhiêu lần.</summary>
        public int Uses(KitStats.Control c) => Elements.Stats.Uses[(int)Actors.ElementOf(Me), (int)c];

        public bool Holds(Side side) => Body.Grasp[side]?.Obj != null && Body.Grasp[side].Mode != SlotMode.Reach;

        public Entity Throw(int x0, int y0, int x1, int y1, byte mat, double vx, double vy)
        {
            var cells = new List<int>();
            TestKit.Fill(Matter, x0, y0, x1, y1, mat);
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) cells.Add(y * GridSpec.GW + x);
            return Matter.Chunks.Make(cells, vx, vy);
        }

        /// <summary>Chém ngang khuỷu tay cho tới khi đứt.</summary>
        public void CutArm(Entity who, Side side)
        {
            LivingBody b = Bodies.Embodied.Get(who).Body;
            for (int k = 0; k < 12 && Bodies.Anatomy.ArmUsable(b, side); k++)
            {
                Joint j = b.Skeleton.Joints.Elbow[side];
                double px = Math.Cos(j.WorldAngle) * 5.5;
                double py = Math.Sin(j.WorldAngle) * 5.5;               // vuông góc với cẳng tay
                Bodies.Anatomy.Slash(b, new Slash
                {
                    X0 = j.Wx - px,
                    Y0 = j.Wy - py,
                    X1 = j.Wx + px,
                    Y1 = j.Wy + py,
                    Force = 920,
                    Layer = side == Side.Front ? DepthLayer.Front : DepthLayer.Back
                });
            }
        }
    }
}
