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
    /// CÓC HÚT KHÍ ÁP — cái bụng nuốt cả chiến trường. Da sần dày, gần như không ăn sát thương khi chưa lật bụng.
    /// <para>Nó hút thật vật chất trên sân vào bụng (nước, lửa, đá) rồi khạc ra đúng thứ đã nuốt; nuốt được cả người.</para>
    /// <para>Năm cách lật ngửa nó, hở Lõi: cho ăn cả nước lẫn lửa để nổ hơi nước; bơm quá nhiều lửa; nhồi đá quá nặng rồi chờ nó nhảy nện;
    /// thổi gió vào họng lúc nó đang hút; chặt lưỡi lúc bụng đang căng.</para>
    /// </summary>
    public sealed partial class ToadScript : BossScript<ToadNumbers, ToadMemory, ToadMove>
    {
        const double TongueReach = 175;
        static readonly RipShape Bite = new RipShape(14, 9, 9, 14);

        public ToadScript() : base("coc-hut-khi-ap") { }
        protected override BossNumbers ReadNumbers(NumberTable t, ArmorRule armor) => new ToadNumbers(t, armor);

        Status Gulped => Def.Statuses[0].Id;
        Arm Tongue => ArmOn(1);

        protected override void Define()
        {
            Move("vacuumInhale", VacuumInhale, start: FaceTarget);
            Move("bellySpit", BellySpit, start: LoadSpit);
            Move("tongueSnatch", TongueSnatch, start: AimTongue);
            Move("bellySlam", BellySlam, start: CrouchForSlam);
            Move("gulletSurge", GulletSurge);
            When("bellyFull", () => S.Total >= 34 && Random.Next() < .78);
            When("foeNearAndHungry", () => Stage > 1 && B.FoeDistance < 120 && S.Total < 40);
            When("foeInSuctionReach", () => B.FoeDistance < N.VacRange + 45);
            When("foeInTongueReach", () => B.FoeDistance < 170);
            Pick("surgeOrSlam", () => Stage > 1 && B.FoeDistance < 42 ? "gulletSurge" : "bellySlam");
        }

        // ================================================================ rình và sự kiện
        /// <summary>Giữ khoảng vừa tầm hút và tầm lưỡi. Vướng gờ đất thì nhảy nhẹ qua, trừ khi bụng quá nặng đá.</summary>
        public override void Idle()
        {
            ref Body p = ref Body;
            double dx = FoeX - Cx;
            int dir = dx < 0 ? -1 : 1;
            double want = Clamp(FoeX - dir * 82, 32, GW - 33);
            B.GoalX += (want - B.GoalX) * DMath.Min(1, Dt * 3.8);
            if (p.Ground && S.Stone < N.StonePopAt && Math.Abs(want - Cx) > 28 && Math.Abs(p.Vx) < 10 && Random.Next() < .07) p.Vy = -255;
        }

        public override void PhaseStarted()
        {
            if (Stage == 3)
            {
                Say("CƠN ĐÓI HỖN LOẠN!", 1.6);
                Fx.Shake(9);
            }
            else
            {
                Say("BỤNG KHÔNG ĐÁY — MỞ BÃO KHÍ ÁP!", 1.4);
                Fx.Shake(6);
            }
        }

        public override void Hurt(double damage, bool open)
        {
            if (!open || !WindowSpent(damage, N.WinCap)) return;
            EndStagger();
            Say("CÓC LẬT SẤP ĐÓNG BỤNG!", .7);
        }

        /// <summary>
        /// Đòn trúng da: đang hút thì nuốt trọn vào bụng, ngậm mồm thì chỉ ngấm một ít. Bụng nặng đá mà ăn đòn mạnh thì lật ngửa.
        /// </summary>
        public override void Guarded(double damage, bool heavy, in Blow blow)
        {
            S.GuardFlash = .14;
            Element by = heavy ? blow.Element : Element.None;
            double raw = heavy ? DMath.Or(blow.Damage, 5) : 5;
            if (S.Inhaling)
            {
                if (by == Element.Fire) ToadMemory.Add(ref S.Fire, DMath.Max(12, raw * 2.2));
                else if (by == Element.Water) ToadMemory.Add(ref S.Water, DMath.Max(12, raw * 2.2));
                else if (by == Element.Earth) ToadMemory.Add(ref S.Stone, DMath.Max(14, raw * 2.4));
                else if (by == Element.Wind && raw >= 6)
                {
                    Choked(10);
                    return;
                }
                Fx.Spark(S.MouthX, S.MouthY, 5, 0xffd27a, -20, .5);
                return;
            }
            if (by == Element.Fire) ToadMemory.Add(ref S.Fire, raw * .6);
            else if (by == Element.Water) ToadMemory.Add(ref S.Water, raw * .6);
            else if (by == Element.Earth) ToadMemory.Add(ref S.Stone, raw * .7);
            if (S.Stone >= N.StonePopAt && raw >= 8 && S.ImmuneTime <= 0) TooHeavy(10, by == Element.None ? Element.Earth : by);
        }

        /// <summary>Lật dậy: ợ một hơi khí áp hất văng ai đứng gần.</summary>
        public override void Recovered()
        {
            B.WindowDamage = 0;
            S.ImmuneTime = 5.5;
            S.Choke = 0;
            Do.Force(Cx, Cy, 44, 520, 170, Effects.Flow.Outward);
            Do.Place(Cx, Cy, Mat.Steam, 16, 16, new LifeRange(45, 80));
            Do.Hit(Cx, Cy, 40, 8, 250, 175, new Cause(Me, Element.Wind), .36);
            Fx.Ring(Cx, Cy, 40, 0x9df57a);
            Fx.Shake(8);
            Body.Vy = -165;
            Say("Ợ KHÍ ÁP — LẬT DẬY!", 1.2);
        }

        /// <summary>Bị ngậm trong mồm: không đi, không đánh được; đổi phím liên tục thì thoát sớm.</summary>
        public override void StatusTick(Entity victim, ref StatusSet s, double dt)
        {
            StunAtLeast(victim, .08);
            if (Struggled(victim)) s.Set(Gulped, DMath.Max(0, s[Gulped] - .26));
        }

        // ================================================================ lật ngửa, hở Lõi
        /// <summary>
        /// Lật ngửa được không: đang lật rồi, hay vừa lật dậy, thì thôi. Được thì nhả con mồi, nảy lên và mở cửa sổ hở Lõi.
        /// </summary>
        bool Flip(string tell, double vy = -155)
        {
            if (B.Stagger > 0 || S.ImmuneTime > 0) return false;
            B.WindowDamage = 0;
            S.Inhaling = false;
            S.Choke = 0;
            if (!S.Swallowed.IsNone && A.IsAlive(S.Swallowed))
            {
                StatusOf(S.Swallowed).Remove(Gulped);
                ref Body f = ref BodyOf(S.Swallowed);
                f.Vx = Face * 180;
                f.Vy = -170;
                S.Swallowed = Entity.None;
            }
            Stagger(N.StaggerTime);
            StunAtLeast(Me, .55);
            ref Body p = ref Body;
            p.Vy = DMath.Min(p.Vy, vy);
            p.Vx = -Face * 110;
            Say(tell, 1.6);
            return true;
        }

        void SteamBlast()
        {
            if (!Flip("NƯỚC + LỬA TRONG BỤNG — NỔ HƠI NƯỚC LẬT BỤNG!")) return;
            S.Water = DMath.Max(0, S.Water - 40);
            S.Fire = DMath.Max(0, S.Fire - 40);
            Do.Force(Cx, Cy, 38, 420, 140, Effects.Flow.Outward);
            Do.Place(Cx, Cy, Mat.Steam, 38, 18, new LifeRange(70, 120));
            Fx.Ring(Cx, Cy, 34, 0xcfeaff);
            Fx.Spark(Cx, Cy, 22, 0xffffff, -50);
            Fx.Shake(12);
            Fx.HitStop(3);
            HurtSelf(13, Element.Water);
        }

        void Overheat()
        {
            if (!Flip("BỤNG QUÁ NHIỆT — TỰ BỤC LẬT NGỬA!")) return;
            S.Fire = DMath.Max(0, S.Fire - 55);
            Do.Heat(Cx, Cy, 22, 235);
            Do.Place(Cx, Cy, Mat.Fire, 26, 14, new LifeRange(45, 85));
            for (int k = 0; k < 12 && GrainsFree > 25; k++)
            {
                double a = Random.Next() * Math.PI * 2;
                double sp = 90 + Random.Next() * 130;
                W.Spawn(Cx, Cy - 4, Mat.Lava, DMath.Cos(a) * sp, DMath.Sin(a) * sp - 70, element: Element.Fire, heat: 255);
            }
            Fx.Ring(Cx, Cy, 30, 0xff7a2f);
            Fx.Spark(Cx, Cy, 20, 0xffd27a, -45);
            Fx.Shake(10);
            Fx.HitStop(3);
            HurtSelf(11, Element.Fire);
        }

        void TooHeavy(double damage, Element by, double vy = -155)
        {
            if (!Flip("BỤNG QUÁ NẶNG ĐÁ — ĐẬP SÀN LẬT NGỬA!", vy)) return;
            S.Stone = DMath.Max(0, S.Stone - 65);
            for (int k = 0; k < 22 && GrainsFree > 25; k++)
            {
                double a = -Math.PI * Random.Next();
                double sp = 85 + Random.Next() * 145;
                double x = Cx + (Random.Next() - .5) * 14;
                W.Spawn(x, Cy, Mat.Gravel, DMath.Cos(a) * sp, DMath.Sin(a) * sp - 45, element: Element.Earth);
            }
            W.Carve(DMath.Round(Cx), DMath.Round(Body.Y + Body.H), 14, 2.4, .5, 120);
            StructureChanged(true);
            Fx.Ring(Cx, Cy, 28, 0xf0d3a8);
            Fx.Spark(Cx, Cy, 18, 0xffd27a, -40);
            Fx.Shake(10);
            Fx.HitStop(3);
            HurtSelf(damage, by);
        }

        void Choked(double damage)
        {
            if (!Flip("SẶC KHÍ ÁP — NGẠT THỞ LẬT BỤNG!")) return;
            Do.Force(Cx, Cy, 30, 360, 110, Effects.Flow.Outward);
            Fx.Ring(Cx, Cy, 28, 0x8fe3d0);
            Fx.Spark(Cx, Cy, 18, 0xe4fff8, -45);
            Fx.Shake(9);
            Fx.HitStop(3);
            HurtSelf(damage, Element.Wind);
        }

        void BurstThroat()
        {
            if (!Flip("ĐỨT LƯỠI VỠ BỌNG HỌNG — LẬT BỤNG!")) return;
            S.Water *= .5;
            S.Fire *= .5;
            S.Stone *= .5;
            Fx.Ring(Cx, Cy, 26, 0x9df57a);
            Fx.Spark(Cx, Cy, 16, 0xffd27a, -40);
            Fx.Shake(8);
            Fx.HitStop(2);
            HurtSelf(6, Element.Neutral);
        }

        // ================================================================ mỗi khung: bụng, lưỡi, con mồi
        public override void Passive()
        {
            string move = B.Move?.Def.Id;
            if (move != "vacuumInhale" && move != "gulletSurge") S.Inhaling = false;
            S.ImmuneTime = DMath.Max(0, S.ImmuneTime - Dt);
            S.GuardFlash = DMath.Max(0, S.GuardFlash - Dt);
            if (!S.Inhaling)
            {
                S.Jaw = DMath.Max(0, S.Jaw - Dt * 3);
                S.Choke = DMath.Max(0, S.Choke - Dt * .8);
            }
            WatchTongue();
            HoldPrey();
            if (B.Stagger > 0) return;
            if (S.Water >= N.SteamAt && S.Fire >= N.SteamAt && S.ImmuneTime <= 0)
            {
                SteamBlast();
                return;
            }
            if (S.Fire >= N.FirePopAt && S.ImmuneTime <= 0)
            {
                Overheat();
                return;
            }
            if (S.Stone >= N.StonePopAt + 20 && S.ImmuneTime <= 0)
            {
                TooHeavy(10, Element.Earth);
                return;
            }
            // sắp nổ: xì hơi trắng
            if (S.Water >= 14 && S.Fire >= 14 && Frame % 6 == 0) Fx.Spark(Cx + Face * 9, Cy - 8, 2, 0xe8f7ff, -50, .4);
            ref Body p = ref Body;
            if (Piloted && Steering.DirY < 0 && p.Ground && B.Move == null)    // người lái bấm lên: nhảy cóc
            {
                p.Vy = -295 * (S.Stone >= N.StonePopAt ? .55 : 1);
                Fx.Spark(Cx, p.Y + p.H, 6, 0x9df57a, -20);
            }
        }

        /// <summary>Lưỡi vừa bị chặt hay đốt đứt giữa chừng: đau, và nếu bụng đang căng thì vỡ bọng họng.</summary>
        void WatchTongue()
        {
            Arm t = Tongue;
            if (S.TongueOut && !t.Active && B.Move == null && B.Tell == t.Def.InterruptTell)
            {
                HurtSelf(11, Element.Neutral);
                if (S.Total >= 30 && S.ImmuneTime <= 0) BurstThroat();
            }
            S.TongueOut = t.Active;
        }

        /// <summary>Con mồi nằm trong mồm: đi theo đầu cóc, hết giờ thì bị nhổ bay.</summary>
        void HoldPrey()
        {
            if (S.Swallowed.IsNone) return;
            Entity f = S.Swallowed;
            if (!A.IsAlive(f) || !(StatusOf(f)[Gulped] > 0) || B.Stagger > 0)
            {
                S.Swallowed = Entity.None;
                return;
            }
            S.SwallowTime -= Dt;
            ref Body b = ref BodyOf(f);
            b.X = Cx + Face * 10 - b.W / 2;
            b.Y = Cy - 2 - b.H / 2;
            b.Vx = b.Vy = 0;
            if (S.SwallowTime > 0) return;
            StatusOf(f).Remove(Gulped);
            S.Swallowed = Entity.None;
            if (Hit(f, 8, Element.Wind, Face * 340, -165, .38))
            {
                Fx.Shake(6);
                Fx.Ring(Cx + Face * 12, Cy - 2, 18, 0xffd27a);
            }
            Say("NHỔ BAY CON MỒI!", .9);
        }

        void Gulp(Entity f, double x, double y)
        {
            S.Swallowed = f;
            S.SwallowTime = N.GulpTime;
            A.Apply(f, Gulped, N.GulpTime + .1);                        // giam lâu hơn đồng hồ nhổ một chút, kẻo tự thoát trước khi kịp nhổ
            Fx.Ring(x, y, 18, 0xffd27a);
            Say("NUỐT CHỬNG CON MỒI — VÙNG VẪY ĐỂ THOÁT!", 1);
        }

        // ================================================================ hút
        /// <summary>
        /// Một khung hút: gió kéo về miệng, bốc vật chất rời trong phễu, nuốt mọi thứ chạm miệng. True nếu vừa bị sặc gió.
        /// </summary>
        bool Inhale(int dir, double range, bool around)
        {
            double mx = around ? Cx : Cx + dir * 13, my = Cy - 2;
            S.MouthX = mx;
            S.MouthY = my;
            S.Inhaling = true;
            S.Jaw = 1;
            if (around) Do.Force(Cx, Cy, range, 520, 0, Effects.Flow.Inward);
            else                                                        // hai đĩa gió nối nhau thành một phễu dài
            {
                Do.Force(mx + dir * range * .28, my, DMath.Round(range * .55), 560, 0, Effects.Flow.Inward);
                Do.Force(mx + dir * range * .62, my - 4, DMath.Round(range * .65), 460, 0, Effects.Flow.Inward);
            }
            PullLoose(mx, my, dir, range, around);
            Swallow(mx, my);
            foreach (Entity f in Enemies())
                if (Feed(f, mx, my, around)) return true;
            if (Frame % 3 == 0) Fx.Inflow(mx, my, around || dir > 0 ? 0 : Math.PI, around ? Math.PI * 2 : 1.05, 26, range, 18, .14);
            return false;
        }

        /// <summary>Bốc ngẫu nhiên vật chất rời trong phễu thành hạt bay thẳng vào miệng.</summary>
        void PullLoose(double mx, double my, int dir, double range, bool around)
        {
            int pulled = 0, most = around ? 12 : 9;
            double x0 = DMath.Max(5, DMath.Round(around ? Cx - range : dir > 0 ? mx + 10 : mx - range));
            double x1 = DMath.Min(GW - 6, DMath.Round(around ? Cx + range : dir > 0 ? mx + range : mx - 10));
            double y0 = DMath.Max(8, DMath.Round(my - range * .55));
            double y1 = DMath.Min(GH - 14, DMath.Round(my + range * .55));
            for (int tries = 0; tries < 46 && pulled < most && GrainsFree > 35; tries++)
            {
                int x = (int)x0 + DMath.Floor(Random.Next() * DMath.Max(1, x1 - x0));
                int y = (int)y0 + DMath.Floor(Random.Next() * DMath.Max(1, y1 - y0));
                double dx = x - mx, dy = y - my, d = DMath.Hypot(dx, dy);
                if (d < 12 || d > range || (!around && Math.Abs(dy) > Math.Abs(dx) * .78 + 12)) continue;
                int i = y * GW + x;
                byte m = G.Mat[i];
                if (G.Dyn[i] != 0 || (m != Mat.Water && m != Mat.Fire && m != Mat.Lava && m != Mat.Gravel && m != Mat.Mud && m != Mat.Steam
                    && m != Mat.Smoke))
                    continue;
                int heat = G.Heat[i];
                G.Set(i, 0);
                double sp = 210 + Random.Next() * 90;
                W.Spawn(x + .5, y + .5, m, -dx / d * sp, -dy / d * sp - 25, heat: heat);
                pulled++;
            }
        }

        /// <summary>Nuốt vật chất chạm miệng; khối đá bay tới thì bị cắn vụn.</summary>
        void Swallow(double mx, double my)
        {
            int rock = 0;
            Disc.Cursor it = new Disc(mx, my, 14).Cells();
            while (it.Next())
            {
                int i = it.I;
                byte m = G.Mat[i];
                if (G.Dyn[i] > 0)
                {
                    rock++;
                    continue;
                }
                if (m == Mat.Water || m == Mat.Steam) ToadMemory.Add(ref S.Water, m == Mat.Water ? 1.5 : .7);
                else if (m == Mat.Fire) ToadMemory.Add(ref S.Fire, 2);
                else if (m == Mat.Lava)
                {
                    ToadMemory.Add(ref S.Fire, 4);
                    ToadMemory.Add(ref S.Stone, 1.2);
                }
                else if (m == Mat.Gravel || m == Mat.Mud)
                {
                    ToadMemory.Add(ref S.Stone, 1.7);
                    if (m == Mat.Mud) ToadMemory.Add(ref S.Water, .6);
                }
                else if (m != Mat.Smoke) continue;
                G.Set(i, 0);
            }
            if (rock < 3) return;
            W.Carve(DMath.Round(mx), DMath.Round(my), 10, 4.5, 0, 0);
            ToadMemory.Add(ref S.Stone, DMath.Min(24, rock * 2.4));
            Fx.Spark(mx, my, 6, 0xf0d3a8, -20, .5);
        }

        /// <summary>
        /// Một địch đứng trước miệng: bị nuốt nếu đủ nhẹ; tay Gió làm cóc sặc; tay Lửa và Nước bơm thẳng vào bụng. True nếu sặc.
        /// </summary>
        bool Feed(Entity f, double mx, double my, bool around)
        {
            ref Body b = ref BodyOf(f);
            if (!around && S.Swallowed.IsNone && DMath.Hypot(b.Cx - mx, b.Cy - my) < 16 && E.Vines.MassOfFighter(f) <= N.GulpMaxMass)
                Gulp(f, mx, my);
            if (!E.HandPool.Has(f)) return false;
            Hand h = E.HandPool.Get(f);
            Element el = A.ElementOf(f);
            double near = DMath.Hypot(h.Cx - mx, h.Cy - my);
            if (el == Element.Wind)
            {
                if (E.Punches.Has(f) && DMath.Hypot(E.Punches.Get(f).X - mx, E.Punches.Get(f).Y - my) < 58)
                {
                    Choked(10);
                    return true;
                }
                if (h.Primary && near < 42)
                {
                    S.Choke += Dt * 1.45;
                    if (S.Choke >= 1)
                    {
                        Choked(9);
                        return true;
                    }
                }
            }
            if ((h.Primary || h.Secondary) && near < 58)
            {
                if (el == Element.Fire) ToadMemory.Add(ref S.Fire, 34 * Dt);
                else if (el == Element.Water) ToadMemory.Add(ref S.Water, 34 * Dt);
            }
            return false;
        }
    }
}
