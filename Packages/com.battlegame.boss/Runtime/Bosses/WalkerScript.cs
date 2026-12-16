using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;
using Pillar = Battle.Bosses.WalkerMemory.Pillar;

namespace Battle.Bosses
{
    /// <summary>
    /// CỰ HÀNH CỔ CƠ — bốn trụ chống trời. Thân máy nằm ngoài mép trên màn hình, người chơi chỉ thấy bốn cây chân và khe Lõi trên đỉnh.
    /// <para>Cách một: chạm vào chân rồi giữ nút lên để LEO, đứng nghỉ trên khớp gối, tới bệ gầm thì đánh thẳng vào Lõi (xuyên
    /// gần hết giáp).</para>
    /// <para>Cách hai: PHÁ KHỚP GỐI. Giáp đá và dây cáp của chân là pixel thật: đục, bốc, nung, cắt đều làm gối mất độ bền. Gãy đủ chân thì
    /// cả cỗ máy quỳ rạp xuống sàn, hở Lõi.</para>
    /// </summary>
    public sealed partial class WalkerScript : BossScript<WalkerNumbers, WalkerMemory, WalkerMove>
    {
        /// <summary>Độ cao Lõi khi đứng thẳng · mỗi bước chân: dài bao lâu, nhấc cao bao nhiêu.</summary>
        const double StandY = 27, StepSeconds = .42, StepLift = 34;
        static PillarShape Shape(int k) => WalkerMemory.Shapes[k];

        public WalkerScript() : base("cu-hanh-co-co") { }
        protected override BossNumbers ReadNumbers(NumberTable t, ArmorRule armor) => new WalkerNumbers(t, armor);

        protected override void Define()
        {
            Move("colossusStomp", ColossusStomp, start: LiftForStomp);
            Move("legSweep", LegSweep, start: CoilForSweep);
            Move("skyBeam", SkyBeam, start: AimBeam);
            Move("pistonShake", PistonShake);
            Move("marchCrush", MarchCrush, start: PlanMarch);
            When("climberTooHigh", () => S.HighTime >= N.VentHold && S.VentCooldown <= 0);
            When("enoughLegsToMarch", () => Stage > 1 && S.Broken <= 1);
            When("foeNearFloor", () => FoeY > 125);
        }

        // ================================================================ rình và sự kiện
        /// <summary>Sải bước chậm để đứng trùm lên đầu đối thủ.</summary>
        public override void Idle() => B.GoalX += (Clamp(FoeX, 96, GW - 96) - B.GoalX) * DMath.Min(1, Dt * 1.6);

        public override void PhaseStarted()
        {
            if (Stage == 3)
            {
                Say("SỤP ĐỔ HỆ THỐNG — CÀN QUÉT TOÀN SÂN!", 1.8);
                Fx.Shake(10);
                ShakeCeiling(3);
            }
            else
            {
                Say("QUÁ TẢI THỦY LỰC!", 1.5);
                Fx.Shake(7);
            }
        }

        public override void Hurt(double damage, bool open)
        {
            if (Life.Hp <= 0)
            {
                Died();
                return;
            }                                                           // đã gục mà còn trúng thêm đòn trong cùng khung
            if (!open || !WindowSpent(damage, N.WinCap)) return;
            EndStagger();
            Say("LÕI GẦM ĐÓNG CỬA GIÁP!", .7);
        }

        /// <summary>Có người đã leo tới sát Lõi thì giáp gần như vô dụng: bù thêm phần sát thương bị chặn.</summary>
        public override void Guarded(double damage, bool heavy, in Blow blow)
        {
            bool atCore = false;
            foreach (Entity f in Enemies())
            {
                ref Body b = ref BodyOf(f);
                if (DMath.Hypot(b.Cx - Cx, b.Cy - Cy) > 68 || b.Cy > Cy + 62) continue;
                atCore = true;
                break;
            }
            if (!atCore || N.Guard >= N.TopVuln)
            {
                S.GuardFlash = .14;
                Fx.Spark(Cx, Cy, 2, 0x9ca1c0, 18, .4, .5);
                return;
            }
            double extra = damage / N.Guard * (N.TopVuln - N.Guard);
            if (extra > .3) HurtSelf(extra, heavy ? blow.Element : Element.Neutral, pop: false);
            S.CoreFlash = .2;
            Fx.Spark(Cx, Cy, 6, 0x5ef2c8, 25, .5);
            if (!(B.TellTime > 0)) Say("ĐÁNH TRỰC DIỆN LÕI GẦM BỤNG!", .55);
        }

