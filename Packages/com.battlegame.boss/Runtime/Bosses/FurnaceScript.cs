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
    /// LÒ CỔ NHAM TƯỢNG — kẻ nuốt đất, rèn dung nham. Tượng lò rèn đi bộ trên bốn chân trụ đá thật, vỏ đá chặn phần lớn sát thương.
    /// <para>Mỗi đòn lớn đều nung vỏ nóng thêm. Đỏ rực thì vỏ GIÒN: dội nước gây sốc nhiệt, đập một đòn nặng, hay dựng tường đá cho nó húc
    /// vào, đều làm nứt vỏ, hở Lõi. Nung quá nữa thì vỏ tự chảy. Cách thứ tư: phá chân cho nó khuỵu gối.</para>
    /// <para>Pha cuối: vỏ luôn đỏ rực, trần hang rụng từng mảng đá nóng.</para>
    /// </summary>
    public sealed partial class FurnaceScript : BossScript<FurnaceNumbers, FurnaceMemory, FurnaceMove>
    {
        const double ArmReach = 152, WarmIdle = 75;
        static readonly RipShape Lump = new RipShape(14, 10, 10, 14);

        public FurnaceScript() : base("lo-co-nham-tuong") { }
        protected override BossNumbers ReadNumbers(NumberTable t, ArmorRule armor) => new FurnaceNumbers(t, armor);

        bool RedHot => S.Heat >= N.HotAt;
        /// <summary>Nhiệt mà vỏ luôn trở về khi không ai động tới.</summary>
        double RestHeat => Stage == 3 ? N.OverloadMin : WarmIdle;
        void Stoke(double degrees) => S.Heat = DMath.Min(255, S.Heat + degrees);

        protected override void Define()
        {
            Move("forgeSlag", ForgeSlag, RockNearFoe, RockUnderHand, meter: () => M.Glow);
            Move("furnaceCharge", FurnaceCharge, start: FaceFoe);
            Move("anvilSlam", AnvilSlam, start: FaceFoe);
            Move("slagVent", SlagVent, start: FaceFoe);
            Move("kilnDome", KilnDome, GroundUnderFoe, GroundUnderHand);
            When("nearMelting", () => S.Heat >= N.MeltAt - 22 && Stage < 3);
            When("foeOnGroundNear", () => Stage > 1 && HasFoe && BodyOf(Foe).Ground && B.FoeDistance < 170);
            When("foeVeryNear", () => B.FoeDistance < 68);
            When("foeInChargeLane", () => Body.Ground && B.FoeDistance >= 64 && B.FoeDistance < 210 && Math.Abs(FoeY - Cy) < 42);
            When("foeInVentReach", () => B.FoeDistance < 145);
            Pick("domeOrVent", () => Stage > 1 && HasFoe && BodyOf(Foe).Ground ? "kilnDome" : "slagVent");
        }

        // ================================================================ rình và sự kiện
        /// <summary>Giữ khoảng vừa tầm đúc đá và húc. Đang đỏ rực mà đứng trong nước thì chạy lên chỗ khô.</summary>
        public override void Idle()
        {
            ref Body p = ref Body;
            double want = Clamp(FoeX - (FoeX < Cx ? -1 : 1) * 68, 36, GW - 37);
            if (RedHot && G.At(DMath.Round(Cx), Math.Min(GH - 1, DMath.Floor(p.Y + p.H + 1))) == Mat.Water)
            {
                want = Cx < GW / 2 ? 96 : GW - 96;
                if (p.Ground) p.Vy = -245;
            }
            B.GoalX += (want - B.GoalX) * DMath.Min(1, Dt * 4);
            if (p.Ground && Math.Abs(want - Cx) > 20 && Math.Abs(p.Vx) < 8 && Random.Next() < .08) p.Vy = -245;
        }

        public override void PhaseStarted()
        {
            if (Stage == 3)
            {
                S.Heat = DMath.Max(S.Heat, 190);
                S.TremorTime = 2;
                Say("LÕI QUÁ TẢI — TOÀN THÂN ĐỎ RỰC!", 1.8);
                Fx.Shake(9);
                return;
            }
            S.Heat = DMath.Max(S.Heat, 165);
            Say("LÒ MỞ CỬA!", 1.4);
            Fx.Shake(6);
        }

        public override void Hurt(double damage, bool open)
        {
            if (!open || !WindowSpent(damage, N.WinCap)) return;
            EndStagger();
            Say("LÕI ĐÓNG VỎ!", .7);
        }

        /// <summary>Đòn trúng vỏ: lửa nung nó nóng thêm; vỏ đang đỏ rực thì đòn nước hay đòn vật lý đủ nặng làm nứt luôn.</summary>
        public override void Guarded(double damage, bool heavy, in Blow blow)
        {
            S.GuardFlash = .14;
            Fx.Spark(Cx, Cy, 3, RedHot ? 0xffd27a : 0xcfd2ea, -25, .45, .6);
            if (!heavy) return;
            Element by = blow.Element;
            if (by == Element.Fire) Stoke(DMath.Max(8, blow.Damage * 2.2));
            if (!RedHot) return;
            if (by == Element.Water && blow.Damage >= 6)
            {
                Shock(8);
                return;
            }
            if (blow.Damage >= N.CrackDmg && (by == Element.Earth || by == Element.Wind || by == Element.Neutral))
                Crack("VỎ NÓNG GIÒN — VỠ GIÁP!", 6, by);
        }

        /// <summary>Vá vỏ: xả xỉ hất văng ai đứng sát, dựng lại vài chân.</summary>
        public override void Recovered()
        {
            B.WindowDamage = 0;
            S.ImmuneTime = 6.5;
            S.Heat = Stage == 3 ? 175 : 95;
            RegrowNow(N.BurstRegrow, 84, 1.5);
            Do.Place(Cx, Cy, Mat.Smoke, 18, 16, new LifeRange(50, 90));
            Do.Hit(Cx, Cy, N.BurstR, N.BurstDmg, 260, 150, new Cause(Me, Element.Fire), .38);
            Rubble(10, 155, 160);
            Fx.Ring(Cx, Cy, N.BurstR, 0xff9d57);
            Fx.Shake(7);
            Say("XẢ XỈ VÁ VỎ!", 1.2);
        }

        // ================================================================ vỡ vỏ, hở Lõi
        bool Break(string tell)
        {
            if (B.Stagger > 0 || S.ImmuneTime > 0) return false;
            B.WindowDamage = 0;
            Stagger(N.StaggerTime);
            StunAtLeast(Me, .55);
            Say(tell, 1.5);
            return true;
        }

        /// <summary>Sốc nhiệt: nước dội lên vỏ đỏ rực.</summary>
        void Shock(double damage)
        {
            if (!Break("SỐC NHIỆT — VỎ ĐÁ NỨT TOÁC!")) return;
            S.Heat = 55;
            Do.Cool(Cx, Cy, 22, 120);
            Do.Place(Cx, Cy, Mat.Steam, 34, 16, new LifeRange(65, 115));
            Rubble(16, 175, 160);
            Fx.Ring(Cx, Cy, 28, 0xcfeaff);
            Fx.Spark(Cx, Cy, 18, 0xffffff, -35);
            Fx.Shake(10);
            Fx.HitStop(3);
            HurtSelf(damage, Element.Water);
        }

        /// <summary>Vỏ chảy thành dung nham thật.</summary>
        void Melt()
        {
            if (!Break("VỎ CHẢY DUNG NHAM — LÕI HỞ!")) return;
            S.Heat = 135;
            for (int k = 0; k < 22 && GrainsFree > 20; k++)
            {
                double a = Random.Next() * Math.PI * 2;
                double sp = 75 + Random.Next() * 125;
                double x = Cx + (Random.Next() - .5) * 14;
                double y = Cy + (Random.Next() - .5) * 14;
                W.Spawn(x, y, Mat.Lava, DMath.Cos(a) * sp, DMath.Sin(a) * sp - 65, element: Element.Fire, heat: 255);
            }
            Fx.Ring(Cx, Cy, 26, 0xff6a1e);
            Fx.Spark(Cx, Cy, 20, 0xffd27a, -40);
            Fx.Shake(9);
            Fx.HitStop(3);
            HurtSelf(8, Element.Fire);
        }

        /// <summary>Vỏ đỏ rực bị đập nứt (đòn nặng, hay tự đâm vào tường đá).</summary>
        bool Crack(string tell, double damage, Element by)
        {
            if (!Break(tell)) return false;
            S.Heat = DMath.Max(90, S.Heat - 75);
            Rubble(18, 200, 190);
            Fx.Ring(Cx, Cy, 26, 0xffd27a);
            Fx.Spark(Cx, Cy, 16, 0xf0d3a8, -35);
            Fx.Shake(9);
            Fx.HitStop(3);
            HurtSelf(damage, by);
            return true;
        }

        void Kneel()
        {
            if (!Break("GÃY CHÂN ĐÁ — KHUỴU GỐI!")) return;
            S.Heat = DMath.Max(80, S.Heat - 40);
            Rubble(12, 130, 110);
            Fx.Ring(Cx, Cy, 22, 0xff9d57);
            Fx.Spark(Cx, Cy, 14, 0xf0d3a8, -30);
            Fx.Shake(7);
            HurtSelf(6, Element.Earth);
        }

        /// <summary>Mảnh vỏ văng ra bốn phía.</summary>
        void Rubble(int count, double speed, int heat)
        {
            for (int k = 0; k < count && GrainsFree > 20; k++)
            {
                double a = Random.Next() * Math.PI * 2;
                double sp = speed * (.5 + Random.Next() * .7);
                double x = Cx + (Random.Next() - .5) * 14;
                double y = Cy + (Random.Next() - .5) * 14;
                W.Spawn(x, y, Mat.Gravel, DMath.Cos(a) * sp, DMath.Sin(a) * sp - 55, element: Element.Earth, heat: heat);
            }
        }

        // ================================================================ mỗi khung
        public override void Passive()
        {
            if (!S.Built)
            {
                S.Built = true;
                S.LastHp = Life.Hp;
            }
            S.ImmuneTime = DMath.Max(0, S.ImmuneTime - Dt);
            S.SteamCooldown = DMath.Max(0, S.SteamCooldown - Dt);
            S.VineCooldown = DMath.Max(0, S.VineCooldown - Dt);
            S.LegCooldown = DMath.Max(0, S.LegCooldown - Dt);
            S.GuardFlash = DMath.Max(0, S.GuardFlash - Dt);
            FeelHeat();
            ShockLegs();
            if (B.Stagger <= 0 && S.ImmuneTime <= 0 && B.LegsAlive <= N.DropAt) Kneel();
            EatSoil();
            BurnVines();
            Tremble();
            ref Body p = ref Body;
            if (!Piloted || !(Steering.DirY < 0) || !p.Ground || B.Move != null || B.Stagger > 0) return;
            p.Vy = -255;                                                // người lái bấm lên: nhảy
            Fx.Spark(Cx, p.Y + p.H, 6, 0xf0d3a8, -20);
        }

        readonly List<int> _wet = new List<int>();

        /// <summary>Lửa, dung nham, nước quanh thân làm vỏ nóng lên hay nguội đi, và những gì xảy ra khi nó quá nóng.</summary>
        void FeelHeat()
        {
            int hot = 0, fire = 0;
            _wet.Clear();
            Disc.Cursor it = new Disc(Cx, Cy, 16).Cells();
            while (it.Next())
            {
                byte m = G.Mat[it.I];
                if (m == Mat.Water) _wet.Add(it.I);
                else if (m == Mat.Lava)
                {
                    fire += 2;
                    hot++;
                }
                else if (m == Mat.Fire)
                {
                    fire++;
                    hot++;
                }
                else if (G.Heat[it.I] > 115) hot++;
            }
            ref StatusSet status = ref StatusOf(Me);
            bool drowned = status[Status.Submerged] > 0;
            bool damp = drowned || status[Status.Wet] > 0;
            if (B.Stagger > 0)
            {
                S.Heat = DMath.Max(70, S.Heat - 18 * Dt);
                return;
            }
            if (fire > 0 || hot >= 6) Stoke((16 + fire * 4.5 + hot * .9) * Dt);
            else if (S.Heat > RestHeat) S.Heat = DMath.Max(RestHeat, S.Heat - (damp ? 16 : N.CoolRate) * Dt);
            else if (S.Heat < RestHeat) S.Heat = DMath.Min(RestHeat, S.Heat + 22 * Dt);

            if (_wet.Count >= 5 || drowned)
            {
                if (RedHot && S.ImmuneTime <= 0)
                {
                    BoilOff();
                    Shock(10);
                    return;
                }
                if (S.SteamCooldown <= 0) PuffSteam();
            }
            if (S.Heat >= N.MeltAt && S.ImmuneTime <= 0)
            {
                Melt();
                return;
            }
            if (!RedHot || Frame % 8 != 0) return;
            Do.Heat(Cx, Cy + 4, 18, DMath.Round(S.Heat * .85));         // hào quang nhiệt: nung sàn, đốt cầu gỗ dưới chân
            Fx.SparkIn(Cx, Cy, 16, 16, 1, 0xffd27a, -28, .4, .5);
        }

        void BoilOff()
        {
            for (int k = 0; k < _wet.Count; k += 2) G.Set(_wet[k], 0);
        }

        /// <summary>Vỏ chưa đỏ mà gặp nước: chỉ xả hơi đẩy người ra.</summary>
        void PuffSteam()
        {
            BoilOff();
            Do.Place(Cx, Cy, Mat.Steam, 20, 15, new LifeRange(55, 95));
            Do.Hit(Cx, Cy, 24, 3, 130, 75, new Cause(Me, Element.Fire));
            S.Heat = DMath.Max(RestHeat - 10, S.Heat - 24);
            S.SteamCooldown = 1.6;
            Say("VỎ NGUỘI — XẢ ÁP HƠI NƯỚC!", .9);
        }

        int WaterAround(double x, double y, double r)
        {
            int n = 0;
            Disc.Cursor it = new Disc(x, y, r).Cells();
            while (it.Next())
                if (G.Mat[it.I] == Mat.Water) n++;
            return n;
        }

        /// <summary>Lò đang nóng mà nước dội trúng gối hay bàn chân: gãy luôn chân đó.</summary>
        void ShockLegs()
        {
            if (B.Stagger > 0 || S.LegCooldown > 0 || S.Heat < N.HotAt - 15) return;
            foreach (Leg l in B.Legs)
            {
                if (!l.Alive) continue;
                int wet = WaterAround(l.KneeX, l.KneeY, 6);
                if (wet < 4) wet += WaterAround(l.FootX, l.FootY - 2, 5);
                if (wet < 4) continue;
                double x = l.KneeX, y = l.KneeY;
                Shed(l);
                Do.Place(x, y, Mat.Steam, 10, 8, new LifeRange(40, 70));
                S.LegCooldown = .7;
                Say("SỐC NHIỆT — GÃY CHÂN ĐÁ!", .9);
                return;
            }
        }

        /// <summary>Đứng yên trên đất, bùn hay sỏi thì nuốt dần để hồi máu.</summary>
        void EatSoil()
        {
            ref Vitals v = ref Life;
            ref Body p = ref Body;
            if (v.Hp < S.LastHp - .05) S.EatPause = N.EatPause;
            S.LastHp = v.Hp;
            S.EatPause = DMath.Max(0, S.EatPause - Dt);
            if (B.Stagger > 0 || S.EatPause > 0 || !p.Ground || v.Hp >= v.MaxHp) return;
            int soil = 0;
            int y = Math.Min(GH - 2, DMath.Floor(p.Y + p.H + 1));
            for (int x = Math.Max(5, DMath.Floor(p.X)); x <= Math.Min(GW - 6, DMath.Floor(p.X + p.W)); x += 2)
            {
                byte m = G.At(x, y);
                if (m == Mat.Dirt || m == Mat.Mud || m == Mat.Gravel) soil++;
            }
            if (soil < 3) return;
            Heal(N.EatRate * Dt);
            if (Frame % 27 == 0) Fx.SparkIn(Cx, p.Y + p.H, 14, 0, 3, 0xc09060, -45, .4);
        }

        /// <summary>Bị dây leo trói hay quấn quanh: xả nhiệt đốt rụi.</summary>
        void BurnVines()
        {
            if (B.Stagger > 0 || S.VineCooldown > 0 || S.Heat < 105) return;
            if (!(StatusOf(Me)[Status.Entangled] > .2))
            {
                int vines = 0;
                Disc.Cursor it = new Disc(Cx, Cy, 15).Cells();
                while (it.Next())
                    if (G.Mat[it.I] == Mat.Vine) vines++;
                if (vines < 10) return;
            }
            Do.Heat(Cx, Cy, 22, 230);
            Do.Place(Cx, Cy, Mat.Fire, 14, 13, new LifeRange(30, 55));
            StatusOf(Me).Remove(Status.Entangled);
            S.VineCooldown = 3.2;
            Say("XẢ NHIỆT ĐỐT DÂY LEO!", .9);
        }

        /// <summary>Pha cuối: cứ một lúc lại rụng một mảng trần nóng xuống đầu kẻ gần nhất.</summary>
        void Tremble()
        {
            if (Stage == 3 && B.Stagger <= 0)
            {
                S.TremorTime -= Dt * B.Tempo;
                if (S.TremorTime <= 0)
                {
                    S.TremorTime = N.TremorEvery;
                    Entity near = Entity.None;
                    double best = 1e9;
                    foreach (Entity f in Enemies())
                    {
                        double d = Math.Abs(BodyOf(f).Cx - Cx);
                        if (d >= best) continue;
                        best = d;
                        near = f;
                    }
                    if (!near.IsNone) LoosenRoof(S.Falls, BodyOf(near).Cx + BodyOf(near).Vx * .35, 40, 1);
                }
            }
            DropRoof(S.Falls, 48, 0xff9d57, 210);
        }
    }
}
