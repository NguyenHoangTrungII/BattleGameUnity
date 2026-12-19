using System;
using Battle.Anatomy;
using Battle.Model;
using Battle.Numerics;
using Battle.State;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>
    /// Module Cơ thể chạy MỘT MÌNH trên thế giới mẫu: đứng, đi, chạy, bị xô, mất chi, chết, lưu rồi nạp. Không có võ sĩ, kit hay
    /// game nào ở đây.
    /// </summary>
    public class AnatomyTests
    {
        const int Floor = 220;
        static BodyDef _def;
        static BodyDef Def => _def = _def ?? TestKit.LoadBody();

        static BodyLab NewLab(byte floor = Mat.Stone, int seed = 3)
        {
            var lab = new BodyLab(Def, seed);
            lab.Fill(0, Floor, BodyLab.W - 1, BodyLab.H - 1, floor);
            return lab;
        }

        static BodyInput Walk(int dir, bool sprint = false, bool jump = false)
        {
            BodyInput i = BodyInput.Idle;
            i.MoveDir = dir;
            i.Sprint = sprint;
            i.Jump = jump;
            return i;
        }

        /// <summary>Chạy một thân; ý điều khiển của từng khung lấy từ <paramref name="input"/>.</summary>
        static LivingBody Run(BodyLab lab, int frames, Func<int, LivingBody, BodyInput> input = null, double x = 240, int face = 1,
            string build = "thach")
        {
            LivingBody b = lab.Spawn(build, x, face);
            for (int k = 0; k < frames; k++) lab.Step(input == null ? BodyInput.Idle : input(k, b));
            return b;
        }

        static double Feet(LivingBody b) => b.Y + LivingBody.StandHeight;

        // ---------------------------------------------------------------- đứng và đi
        [Test]
        public void Stands_StillOnAFlatFloor()
        {
            foreach (BuildDef build in Def.Builds)
            {
                LivingBody b = Run(NewLab(), 600, null, 240, 1, build.Key);
                Assert.IsTrue(Math.Abs(Feet(b) - Floor) <= 2.5, build.Key + ": chân ở " + Feet(b));
                Assert.IsTrue(Math.Abs(b.X - 240) < 3, build.Key + " trôi tới " + b.X);
                Assert.AreEqual(Footing.Balanced, b.Locomotion.Footing, build.Key);
            }
        }

        [Test]
        public void Walks_AndMudIsSlowerThanStone()
        {
            double Go(byte floor) => Run(NewLab(floor), 150, (k, b) => Walk(k > 20 ? 1 : 0), 200).X - 200;
            double stone = Go(Mat.Stone), mud = Go(Mat.Mud);
            Assert.IsTrue(stone > 20, "đi hai giây trên đá mới được " + stone);
            Assert.IsTrue(mud < stone, "bùn " + mud + " mà đá " + stone);
        }

        /// <summary>Đứng, đi, chạy, phanh gấp, quay đầu: cả hai hướng đều không lảo đảo hay ngã.</summary>
        [Test]
        public void Gait_NeverStumblesByItself()
        {
            (string name, int frames, Func<int, BodyInput> input)[] plans =
            {
                ("đứng", 600, k => BodyInput.Idle),
                ("đi", 240, k => Walk(1)),
                ("chạy", 240, k => Walk(1, true)),
                ("phanh", 240, k => k < 110 ? Walk(1, true) : BodyInput.Idle),
                ("quay đầu", 240, k => k < 110 ? Walk(1, true) : Walk(-1))
            };
            foreach (int face in new[] { 1, -1 })
                foreach ((string name, int frames, Func<int, BodyInput> input) p in plans)
                    Run(NewLab(), p.frames, (k, b) => {
                        Assert.AreEqual(Footing.Balanced, b.Locomotion.Footing, p.name + " hướng " + face + " khung " + k);
                        BodyInput i = p.input(k);
                        i.MoveDir *= face;
                        if (i.MoveDir != 0) b.Face = i.MoveDir;
                        return i;
                    }, face > 0 ? 120 : 360, face);
        }

        [Test]
        public void Sprint_ClimbsAStaircase()
        {
            BodyLab lab = NewLab();
            for (int i = 0; i < 6; i++) lab.Fill(160 + i * 14, Floor - 3 * (i + 1), BodyLab.W - 1, Floor - 3 * i - 1, Mat.Stone);
            LivingBody b = Run(lab, 400, (k, me) => {
                Assert.IsTrue(!me.Down, "ngã ở khung " + k + ", x = " + me.X);
                return Walk(1, true);
            }, 120);
            Assert.IsTrue(b.X > 260 && Feet(b) < Floor - 15, "mới tới x = " + b.X + ", chân ở " + Feet(b));
        }

        // ---------------------------------------------------------------- thăng bằng
        static (int fell, int steps) Push(int face, double dv)
        {
            int fell = -1;
            BodyLab lab = NewLab();
            LivingBody b = Run(lab, 230, (k, me) => {
                if (k == 30) lab.World.Push(me, face * dv, -dv * .08, -Math.Min(9, dv * .04));
                if (k >= 30 && fell < 0 && me.Locomotion.Footing == Footing.Fallen) fell = k - 30;
                return BodyInput.Idle;
            }, 240, face);
            return (fell, b.Reflex.RecoverySteps);
        }

        /// <summary>Xô nhẹ thì bước cứu rồi đứng vững, xô mạnh thì ngã ngay; hai hướng như nhau.</summary>
        [Test]
        public void Push_IsGraded()
        {
            (int fell, int steps) soft = Push(1, 60);
            (int fell, int steps) hard = Push(1, 95);
            (int fell, int steps) mirror = Push(-1, 95);
            (int fell, int steps) flat = Push(1, 150);
            Assert.IsTrue(soft.fell < 0 && soft.steps >= 1, "xô 60: ngã " + soft.fell + ", " + soft.steps + " bước");
            Assert.IsTrue(hard.fell < 0 && hard.steps >= 2, "xô 95: ngã " + hard.fell + ", " + hard.steps + " bước");
            Assert.AreEqual(hard.steps, mirror.steps, "xô từ phía kia phải y như vậy");
            Assert.IsTrue(flat.fell >= 0 && flat.fell <= 3, "xô 150: ngã ở khung " + flat.fell);
        }

        [Test]
        public void Sprint_SurvivesNudgesAndJumps()
        {
            foreach (double dv in new[] { 20.0, 40 })
            {
                BodyLab lab = NewLab();
                Run(lab, 300, (k, b) => {
                    if (k == 90) lab.World.Push(b, dv, -dv * .08, -Math.Min(9, dv * .04));
                    Assert.IsTrue(b.Locomotion.Footing != Footing.Fallen, "đang chạy bị xô " + dv + " thì ngã ở khung " + k);
                    return Walk(1, true);
                }, 150);
            }
            Run(NewLab(), 300, (k, b) => {
                Assert.AreEqual(Footing.Balanced, b.Locomotion.Footing, "chạy và nhảy, khung " + k);
                return Walk(1, true, k % 50 == 7);
            }, 100);
        }

        /// <summary>Trọng tâm ra khỏi mép vực thì rơi, còn ở trong thì đứng yên.</summary>
        [Test]
        public void Edge_DecidesWhoFalls()
        {
            double Stand(double offset)
            {
                BodyLab lab = NewLab();
                lab.Fill(240, Floor, BodyLab.W - 1, Floor + 11, Mat.Empty);
                return Feet(Run(lab, 240, null, 240 + offset));
            }
            Assert.IsTrue(Stand(1.5) > Floor + 6, "vượt mép mà vẫn lơ lửng");
            Assert.IsTrue(Stand(-1) < Floor + 3, "chưa tới mép mà đã rơi");
        }

        // ---------------------------------------------------------------- vết thương, chi đứt, xác
        static readonly BodyInput Nothing = BodyInput.Idle;

        static void CutArm(BodyLab lab, LivingBody b)
        {
            Joint elbow = b.Skeleton.Joints.Elbow.Front;
            for (int k = 0; k < 12 && lab.World.ArmUsable(b, Side.Front); k++)
                lab.World.Slash(b, new Slash
                {
                    X0 = elbow.Wx - 5,
                    Y0 = elbow.Wy - .6,
                    X1 = elbow.Wx + 5,
                    Y1 = elbow.Wy + .6,
                    Force = 520,
                    Layer = DepthLayer.Front
                });
        }

        [Test]
        public void SeveredArm_FallsToTheFloorAndTheBodyLivesOn()
        {
            BodyLab lab = NewLab();
            LivingBody b = Run(lab, 30);
            double mass = b.Locomotion.MassKg;
            CutArm(lab, b);
            Assert.IsTrue(!lab.World.ArmUsable(b, Side.Front), "tay trước đứt rồi mà vẫn dùng được");
            Assert.IsTrue(lab.World.ArmUsable(b, Side.Back), "tay sau không việc gì");
            Assert.IsTrue(b.Alive && lab.World.Pieces.Count > 0, "phải có mảnh rời");
            for (int k = 0; k < 240; k++)
            {
                lab.Step(Nothing);
                lab.World.StepPieces(BodyLab.Dt);
            }
            Assert.IsTrue(b.Locomotion.MassKg < mass, "mất tay mà không nhẹ đi");
            foreach (RigidPiece r in lab.World.Pieces)
                if (!r.Dead)
                    Assert.IsTrue(r.Wy > Floor - 8 && r.Wy < Floor + 2 && Math.Abs(r.Vx) < 1 && Math.Abs(r.Vy) < 1,
                        "mảnh chưa nằm yên: y = " + r.Wy + ", v = " + r.Vx);
        }

        [Test]
        public void Kill_LeavesACorpseOnTheFloor()
        {
            BodyLab lab = NewLab();
            LivingBody b = Run(lab, 30);
            lab.World.Kill(b, 60, -40);
            Assert.IsTrue(!b.Alive && lab.World.Pieces.Count > 0, "chết mà không để lại xác");
            for (int k = 0; k < 300; k++)
            {
                lab.World.Frame++;
                lab.World.StepPieces(BodyLab.Dt);
            }
            foreach (RigidPiece r in lab.World.Pieces)
                if (!r.Dead) Assert.IsTrue(r.Wy < Floor + 3 && r.Wy > Floor - 14, "xác ở y = " + r.Wy);
        }

        /// <summary>Chém mãi cũng không chất thành đống mảnh vô hạn.</summary>
        [Test]
        public void Pieces_HaveALimit()
        {
            BodyLab lab = NewLab();
            var rng = new SimRandom(5);
            for (int n = 0; n < 24; n++)
            {
                LivingBody b = lab.Spawn("thach", 60 + n * 15);
                for (int k = 0; k < 30 && b.Alive; k++)
                {
                    double y = b.Y + rng.Next() * 17;
                    lab.World.Slash(b,
                        new Slash { X0 = b.X - 6, Y0 = y, X1 = b.X + 6, Y1 = y + rng.Next() * 2, Force = 900, Cleave = true });
                }
            }
            lab.World.Bodies.Clear();
            for (int k = 0; k < 60; k++)
            {
                lab.World.Frame++;
                lab.World.StepPieces(BodyLab.Dt);
            }
            Assert.IsTrue(lab.World.Pieces.Count <= 64, lab.World.Pieces.Count + " mảnh");
        }

        // ---------------------------------------------------------------- tất định, lưu và nạp
        /// <summary>Người chơi giả: bốn chi bấm loạn, cùng số khung thì luôn bấm cùng một thứ.</summary>
        static BodyInput Flail(int k, LivingBody b)
        {
            double a = k * .13;
            return new BodyInput
            {
                MoveDir = k / 40 % 3 - 1,
                Jump = k % 70 < 3,
                Sprint = k / 80 % 2 == 1,
                Assist = .88,
                Balance = new BalanceInput { Manual = true, RiseHold = k % 50 > 20, Brace = k % 90 > 80 },
                Limbs = new LimbInput
                {
                    Enabled = true,
                    CursorX = b.X + Math.Cos(a) * (5 + k % 7),
                    CursorY = b.Y + 6 + Math.Sin(a) * 8,
                    HoverAim = true,
                    FrontArm = k % 60 > 20,
                    BackArm = k % 75 > 40,
                    FrontKick = k % 110 > 95,
                    BackKick = k % 130 > 115,
                    Grab = k % 160 > 90
                }
            };
        }

        static BodyLab Arena()
        {
            BodyLab lab = NewLab(Mat.Dirt);
            lab.Fill(262, 150, 270, Floor - 1, Mat.Stone);
            lab.Fill(200, Floor - 6, 214, Floor - 1, Mat.Gravel);
            lab.Spawn("thach", 225);
            lab.Spawn("phong", 250, -1);
            return lab;
        }

        static void Beat(BodyLab lab, int k)
        {
            if (k % 45 == 44)
                lab.World.Crush(lab.World.Bodies[k / 45 % 2], lab.World.Bodies[0].X, lab.World.Bodies[0].Y + 8, 40, -10, 4, 260, "ĐÒN");
            if (k % 140 == 100) lab.World.Heat(lab.World.Bodies[1], lab.World.Bodies[1].X, lab.World.Bodies[1].Y + 9, 6, 160);
            if (k == 250) CutArm(lab, lab.World.Bodies[1]);
            lab.Step(Flail(k, lab.World.Bodies[0]), Flail(k + 17, lab.World.Bodies[1]));
            lab.World.StepPieces(BodyLab.Dt);
        }

        static uint Hash(BodyLab lab)
        {
            var w = new StateWriter();
            lab.Write(w);
            return w.Hash();
        }

        [Test]
        public void SaveAndLoad_ContinuesExactlyTheSame()
        {
            BodyLab a = Arena();
            for (int k = 0; k < 400; k++) Beat(a, k);
            var w = new StateWriter();
            a.World.Sync(new StateSync(w));
            var b = new BodyLab(Def);
            b.World.Sync(new StateSync(new StateReader(w.ToArray())));
            b.World.Frame = a.World.Frame;
            b.Rng.State = a.Rng.State;
            Array.Copy(a.Grid, b.Grid, a.Grid.Length);
            (b.Taken, b.Given, b.Casts) = (a.Taken, a.Given, a.Casts);
            Assert.AreEqual(Hash(a), Hash(b), "ngay sau khi nạp");
            for (int k = 400; k < 800; k++)
            {
                Beat(a, k);
                Beat(b, k);
                if (k % 20 == 0) Assert.AreEqual(Hash(a), Hash(b), "khung " + k);
            }
        }

        // ---------------------------------------------------------------- dữ liệu
        [Test]
        public void WrongContent_NamesThePlace()
        {
            string Problem(string file, string from, string to)
            {
                try
                {
                    TestKit.LoadBody((name, text) => name == file ? text.Replace(from, to) : text);
                }
                catch (ContentException e)
                {
                    return e.Message;
                }
                return "không báo lỗi";
            }
            StringAssert.Contains("skeleton.json", Problem("Body/skeleton", "\"joints\"", "\"jonts\""));
            StringAssert.Contains("muscel", Problem("Body/builds", "\"muscle\": 1.14", "\"muscle\": 1.14, \"muscel\": 1"));
            StringAssert.Contains("backToe", Problem("Body/skeleton", "\"child\": \"backFoot\"", "\"child\": \"backToe\""));
        }
    }
}