        public override void Died() => ClearLegCells();

        /// <summary>Đứng dậy: mọi khớp gối lành lại, hất văng ai còn đứng sát.</summary>
        public override void Recovered()
        {
            B.WindowDamage = 0;
            S.ImmuneTime = 6;
            S.Landed = false;
            S.HighTime = 0;
            foreach (Pillar l in S.Legs)
            {
                l.Broken = l.Stepping = l.Locked = false;
                l.Hp = N.LegHp;
                l.Heat = 0;
            }
            Do.Force(Cx, Cy, 52, 440, 160, Effects.Flow.Outward);
            Do.Hit(Cx, Cy, 50, 8, 250, 185, new Cause(Me, Element.Earth), .36);
            Fx.Ring(Cx, Cy, 46, 0x5ef2c8);
            Fx.Shake(8);
            Say("KHỞI ĐỘNG THỦY LỰC — ĐỨNG DẬY!", 1.3);
        }

        public override void HeldCells(List<int> into)
        {
            foreach (Pillar l in S.Legs)
            {
                foreach (int i in l.Stone)
                    if (G.Mat[i] == Mat.Stone) into.Add(i);
                foreach (int i in l.Cable)
                    if (G.Mat[i] == Mat.Vine) into.Add(i);
            }
        }

        void ShakeCeiling(int count) => LoosenRoof(S.Falls, FoeX, count, 58, 20, 34, .8, .2);

        // ================================================================ mỗi khung
        public override void Passive()
        {
            if (!S.Built) Build();
            for (int k = 0; k < S.Legs.Length; k++) InspectLeg(S.Legs[k]);
            HoldHeight();
            for (int k = 0, stepping = SteppingLegs(); k < S.Legs.Length; k++) StepLeg(S.Legs[k], Shape(k), ref stepping);
            CarryRiders();
            DropRoof(S.Falls, 42, 0xcfd2ea);
            PaintLegs();
        }

        void Build()
        {
            S.Built = true;
            S.LastX = Cx;
            S.LastY = Cy;
            for (int k = 0; k < S.Legs.Length; k++)
            {
                Pillar l = S.Legs[k];
                PillarShape p = Shape(k);
                l.Hp = N.LegHp;
                l.FootX = Clamp(Cx + p.Home, 16, GW - 17);
                l.FootY = DMath.Min(GH - 10, SurfaceBelow(DMath.Round(l.FootX), 110));
                l.HipX = Cx + p.Hip;
                l.HipY = Cy - 22;
                BendKnee(l, p);
                l.LastKneeX = l.KneeX;
                l.LastKneeY = l.KneeY;
                l.LastFootX = l.FootX;
            }
        }

        /// <summary>Hai đốt chân dài cố định: từ hông và mũi chân suy ra gối nằm ở đâu.</summary>
        static void BendKnee(Pillar l, PillarShape p, double thigh = 1, double shin = 1)
        {
            double a = p.Thigh * thigh;
            double b = p.Shin * shin;
            double dx = l.FootX - l.HipX;
            double dy = l.FootY - l.HipY;
            double d = DMath.Max(24, DMath.Min(a + b - 2, DMath.Or(DMath.Hypot(dx, dy), 1)));
            double cos = DMath.Max(-1, DMath.Min(1, (a * a + d * d - b * b) / (2 * a * d)));
            double angle = DMath.Atan2(dy, dx) + p.Bend * DMath.Acos(cos);
            l.KneeX = l.HipX + DMath.Cos(angle) * a;
            l.KneeY = l.HipY + DMath.Sin(angle) * a;
        }

