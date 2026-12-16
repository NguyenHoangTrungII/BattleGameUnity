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
    /// ĐÀN GIÁC PHONG — bầy hình khối sống. Hạch Chúa bay lơ lửng, chỉ huy vài chục con ong tam giác được mô phỏng từng con.
    /// <para>Đàn là giáp: còn nhiều con hộ vệ thì gần như không ăn sát thương. Lúc đàn rời đi xếp hình tấn công thì hở sườn.</para>
    /// <para>Phá đàn bằng vật lý: lửa cháy lan, nước làm nặng cánh, khối đá nghiền nát, gió thổi tản, dây leo giữ chân. Còn quá ít con thì
    /// Hạch Chúa mất lực nâng, rơi xuống đất và hở Lõi; hết hở thì gặm đất đẻ đàn mới.</para>
    /// </summary>
    public sealed partial class HornetSwarmScript : BossScript<HornetSwarmNumbers, HornetSwarmMemory, HornetSwarmMove>
    {
        const double FlyTop = 36, FlyBottom = 156;

        public HornetSwarmScript() : base("dan-giac-phong") { }
        protected override BossNumbers ReadNumbers(NumberTable t, ArmorRule armor) => new HornetSwarmNumbers(t, armor);

        protected override void Define()
        {
            Func<Spot?> Foe(int least) => () => S.Fit >= least ? new Spot(FoeX, FoeY) : (Spot?)null;
            Func<Spot?> Hand(int least) => () => S.Fit >= least ? new Spot(HandX, HandY) : (Spot?)null;
            Move("swordDrop", SwordDrop, () => S.Fit >= 20 ? new Spot(Clamp(FoeX, 28, GW - 29), FoeY) : (Spot?)null,
                () => S.Fit >= 20 ? new Spot(Clamp(HandX, 28, GW - 29), HandY) : (Spot?)null, GatherSword, () => M.Lock);
            Move("prismDrill", PrismDrill, Foe(18), Hand(18), GatherDrill);
            Move("hexSaw", HexSaw, Foe(20), Hand(20), GatherSaw);
            Move("prismClap", PrismClap, Foe(24), Foe(24), GatherPlates, () => M.Lock);
            Move("swarmHarass", SwarmHarass, start: GatherSquads);
            When("enoughToCageFoe", () => Stage > 1 && HasFoe && S.Fit >= 28);
            When("enoughForSword", () => S.Fit >= 28);
            When("enoughForDrill", () => S.Fit >= 22);
            When("enoughForSaw", () => S.Fit >= 24);
            Pick("clapOrHarass", () => (Stage > 1 || HasFoe) && S.Fit >= 24 ? "prismClap" : "swarmHarass");
        }

        // ================================================================ rình và sự kiện
        /// <summary>Lượn ở góc trên đối thủ, liên tục đổi bên.</summary>
        public override void Idle()
        {
            double t = Frame * .038, ease = DMath.Min(1, Dt * 4.5);
            double wantX = Clamp(FoeX + (DMath.Sin(t * .7) >= 0 ? 1 : -1) * (78 + DMath.Cos(t) * 28), 38, GW - 39);
            double wantY = Clamp(DMath.Min(FoeY - 62, 110) + DMath.Sin(t * 1.4) * 20, FlyTop, FlyBottom);
            B.GoalX += (wantX - B.GoalX) * ease;
            S.HoverY += (wantY - S.HoverY) * ease;
        }

        public override void PhaseStarted()
        {
            if (Stage == 3)
            {
                Hatch(14, Cx, Cy, 22);
                Say("LOẠN HÌNH BẤT TẬN!", 1.6);
                Fx.Shake(8);
                Fx.Ring(Cx, Cy, 30, 0x5ce1e6);
            }
            else
            {
                Hatch(8, Cx, Cy, 20);
                Say("LIÊN HOÀN ĐA GIÁC!", 1.4);
                Fx.Shake(5);
                Fx.Ring(Cx, Cy, 24, 0xffd86b);
            }
        }

        public override void Hurt(double damage, bool open)
        {
            if (!open || !WindowSpent(damage, N.WinCap)) return;
            EndStagger();
            Say("HẠCH CHÚA THU ĐÀN!", .7);
        }

        /// <summary>Càng ít con hộ vệ thì giáp càng mỏng. Đòn trúng Hạch Chúa cũng làm rụng vài con đang bám sát.</summary>
        public override void Guarded(double damage, bool heavy, in Blow blow)
        {
            double cover = Clamp(S.Escort / 18.0, 0, 1);
            if (cover < .85 && N.Guard < N.FlankMax)
            {
                double extra = damage / N.Guard * DMath.Max(0, Lerp(N.FlankMax, N.Guard, cover) - N.Guard);
                if (extra > .4)
                {
                    HurtSelf(extra, heavy ? blow.Element : Element.Neutral, pop: false);
                    S.FlankFlash = .18;
                    if (cover < .35 && !(B.TellTime > 0)) Say("ĐÀN RỜI LÕI — HỞ SƯỜN!", .6);
                }
            }
            else S.GuardFlash = .14;
            Element by = heavy ? blow.Element : Element.None;
            double loss = DMath.Max(45, (heavy ? DMath.Or(blow.Damage, 6) : 6) * 8);
            int struck = 0;
            foreach (Hornet h in S.Hornets)
            {
                if (struck >= 4) break;
                if (DMath.Hypot(h.X - Cx, h.Y - Cy) >= 26) continue;
                if (by == Element.Fire) h.Fire = DMath.Max(h.Fire, 1.8);
                else if (by == Element.Water) h.Wet = DMath.Max(h.Wet, 2.2);
                else if (by == Element.Wind)
                {
                    h.Scatter = 1.1;
                    h.Vx += (h.X - Cx) * 14;
                    h.Vy -= 80;
                }
                h.Health -= loss;
                struck++;
            }
            Fx.Spark(Cx, Cy, 3, S.FlankFlash > 0 ? 0xffd86b : 0x5ce1e6, -20, .4, .6);
        }

        /// <summary>Gặm đất dưới chân đẻ lứa mới, hất văng ai đứng sát rồi bay vụt lên.</summary>
        public override void Recovered()
        {
            B.WindowDamage = 0;
            S.ImmuneTime = 5.5;
            S.Landed = false;
            int chewed = 0;
            Disc.Cursor it = new Disc(DMath.Round(Cx), DMath.Min(GH - 8, DMath.Round(Body.Y + Body.H + 4)), 16).Cells();
            while (it.Next() && chewed < 28)
            {
                byte m = G.Mat[it.I];
                if (G.Dyn[it.I] != 0 || (m != Mat.Dirt && m != Mat.Gravel && m != Mat.Mud && !(m == Mat.Stone && chewed < 14))) continue;
                G.Set(it.I, 0);
                if (++chewed % 3 == 0) Fx.Spark(it.X, it.Y, 2, 0x5ce1e6, -65, .5);
            }
            if (chewed > 0) StructureChanged(true);
            Hatch(DMath.Max(24, N.MaxBees - S.Hornets.Count), Cx, Cy, 22);
            Do.Force(Cx, Cy, 34, 420, 120, Effects.Flow.Outward);
            Do.Hit(Cx, Cy, 34, N.RecoverDmg, 250, 170, new Cause(Me, Element.Wind), .36);
            Fx.Ring(Cx, Cy, 34, 0x5ce1e6);
            Fx.Shake(7);
            Body.Vy = -210;
            S.HoverY = 74;
            Say("GẶM ĐẤT ĐẺ ĐÀN!", 1.2);
        }

        // ================================================================ mỗi khung
        public override void Passive()
        {
            if (!S.Built)
            {
                S.Built = true;
                Hatch(N.MaxBees, Cx, Cy, 24);
            }
            S.ImmuneTime = DMath.Max(0, S.ImmuneTime - Dt);
            S.RegenPause = DMath.Max(0, S.RegenPause - Dt);
            S.GuardFlash = DMath.Max(0, S.GuardFlash - Dt);
            S.FlankFlash = DMath.Max(0, S.FlankFlash - Dt);
            if (B.Move == null && S.Forming) Disband();
            FeelHands();
            StepHornets();
            Regrow();
            if (B.Stagger <= 0 && S.ImmuneTime <= 0 && S.Fit <= N.DropBees) Collapse();
            Fly();
        }

        /// <summary>Vỡ đàn: Hạch Chúa mất lực nâng.</summary>
        void Collapse()
        {
            B.WindowDamage = 0;
            S.Landed = false;
            Disband();
            Stagger(N.StaggerTime);
            StunAtLeast(Me, .45);
            Say("VỠ ĐÀN GIÁC PHONG — HẠCH CHÚA RƠI!", 1.5);
            Fx.Ring(Cx, Cy, 26, 0xffd86b);
            Fx.Spark(Cx, Cy, 18, 0x5ce1e6, -35);
            Fx.Shake(7);
            Fx.HitStop(2);
        }

        void Fly()
        {
            if (B.Stagger > 0)
            {
                if (!Body.Ground || S.Landed) return;
                S.Landed = true;
                Fx.Shake(6);
                Fx.Ring(Cx, Body.Y + Body.H, 18, 0xffd86b);
                Fx.Spark(Cx, Body.Y + Body.H, 12, 0xffd86b, -40);
                return;
            }
            if (B.Move != null && B.Move.Def.Id == "prismDrill" && B.Move.Sub == 1) return;    // mũi khoan tự lái thân
            Hover(Piloted ? PilotClimb(145, FlyTop, GH - 48) : Clamp((Clamp(S.HoverY, FlyTop, FlyBottom) - Cy) * 5.2, -135, 135), 8);
        }

        // ================================================================ đàn ong
        double MaxNow => N.MaxBees + (Stage == 3 ? 8 : 0);

        void Hatch(double count, double x, double y, double spread)
        {
            for (int k = 0; k < count && S.Hornets.Count < MaxNow; k++)
            {
                double a = Random.Next() * Math.PI * 2;
                double r = 6 + Random.Next() * spread;
                var h = new Hornet
                {
                    X = Clamp(x + DMath.Cos(a) * r, 8, GW - 9),
                    Y = Clamp(y + DMath.Sin(a) * r, 10, GH - 16),
                    Vx = (Random.Next() - .5) * 60,
                    Vy = (Random.Next() - .5) * 60,
                    Angle = a,
                    Radius = 13 + Random.Next() * 14,
                    SlotX = x,
                    SlotY = y
                };
                int way = Random.Next() < .5 ? 1 : -1;
                h.Spin = way * (2.6 + Random.Next() * 2.2);
                S.Hornets.Add(h);
            }
        }

        /// <summary>Yên ổn một lúc thì đẻ thêm từng con.</summary>
        void Regrow()
        {
            if (B.Stagger > 0 || S.RegenPause > 0 || S.Hornets.Count >= MaxNow) return;
            S.RegenTime += Dt;
            if (S.RegenTime < N.RegenEvery) return;
            S.RegenTime = 0;
            Hatch(1, Cx, Cy, 8);
        }

        void Kill(Hornet h, int rgb, double lift = -25)
        {
            h.Health = 0;
            S.RegenPause = N.RegenPause;
            Fx.Spark(h.X, h.Y, 2, rgb, lift, .55, .55);
        }

        /// <summary>Tay phép đang khua giữa đàn.</summary>
        struct Sweep
        {
            public Element By;
            public double X, Y, R, Damage;
            public bool Pull;
        }

        readonly List<Sweep> _sweeps = new List<Sweep>();

        void FeelHands()
        {
            _sweeps.Clear();
            foreach (Entity f in Enemies())
            {
                if (!E.HandPool.Has(f)) continue;
                Hand h = E.HandPool.Get(f);
                Element el = A.ElementOf(f);
                bool held = h.Primary || h.Secondary;
                bool punched = E.Punches.Has(f);
                RecentPunch p = punched ? E.Punches.Get(f) : default;
                if (el == Element.Wind && punched) _sweeps.Add(new Sweep { By = el, X = p.X, Y = p.Y, R = 28, Damage = 52 });
                else if (el == Element.Wind && held)
                    _sweeps.Add(new Sweep
                    {
                        By = el,
                        X = h.Cx,
                        Y = h.Cy,
                        R = h.R + (h.Secondary ? 24 : 18),
                        Pull = h.Secondary,
                        Damage = h.Secondary ? 14 : 26
                    });
                else if (el == Element.Water && held) _sweeps.Add(new Sweep { By = el, X = h.Cx, Y = h.Cy, R = h.R + 12 });
                else if (el == Element.Fire && held) _sweeps.Add(new Sweep { By = el, X = h.Cx, Y = h.Cy, R = h.R + 10 });
                else if (el == Element.Earth && punched) _sweeps.Add(new Sweep { By = el, X = p.X, Y = p.Y, R = 22 });
            }
        }

        void StepHornets()
        {
            int burning = 0;
            S.Escort = S.Fit = 0;
            for (int k = S.Hornets.Count - 1; k >= 0; k--)
            {
                Hornet h = S.Hornets[k];
                if (h.Health <= 0 || !Survive(h, ref burning))
                {
                    S.Hornets.RemoveAt(k);
                    continue;
                }
                Steer(h);
            }
            if (burning > 0 && Frame % 5 == 0) SpreadFire();
        }

        /// <summary>Ô lưới dưới cánh và tay phép xung quanh làm gì con này. False nếu nó chết.</summary>
        bool Survive(Hornet h, ref int burning)
        {
            int i = DMath.Clamp(DMath.Floor(h.Y), 2, GH - 4) * GW + DMath.Clamp(DMath.Floor(h.X), 4, GW - 5);
            byte m = G.Mat[i];
            if (G.Dyn[i] > 0)
            {
                Kill(h, 0xf0d3a8, -35);
                return false;
            }                                                           // khối đá bay xuyên đàn: nghiền nát
            if (m == Mat.Fire || m == Mat.Lava || G.Heat[i] > 115)
            {
                h.Fire = DMath.Max(h.Fire, m == Mat.Lava ? 2.6 : 1.7);
                h.Wet = h.Vine = 0;
                if (m == Mat.Lava) h.Health -= 120 * Dt;
            }
            if (m == Mat.Water)
            {
                h.Fire = 0;
                h.Wet = DMath.Max(h.Wet, 2.3);
                h.Drowning += Dt;
                h.Vx *= .84;
                h.Vy = DMath.Min(h.Vy + 140 * Dt, 110);
                if (h.Drowning > .48)
                {
                    Kill(h, 0xa9d6ff, -10);
                    return false;
                }
            }
            else h.Drowning = DMath.Max(0, h.Drowning - Dt * .6);
            if (m == Mat.Vine && h.Fire <= 0)
            {
                h.Vine = DMath.Max(h.Vine, 1.5);
                h.Vx *= .55;
                h.Vy *= .55;
                h.Health -= 16 * Dt;
            }
            foreach (Sweep s in _sweeps) Brush(h, s);

            if (h.Fire > 0)
            {
                h.Fire -= Dt;
                h.Health -= 54 * Dt;
                Fx.Spark(h.X, h.Y, 1, 0xff7a2f, -35, .4, .22);
                burning++;
            }
            if (h.Wet > 0)
            {
                h.Wet -= Dt;
                h.Assigned = false;
            }
            if (h.Vine > 0)
            {
                h.Vine -= Dt;
                h.Assigned = false;
            }
            if (h.Scatter > 0)
            {
                h.Scatter -= Dt;
                h.Assigned = false;
            }
            if (h.Health > 0) return true;
            Kill(h, h.Fire > 0 ? 0xff7a2f : 0xffd86b);
            return false;
        }

        void Brush(Hornet h, in Sweep s)
        {
            double dx = h.X - s.X;
            double dy = h.Y - s.Y;
            double d = DMath.Hypot(dx, dy);
            if (d > s.R) return;
            switch (s.By)
            {
                case Element.Wind:
                    d = DMath.Or(d, 1);
                    h.Assigned = false;
                    h.Scatter = DMath.Max(h.Scatter, 1.15);
                    if (s.Pull)                                         // lốc xoáy: xoắn vào tâm
                    {
                        h.Vx += (-dx / d * 320 - dy / d * 220) * Dt * 4;
                        h.Vy += (-dy / d * 320 + dx / d * 220) * Dt * 4;
                    }
                    else
                    {
                        h.Vx = dx / d * 260 + (Random.Next() - .5) * 90;
                        h.Vy = dy / d * 260 - 40;
                    }
                    h.Health -= s.Damage * Dt * 2.5;
                    break;
                case Element.Water:
                    h.Fire = 0;
                    h.Wet = DMath.Max(h.Wet, 2.2);
                    h.Assigned = false;
                    h.Health -= 36 * Dt;
                    break;
                case Element.Fire:
                    h.Fire = DMath.Max(h.Fire, 1.8);
                    h.Health -= 44 * Dt;
                    break;
                default: h.Health = 0; break;
            }
        }

        void Steer(Hornet h)
        {
            if (h.Vine > 0)                                             // vướng dây: giãy tại chỗ
            {
                h.X += (Random.Next() - .5) * 1.4;
                h.Y += (Random.Next() - .5) * 1.4;
                return;
            }
            if (h.Wet > 0 || B.Stagger > 0)                             // cánh nặng, hay mất chỉ huy: rơi
            {
                h.Vy = DMath.Min(h.Vy + (B.Stagger > 0 ? 220 : 420) * Dt, 210);
                h.Vx *= 1 - DMath.Min(1, Dt * 3);
                double x = Clamp(h.X + h.Vx * Dt, 6, GW - 7);
                double y = Clamp(h.Y + h.Vy * Dt, 6, GH - 14);
                if (Open(DMath.Round(x), DMath.Round(y)))
                {
                    h.X = x;
                    h.Y = y;
                }
                else
                {
                    h.Vx *= -.3;
                    h.Vy = 0;
                }
                return;
            }
            if (h.Scatter > 0)
            {
                double drag = 1 - DMath.Min(1, Dt * 2.2);
                h.Vx *= drag;
                h.Vy *= drag;
            }
            else
            {
                S.Fit++;
                double tx = h.SlotX, ty = h.SlotY, gain = 19, most = 460;
                if (!h.Assigned || B.Move == null)                      // bay vòng quanh Hạch Chúa
                {
                    h.Angle += h.Spin * Dt;
                    double r = h.Radius + DMath.Sin(Frame * .08 + h.Angle * 2) * 3;
                    tx = Cx + DMath.Cos(h.Angle) * r;
                    ty = Cy + DMath.Sin(h.Angle) * r * .82;
                    gain = 10;
                    most = 280;
                }
                double blend = DMath.Min(1, Dt * (h.Assigned ? 16 : 9));
                h.Vx += (Clamp((tx - h.X) * gain, -most, most) - h.Vx) * blend;
                h.Vy += (Clamp((ty - h.Y) * gain, -most, most) - h.Vy) * blend;
            }
            h.X = Clamp(h.X + h.Vx * Dt, 6, GW - 7);
            h.Y = Clamp(h.Y + h.Vy * Dt, 8, GH - 15);
            if (h.Scatter <= 0 && !h.Assigned && DMath.Hypot(h.X - Cx, h.Y - Cy) < 30) S.Escort++;
        }

        readonly List<Hornet> _hot = new List<Hornet>();

        /// <summary>Lửa lan giữa những con đang tụ sát nhau: đốt một góc là cháy cả mảng hình.</summary>
        void SpreadFire()
        {
            _hot.Clear();
            foreach (Hornet h in S.Hornets)
                if (h.Fire > .2) _hot.Add(h);
            foreach (Hornet hot in _hot)
                foreach (Hornet h in S.Hornets)
                    if (h.Fire <= 0 && h.Wet <= 0 && Math.Abs(h.X - hot.X) < 9 && Math.Abs(h.Y - hot.Y) < 9) h.Fire = 1.45;
        }

        // ================================================================ đội hình
        void Disband()
        {
            foreach (Hornet h in S.Hornets) h.Assigned = false;
            S.Forming = false;
        }

        /// <summary>Gọi tối đa most con còn sức, gần (x, y) trước, vào đội hình mới.</summary>
        void Recruit(List<Hornet> into, int most, double x, double y)
        {
            var near = new List<(double d, int order, Hornet h)>();
            foreach (Hornet h in S.Hornets)
                if (h.Health > 0 && h.Wet <= 0 && h.Vine <= 0 && h.Scatter <= 0) near.Add((DMath.Hypot(h.X - x, h.Y - y), near.Count, h));
            near.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.order - b.order);
            for (int k = 0; k < near.Count && k < most; k++)
            {
                near[k].h.Assigned = true;
                into.Add(near[k].h);
            }
        }

        static void Muster(List<Hornet> form) => form.RemoveAll(h => !h.InForm);

        /// <summary>Xếp đội vào hình. snap &gt; 0: kéo ngay từng con về chỗ một phần (khi cả khối đang lao nhanh).</summary>
        static void Arrange(List<Hornet> form, HornetShape shape, double snap = 0)
        {
            for (int k = 0; k < form.Count; k++)
            {
                Hornet h = form[k];
                (h.SlotX, h.SlotY) = shape.Slots[k % shape.Slots.Count];
                if (snap <= 0) continue;
                h.X = Lerp(h.X, h.SlotX, snap);
                h.Y = Lerp(h.Y, h.SlotY, snap);
            }
        }
    }
}
