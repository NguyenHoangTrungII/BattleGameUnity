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
    /// NHỆN RỄ CỔ THỤ — kẻ săn mồi trên mạng tơ.
    /// <para>Treo trên trần thì Lõi có Vỏ Cổ Thụ, gần như không ăn sát thương: phải cắt, đốt hay bứng sáu chân VINE thật để kéo
    /// nó rơi. Chân
    /// cắm đất màu hút nhựa hồi máu. Hết hở Lõi thì Bật Rễ: quật kẻ đứng sát dưới và phóng chân lên lại trần.</para>
    /// <para>Mạng tơ cảm rung: ai chạm tơ là nhện biết và vồ trói ngay; trói đủ lâu thì bọc kén hút máu. Tơ cháy rất nhanh, là ngòi lửa
    /// lên tận chân; chân nóng quá thì nhện tự bứt bỏ rồi đu đi.</para>
    /// <para>Ba pha: giăng tơ · rễ trồi từ nền · cổ thụ thức giấc (trần sập theo nhịp trên đầu con mồi).</para>
    /// </summary>
    public sealed partial class SpiderScript : BossScript<SpiderNumbers, SpiderMemory, SpiderMove>
    {
        /// <summary>Tầm tay rễ · tầm phóng tơ · người lái kéo người bị trói được tối đa bao lâu.</summary>
        const double Reach = 175, SnareRange = 185, SnareHold = 1.6;
        static readonly RipShape Tall = new RipShape(14, 6, 18), Wide = new RipShape(13, 16, 7), Roof = new RipShape(6, 6, 8, 12);

        static readonly SplitSpec SplitStone = new SplitSpec
        {
            Debris = Mat.Gravel,
            Effect = new GrainEffect { Damage = .35, Push = 8 },
            Element = Element.Earth,
            FlingX = 115,
            FlingY = 55,
            MinLive = 20,
            RingRgb = 0xf0d3a8,
            DustRgb = 0xffd9a0
        };

        public SpiderScript() : base("nhen-re-co-thu") { }
        protected override BossNumbers ReadNumbers(NumberTable t, ArmorRule armor) => new SpiderNumbers(t, armor);

        StatusDef Cocoon => Def.Statuses[0];
        bool InCocoon(Entity f) => StatusOf(f)[Cocoon.Id] > 0;
        bool FoeInCocoon => HasFoe && InCocoon(Foe);
        bool CeilingFalls => Stage == 3;

        protected override void Define()
        {
            Move("weave", Weave, () => PlanStrand(FoeX, FoeY, false), () => PlanStrand(HandX, HandY, true));
            Move("pillarYank", PillarYank, () => FoeInCocoon ? PillarAboveFoe() : Pillar(), AimWood);
            Move("rockShield", RockShield, Stone, AimStone);
            Move("twinSnap", TwinSnap, Stone, AimStone, meter: () => M.Snap);
            Move("snareSlam", SnareSlam, start: StartSnare);
            Move("rootSpike", RootSpike, SpikeUnderFoe, SpikeUnderHand);
            Move("webSwing", WebSwing, SwingAside, SwingToHand);
            Move("lignifyWeb", LignifyWeb);
            When("dodging", () => S.DodgeSide != 0);
            When("foeInCocoon", () => FoeInCocoon);
            When("webTrembles", () => Trembling && DMath.Hypot(S.TremorX - Cx, S.TremorY - Cy) < SnareRange + 10);
            When("foeStandsOnRoots", () => Stage > 1 && HasFoe && BodyOf(Foe).Ground);
            When("hurtALot", () => B.Threat >= 24);
            When("noWebNearFoe", () => S.Strands.Count < N.WebMax && !WebNear(FoeX, FoeY, 30));
            When("foeInSnareRange", () => B.FoeDistance < SnareRange);
            When("foeFarAside", () => Math.Abs(FoeX - Cx) > 140);
            When("webNotFull", () => S.Strands.Count < N.WebMax);
            Pick("grabNearest", GrabNearest);
            Pick("spikeOrSnare", () => !HasFoe && Stage > 1 && HandOnGround ? "rootSpike" : "snareSlam");
        }

        // ================================================================ rình
        /// <summary>Lượn cạnh đối thủ, nhấp nhô theo nhịp; pha sau hạ thấp hơn. Kẹt dưới cầu thì né sang cột trống rồi mới leo.</summary>
        public override void Idle()
        {
            BodyRule r = Def.Body;
            if (Cy > r.AreaY1 + 8)
            {
                double x = ClearColumn();
                B.GoalX = x;
                B.GoalY = Math.Abs(x - Cx) < 8 ? r.AreaY0 + 24 : Cy - 2;
                return;
            }
            double sway = Frame * .018;
            double side = Cx >= FoeX ? 1 : -1;
            double ease = DMath.Min(1, Dt * 2.4);
            double wantX = Clamp(FoeX + side * (92 + DMath.Sin(sway) * 38), r.AreaX0, r.AreaX1);
            double wantY = Clamp(68 + DMath.Sin(sway * 1.3) * 28 + (Stage > 1 ? 14 : 0), r.AreaY0, r.AreaY1);
            B.GoalX += (wantX - B.GoalX) * ease;
            B.GoalY += (wantY - B.GoalY) * ease;
        }

        /// <summary>Cột trống gần nhất từ thân thẳng lên vùng rình, nhớ nửa giây.</summary>
        double ClearColumn()
        {
            if (S.ClimbFrame > Frame - 30) return S.ClimbX;
            BodyRule r = Def.Body;
            double top = Body.Y - 2, best = Cx;
            bool Clear(double at)
            {
                int x = DMath.Round(at);
                for (int y = (int)r.AreaY0; y <= top; y += 3)
                    if (!Open(x - 8, y) || !Open(x, y) || !Open(x + 8, y)) return false;
                return true;
            }
            for (int d = 0; d <= 160; d += 8)
            {
                double a = Clamp(Cx + d, r.AreaX0, r.AreaX1);
                double b = Clamp(Cx - d, r.AreaX0, r.AreaX1);
                if (Clear(a))
                {
                    best = a;
                    break;
                }
                if (Clear(b))
                {
                    best = b;
                    break;
                }
            }
            S.ClimbX = best;
            S.ClimbFrame = Frame;
            return best;
        }

        // ================================================================ sự kiện
        public override void PhaseStarted()
        {
            if (Stage == 3)
            {
                Say("CỔ THỤ THỨC GIẤC!", 1.6);
                Fx.Shake(8);
                S.CollapseTime = 2;
            }
            else Say("RỄ TRỒI!", 1.4);
        }

        /// <summary>Mỗi lần hở Lõi chỉ lấy được một phần máu: ăn quá mức đó thì vỏ khép lại sớm.</summary>
        public override void Hurt(double damage, bool open)
        {
            if (!open || !WindowSpent(damage, N.WinCap)) return;
            EndStagger();
            Say("LÕI KHÉP VỎ!", .6);
        }

        /// <summary>Đá tảng hay đòn Đất đủ nặng đập vào thân đang treo thì rung bật một chân bám.</summary>
        public override void Guarded(double damage, bool heavy, in Blow blow)
        {
            Fx.Spark(Body.Cx, Body.Cy, 2, 0xc9a26b, -20, .4, .5);
            S.BarkFlash = .12;
            if (heavy && blow.Damage >= N.PopDmg && (blow.Element == Element.Earth || blow.Element == Element.Neutral)) PopLeg();
        }

        /// <summary>Rơi đập đất: mạng tơ giữ kén mất chỗ treo, mọi kén bung ra.</summary>
        public override void Fell()
        {
            B.WindowDamage = 0;
            foreach (Entity f in Enemies())
            {
                if (!InCocoon(f)) continue;
                StatusOf(f).Remove(Cocoon.Id);
                Fx.Spark(BodyOf(f).Cx, BodyOf(f).Cy, 10, 0xd9ecb8, -30);
                Fx.Ring(BodyOf(f).Cx, BodyOf(f).Cy, 14, 0xd9ecb8);
            }
        }

        /// <summary>Bật Rễ: phóng vài chân từ đất lên tận trần, quật văng ai đứng sát dưới.</summary>
        public override void Recovered()
        {
            RegrowNow(N.BurstRegrow, 230, 3, 40);
            foreach (Entity f in Enemies())
            {
                double fx = BodyOf(f).Cx, fy = BodyOf(f).Cy;
                if (Math.Abs(fx - Cx) < N.BurstR && fy > Cy - 14 && fy < Cy + 44)
                    Hit(f, N.BurstDmg, Element.Wood, Toward(Cx, fx) * 230, -170, .35);
            }
            Fx.Ring(Cx, Cy, N.BurstR, 0x9df57a);
            Fx.Spark(Cx, Cy + 6, 16, 0x9df57a, -60);
            Fx.Shake(6);
            Say("BẬT RỄ!", 1.2);
            B.GoalX = Cx;
            B.GoalY = 64;
            Lift(1.3);
            S.FreshTime = N.FreshTime;
        }

        /// <summary>Trong kén: không đi, không đánh, không dùng tay. Đổi phím liên tục hay lửa thì thoát sớm.</summary>
        public override void StatusTick(Entity victim, ref StatusSet s, double dt)
        {
            Status id = Cocoon.Id;
            StunAtLeast(victim, .1);
            if (Struggled(victim)) s.Set(id, DMath.Max(0, s[id] - .22));
            if (s.Has(Status.Burning)) s.Set(id, DMath.Max(0, s[id] - dt * 2.5));
            BodyOf(victim).Vx *= .85;
        }

        // ================================================================ nội tại mỗi khung
        public override void Passive()
        {
            RebindShock();
            ShakeOff();
            SapRoots();
            CoolRoots();
            ShedBurning();
            TendWeb();
            CollapseCeiling();
            S.BarkFlash = DMath.Max(0, S.BarkFlash - Dt);
            ClimbBack();
        }

        /// <summary>
        /// Chấn chân: một chân bị cắt đứt thật thì mọi chân dự phòng phải chờ thêm mới bám lại được. Cắt liền tay hai chân là kéo được nhện
        /// rơi, kể cả khi nó còn chân dự phòng.
        /// </summary>
        void RebindShock()
        {
            if (S.SeenAlive.Length != B.Legs.Length) S.SeenAlive = new bool[B.Legs.Length];
            bool shock = false;
            for (int k = 0; k < B.Legs.Length; k++)
            {
                Leg l = B.Legs[k];
                shock |= S.SeenAlive[k] && !l.Alive && l.RegrowTime >= 2;
                S.SeenAlive[k] = l.Alive;
            }
            if (!shock) return;
            foreach (Leg l in B.Legs)
                if (!l.Alive) l.RegrowTime = DMath.Max(l.RegrowTime, N.Rebind);
        }

        /// <summary>Chân bám xa thân nhất (bám lỏng nhất) bị rung bật ra.</summary>
        void PopLeg()
        {
            if (!B.Suspended || S.PopCooldown > 0) return;
            Leg best = null;
            double far = -1;
            foreach (Leg l in B.Legs)
            {
                if (!l.Alive) continue;
                double d = DMath.Hypot(l.FootX - Cx, l.FootY - Cy);
                if (d > far)
                {
                    far = d;
                    best = l;
                }
            }
            if (best == null) return;
            Shed(best);
            S.PopCooldown = N.PopCd;
            Fx.Shake(4);
            Say("ĐÁ ĐẬP BẬT RỄ!", 1);
        }

        /// <summary>Rũ mồi: ai leo lên sát thân quá lâu thì bị hất văng.</summary>
        void ShakeOff()
        {
            ref Body p = ref Body;
            S.ShakeCooldown = DMath.Max(0, S.ShakeCooldown - Dt);
            S.PopCooldown = DMath.Max(0, S.PopCooldown - Dt);
            if (p.Ground && S.AirTime > .35 && B.LandImmune > 0 && B.Stagger <= 0 && !(B.TellTime > 0)) Say("RỄ MỚI DẺO — LÕI CHƯA HỞ!", 1);
            S.AirTime = p.Ground || B.Suspended ? 0 : S.AirTime + Dt;
            if (!B.Suspended)
            {
                S.HugTime = 0;
                return;
            }
            List<Entity> on = Enemies();
            for (int k = on.Count - 1; k >= 0; k--)
            {
                ref Body f = ref BodyOf(on[k]);
                if (!(f.X + f.W > p.X - 20 && f.X < p.X + p.W + 20 && f.Y + f.H > p.Y - 10 && f.Y < p.Y + p.H + 10)) on.RemoveAt(k);
            }
            S.HugTime = on.Count > 0 ? S.HugTime + Dt : 0;
            if (S.HugTime < N.ShakeHold || S.ShakeCooldown > 0) return;
            foreach (Entity f in on) Hit(f, N.ShakeDmg, Element.Wood, Toward(Cx, BodyOf(f).Cx) * 230, -110, .35);
            S.ShakeCooldown = N.ShakeCd;
            S.HugTime = 0;
            Fx.Ring(Cx, Cy, 16, 0xc9a26b);
            Fx.Shake(3);
            Say("RŨ MỒI!", .8);
        }

        /// <summary>Chân cắm đất màu hút nhựa hồi máu, ngưng một lúc sau mỗi lần trúng đòn. Con mồi trong kén cũng nuôi nhện.</summary>
        void SapRoots()
        {
            ref Vitals v = ref Life;
            if (v.Hp < S.LastHp - .05) S.SapPause = N.SapPause;
            S.SapPause = DMath.Max(0, S.SapPause - Dt);
            int n = 0;
            if (B.Suspended && S.SapPause <= 0)
                foreach (Leg l in B.Legs)
                    if (l.Alive && l.Fertile && l.Heat < 60) n++;
            if (n > 0 && v.Hp < v.MaxHp)
            {
                Heal(n * N.SapRate * Dt);
                if (Frame % 14 == 0)
                    foreach (Leg l in B.Legs)
                        if (l.Alive && l.Fertile) Fx.Spark(l.KneeX, l.KneeY, 1, 0xb5f5c0, -30, .5);
            }
            int fed = 0;
            foreach (Entity f in Enemies())
                if (InCocoon(f)) fed++;
            if (fed > 0) Heal(fed * Cocoon.Dps * Dt);
            S.LastHp = v.Hp;
        }

        /// <summary>
        /// Rễ mới đầy nhựa thì chưa nóng lên được. Rễ cũ bắt đầu nóng thì tiết nhựa hạ nhiệt mọi chân, rồi phải nghỉ: người chơi lửa nhử nó
        /// dùng trước, rồi đốt nhiều chân trong lúc nó còn nghỉ.
        /// </summary>
        void CoolRoots()
        {
            if (S.FreshTime > 0) S.FreshTime -= Dt;
            foreach (Leg l in B.Legs)
                if (l.Alive && (l.StretchTime > 0 || S.FreshTime > 0)) l.Heat = DMath.Min(l.Heat, 45);
            S.DouseCooldown = DMath.Max(0, S.DouseCooldown - Dt);
            if (S.DouseCooldown > 0 || !B.Suspended) return;
            bool hot = false;
            foreach (Leg l in B.Legs) hot |= l.Alive && l.Heat >= 60;
            if (!hot) return;
            foreach (Leg l in B.Legs)
                if (l.Alive) l.Heat = 20;
            S.DouseCooldown = N.DouseCd;
            Say("NHỰA DẬP LỬA!", 1);
        }

        /// <summary>
        /// Chân nóng quá thì tự bứt bỏ trước khi lửa lan vào Lõi (bứt xong vẫn phải còn treo được), rồi đu tơ né phía có lửa.
        /// </summary>
        void ShedBurning()
        {
            S.ShedCooldown = DMath.Max(0, S.ShedCooldown - Dt);
            if (S.ShedCooldown <= 0 && B.LegsAlive > N.DropAt + 1)
            {
                Leg hot = null;
                foreach (Leg l in B.Legs)
                    if (l.Alive && l.Heat >= N.ShedHeat && (hot == null || l.Heat > hot.Heat)) hot = l;
                if (hot != null)
                {
                    Shed(hot, true);
                    S.DodgeSide = hot.Side;
                    S.DodgeTime = 1.4;
                    S.ShedCooldown = .4;
                    Say("TỰ BỨT CHÂN CHÁY!", 1);
                }
            }
            if (S.DodgeSide == 0) return;
            S.DodgeTime -= Dt;
            if (S.DodgeTime <= 0) S.DodgeSide = 0;
        }

        /// <summary>Nằm đất mà không hở Lõi (rơi nhẹ, bị đẩy): phóng rễ leo lại trần thay vì nằm chờ.</summary>
        void ClimbBack()
        {
            if (B.Suspended)
            {
                S.GroundTime = 0;
                return;
            }
            if (B.Stagger > 0 || !Body.Ground) return;
            S.GroundTime += Dt;
            if (S.GroundTime <= .45) return;
            RegrowNow(N.BurstRegrow, 230, 3, 40);
            Lift(1.3);
            B.GoalX = Cx;
            B.GoalY = 66;
            S.GroundTime = -1.2;
            S.FreshTime = N.FreshTime;
            Say("LEO TƠ!", 1);
            Fx.Streak(Cx, Cy, Cx, 14, .3);
        }

        // ================================================================ trần sập (pha cuối)
        void CollapseCeiling()
        {
            if (CeilingFalls && B.Suspended)
            {
                S.CollapseTime -= Dt * B.Tempo;
                if (S.CollapseTime <= 0)
                {
                    S.CollapseTime = N.CollapseEvery;
                    Entity prey = Entity.None;
                    double near = 1e9;
                    foreach (Entity f in Enemies())
                    {
                        double d = Math.Abs(BodyOf(f).Cx - Cx);
                        if (d < near)
                        {
                            near = d;
                            prey = f;
                        }
                    }
                    if (!prey.IsNone) PlanCollapse(BodyOf(prey).Cx + BodyOf(prey).Vx * .35);
                }
            }
            foreach (SpiderMemory.Fall f in S.Falls)
            {
                f.Left -= Dt;
                Fx.SparkIn(f.X - 5, f.Y + 2, 10, 0, 1, 0xd8c7a4, 40, .6, .55);    // bụi rơi báo trước
                if (f.Left > 0) continue;
                Entity c = RipChunk(f.X, f.Y, f.Material, N.CollapseCells, Roof);
                if (c.IsNone) continue;
                ThrowChunk(c, 0, 30);
                Fx.Shake(5);
                Fx.Ring(f.X, f.Y + 6, 14, 0xd8c7a4);
            }
            S.Falls.RemoveAll(f => f.Left <= 0);
        }

        void PlanCollapse(double at)
        {
            int x = DMath.Round(Clamp(at, 14, GW - 15));
            for (int pass = 0; pass < 3; pass++)                        // tránh chỗ chân mình đang bám
            {
                bool moved = false;
                foreach (Leg l in B.Legs)
                    if (l.Alive && Math.Abs(l.FootX - x) < 12)
                    {
                        x += l.FootX <= x ? 14 : -14;
                        moved = true;
                    }
                if (!moved) break;
            }
            x = DMath.Clamp(x, 14, GW - 15);
            int y = DMath.Round(DMath.Min(Cy, 120));
            while (y > 3 && Open(x, y)) y--;
            byte m = G.At(x, y);
            if (m != Mat.Dirt && m != Mat.Stone) return;                // đá gốc: không sập được
            S.Falls.Add(new SpiderMemory.Fall { X = x, Y = y, Material = m, Left = N.CollapseTell, Total = N.CollapseTell });
        }

        public override void HeldCells(List<int> into)
        {
            foreach (SpiderMemory.Strand t in S.Strands)
                foreach (int i in t.Cells)
                    if (G.Mat[i] == Mat.Vine) into.Add(i);
        }
    }
}