        // ================================================================ độ bền của chân
        /// <summary>Xem giáp và cáp của chân bị làm gì từ khung trước (rồi xoá để vẽ lại), và ai đang đánh vào gối hay cổ chân.</summary>
        void InspectLeg(Pillar l)
        {
            int total = l.Stone.Count;
            int gone = 0;
            int lava = 0;
            int hottest = 0;
            int inChunk = 0;
            foreach (int i in l.Stone)
            {
                byte m = G.Mat[i];
                if (G.Dyn[i] > 0) inChunk++;
                if (m == Mat.Stone)
                {
                    hottest = Math.Max(hottest, G.Heat[i]);
                    G.Set(i, 0);
                }
                else
                {
                    gone++;
                    if (m == Mat.Lava) lava++;
                }
            }
            l.Stone.Clear();
            foreach (int i in l.Cable)
                if (G.Mat[i] == Mat.Vine) G.Set(i, 0);
            l.Cable.Clear();
            if (l.Broken || B.Stagger > 0) return;

            if (total > 0 && gone > 0) Damage(l, DMath.Min(26, gone * 1.15 + lava * 5), lava > 0 ? Element.Fire : Element.Earth);
            if (inChunk > 0 && l.HitCooldown <= 0)
            {
                Damage(l, DMath.Min(34, 10 + inChunk * 3.5), Element.Earth);
                l.HitCooldown = .25;
            }
            FeelSurroundings(l, hottest);
            foreach (Entity f in Enemies())
                if (E.HandPool.Has(f)) FeelHand(l, f);
        }

        /// <summary>Lửa, nước và khối đá bay chạm vào gối hay cổ chân. Gối nóng mà gặp nước thì sốc nhiệt.</summary>
        void FeelSurroundings(Pillar l, int hottest)
        {
            int fire = 0, water = 0;
            bool struck = false;
            Disc.Cursor it = new Disc(l.KneeX, l.KneeY, 11).Cells();
            while (it.Next())
            {
                byte m = G.Mat[it.I];
                struck |= G.Dyn[it.I] > 0;
                if (m == Mat.Fire) fire++;
                else if (m == Mat.Lava) fire += 3;
                else if (G.Heat[it.I] > 125) fire++;
                else if (m == Mat.Water) water++;
            }
            it = new Disc(l.FootX, l.FootY - 10, 10).Cells();
            while (it.Next())
            {
                byte m = G.Mat[it.I];
                struck |= G.Dyn[it.I] > 0;
                if (m == Mat.Fire) fire++;
                else if (m == Mat.Lava) fire += 2;
                else if (m == Mat.Water) water++;
            }
            if (struck && l.HitCooldown <= 0)
            {
                Damage(l, 22, Element.Earth);
                l.HitCooldown = .28;
            }
            if (fire >= 2)
            {
                l.Heat = DMath.Min(255, l.Heat + (36 + fire * 9) * Dt);
                Damage(l, (8 + fire * 2.4) * Dt, Element.Fire, true);
            }
            else if (hottest > 90) l.Heat = DMath.Min(255, DMath.Max(l.Heat, hottest));
            else l.Heat = DMath.Max(0, l.Heat - 18 * Dt);
            if (water < 4 || l.Heat < 135 || l.HitCooldown > 0) return;
            l.Heat = 40;
            Damage(l, 30, Element.Water);
            Do.Place(l.KneeX, l.KneeY, Mat.Steam, 16, 10, new LifeRange(45, 80));
            Say("SỐC NHIỆT KHỚP GỐI!", .9);
            l.HitCooldown = .6;
        }

        /// <summary>Tay của một địch: cú đấm trúng cẳng chân, hay tay phép đang giữ vào nó.</summary>
        void FeelHand(Pillar l, Entity f)
        {
            Element el = A.ElementOf(f);
            if (E.Punches.Has(f) && l.HitCooldown <= 0)
            {
                RecentPunch p = E.Punches.Get(f);
                if (ToSegment(p.X, p.Y, l.KneeX, l.KneeY, l.FootX, l.FootY) <= 18 || DMath.Hypot(p.X - l.KneeX, p.Y - l.KneeY) <= 18)
                {
                    Damage(l, el == Element.Earth ? 24 : 17, el);
                    l.HitCooldown = .24;
                }
            }
            Hand h = E.HandPool.Get(f);
            if ((!h.Primary && !h.Secondary) || ToSegment(h.Cx, h.Cy, l.KneeX, l.KneeY, l.FootX, l.FootY) > h.R + 10) return;
            if (el == Element.Fire)
            {
                l.Heat = DMath.Min(255, l.Heat + 75 * Dt);
                Damage(l, 22 * Dt, el, true);
            }
            else if (el == Element.Water) Damage(l, 18 * Dt, el, true);
            else if (el == Element.Wind) Damage(l, 16 * Dt, el, true);
            else if (el == Element.Wood) Damage(l, 14 * Dt, el, true);
        }

