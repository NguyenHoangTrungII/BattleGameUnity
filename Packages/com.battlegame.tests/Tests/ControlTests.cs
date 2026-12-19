using System;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Elements;
using Battle.Embody;
using Battle.Game;
using Battle.Model;
using Battle.Modes;
using Battle.View;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>Từ phím chuột tới ý điều khiển: lớp gom phím, luật chia hai bàn tay, và bảng nhắc trên màn hình.</summary>
    public class ControlTests
    {
        const BodyKey Hand = BodyKey.FrontHand;

        // ---------------------------------------------------------------- gom phím
        /// <summary>Bấm rồi nhả giữa hai khung mô phỏng vẫn là một cú bấm dài đúng một khung.</summary>
        [Test]
        public void QuickTap_IsNeverLost()
        {
            var keys = new ControlLatch();
            keys.Press(Hand, 0);
            keys.Lift(Hand);
            BodyControls a = keys.Sample();
            BodyControls b = keys.Sample();
            BodyControls c = keys.Sample();
            Assert.IsTrue(a.Is(Hand) && (a.Pressed & Hand) != 0 && (a.Released & Hand) == 0);
            Assert.IsTrue(!b.Is(Hand) && (b.Released & Hand) != 0);
            Assert.AreEqual(BodyKey.None, c.Held | c.Pressed | c.Released);
        }

        [Test]
        public void PressLiftPress_InOneFrame_IsBothReleasedAndPressed()
        {
            var keys = new ControlLatch();
            keys.Press(Hand, 0);
            keys.Sample();
            keys.Lift(Hand);
            keys.Press(Hand, .01);
            BodyControls c = keys.Sample();
            Assert.IsTrue(c.Is(Hand) && (c.Pressed & Hand) != 0 && (c.Released & Hand) != 0);
        }

        [Test]
        public void DoubleTap_MustBeQuickAndTheSameWay()
        {
            bool Sprints(BodyKey first, double gap)
            {
                var keys = new ControlLatch();
                keys.Press(first, 1);
                keys.Lift(first);
                keys.Press(BodyKey.Right, 1 + gap);
                return keys.Sample().Sprint;
            }
            Assert.IsTrue(Sprints(BodyKey.Right, .2));
            Assert.IsTrue(!Sprints(BodyKey.Right, .4), "chậm quá thì chỉ là đi");
            Assert.IsTrue(!Sprints(BodyKey.Left, .2), "hai hướng khác nhau không phải nhấn đúp");
        }

        [Test]
        public void Feed_FollowsTheDevice()
        {
            var keys = new ControlLatch();
            keys.Feed(BodyKey.Grab, true, true, 0);
            Assert.IsTrue(keys.Sample().Is(BodyKey.Grab));
            keys.Feed(BodyKey.Grab, false, true, .1);
            Assert.AreEqual(BodyKey.None, keys.Sample().Pressed, "giữ không phải là bấm lại");
            keys.Feed(BodyKey.Grab, false, false, .2);
            Assert.AreEqual(BodyKey.Grab, keys.Sample().Released);
        }

        [Test]
        public void LiftAllAndResync_LeaveNothingStuck()
        {
            var keys = new ControlLatch();
            foreach (BodyKey k in new[] { Hand, BodyKey.Right, BodyKey.Up, BodyKey.Grab }) keys.Press(k, 0);
            keys.Turn(3);
            keys.Sample();
            keys.LiftAll();
            keys.Sample();
            Assert.AreEqual(BodyKey.None, keys.Sample().Held);
            keys.Press(Hand, 1);
            keys.Turn(2);
            keys.Resync();
            BodyControls c = keys.Sample();
            Assert.IsTrue(c.Is(Hand) && c.Pressed == BodyKey.None && c.Wheel == 0, "nút đang giữ sẵn không tính là vừa bấm");
        }

        // ---------------------------------------------------------------- ai nhận nút chuột
        /// <summary>Client quên báo nhả (nạp bản lưu, mất tiêu điểm): không còn giữ nút thì tay và phép phải buông.</summary>
        [Test]
        public void ForgottenRelease_StillLetsGo()
        {
            var r = new BodyRig();
            r.Aim(230, 200);
            r.Press(Hand);
            r.Step(5);
            Assert.IsTrue(r.Hand.Primary);
            r.Bodies.Controls.Get(r.Me) = default;                      // khung tới không thấy nút này nữa, cũng không có lệnh nhả
            r.Elements.Inputs.Get(r.Me) = new PlayerInput { SwapTo = -1, Radius = 11, PointerX = 230, PointerY = 200 };
            TestKit.Run(r.Engine, 2);
            Assert.IsTrue(!r.Hand.Primary);
            Assert.AreEqual(HandOwner.Free, r.Share.Hands.Front.Claim.Owner);
        }

        /// <summary>Ai nhận nút được quyết một lần lúc bấm: kéo con trỏ qua chỗ khác giữa chừng không đổi chủ.</summary>
        [Test]
        public void Owner_IsDecidedOnceWhenPressed()
        {
            var r = new BodyRig();
            r.Dummy(161);
            r.Aim(230, 200);
            r.Step(10);
            r.Press(Hand);
            r.Step(5);
            Assert.AreEqual(HandOwner.Kit, r.Share.Hands.Front.Claim.Owner);
            r.Aim(165, 211);
            r.Step(10);
            Assert.AreEqual(HandOwner.Kit, r.Share.Hands.Front.Claim.Owner, "đang niệm mà con trỏ lướt qua người địch: vẫn là phép");
            r.Lift(Hand);
            r.Step(3);
            r.Press(Hand);
            r.Step(3);
            r.Aim(230, 200);
            r.Step(10);
            Assert.AreEqual(HandReason.Enemy, r.Share.Hands.Front.Claim.Reason, "đã vung tay thật thì kéo ra xa vẫn là tay");
        }

        /// <summary>Con trỏ ra khỏi sân (đang bấm menu): lần bấm mới không thành phép lẫn cú đấm ở chỗ lạ.</summary>
        [Test]
        public void PointerOutside_AimsStraightAhead()
        {
            var r = new BodyRig();
            r.Aim(230, 40);
            r.Step(5);
            r.Keys.AimInside = false;
            r.Step(5);
            Point at = r.Share.LastCursor.Value;
            Assert.IsTrue(Math.Abs(at.X - r.Body.X) < 12 && Math.Abs(at.Y - r.Body.Y) < 20,
                "con trỏ ngoài sân thì nhắm ngay trước mặt, đang là " + at.X + "," + at.Y);
        }

        // ---------------------------------------------------------------- bảng trên màn hình
        static string Screen(BattleView view, BodyRig r, int frames = 1)
        {
            r.Step(frames);
            view.AfterTick();
            view.Draw();
            string all = "";
            foreach (HudText t in view.Hud.Texts) all += t.Text + "\n";
            return all;
        }

        [Test]
        public void Panel_SaysWhatEachButtonDoes_AndStaysClearOfTheOtherCards()
        {
            var r = new BodyRig("thach", 150, m => TestKit.Fill(m, 162, 120, 172, 221, Mat.Stone));
            BattleView view = FullGame.CreateView(r.Engine);
            view.PointerInside = true;
            void Fits()
            {
                foreach (HudRect q in view.Hud.Rects)                   // hàng trên cùng (tới y = 68) là chỗ của thẻ máu và thẻ boss
                    if (q.X < 20 && q.Y > 30 && q.Y < 120)
                        Assert.IsTrue(q.Y >= 69 && q.X + q.W < BattleView.Width, "bảng hai tay ở " + q.X + "," + q.Y + ", rộng " + q.W);
            }
            r.Aim(260, 200);
            StringAssert.Contains("phép ›", Screen(view, r, 12));
            Fits();
            r.Press(Hand);
            StringAssert.Contains("PHÉP", Screen(view, r, 3));
            r.Lift(Hand);
            r.Aim(162, r.Body.Y + 4.5);
            StringAssert.Contains("tay thật ›", Screen(view, r, 3));
            r.Press(Hand);
            StringAssert.Contains("TAY THẬT", Screen(view, r, 6));
            StringAssert.Contains("ĐANG LEO", Screen(view, r));
            Fits();
            r.Lift(Hand);
            r.Step(30);
            r.CutArm(r.Me, Side.Front);
            StringAssert.Contains("TAY HỎNG", Screen(view, r, 12));
            r.Bodies.Anatomy.Push(r.Body, -150, -12, 14.5);
            StringAssert.Contains("ĐANG NẰM", Screen(view, r, 60));
            Fits();
            r.Tap(BodyKey.Mode);
            StringAssert.Contains("LUÔN TAY THẬT", Screen(view, r));
            Fits();
        }

        /// <summary>Người đứng ở đâu thì ở đó có hình một cơ thể: có đầu, có mình, có chân, không phải một cái hộp đặc.</summary>
        [Test]
        public void Picture_ShowsABody()
        {
            uint[] Shot(double at)
            {
                var r = new BodyRig("thach", at);
                BattleView view = FullGame.CreateView(r.Engine);
                r.Aim(400, 60);
                r.Step(30);
                view.AfterTick();
                view.Draw();
                return (uint[])view.Canvas.Pixels.Clone();
            }
            uint[] here = Shot(200), elsewhere = Shot(320);
            int Changed(int y0, int y1)
            {
                int n = 0;
                for (int y = y0 * 2; y < y1 * 2; y++)
                    for (int x = 190 * 2; x < 220 * 2; x++)
                        if (here[y * BattleView.Width + x] != elsewhere[y * BattleView.Width + x]) n++;
                return n;
            }
            int head = Changed(204, 210);
            int trunk = Changed(210, 216);
            int legs = Changed(216, 222);
            int box = 9 * 6 * 4;
            Assert.IsTrue(head > 15 && trunk > 20 && legs > 15, "đầu " + head + ", mình " + trunk + ", chân " + legs + " điểm ảnh");
            Assert.IsTrue(legs < box, "chân mà đặc kín cả hộp " + box + " điểm ảnh");
        }
    }
}
