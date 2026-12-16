using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>
    /// CỰ THÚ CỔ THÀNH — ngọn núi biết đi. Bốn chân trụ đá thật chống cả pháo đài lên cao, hai tay đá thật để quét và ném.
    /// <para>Đường thứ nhất: PHÁ CHÂN (đục, bốc, nung chảy, cắt). Còn quá ít chân thì cả ngọn núi đổ sập, Ấn Lõi xuống sát đất và
    /// hở.</para>
    /// <para>Đường thứ hai: LEO lên theo chân, tay hay mạn sườn rêu. Đứng trên lưng thì được chở đi; đánh vào Ấn Lõi từ đó xuyên
    /// gần hết giáp,
    /// đòn đủ nặng còn làm nứt gãy luôn một chân.</para>
    /// </summary>
    public sealed partial class TitanScript : BossScript<TitanNumbers, TitanMemory, TitanMove>
    {
        const double ArmReach = 195;
        static readonly RipShape Slab = new RipShape(16, 18, 8, 16);

        public TitanScript() : base("cu-thu-co-thanh") { }
        protected override BossNumbers ReadNumbers(NumberTable t, ArmorRule armor) => new TitanNumbers(t, armor);

        protected override void Define()
        {
            Move("titanStomp", TitanStomp, start: AimStomp);
            Move("colossusSweep", ColossusSweep, start: AimSweep);
            Move("ramBulldoze", RamBulldoze, start: AimRam);
            Move("shakeOff", ShakeOff);
            Move("ruinAvalanche", RuinAvalanche, SlabNearFoe, SlabUnderHand);
            When("riderTooLong", () => S.RiderTime >= N.ShakeHold && S.ShakeCooldown <= 0);
            When("foeFarOnFloor", () => Stage > 1 && B.FoeDistance > 95 && FoeY > 135);
            When("foeInSweepReach", () => FoeY > 130 && Math.Abs(FoeX - Cx) < 175);
            When("pastFirstPhase", () => Stage > 1);
            Pick("throwOrStomp", () => Stage > 1 && SlabUnderHand() != null ? "ruinAvalanche" : "titanStomp");
        }

        // ================================================================ rình và sự kiện
        /// <summary>Bước nặng nề áp sát đối thủ, nhấp nhô theo nhịp chân.</summary>
        public override void Idle()
        {
            BodyRule r = Def.Body;
            double wantX = Clamp(FoeX - (FoeX < Cx ? -1 : 1) * 52, r.AreaX0, r.AreaX1);
            double wantY = Clamp(76 + DMath.Sin(Frame * .025) * 6, r.AreaY0, r.AreaY1);
            B.GoalX += (wantX - B.GoalX) * DMath.Min(1, Dt * 1.4);
            B.GoalY += (wantY - B.GoalY) * DMath.Min(1, Dt * 2.4);
        }

        public override void PhaseStarted()
        {
            if (Stage == 3)
            {
                Say("NỔI ĐIÊN ĐỔ THÀNH!", 1.8);
                Fx.Shake(10);
                ShakeCeiling(3);
            }
            else
            {
                Say("GIÁP CỔ NỨT TOÁC!", 1.5);
                Fx.Shake(7);
            }
        }

        void ShakeCeiling(int count) => LoosenRoof(S.Falls, FoeX, count, 56, 24, 36, .85, .18);

        public override void Hurt(double damage, bool open)
        {
            if (!open || !WindowSpent(damage, N.WinCap)) return;
            EndStagger();
            Say("ẤN LÕI ĐÓNG GIÁP!", .7);
        }

        /// <summary>Có người đã leo lên sát Ấn Lõi thì giáp gần như vô dụng: bù thêm phần bị chặn, và đòn nặng thì nứt một chân.</summary>
        public override void Guarded(double damage, bool heavy, in Blow blow)
        {
            bool onTop = false;
            foreach (Entity f in Enemies())
            {
                ref Body b = ref BodyOf(f);
                if (DMath.Hypot(b.Cx - Cx, b.Cy - Cy) > 56 || b.Cy > Cy + 46) continue;
                onTop = true;
                break;
            }
            if (!onTop || N.Guard >= N.ClimbVuln)
            {
                S.GuardFlash = .14;
                Fx.Spark(Cx, Cy, 2, 0x9ca1c0, -15, .4, .5);
                return;
            }
            double extra = damage / N.Guard * (N.ClimbVuln - N.Guard);
            if (extra > .3) HurtSelf(extra, heavy ? blow.Element : Element.Neutral, pop: false);
            S.SealFlash = .22;
            Fx.Spark(Cx, Cy, 6, 0xffd27a, -30, .5);
            bool hard = heavy && blow.Damage >= N.CrackDmg;
            if (hard && CrackLeg()) return;
            if (!(B.TellTime > 0)) Say("ĐÁNH TRỰC DIỆN ẤN LÕI!", hard ? .6 : .5);
        }

        /// <summary>Chấn động từ đỉnh truyền xuống: gãy một chân, chân ngoài trước.</summary>
        bool CrackLeg()
        {
            if (S.CrackCooldown > 0) return false;
            Leg first = null;
            foreach (Leg l in B.Legs)
                if (l.Alive && (first == null || l.Slot < first.Slot)) first = l;
            if (first == null) return false;
            Shed(first);
            S.CrackCooldown = 2.6;
            Fx.Shake(6);
            Say("CHẤN ĐỘNG ĐỈNH — NỨT GÃY 1 CHÂN ĐÁ!", 1.1);
            return true;
        }

        public override void Fell()
        {
            B.WindowDamage = 0;
            Crash();
        }

        /// <summary>Cả khối thân đập xuống sàn, nghiền nát công trình bên dưới.</summary>
        void Crash()
        {
            ClearMoss();
            double floor = DMath.Min(GH - 15, DMath.Round(Body.Y + Body.H + 4));
            W.Carve(DMath.Round(Cx), DMath.Round(floor), 22, 2.8, .7, 155);
            Do.Hit(Cx, floor, 44, 9, 220, 170, new Cause(Me, Element.Earth), .4);
            Do.Flash(Cx, floor, Element.Earth);
            StructureChanged(true);
            Fx.Shake(13);
            Fx.HitStop(3);
            Fx.Ring(Cx, floor, 42, 0xffd27a);
            Fx.Spark(Cx, floor, 26, 0xf0d3a8, -60);
            Say("GÃY CHÂN TRỤ — CỰ THÚ ĐỔ SẬP!", 1.6);
        }

        /// <summary>Dựng lại vài chân trụ và nâng cả thân lên.</summary>
        void Rise(double lift, double hold)
        {
            RegrowNow(N.BurstRegrow, 210, 3);
            Lift(lift);
            B.GoalX = Clamp(Cx, Def.Body.AreaX0, Def.Body.AreaX1);
            B.GoalY = 74;
            Say("CỰ THÚ GẦM DẬY — DỰNG CHÂN ĐÁ!", hold);
        }

        public override void Recovered()
        {
            B.WindowDamage = 0;
            Rise(1.7, 1.3);
            Do.Force(Cx, Cy, 44, 420, 140, Effects.Flow.Outward);
            Do.Hit(Cx, Cy, 44, 9, 250, 185, new Cause(Me, Element.Earth), .38);
            Fx.Ring(Cx, Cy, 44, 0xc9a26b);
            Fx.Shake(9);
            S.RiderTime = 0;
        }

        public override void HeldCells(List<int> into)
        {
            foreach (int i in S.Moss)
                if (G.Mat[i] == Mat.Vine) into.Add(i);
        }

        // ================================================================ mỗi khung
        public override void Passive()
        {
            if (!S.Built)
            {
                S.Built = true;
                S.LastX = Cx;
                S.LastY = Cy;
            }
            S.ShakeCooldown = DMath.Max(0, S.ShakeCooldown - Dt);
            S.CrackCooldown = DMath.Max(0, S.CrackCooldown - Dt);
            S.MossBurn = DMath.Max(0, S.MossBurn - Dt);
            S.GuardFlash = DMath.Max(0, S.GuardFlash - Dt);
            S.SealFlash = DMath.Max(0, S.SealFlash - Dt);
            S.Shudder = DMath.Max(0, S.Shudder - Dt * 4);
            if (S.StompGrace > 0)
            {
                S.StompGrace -= Dt;
                foreach (Leg l in B.Legs)
                    if (!l.Alive && Math.Abs(l.FootX - S.StompX) < 30 && l.RegrowTime > .15) l.RegrowTime = 0;
            }
            if (HasFoe && Math.Abs(FoeX - Cx) > 26 && B.Move?.Def.Id != "ramBulldoze") S.Facing = Toward(Cx, FoeX);
            S.TurnX += (S.Facing - S.TurnX) * DMath.Min(1, Dt * 3.5);
            ClearMoss();
            PaintMoss();
            CarryRiders();
            DropRoof(S.Falls, 44, 0xf0d3a8);
            GetUpOrCollapse();
        }

        /// <summary>
        /// Gãy chân mà chỉ rơi nhẹ (đáp lên cầu cao) thì vẫn phải hở Lõi. Còn trong thời gian miễn, hoặc còn đủ chân, thì thử
        /// dựng chân đứng
        /// dậy.
        /// </summary>
        void GetUpOrCollapse()
        {
            if (B.Suspended || B.Stagger > 0 || !Body.Ground)
            {
                S.DownTime = S.RiseTime = 0;
                return;
            }
            if (B.LegsAlive <= N.CrashAt && !(B.LandImmune > 0))
            {
                S.DownTime += Dt;
                if (S.DownTime < .18) return;
                S.DownTime = 0;
                B.WindowDamage = 0;
                Stagger(N.StaggerTime);
                Crash();
                return;
            }
            S.RiseTime += Dt;
            if (S.RiseTime < .55) return;
            S.RiseTime = 0;
            Rise(1.6, 1);
        }

        // ================================================================ rêu sườn
        void ClearMoss()
        {
            int burnt = 0;
            foreach (int i in S.Moss)
                if (G.Mat[i] == Mat.Vine) G.Set(i, 0);
                else if (G.Mat[i] == Mat.Fire) burnt++;
            S.Moss.Clear();
            if (burnt < 3 || S.MossBurn > 0) return;
            S.MossBurn = 5.5;
            Say("RÊU SƯỜN BỐC CHÁY!", .9);
        }

        static readonly (int x, int y, int len)[] MossStrips = { (-56, 28, 18), (56, 28, 18), (-32, 14, 14), (32, 14, 14) };

        /// <summary>Bốn dải rêu mảnh dọc sườn: không chắn người, nhưng là dây leo thật nên móc vào được, và cháy được.</summary>
        void PaintMoss()
        {
            if (!B.Suspended || B.Stagger > 0 || S.MossBurn > 0) return;
            int cx = DMath.Round(Cx), cy = DMath.Round(Cy);
            foreach ((int sx, int sy, int len) in MossStrips)
                for (int dy = 0; dy < len; dy += 2)
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int x = cx + sx + dx, y = cy + sy + dy;
                        if (x < 5 || x >= GW - 5 || y < 12 || y >= GH - 15 || G.Pocc[y * GW + x] != 0) continue;
                        int i = Grow(x, y, Mat.Vine);
                        if (i >= 0) S.Moss.Add(i);
                    }
        }

        // ================================================================ leo và đứng trên thân
        /// <summary>Mặt sàn mà feet đang chạm tới: đỉnh, hai vai, rồi bốn gối. NaN nếu không có. high = đỉnh hay vai.</summary>
        double LedgeUnder(in Body b, out bool crown, out bool high)
        {
            double feet = b.Y + b.H, x0 = b.X, x1 = b.X + b.W;
            bool On(double left, double right, double y) => x1 > left + 1 && x0 < right - 1 && feet >= y - 5 && feet <= y + 8;
            crown = On(Cx - 32, Cx + 32, Cy + 12);
            high = true;
            if (crown) return Cy + 12;
            if (On(Cx - 72, Cx - 30, Cy + 26) || On(Cx + 30, Cx + 72, Cy + 26)) return Cy + 26;
            high = false;
            foreach (Leg l in B.Legs)
                if (l.Alive && On(l.KneeX - 11, l.KneeX + 11, l.KneeY - 2)) return l.KneeY - 2;
            return double.NaN;
        }

        enum Hold { None, Limb, Flank }

        /// <summary>Chỗ bám được ở điểm này: chân đá, tay đá đang vươn, hay mạn sườn.</summary>
        Hold HoldAt(double x, double y)
        {
            foreach (Leg l in B.Legs)
                if (l.Alive && (ToSegment(x, y, l.StartX, l.StartY, l.KneeX, l.KneeY) <= 13
                    || ToSegment(x, y, l.KneeX, l.KneeY, l.TipX, l.TipY) <= 13))
                    return Hold.Limb;
            foreach (Arm a in B.Arms)
                if (a.Active && ToSegment(x, y, a.RootX, a.RootY, a.TipX, a.TipY) <= 13) return Hold.Limb;
            return x >= Cx - 68 && x <= Cx + 68 && y >= Cy + 6 && y <= Cy + 58 ? Hold.Flank : Hold.None;
        }

        void CarryRiders()
        {
            double dx = Cx - S.LastX, dy = Cy - S.LastY;
            S.LastX = Cx;
            S.LastY = Cy;
            S.Riders.Clear();
            if (!B.Suspended || B.Stagger > 0)
            {
                S.RiderTime = DMath.Max(0, S.RiderTime - Dt * 2);
                return;
            }
            bool high = false;
            foreach (Entity f in Enemies()) high |= Ride(f, dx, dy);
            if (Stage == 3 && Frame % 18 == 0)                          // pha cuối: khe dung nham trên vai và gối làm bỏng
                foreach (Rider r in S.Riders)
                    if (r.Stands && !r.AtTop && Random.Next() < .35) A.Apply(r.Who, Status.Burning, 1);
            S.RiderTime = high ? S.RiderTime + Dt : DMath.Max(0, S.RiderTime - Dt * 1.4);
        }

        /// <summary>Một người chạm vào thân: đứng, leo hay bám hờ. True nếu người đó đang ở trên cao.</summary>
        bool Ride(Entity f, double dx, double dy)
        {
            ref Body b = ref BodyOf(f);
            double x = b.Cx, y = b.Cy;
            bool crown = false, high = false;
            double top = b.Vy >= -12 ? LedgeUnder(b, out crown, out high) : double.NaN;
            if (!double.IsNaN(top))
            {
                StandOn(f, top, dx, dy);
                S.Riders.Add(new Rider { Who = f, Stands = true, AtTop = crown, X = x, Y = y });
                return high;
            }
            Hold on = HoldAt(x, y);
            if (on == Hold.None || MotorOf(f).Stun > 0) return false;
            MoveIntent i = A.Intents.Get(f);
            if (i.Up || i.Jump)
            {
                double speed = 148 * (on == Hold.Flank && S.MossBurn > 0 ? .68 : 1);    // rêu cháy rồi thì sườn khó leo hơn
                Hoist(f, speed, speed + 20, 40, b.X + dx * .85);
                S.Riders.Add(new Rider { Who = f, X = x, Y = y });
                Fx.Spark(x, y + 4, 1, S.MossBurn > 0 ? 0xff9d57 : 0x9df57a, 20, .35, .22);
                return y < Cy + 42;
            }
            if ((!i.Left && !i.Right) || !(b.Vy > 22)) return false;
            Cling(f, 48);
            S.Riders.Add(new Rider { Who = f, X = x, Y = y });
            return false;
        }
    }
}