        /// <summary>Gối mất độ bền; hết thì vỡ. Gãy đủ chân thì cả cỗ máy quỳ rạp. quiet = sát thương rỉ rả, không toé lửa.</summary>
        void Damage(Pillar l, double amount, Element by, bool quiet = false)
        {
            if (l.Broken || amount <= 0 || B.Stagger > 0) return;
            l.Hp = DMath.Max(0, l.Hp - amount);
            l.Flash = .16;
            if (!quiet) Fx.Spark(l.KneeX, l.KneeY, 6, by == Element.Fire ? 0xff9d57 : 0x5ef2c8, -25, .5);
            if (l.Hp > 0) return;
            l.Broken = true;
            l.RepairTime = N.Regrow;
            l.Stepping = l.Locked = false;
            Fx.Ring(l.KneeX, l.KneeY, 24, 0x5ef2c8);
            Fx.Spark(l.KneeX, l.KneeY, 20, 0xffd27a, -45, .7);
            Fx.Shake(8);
            Fx.HitStop(3);
            for (int k = 0; k < 12 && GrainsFree > 25; k++)
            {
                double a = Random.Next() * Math.PI * 2;
                double sp = 90 + Random.Next() * 140;
                W.Spawn(l.KneeX, l.KneeY, Mat.Gravel, DMath.Cos(a) * sp, DMath.Sin(a) * sp - 45, element: Element.Earth, heat: (int)l.Heat);
            }
            HurtSelf(14, by);
            if (S.Broken < N.KneelAt || S.ImmuneTime > 0 || B.Stagger > 0)
            {
                Say("VỠ KHỚP GỐI — MỘT TRỤ CHÂN KHUỴU GÃY!", 1.1);
                return;
            }
            B.WindowDamage = 0;
            S.Landed = false;
            ClearLegCells();
            Stagger(N.StaggerTime);
            StunAtLeast(Me, .55);
            Body.Vy = 95;
            Say("GÃY CHÂN TRỤ — CỰ HÀNH CỔ CƠ QUỲ RẠP XUỐNG SÀN!", 1.8);
            Fx.Shake(10);
        }

        // ================================================================ pixel thật của chân
        void ClearLegCells()
        {
            foreach (Pillar l in S.Legs)
            {
                foreach (int i in l.Stone)
                    if (G.Mat[i] == Mat.Stone) G.Set(i, 0);
                foreach (int i in l.Cable)
                    if (G.Mat[i] == Mat.Vine) G.Set(i, 0);
                l.Stone.Clear();
                l.Cable.Clear();
            }
        }

        void PaintLegs()
        {
            if (B.Stagger > 0 || !A.IsAlive(Me)) return;
            for (int k = 0; k < S.Legs.Length; k++)
                if (!S.Legs[k].Broken)
                {
                    PaintArmor(S.Legs[k]);
                    PaintCable(S.Legs[k], Shape(k).Bend * 5);
                }
        }

        /// <summary>Giáp đá: một cục quanh gối và vài mảnh dọc hai đốt. Luôn cao hơn đầu người đứng dưới sàn nên không cản đường.</summary>
        void PaintArmor(Pillar l)
        {
            void Put(int x, int y)
            {
                if (x < 5 || x >= GW - 5 || y < 22 || y > 176) return;
                int i = y * GW + x;
                if (G.Pocc[i] == 0 && G.Dyn[i] == 0 && Grow(x, y, Mat.Stone, l.Heat) >= 0) l.Stone.Add(i);
            }
            int kx = DMath.Round(l.KneeX), ky = DMath.Round(l.KneeY);
            for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
                    if (dx * dx + dy * dy <= 18) Put(kx + dx, ky + dy);
            for (double t = .25; t <= .85; t += .15)
            {
                int x = DMath.Round(Lerp(l.HipX, l.KneeX, t));
                int y = DMath.Round(Lerp(l.HipY, l.KneeY, t));
                Put(x, y);
                Put(x + 1, y);
                x = DMath.Round(Lerp(l.KneeX, l.FootX, t));
                y = DMath.Round(Lerp(l.KneeY, l.FootY, t));
                Put(x, y);
                Put(x + 1, y);
            }
        }

