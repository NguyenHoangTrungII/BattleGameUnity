using System;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Elements;
using Battle.Embody;
using Battle.Game;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.View;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>
    /// Thân giải phẫu sống trong trận: đứng trên nền pixel, trúng đạn đá, lửa, gió, và hai nút chuột chia cho tay thật và phép.
    /// Phần lớn là bộ kiểm thử nhóm J của bản JS viết lại.
    /// </summary>
    public class EmbodyTests
    {
        const int Floor = BodyRig.Floor;

        // ================================================================ thân trong thế giới pixel
        [Test]
        public void Body_StandsOnThePixelGround()
        {
            var r = new BodyRig("thach", 200);
            double x = r.Box.X;
            r.Step(150);
            Assert.IsTrue(r.Box.Ground && Math.Abs(r.Box.Y + r.Box.H - Floor) <= 2, "chân ở " + (r.Box.Y + r.Box.H));
            Assert.IsTrue(Math.Abs(r.Box.X - x) < 6, "trôi " + (r.Box.X - x));
            Assert.AreEqual(Footing.Balanced, r.Body.Locomotion.Footing);
        }

        [Test]
        public void PouredGravel_PilesAroundTheBody()
        {
            var r = new BodyRig("thach", 200);
            int before = r.Count(Mat.Gravel);
            r.Step(200, k => {
                for (int n = 0; n < 4 && k >= 10 && k < 70 && k % 2 == 0; n++)
                    r.Matter.Spawn(196 + r.Matter.Random.Next() * 14, 150, Mat.Gravel, 0, 0);
            });
            Assert.AreEqual(before + 120, r.Count(Mat.Gravel), "sỏi phải còn đủ");
            Body b = r.Box;
            for (int y = b.Y0; y < b.Y1; y++) for (int x = b.X0; x < b.X1; x++)
                    Assert.IsTrue(r.Matter.Cells.Mat[y * GridSpec.GW + x] != Mat.Gravel, "sỏi lọt vào trong người ở " + x + "," + y);
        }

        [Test]
        public void FlyingRock_HurtsAndKnocksBack()
        {
            var r = new BodyRig("thach", 220);
            double x = r.Box.X, far = 0;
            r.Throw(150, 196, 157, 203, Mat.Stone, 260, -40);
            r.Step(150, _ => far = Math.Max(far, r.Box.X - x));
            Assert.IsTrue(r.Actors.Vitals.Get(r.Me).Taken >= 5, "mất " + r.Actors.Vitals.Get(r.Me).Taken + " máu");
            Assert.IsTrue(far >= 3, "bị hất " + far);
        }

        static double HeatOf(LivingBody b)
        {
            double sum = 0;
            foreach (BodyPart p in b.Parts.Order)
                foreach (float h in p.Heat) sum += h;
            return sum;
        }

        [Test]
        public void FireSkill_BurnsRealTissue()
        {
            var r = new BodyRig("phong", 200);
            EffectBag fire = r.Actors.Model.ReadBag(Json.Parse("{ \"heat\": { \"r\": 10, \"amount\": 200 }, "
                + "\"hit\": { \"r\": 12, \"damage\": 8, \"push\": 120, \"lift\": 60, \"status\": { \"burning\": 2 } } }", "thử"));
            Entity foe = r.Actors.Spawn(r.Actors.Model.Character("viem"), 150, 1, 1, 1, immortal: true);
            r.Step(10);
            double cold = HeatOf(r.Body);
            r.Actors.Effects.Run(fire, r.Box.Cx, r.Box.Y + 9, new Cause(foe, Element.Fire));
            Assert.IsTrue(HeatOf(r.Body) > cold + 50, "mô không nóng lên");
            Assert.IsTrue(r.Actors.Statuses.Get(r.Me).Has(Status.Burning));
            r.Step(80);
            Assert.IsTrue(r.Actors.Vitals.Get(r.Me).Taken >= 4);
        }

        [Test]
        public void Wind_CarriesTheBody()
        {
            var r = new BodyRig("phong", 200);
            double x = r.Box.X;
            r.Step(120, k => {
                if (k < 10 || k > 40) return;
                for (double y = r.Box.Y - 4; y <= r.Box.Y + r.Box.H + 2; y += 4)
                    for (double gx = r.Box.X - 8; gx <= r.Box.X + r.Box.W + 8; gx += 4) r.Matter.Force.Write(gx, y, 420, 0);
            });
            Assert.IsTrue(r.Box.X - x >= 4, "gió thổi nửa giây mà mới trôi " + (r.Box.X - x));
        }

        [Test]
        public void Mud_SlowsTheWalk()
        {
            double Walk(byte floor)
            {
                var r = new BodyRig("thach", 80, m => TestKit.Fill(m, 60, 222, 200, 226, floor));
                double x = r.Box.X;
                r.Press(BodyKey.Right);
                r.Step(160);
                return r.Box.X - x;
            }
            double stone = Walk(Mat.Stone), mud = Walk(Mat.Mud);
            Assert.IsTrue(stone > 25 && mud < stone * .8, "trên đá " + stone + ", trên bùn " + mud);
        }

        /// <summary>
        /// Bản JS: vụn rơi trúng vai là nhấc cả người lên 25 ô, tấm đá rộng sập xuống thì người lọt xuống dưới sàn và kẹt luôn.
        /// </summary>
        [Test]
        public void Rubble_BuriesTheBodyButNeverLiftsIt()
        {
            foreach (byte mat in new[] { Mat.Gravel, Mat.Stone, Mat.Wood })
            {
                var r = new BodyRig("thach", 150);
                r.Step(30);
                double stand = r.Body.Y;
                TestKit.Fill(r.Matter, 138, Floor - 60, 162, Floor - 40, mat);
                for (int f = 0; f < 120; f++)
                {
                    r.Step();
                    Assert.IsTrue(Math.Abs(r.Body.Y - stand) < 2,
                        "chất " + mat + ", khung " + f + ": người lệch " + (stand - r.Body.Y) + " ô");
                }
                r.Press(BodyKey.Right);
                for (int f = 0; f < 720 && r.Body.X < 180; f++)
                {
                    if (f % 45 == 0) r.Press(BodyKey.Up);
                    if (f % 45 == 20) r.Lift(BodyKey.Up);
                    r.Step();
                }
                Assert.IsTrue(r.Body.X >= 180, "chất " + mat + ": nhảy 12 giây vẫn chưa chui ra khỏi đống đổ nát");
            }
        }

        /// <summary>Bản JS lấy nhầm trần thấp làm nền: hầm thấp hơn 25 ô là kẹt.</summary>
        [Test]
        public void LowTunnel_CanBeWalkedThrough()
        {
            for (int high = 18; high <= 26; high += 2)
            {
                int top = Floor - high;
                var r = new BodyRig("phong", 100, m => TestKit.Fill(m, 130, top - 12, 200, top - 1, Mat.Bed));
                r.Step(20);
                double stand = r.Body.Y;
                r.Press(BodyKey.Right);
                for (int f = 0; f < 210; f++)
                {
                    r.Step();
                    Assert.IsTrue(Math.Abs(r.Body.Y - stand) < 2,
                        "hầm cao " + high + ", khung " + f + ": người lệch " + (stand - r.Body.Y));
                }
                Assert.IsTrue(r.Body.X > 205, "hầm cao " + high + ": mới tới x = " + r.Body.X);
            }
        }

        [Test]
        public void TakenMatter_IsCountedAndGivenBack()
        {
            var r = new BodyRig("thach", 200, m => TestKit.Fill(m, 240, 214, 262, 221, Mat.Gravel));
            IBodyHost host = r.Bodies.Anatomy.Host;
            r.Step(5);
            int all = r.Count(Mat.Gravel);
            var only = new bool[256];
            only[Mat.Gravel] = true;
            Assert.IsTrue(host.Take(250, 214, 24, only, out TakenMatter got));
            Assert.AreEqual(24, got.Cells);
            Assert.AreEqual(24, r.Bodies.HeldCells(Mat.Gravel));
            Assert.AreEqual(all - 24, TestKit.Count(r.Matter, Mat.Gravel));
            for (int k = 0; k < 34; k++) host.GiveBack(Mat.Gravel, 230 + k * .4, 190, 0, -20);    // trả dư 10 ô: không được sinh thêm
            r.Step(60);
            Assert.AreEqual(0, r.Bodies.HeldCells(Mat.Gravel));
            Assert.AreEqual(all, r.Count(Mat.Gravel));
        }

        // ================================================================ hai nút chuột, hai bàn tay
        static double Cos(Joint from, Point a, Point b)
        {
            double ax = a.X - from.Wx;
            double ay = a.Y - from.Wy;
            double bx = b.X - from.Wx;
            double by = b.Y - from.Wy;
            return (ax * bx + ay * by) / (Math.Sqrt(ax * ax + ay * ay) * Math.Sqrt(bx * bx + by * by));
        }

        [Test]
        public void FarClick_IsTheKit_AndTheArmPointsThere()
        {
            var r = new BodyRig();
            r.Aim(215, 223);
            r.Step(10);
            r.Press(BodyKey.FrontHand);
            r.Step(20);
            Assert.AreEqual(HandOwner.Kit, r.Share.Hands.Front.Claim.Owner);
            Assert.AreEqual(1, r.Uses(KitStats.Control.Primary));
            Assert.IsTrue(r.Hand.Primary, "kit phải đang giữ nút");
            Joint shoulder = r.Body.Skeleton.Joints.Shoulder.Front;
            Point palm = r.Bodies.Anatomy.Palm(r.Body, Side.Front);
            Point zone = new Point(r.Hand.Cx, r.Hand.Cy);
            Assert.IsTrue(Cos(shoulder, palm, zone) > .9, "tay không chỉ về vùng phép");
            Assert.AreEqual(0, r.Body.Limbs.StrikeCount, "niệm phép mà lại đấm");
            r.Lift(BodyKey.FrontHand);
            r.Step(30);
            Assert.AreEqual(HandOwner.Free, r.Share.Hands.Front.Claim.Owner);
            Assert.IsTrue(!r.Hand.Primary && r.Bodies.Embodied.Get(r.Me).Casting.Front == null);
        }

        [Test]
        public void ClickOnANearFoe_IsARealPunch()
        {
            var r = new BodyRig();
            Entity foe = r.Dummy(161);
            r.Aim(165, 211);
            r.Step(20);
            r.Press(BodyKey.FrontHand);
            r.Step(3);
            Assert.AreEqual(HandReason.Enemy, r.Share.Hands.Front.Claim.Reason);
            r.Aim(146, 209);                                            // kéo tay ra sau
            r.Step(9);
            r.Aim(174, 211);                                            // vung tới
            r.Step(18);
            r.Lift(BodyKey.FrontHand);
            r.Step(20);
            Assert.AreEqual(0, r.Uses(KitStats.Control.Primary), "đấm thì không được ra phép");
            Assert.IsTrue(r.Actors.Vitals.Get(foe).Taken > 0, "bia không mất máu");
        }

        [Test]
        public void HeldGravel_IsThrownNotCast_AndNothingIsLost()
        {
            var r = new BodyRig("thach", 150, m => TestKit.Fill(m, 158, 222, 166, 224, Mat.Gravel));
            int all = r.Count(Mat.Gravel);
            r.Aim(158.5, 222.5);
            r.Step(10);
            r.Press(BodyKey.Grab);
            r.Step(56);
            Assert.IsTrue(r.Holds(Side.Front) || r.Holds(Side.Back), "không bốc được nắm sỏi nào");
            Assert.IsTrue(r.Bodies.HeldCells(Mat.Gravel) > 0);
            Assert.AreEqual(all, r.Count(Mat.Gravel));
            r.Press(BodyKey.FrontHand);
            r.Step(4);
            Assert.AreEqual(HandReason.Holding, r.Share.Hands.Front.Claim.Reason);
            r.Step(7, k => r.Aim(161 + k * 5, 214 - k * 3));
            r.Lift(BodyKey.Grab);
            r.Step(4);
            r.Lift(BodyKey.FrontHand);
            r.Step(120);
            Assert.IsTrue(!r.Holds(Side.Front) && !r.Holds(Side.Back), "nhả rồi mà vẫn cầm");
            Assert.AreEqual(0, r.Uses(KitStats.Control.Primary));
            Assert.AreEqual(0, r.Bodies.HeldCells(Mat.Gravel));
            Assert.AreEqual(all, r.Count(Mat.Gravel), "sỏi phải về đủ");
        }

        [Test]
        public void BrokenArm_CannotCast_TheOtherStillCan()
        {
            var r = new BodyRig();
            r.Aim(215, 223);
            r.Step(8);
            r.CutArm(r.Me, Side.Front);
            r.Step(12);
            r.Press(BodyKey.FrontHand);
            r.Step(5);
            Assert.AreEqual(HandOwner.Nobody, r.Share.Hands.Front.Claim.Owner);
            Assert.AreEqual(HandReason.Arm, r.Share.Hands.Front.Claim.Reason);
            r.Lift(BodyKey.FrontHand);
            r.Press(BodyKey.BackHand);
            r.Step(5);
            Assert.AreEqual(HandOwner.Kit, r.Share.Hands.Back.Claim.Owner);
            Assert.AreEqual(0, r.Uses(KitStats.Control.Primary));
            Assert.AreEqual(1, r.Uses(KitStats.Control.Secondary));
        }

        /// <summary>Đang niệm mà tay đứt: phép của tay đó tắt ngay.</summary>
        [Test]
        public void ArmLostWhileCasting_StopsTheSpell()
        {
            var r = new BodyRig();
            r.Aim(215, 223);
            r.Press(BodyKey.FrontHand);
            r.Step(10);
            Assert.IsTrue(r.Hand.Primary);
            r.CutArm(r.Me, Side.Front);
            r.Step(2);
            Assert.IsTrue(!r.Hand.Primary, "tay đứt rồi mà kit vẫn giữ nút");
            Assert.AreEqual(HandOwner.Nobody, r.Share.Hands.Front.Claim.Owner);
        }

        [Test]
        public void Mode_CyclesAndDecidesTheOwner()
        {
            var r = new BodyRig();
            r.Dummy(161);
            HandClaim Click()
            {
                r.Press(BodyKey.FrontHand);
                r.Step(4);
                HandClaim c = r.Share.Hands.Front.Claim;
                r.Lift(BodyKey.FrontHand);
                r.Step(4);
                return c;
            }
            r.Aim(215, 223);
            r.Step(8);
            r.Tap(BodyKey.Mode);
            Assert.AreEqual(HandMode.Body, r.Share.Mode);
            Assert.AreEqual(HandOwner.Body, Click().Owner, "luôn tay thật: bấm xa cũng là tay");
            r.Tap(BodyKey.Mode);
            Assert.AreEqual(HandMode.Kit, r.Share.Mode);
            r.Aim(165, 211);
            Assert.AreEqual(HandOwner.Kit, Click().Owner, "luôn phép: bấm lên địch sát bên cũng là phép");
            r.Tap(BodyKey.Mode);
            Assert.AreEqual(HandMode.Auto, r.Share.Mode);
            Assert.AreEqual(HandReason.Enemy, Click().Reason);
        }

        [Test]
        public void Keys_KickWheelMeleeAndMobility()
        {
            var r = new BodyRig();
            r.Aim(215, 200);
            r.Step(8);
            double back = 0, front = 0;
            r.Press(BodyKey.BackKick);
            r.Step(8, _ => back = Math.Max(back, r.Body.Limbs.Legs.Back.KickTimer));
            r.Lift(BodyKey.BackKick);
            r.Step(8);
            r.Press(BodyKey.FrontKick);
            r.Step(8, _ => front = Math.Max(front, r.Body.Limbs.Legs.Front.KickTimer));
            r.Lift(BodyKey.FrontKick);
            Assert.IsTrue(back > 0 && front > 0, "đá chân sau " + back + ", chân trước " + front);
            Assert.AreEqual(11, r.Share.Radius);
            r.Keys.Turn(1);
            r.Keys.Turn(1);
            r.Step(2);
            Assert.AreEqual(13, r.Share.Radius, "lăn chuột khi tay rảnh: cỡ vùng phép");
            r.Melee = true;
            r.Step();
            r.Mobility = true;
            r.Step(2);
            Assert.AreEqual(1, r.Uses(KitStats.Control.Melee));
            Assert.AreEqual(1, r.Uses(KitStats.Control.Mobility));
        }

        [Test]
        public void DoubleTap_Sprints()
        {
            double Go(bool twice)
            {
                var r = new BodyRig("thach", 40);
                double x = r.Box.X;
                r.Step(10);
                if (twice)
                {
                    r.Press(BodyKey.Right);
                    r.Step(4);
                    r.Lift(BodyKey.Right);
                }
                else r.Step(4);
                r.Step(4);
                r.Press(BodyKey.Right);
                r.Step(84);
                return r.Box.X - x;
            }
            double run = Go(true), walk = Go(false);
            Assert.IsTrue(walk > 20 && run > walk * 1.15, "chạy " + run + ", đi " + walk);
        }

        // ================================================================ leo, bò, đứng dậy
        [Test]
        public void Wall_IsClimbedHandOverHand_AndTheFreeHandStillCasts()
        {
            var r = new BodyRig("thach", 150, m => TestKit.Fill(m, 162, 120, 172, 221, Mat.Stone));
            r.Step(12);
            double start = r.Body.Y;
            for (int n = 0; n < 3; n++)
            {
                BodyKey hand = n % 2 == 0 ? BodyKey.FrontHand : BodyKey.BackHand;
                double y = r.Body.Y + 4.5;
                r.Aim(162, y);
                r.Press(hand);
                r.Step(6);
                Assert.AreEqual(HandReason.Climb, r.Share.Hands[n % 2 == 0 ? Side.Front : Side.Back].Claim.Reason, "nhịp " + n);
                r.Step(18, k => r.Aim(162, y + (k + 1) * .42));         // kéo xuống: người lên
                if (n < 2) r.Lift(hand);
                r.Step(2);
            }
            Assert.IsTrue(r.Body.Limbs.Climbing && start - r.Body.Y >= 8, "mới lên được " + (start - r.Body.Y));
            Assert.AreEqual(0, r.Uses(KitStats.Control.Primary) + r.Uses(KitStats.Control.Secondary));
            r.Aim(240, 140);
            r.Press(BodyKey.BackHand);
            r.Step(3);
            Assert.AreEqual(HandOwner.Kit, r.Share.Hands.Back.Claim.Owner, "đang treo, bấm xa bằng tay kia: phép");
            Assert.IsTrue(r.Body.Limbs.Arms.Front.Grip != null, "niệm phép mà tuột tay đang bám");
        }

        /// <summary>Đang bay khỏi tường mà chụp trúng trần thì treo người ở đó, nhả ra thì rơi.</summary>
        [Test]
        public void Ceiling_CanBeHungFrom()
        {
            var r = new BodyRig("phong", 150);
            TestKit.Fill(r.Matter, 120, 186, 190, 192, Mat.Bed);        // nền móng thì tự nó không rơi
            r.Step(8);
            r.Press(BodyKey.Up);
            for (int k = 0; k < 40 && r.Body.Limbs.Arms.Front.Grip == null; k++)
            {
                r.Aim(r.Body.X + 1, 192.6);
                if (r.Share.Preview.Front.Owner == HandOwner.Body) r.Press(BodyKey.FrontHand);
                if (!r.Body.Ground)
                {
                    r.Lift(BodyKey.Up);                                 // còn giữ W thì chụp được là bật ra ngay
                    r.Body.Limbs.DynoTimer = .5;
                }
                r.Step();
            }
            r.Step(90);
            Assert.IsTrue(r.Body.Limbs.Climbing && !r.Body.Ground, "chụp trần mà không treo lại được");
            Assert.AreEqual(ClimbSurface.Ceiling, r.Body.Limbs.Climb);
            Assert.IsTrue(Math.Abs(r.Body.Skeleton.RootAngle) < 1.2 && r.Body.Y > 192, "treo ở " + r.Body.Y);
            r.Lift(BodyKey.FrontHand);
            r.Step(60);
            Assert.IsTrue(r.Body.Ground, "nhả tay mà không rơi xuống");
        }

        [Test]
        public void Fallen_CrawlsAndStandsUpOnlyWhenAsked()
        {
            var r = new BodyRig("thach", 200);
            r.Step(10);
            r.Bodies.Anatomy.Push(r.Body, 150, -12, -14.5);
            r.Aim(r.Body.X + 5, 205);
            r.Step(100);
            Assert.AreEqual(Footing.Fallen, r.Body.Locomotion.Footing, "không giữ W thì phải nằm yên");
            double x = r.Body.X, cursor = x + 5.2;
            r.Aim(cursor, 221.8);
            r.Press(BodyKey.FrontHand);
            r.Step(41, k => {
                if (k >= 4) r.Aim(cursor -= .28, 221.8);
            });
            Assert.AreEqual(HandReason.Crawl, r.Share.Hands.Front.Claim.Reason);
            Assert.IsTrue(r.Body.X - x >= 2.5, "kéo tay mà mới trườn " + (r.Body.X - x));
            r.Lift(BodyKey.FrontHand);
            r.Step(3);
            r.Press(BodyKey.Up);
            r.Press(BodyKey.FrontHand);
            r.Press(BodyKey.BackHand);
            for (int k = 0; k < 136 && r.Body.Down; k++)
            {
                r.Aim(r.Body.X + 3.5, 221.8);
                r.Step();
            }
            Assert.IsTrue(!r.Body.Down, "giữ W và chống tay mà không đứng dậy được");
        }

        [Test]
        public void Crouching_TurnsTheGroundClickIntoACrawl()
        {
            var r = new BodyRig("thach", 200);
            r.Step(8);
            r.Press(BodyKey.Down);
            r.Step(6);
            double x = r.Body.X;
            r.Aim(x + 3, 221.8);
            r.Press(BodyKey.FrontHand);
            r.Step(48, k => {
                if (k >= 12) r.Aim(x + 3 - (k - 11) * .35, 222.3);
            });
            Assert.AreEqual(HandReason.Crawl, r.Share.Hands.Front.Claim.Reason);
            Assert.IsTrue(r.Body.X - x >= 2, "mới bò được " + (r.Body.X - x));
            r.Lift(BodyKey.FrontHand);
            r.Lift(BodyKey.Down);
            r.Step(18);
            r.Aim(r.Body.X + 3, 222.2);
            r.Press(BodyKey.FrontHand);
            r.Step(3);
            Assert.AreEqual(HandOwner.Kit, r.Share.Hands.Front.Claim.Owner, "đứng thẳng bấm xuống nền vẫn là phép");
        }

        // ================================================================ phần bản JS chưa có
        /// <summary>Lướt là tự lao đi: đi được gần bằng võ sĩ hộp và không ngã, dù lướt về phía nào.</summary>
        [Test]
        public void Dash_KeepsTheFighterOnItsFeet()
        {
            foreach (string who in new[] { "viem", "lam", "phong", "diep" })
                foreach (int dir in new[] { 1, -1 })
                {
                    double Go(bool body)
                    {
                        var r = new BodyRig(who, 240);
                        if (!body) r.Bodies.Mode = AttachMode.Nobody;
                        r.Aim(244 + dir * 60, 212);
                        r.Step(20);
                        double x = r.Box.X;
                        r.Mobility = true;
                        r.Step(60, k => Assert.IsTrue(!body || !r.Body.Down, who + " lướt mà ngã ở khung " + k));
                        return (r.Box.X - x) * dir;
                    }
                    double real = Go(true), box = Go(false);
                    Assert.IsTrue(real > box * .7 && real < box * 1.8, who + ": thân thật lướt " + real + ", hộp " + box);
                }
        }

        /// <summary>Bản JS coi A/D lúc loạng choạng là nghiêng người, nên ai giữ phím đi tới thì đứng lảo đảo mãi tại chỗ.</summary>
        [Test]
        public void Stumble_EndsWhileHoldingForward()
        {
            foreach (string who in new[] { "thach", "viem", "lam", "phong", "diep" })
            {
                var r = new BodyRig(who, 200);
                r.Press(BodyKey.Right);
                r.Step(40);
                r.Bodies.Anatomy.Push(r.Body, -60, 0, 2.5);
                int shaky = 0, worst = 0;
                r.Step(150, _ => {
                    shaky = r.Body.Locomotion.Footing == Footing.Stumble ? shaky + 1 : 0;
                    worst = Math.Max(worst, shaky);
                });
                Assert.IsTrue(worst > 0 && worst < 60, who + " loạng choạng " + worst + " khung");
                Assert.IsTrue(r.Body.Vx > 20, who + " giữ D mà chỉ đi " + r.Body.Vx);
            }
        }

        /// <summary>Ngã rồi thì chỉ cần giữ W, kể cả khi đang giữ thêm D: không phải chống tay, không lăn đi mất.</summary>
        [Test]
        public void StandingUp_NeedsOnlyTheUpKey()
        {
            var r = new BodyRig("phong", 200);
            r.Step(20);
            r.Bodies.Anatomy.Push(r.Body, 170, -30, 6);
            r.Step(40);
            Assert.AreEqual(Footing.Fallen, r.Body.Locomotion.Footing);
            r.Aim(r.Body.X + 90, 150);
            r.Press(BodyKey.Right);
            r.Press(BodyKey.Up);
            int frames = 0;
            while (r.Body.Down && frames++ < 400) r.Step();
            Assert.IsTrue(frames < 200, "giữ W mà " + frames + " khung mới đứng dậy");
        }

        /// <summary>Hết hơi thì chậm và yếu, nhưng vẫn đứng vững và vẫn niệm được phép.</summary>
        [Test]
        public void OutOfBreath_IsTiredNotCrippled()
        {
            double Walk(double oxygen, out BodyRig r)
            {
                var rig = r = new BodyRig("phong", 100);
                r.Aim(400, 150);
                r.Press(BodyKey.Right);
                r.Step(120, _ => rig.Body.Oxygen = oxygen);
                return r.Body.X - 100;
            }
            double fresh = Walk(100, out _);
            double spent = Walk(4, out BodyRig tired);
            Assert.AreEqual(Posture.Stand, tired.Body.Posture);
            Assert.IsTrue(spent > fresh * .3 && spent < fresh * .75, "khoẻ đi " + fresh + ", hết hơi đi " + spent);
            tired.Press(BodyKey.FrontHand);
            tired.Step(3, _ => tired.Body.Oxygen = 4);
            Assert.AreEqual(1, tired.Uses(KitStats.Control.Primary), "hết hơi mà không niệm được");
        }

        /// <summary>Số vi điểm ảnh đã nát.</summary>
        static int LostCells(LivingBody b)
        {
            int lost = 0;
            foreach (BodyPart p in b.Parts.Order) lost += p.Plan.Cells - p.LiveCount;
            return lost;
        }

        /// <summary>Vết thương đi theo phần sát thương lọt qua được: kháng lửa thì bỏng nhẹ, mặc giáp đá thì đỡ dập.</summary>
        [Test]
        public void Wounds_FollowTheDamageThatGotThrough()
        {
            double Burn(string who)
            {
                var r = new BodyRig(who, 200);
                r.Step(5);
                r.Actors.Hit(r.Me, new Blow(20, Element.Fire));
                return HeatOf(r.Body);
            }
            Assert.IsTrue(Burn("viem") < Burn("diep") * .7, "Viêm bỏng " + Burn("viem") + ", Diệp bỏng " + Burn("diep"));

            int Crush(bool armored)
            {
                var r = new BodyRig("thach", 200);
                r.Step(5);
                while (armored && r.Actors.Stone.Add(r.Me, 0)) { }
                r.Actors.Hit(r.Me, new Blow(24, Element.Wind, 100, 0));
                return LostCells(r.Body);
            }
            int bare = Crush(false), worn = Crush(true);
            Assert.IsTrue(worn < bare, "không giáp nát " + bare + " ô, có giáp nát " + worn + " ô");
        }

        [Test]
        public void StoneRam_BreaksThroughAWall()
        {
            var r = new BodyRig("thach", 150, m => TestKit.Fill(m, 196, 190, 199, 221, Mat.Wood));
            r.Aim(260, 212);
            r.Step(10);
            while (r.Actors.Stone.Add(r.Me, 0)) { }
            Assert.AreEqual(3, r.Actors.Armors.Get(r.Me).Tier, "giáp phải đầy");
            int wood = r.Count(Mat.Wood);
            r.Mobility = true;
            r.Step(60);
            Assert.IsTrue(r.Count(Mat.Wood) < wood - 8, "giáp đá đầy lao vào vách gỗ mà vách không vỡ");
            Assert.IsTrue(r.Actors.Armors.Get(r.Me).Count < StoneArmor.Max, "húc tường mà giáp còn nguyên");
        }

        [Test]
        public void DeadFighter_FallsAsACorpse()
        {
            var r = new BodyRig("thach", 200);
            r.Step(20);
            r.Actors.Vitals.Get(r.Me).Hp = .01;
            r.Actors.Chip(r.Me, 50, Element.Fire, true);
            Assert.IsTrue(!r.Actors.IsAlive(r.Me));
            r.Step(5);
            Assert.IsTrue(!r.Body.Alive && r.Bodies.Anatomy.Pieces.Count > 0, "gục mà không thành xác");
            r.Step(240);
            foreach (RigidPiece p in r.Bodies.Anatomy.Pieces)
                if (!p.Dead) Assert.IsTrue(p.Wy > Floor - 14 && p.Wy < Floor + 3, "xác ở y = " + p.Wy);
        }

        [Test]
        public void DestroyedDummy_GetsANewBody()
        {
            var r = new BodyRig();
            Entity d = r.Dummy(240);
            r.Step(5);
            LivingBody old = r.Bodies.Embodied.Get(d).Body;
            r.Bodies.Anatomy.Kill(old, 30, -20);
            r.Step(30);
            Assert.IsTrue(!r.Bodies.Embodied.Get(d).Body.Alive && r.Actors.Characters.Has(d));
            r.Step(140);
            LivingBody now = r.Bodies.Embodied.Get(d).Body;
            Assert.IsTrue(now != old && now.Alive, "bia tập nát rồi phải có thân mới");
            Assert.AreEqual(r.Actors.Vitals.Get(d).MaxHp, r.Actors.Vitals.Get(d).Hp);
        }

        [Test]
        public void SwappingCharacter_SwapsTheBuild()
        {
            var r = new BodyRig();
            r.Step(5);
            Assert.AreEqual("thach", r.Body.Plan.Build.Key);
            r.Bodies.Mode = AttachMode.Everyone;
            r.SwapTo = Array.FindIndex(r.Actors.Model.Characters, c => c.Key == "lam");
            r.Step(2);
            Assert.AreEqual("lam", r.Body.Plan.Build.Key);
            r.Step(60);
            Assert.AreEqual(Footing.Balanced, r.Body.Locomotion.Footing, "đổi người xong phải đứng vững");
        }

        /// <summary>Tắt rồi bật thân thật ngay giữa trận: chân không rời chỗ đang đứng, nút đang giữ không kẹt.</summary>
        [Test]
        public void Bodies_CanBeTurnedOffAndOnMidFight()
        {
            var r = new BodyRig("thach", 200);
            r.Aim(260, 200);
            r.Press(BodyKey.FrontHand);
            r.Step(20);
            Assert.IsTrue(r.Hand.Primary);
            double foot = r.Box.Y + r.Box.H;
            r.Bodies.Mode = AttachMode.Nobody;
            r.Step(2);
            Assert.AreEqual(0, r.Bodies.Embodied.Count);
            Assert.IsTrue(r.Box.W == 9 && r.Box.H == 18 && Math.Abs(r.Box.Y + r.Box.H - foot) < 1.5);
            Assert.IsTrue(!r.Hand.Primary, "tháo thân mà kit vẫn giữ nút");
            r.Lift(BodyKey.FrontHand);
            r.Step(30);
            r.Bodies.Mode = AttachMode.Everyone;
            r.Step(60);
            Assert.AreEqual(1, r.Bodies.Embodied.Count);
            Assert.IsTrue(Math.Abs(r.Box.Y + r.Box.H - Floor) <= 2 && r.Body.Locomotion.Footing == Footing.Balanced);
        }

        /// <summary>Khối đang chở hay boss kéo dời người đi: hai bàn chân đi theo, không bị bỏ lại.</summary>
        [Test]
        public void CarriedBody_TakesItsFeetAlong()
        {
            var r = new BodyRig("thach", 200);
            r.Step(20);
            r.Step(10, _ => r.Box.X += 1.5);
            foreach (Side side in Sides.All)
                Assert.IsTrue(Math.Abs(r.Body.Locomotion.Gait.Feet[side].Wx - r.Body.X) < 5, "chân bị bỏ lại");
            r.Step(60);
            Assert.AreEqual(Footing.Balanced, r.Body.Locomotion.Footing);
        }

        // ================================================================ cả trận
        static void Play(BodyRig r, int frames, int from)
        {
            BodyKey[] keys = { BodyKey.Left, BodyKey.Right, BodyKey.Up, BodyKey.Down, BodyKey.FrontHand, BodyKey.BackHand, BodyKey.Grab,
                BodyKey.FrontKick, BodyKey.BackKick };
            for (int k = from; k < from + frames; k++)
            {
                for (int n = 0; n < keys.Length; n++)
                {
                    int beat = 37 + n * 11, at = k % beat;              // mỗi phím một nhịp riêng, không cần số ngẫu nhiên
                    if (at == n) r.Press(keys[n]);
                    if (at == n + 9 + n % 3 * 6) r.Lift(keys[n]);
                }
                double a = k * .09, far = k / 60 % 3 == 2 ? 60 : 7;
                r.Aim(r.Body.X + Math.Cos(a) * far, r.Body.Y + 7 + Math.Sin(a) * (far * .6 + 4));
                if (k % 170 == 60) r.Melee = true;
                if (k % 230 == 110) r.Mobility = true;
                r.Step();
            }
        }

        static BodyRig Brawl(int seed)
        {
            var r = new BodyRig("thach", 200, m => {
                TestKit.Fill(m, 230, 190, 238, 221, Mat.Stone);
                TestKit.Fill(m, 180, 216, 196, 221, Mat.Gravel);
                TestKit.Fill(m, 270, 210, 290, 221, Mat.Dirt);
            }, seed);
            r.Bodies.Mode = AttachMode.Everyone;
            Entity bot = r.Match.Bot(r.Actors.Model.Character("viem"), 262, -1, 1, 1, "BOT", 0xffffff);
            r.Dummy(214);
            r.Match.Face(r.Me, bot);
            foreach (Entity e in r.Actors.Characters.Entities.ToArray()) r.Actors.Vitals.Get(e).Immortal = true;
            return r;
        }

        /// <summary>
        /// Nạp bản lưu của trận này vào một engine đang đánh trận khác (hạt giống khác): từ đó hai bên phải giống nhau tới từng
        /// vi điểm ảnh.
        /// </summary>
        [Test]
        public void SaveAndLoad_MidBrawl_ContinuesExactlyTheSame()
        {
            foreach (int at in new[] { 90, 333, 610 })
            {
                BodyRig a = Brawl(4), b = Brawl(9);
                Play(a, at, 0);
                Play(b, at, 0);
                Assert.IsTrue(a.Engine.Hash() != b.Engine.Hash(), "hai trận phải đang khác nhau");
                b.Engine.Load(a.Engine.Save());
                Assert.AreEqual(a.Engine.Hash(), b.Engine.Hash(), "nạp xong phải đúng như lúc lưu (khung " + at + ")");
                for (int k = at; k < at + 240; k += 20)
                {
                    Play(a, 20, k);
                    Play(b, 20, k);
                    Assert.AreEqual(a.Engine.Hash(), b.Engine.Hash(), "lưu ở khung " + at + ", lệch ở khung " + (k + 20));
                }
            }
        }

        [Test]
        public void Drawing_NeverChangesTheFight()
        {
            BodyRig seen = Brawl(4), unseen = Brawl(4);
            BattleView view = FullGame.CreateView(seen.Engine);
            view.PointerInside = true;
            for (int k = 0; k < 400; k++)
            {
                if (k == 150)
                    foreach (BodyRig r in new[] { seen, unseen }) r.CutArm(r.Actors.Characters[2], Side.Back);
                Play(unseen, 1, k);
                Play(seen, 1, k);
                view.AfterTick();
                if (k % 2 == 0) view.Draw();
                if (k % 25 == 0) Assert.AreEqual(unseen.Engine.Hash(), seen.Engine.Hash(), "vẽ làm lệch trận ở khung " + k);
            }
        }

        /// <summary>Một phút bấm loạn: không có số vô hạn, không ai chui xuống đất, không mất một ô sỏi nào.</summary>
        [Test]
        public void LongBrawl_StaysSane()
        {
            BodyRig r = Brawl(11);
            int iron = r.Count(Mat.Iron), bed = r.Count(Mat.Bed);
            for (int k = 0; k < 3600; k += 30)
            {
                Play(r, 30, k);
                for (int n = 0; n < r.Bodies.Embodied.Count; n++)
                {
                    LivingBody b = r.Bodies.Embodied.Get(r.Bodies.Embodied[n]).Body;
                    Assert.IsTrue(b.X > 0 && b.X < GridSpec.GW && b.Y > -60 && b.Y < GridSpec.GH,
                        "thân ở " + b.X + "," + b.Y + " khung " + k);
                    foreach (BodyPart p in b.Parts.Order) Assert.IsTrue(p.Wx > -50 && p.Wx < GridSpec.GW + 50, p.Id + " ở " + p.Wx);
                }
                Assert.IsTrue(r.Bodies.Anatomy.Pieces.Count <= 64 && r.Bodies.Anatomy.Clumps.Count < 40);
            }
            Assert.AreEqual(iron, r.Count(Mat.Iron));
            Assert.AreEqual(bed, r.Count(Mat.Bed));
        }

        static void CheckBodies(EmbodyWorld w, string where)
        {
            for (int n = 0; n < w.Embodied.Count; n++)
            {
                LivingBody b = w.Embodied.Get(w.Embodied[n]).Body;
                foreach (double v in new[] { b.X, b.Y, b.Vx, b.Vy, b.Skeleton.RootAngle, b.Locomotion.ComX, b.Locomotion.ComY })
                    Assert.IsTrue(Math.Abs(v) < 5000, where + ": số đo " + v);    // NaN và vô hạn cũng rơi vào đây
                Assert.IsTrue(b.X > -20 && b.X < GridSpec.GW + 20, where + ": thân ở x = " + b.X);
            }
        }

        /// <summary>Mỗi boss đánh một võ sĩ có thân trong mười giây: đòn tới được cơ thể, không có số hỏng.</summary>
        [Test]
        public void EveryBoss_FightsARealBody()
        {
            foreach (Bosses.BossDef boss in BodyRig.Content.Bosses.Bosses)
            {
                Modules.Engine e = TestKit.NewFullGame(5, BodyRig.Content);
                var match = e.World.Resource<Match>();
                match.Setup.Mode = MatchMode.Boss;
                match.Setup.Boss = boss.Id;
                match.Start();
                var bodies = e.World.Resource<EmbodyWorld>();
                var actors = e.World.Resource<ActorWorld>();
                actors.Vitals.Get(match.Player).Immortal = true;
                for (int k = 0; k < 600; k += 30)
                {
                    TestKit.Run(e, 30);
                    CheckBodies(bodies, boss.Id + " khung " + k);
                }
                Assert.IsTrue(bodies.Embodied.Has(match.Player), boss.Id + ": người chơi mất thân");
            }
        }

        /// <summary>Năm nhân vật thay nhau làm bot, có thân, đánh nhau nửa phút: trận vẫn có đòn trúng và có người thua.</summary>
        [Test]
        public void BotArena_WorksWithRealBodies()
        {
            double taken = 0;
            for (int seed = 1; seed <= 3; seed++)
            {
                Modules.Engine e = TestKit.NewFullGame(seed, BodyRig.Content);
                var match = e.World.Resource<Match>();
                match.Setup.Mode = MatchMode.BotArena;
                match.Start();
                var bodies = e.World.Resource<EmbodyWorld>();
                var actors = e.World.Resource<ActorWorld>();
                for (int k = 0; k < 1800; k += 60)
                {
                    TestKit.Run(e, 60);
                    CheckBodies(bodies, "hạt giống " + seed + " khung " + k);
                }
                for (int n = 0; n < actors.Characters.Count; n++) taken += actors.Vitals.Get(actors.Characters[n]).Taken;
            }
            Assert.IsTrue(taken > 150, "ba trận bốn bot mà cả thảy chỉ mất " + taken + " máu");
        }
    }
}