        /// <summary>Dây cáp mảnh dọc rìa chân: hệ Mộc móc dây leo vào đây mà đu lên.</summary>
        void PaintCable(Pillar l, double aside)
        {
            for (int s = 0; s <= 12; s++)
            {
                double t = s / 12.0;
                int x = DMath.Round((t < .5 ? Lerp(l.FootX, l.KneeX, t * 2) : Lerp(l.KneeX, l.HipX, (t - .5) * 2)) + aside);
                int y = DMath.Round(t < .5 ? Lerp(l.FootY - 8, l.KneeY, t * 2) : Lerp(l.KneeY, DMath.Max(24, l.HipY), (t - .5) * 2));
                if (x < 5 || x >= GW - 5 || y < 20 || y >= GH - 14 || G.Pocc[y * GW + x] != 0) continue;
                int i = Grow(x, y, Mat.Vine);
                if (i >= 0) l.Cable.Add(i);
            }
        }

        // ================================================================ bước đi
        int SteppingLegs()
        {
            int n = 0;
            foreach (Pillar l in S.Legs)
            {
                if (B.Move == null) l.Locked = false;
                if (l.Stepping) n++;
            }
            return n;
        }

        void StepLeg(Pillar l, PillarShape p, ref int stepping)
        {
            l.LastKneeX = l.KneeX;
            l.LastKneeY = l.KneeY;
            l.LastFootX = l.FootX;
            l.HitCooldown = DMath.Max(0, l.HitCooldown - Dt);
            l.Flash = DMath.Max(0, l.Flash - Dt);
            l.HipX = Cx + p.Hip;
            l.HipY = Cy - 26;
            if (l.Broken)
            {
                Dangle(l, p);
                return;
            }
            if (B.Stagger > 0)
            {
                l.Stepping = l.Locked = false;
                BendKnee(l, p);
                return;
            }
            if (l.Stepping) Stride(l);
            else if (!l.Locked) StandOrStep(l, p, ref stepping);
            BendKnee(l, p);
            if (!(l.Drip > 0)) return;
            l.Drip -= Dt;                                               // nhỏ giọt nước thật
            if (Frame % 4 != 0 || GrainsFree <= 30) return;
            double x = l.FootX + (Random.Next() - .5) * 4;
            double vx = (Random.Next() - .5) * 14;
            double vy = 15 + Random.Next() * 30;
            W.Spawn(x, l.FootY + 1, Mat.Water, vx, vy, element: Element.Water);
        }

        /// <summary>Chân gãy co rũ cạnh hông, tự lành sau một lúc nếu cỗ máy chưa quỳ.</summary>
        void Dangle(Pillar l, PillarShape p)
        {
            if (B.Stagger <= 0)
            {
                l.RepairTime -= Dt;
                if (l.RepairTime <= 0)
                {
                    l.Broken = false;
                    l.Hp = N.LegHp;
                    l.Heat = 0;
                    Fx.Spark(l.KneeX, l.KneeY, 10, 0x5ef2c8, -25);
                }
            }
            double ease = DMath.Min(1, Dt * 4);
            l.FootX += (Clamp(l.HipX + p.Bend * 18, 16, GW - 17) - l.FootX) * ease;
            l.FootY += (DMath.Min(GH - 16, Cy + 128) - l.FootY) * ease;
            BendKnee(l, p, .8, .75);
        }

        void Stride(Pillar l)
        {
            l.StepTime += Dt;
            double k = Clamp(l.StepTime / StepSeconds, 0, 1);
            l.FootX = Lerp(l.FromX, l.ToX, k);
            l.FootY = Lerp(l.FromY, l.ToY, k) - DMath.Sin(k * Math.PI) * StepLift;
            if (k < 1) return;
            l.Stepping = false;
            l.FootY = DMath.Min(GH - 10, SurfaceBelow(DMath.Round(l.FootX), DMath.Round(l.FootY) - 18));
            if (!Splash(l.FootX, l.FootY, 10, 105)) Fx.Spark(l.FootX, l.FootY - 2, 5, 0xcfd2ea, -35, .5);
            Fx.Shake(2.2);
        }

        /// <summary>Thân đã đi quá xa mũi chân, hoặc đất dưới chân bị đào rỗng, thì nhấc bước. Mỗi lúc tối đa hai chân.</summary>
        void StandOrStep(Pillar l, PillarShape p, ref int stepping)
        {
            double home = Clamp(Cx + p.Home, 16, GW - 17);
            double floor = DMath.Min(GH - 10, SurfaceBelow(DMath.Round(l.FootX), DMath.Round(l.FootY) - 12));
            if ((Math.Abs(home - l.FootX) <= 42 && floor - l.FootY <= 14) || stepping >= 2)
            {
                l.FootY += (floor - l.FootY) * DMath.Min(1, Dt * 10);
                return;
            }
            int x = DMath.Round(l.FootX), y = DMath.Round(l.FootY);
            if (G.At(x, y - 2) == Mat.Water || G.At(x, y) == Mat.Water) l.Drip = 1.4;
            l.Stepping = true;
            l.StepTime = 0;
            l.FromX = l.FootX;
            l.FromY = l.FootY;
            l.ToX = Clamp(home + DMath.Sign(Body.Vx) * 18, 16, GW - 17);
            l.ToY = DMath.Min(GH - 10, SurfaceBelow(DMath.Round(l.ToX), 110));
            stepping++;
        }

        readonly List<int> _wet = new List<int>();

        /// <summary>Chân đạp xuống nước: tạt nước thật ra hai bên. False nếu chỗ đó không có nước.</summary>
        bool Splash(double x, double y, int count, double speed)
        {
            _wet.Clear();
            Disc.Cursor it = new Disc(x, y, 10).Cells();
            while (it.Next())
                if (G.Mat[it.I] == Mat.Water) _wet.Add(it.I);
            if (_wet.Count == 0) return false;
            int take = Math.Min(count, _wet.Count);
            for (int k = 0; k < take && GrainsFree > 25; k++)
            {
                int i = _wet[DMath.Floor(Random.Next() * _wet.Count)];
                if (G.Mat[i] != Mat.Water) continue;
                G.Set(i, 0);
                double side = (k % 2 == 0 ? 1 : -1) * (.4 + Random.Next() * .8);
                W.Spawn(i % GW + .5, i / GW - .5, Mat.Water, side * speed, -(speed * .75 + Random.Next() * speed * .7),
                    element: Element.Water);
            }
            Fx.Ring(x, y - 2, 18, 0xa9d6ff);
            return true;
        }

        // ================================================================ cao độ và cú quỳ
        void HoldHeight()
        {
            S.ImmuneTime = DMath.Max(0, S.ImmuneTime - Dt);
            S.VentCooldown = DMath.Max(0, S.VentCooldown - Dt);
            S.GuardFlash = DMath.Max(0, S.GuardFlash - Dt);
            S.CoreFlash = DMath.Max(0, S.CoreFlash - Dt);
            S.Shudder = DMath.Max(0, S.Shudder - Dt * 3.5);
            ref Body p = ref Body;
            if (B.Stagger <= 0)                                         // mỗi chân gãy làm gầm máy hạ xuống một nấc
            {
                Hover(Clamp((Clamp(StandY + S.Broken * 26, 20, 96) - Cy) * 4.5, -135, 145), 8);
                return;
            }
            if (!p.Ground || S.Landed) return;
            S.Landed = true;
            double floor = DMath.Min(GH - 15, DMath.Round(p.Y + p.H + 2));
            W.Carve(DMath.Round(Cx), DMath.Round(floor), 22, 2.7, .7, 155);
            Do.Hit(Cx, floor, 46, 8, 230, 170, new Cause(Me, Element.Earth), .36);
            Do.Flash(Cx, floor, Element.Earth);
            Splash(Cx, floor, 18, 165);
            StructureChanged(true);
            Fx.Shake(14);
            Fx.HitStop(3);
            Fx.Ring(Cx, floor, 44, 0x5ef2c8);
        }

        // ================================================================ leo và bám
        /// <summary>
        /// Người chạm vào cỗ máy: đứng trên bệ gầm, đứng trên gối, hay leo dọc chân. Ai đứng hay bám thì đi theo bước chân của
        /// nó.
        /// </summary>
        void CarryRiders()
        {
            double dx = Cx - S.LastX, dy = Cy - S.LastY;
            S.LastX = Cx;
            S.LastY = Cy;
            S.Riders.Clear();
            if (B.Stagger > 0)
            {
                S.HighTime = DMath.Max(0, S.HighTime - Dt * 2);
                return;
            }
            bool high = false;
            foreach (Entity f in Enemies()) high |= StandOnDeck(f, dx, dy) || StandOnKnee(f) || Climb(f, dx);
            S.HighTime = high ? S.HighTime + Dt : DMath.Max(0, S.HighTime - Dt * 1.2);
        }

        void Stand(Entity f, double top, double dx, double dy, bool atTop)
        {
            double x = BodyOf(f).Cx, y = BodyOf(f).Cy;
            StandOn(f, top, dx, dy);
            S.Riders.Add(new Rider { Who = f, Stands = true, AtTop = atTop, X = x, Y = y });
        }

        bool StandOnDeck(Entity f, double dx, double dy)
        {
            ref Body b = ref BodyOf(f);
            double top = Cy + 20, feet = b.Y + b.H;
            if (!(b.Vy >= -12 && b.X + b.W > Cx - 32 + 1 && b.X < Cx + 32 - 1 && feet >= top - 5 && feet <= top + 8)) return false;
            Stand(f, top, dx, dy, true);
            return true;
        }

        bool StandOnKnee(Entity f)
        {
            ref Body b = ref BodyOf(f);
            if (b.Vy < -12) return false;
            double feet = b.Y + b.H;
            for (int k = 0; k < S.Legs.Length; k++)
            {
                Pillar l = S.Legs[k];
                double r = Shape(k).Deck;
                if (l.Broken || !(b.X + b.W > l.KneeX - r && b.X < l.KneeX + r && feet >= l.KneeY - r - 3 && feet <= l.KneeY - r + 10))
                    continue;
                Stand(f, l.KneeY - r, l.KneeX - l.LastKneeX, l.KneeY - l.LastKneeY, false);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Giữ nút lên thì leo dọc theo độ nghiêng của chân; giữ trái hay phải lúc đang rơi thì bám hờ, trượt chậm. True nếu đã
        /// leo cao.
        /// </summary>
        bool Climb(Entity f, double dx)
        {
            if (MotorOf(f).Stun > 0) return false;
            ref Body b = ref BodyOf(f);
            double x = b.Cx, y = b.Cy;
            Pillar l = null;
            bool upper = false;
            foreach (Pillar q in S.Legs)
            {
                if (q.Broken) continue;
                double low = ToSegment(x, y, q.FootX, q.FootY, q.KneeX, q.KneeY);
                double top = ToSegment(x, y, q.KneeX, q.KneeY, q.HipX, q.HipY);
                if (low > 15 && top > 16) continue;
                l = q;
                upper = top < low;
                break;
            }
            if (l == null) return false;
            MoveIntent i = A.Intents.Get(f);
            if (i.Up || i.Jump)
            {
                double carry = upper ? (l.KneeX - l.LastKneeX) * .5 + dx * .5 : (l.FootX - l.LastFootX) * .5 + (l.KneeX - l.LastKneeX) * .5;
                double lean = Clamp(((upper ? l.HipX : l.KneeX) - x) * .045, -1.6, 1.6);
                Hoist(f, 155, 170, 35, b.X + carry + lean);
                S.Riders.Add(new Rider { Who = f, X = x, Y = y });
                Fx.Spark(x, y + 4, 1, 0x5ef2c8, 22, .35, .24);
                return y < 140;
            }
            if ((!i.Left && !i.Right) || !(b.Vy > 20)) return false;
            Cling(f, 45);
            S.Riders.Add(new Rider { Who = f, X = x, Y = y });
            return false;
        }
    }
}
