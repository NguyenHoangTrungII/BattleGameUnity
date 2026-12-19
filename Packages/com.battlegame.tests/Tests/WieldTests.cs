using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Bosses;
using Battle.Ecs;
using Battle.Elements;
using Battle.Embody;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using Battle.State;
using Battle.Weapons;
using Battle.Wield;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>
    /// Vũ khí trong trận thật: nằm trên sân pixel, rèn từ chính đất đá, trúng võ sĩ, cơ thể và boss, và nằm trong tay người chơi. Phần
    /// lớn là nhóm kiểm thử W và X02 của bản JS viết lại.
    /// </summary>
    public class WieldTests
    {
        const int Floor = BodyRig.Floor;

        static WieldWorld Arms(BodyRig r) => r.Engine.World.Resource<WieldWorld>();
        static WeaponRecipe Recipe(BodyRig r, string key) => Arms(r).Weapons.Catalog.Recipe(key);

        /// <summary>Một chất đang ở đâu cũng tính: lưới, khối, hạt, trong tay, trên vũ khí, vụn và bụi (đơn vị: ô vi).</summary>
        static int Micro(BodyRig r, byte mat) => r.Count(mat) * Arms(r).Weapons.Catalog.Rules.PerCell + Arms(r).Weapons.MicroCells(mat);

        static Weapon Throw(BodyRig r, string key, double x, double y, double vx, double vy, double spin = 0, Entity by = default)
        {
            Weapon w = Arms(r).Weapons.Forge(Recipe(r, key), x, y);
            Arms(r).Weapons.Throw(w, vx, vy, spin, by);
            return w;
        }

        /// <summary>Đứng cạnh một vũ khí nằm đất, chỉ vào nó, giữ chuột trái cho tới khi nó ở trong tay.</summary>
        static Weapon PickUp(BodyRig r, string key, double dx = 6)
        {
            WieldWorld arms = Arms(r);
            Weapon w = arms.LayAt(Recipe(r, key), r.Box.Cx + dx);
            r.Step(6);
            w.ToWorld(w.Tip.Lx - 6, w.Plan.Front.Ly, out double x, out double y);
            r.Aim(x, y - .5);                                           // con trỏ ở trên LƯỠI, tay vẫn khép vào chuôi
            r.Step(2);
            r.Press(BodyKey.FrontHand);
            for (int f = 0; f < 70 && w.Holder.IsNone; f++)
            {
                w.ToWorld(w.Front.Lx, w.Front.Ly, out x, out y);
                r.Aim(x, y - .3);
                r.Step();
            }
            Assert.AreEqual(r.Me, w.Holder, key + " không lên tay");
            return w;
        }

        /// <summary>Vẩy con trỏ từ trên xuống trước mặt, mỗi nhịp 20 khung.</summary>
        static void Swing(BodyRig r, int frames, Action each = null)
        {
            for (int f = 0; f < frames; f++)
            {
                int k = f % 20;
                bool up = k < 10;
                double x = up ? -2 + k * .6 : 4 + (k - 10) * 1.1;
                double y = up ? 2 - k * .8 : -6 + (k - 10) * 2.2;
                r.Aim(r.Body.X + x * r.Body.Face, r.Body.Y + y);
                r.Step();
                each?.Invoke();
            }
        }

        // ================================================================ nằm trên sân, rèn từ sân
        [Test]
        public void EveryWeapon_RestsOnThePixelGround()
        {
            var r = new BodyRig("thach", 60);
            WieldWorld arms = Arms(r);
            for (int k = 0; k < arms.Weapons.Catalog.Recipes.Length; k++) arms.LayAt(arms.Weapons.Catalog.Recipes[k], 90 + k * 30);
            r.Step(120);
            foreach (Weapon w in arms.Weapons.All)
            {
                Assert.AreEqual(WeaponState.Rest, w.State, w.Name);
                foreach (RimPoint p in w.Rim)
                {
                    w.ToWorld(p.Lx, p.Ly, out double x, out double y);
                    Assert.IsTrue(y <= Floor + .01, w.Name + " lún xuống " + y);
                }
            }
        }

        [Test]
        public void GivenUnderALowRoof_ItStillLandsBesideThePlayer()
        {
            foreach (int roof in new[] { 100, 199 })                    // trần cao, rồi trần ngay trên đầu
            {
                var r = new BodyRig("thach", 150);
                TestKit.Fill(r.Matter, 4, roof - 6, 475, roof, Mat.Bed);
                WeaponRecipe sword = Recipe(r, "kiem_sat");
                Weapon w = Arms(r).Give(sword.Plan, sword.Slots, r.Me);
                r.Step(90);
                Assert.AreEqual(WeaponState.Rest, w.State);
                Assert.AreEqual(0, r.Actors.Vitals.Get(r.Me).Taken, "kiếm rơi trúng chính người được cho");
                Assert.IsTrue(w.Y > Floor - 4 && Math.Abs(w.X - r.Box.Cx) < 25,
                    "trần " + roof + ": kiếm nằm ở " + w.X + "," + w.Y + ", người ở " + r.Box.Cx);
            }
        }

        [Test]
        public void Supply_ScattersWeaponsAtTheStartOfEveryRound()
        {
            Engine e = TestKit.NewFullGame(7, BodyRig.Content);
            var m = e.World.Resource<Match>();
            var arms = e.World.Resource<WieldWorld>();
            m.Setup.Mode = MatchMode.Duel;
            m.Setup.Foe = DuelFoe.Dummy;                                // không ai đánh nhau thì vũ khí mới nằm yên cho mà xem
            m.Start();
            TestKit.Run(e, 3);
            Assert.AreEqual(0, arms.Weapons.All.Count, "mặc định thì sân không có vũ khí");
            arms.Supply = 4;
            var seen = new HashSet<string>();
            foreach (ArenaDef a in BodyRig.Content.Model.Arenas)
            {
                if (a.Practice) continue;
                m.Setup.Arena = a.Key;
                for (int seed = 1; seed < 6; seed++)
                {
                    e.World.Resource<MatterWorld>().Random.State = seed;
                    m.Start();
                    TestKit.Run(e, 150);
                    Assert.AreEqual(4, arms.Weapons.All.Count, a.Name);
                    foreach (Weapon w in arms.Weapons.All)
                        Assert.AreEqual(WeaponState.Rest, w.State, a.Name + ", hạt giống " + seed + ": " + w.Name + " chưa nằm yên");
                }
                m.Start();
                byte[] fresh = e.Save();
                TestKit.Run(e, 150);
                foreach (Weapon w in arms.Weapons.All)
                {
                    seen.Add(w.Name);
                    Assert.IsTrue(w.Y > 100, a.Name + ": " + w.Name + " nằm trên nóc, hàng " + w.Y);
                    w.Centre(out double x, out double y);
                    Assert.IsTrue(e.World.Resource<MatterWorld>().Cells.KindAt((int)x, (int)y) != MaterialKind.Liquid,
                        a.Name + ": " + w.Name + " chìm dưới hồ, cột " + x);
                }
                uint hash = e.Hash();
                e.Load(fresh);
                TestKit.Run(e, 150);
                Assert.AreEqual(hash, e.Hash(), a.Name + ": lưu ngay đầu ván rồi nạp lại thì phải rải ra y như cũ");
            }
            Assert.IsTrue(seen.Count >= 4, "lần nào cũng chỉ ra " + seen.Count + " loại");
        }

        [Test]
        public void ForgingFromTheGround_AccountsForEveryCell()
        {
            var r = new BodyRig("thach", 100, m => {
                TestKit.Fill(m, 200, 216, 209, 221, Mat.Iron);
                TestKit.Fill(m, 190, 216, 198, 221, Mat.Wood);
            });
            WeaponWorld arms = Arms(r).Weapons;
            Blueprint axe = arms.Catalog.Plan("riu");
            int iron = Micro(r, Mat.Iron);
            int wood = Micro(r, Mat.Wood);
            int cells = r.Count(Mat.Iron);
            Weapon w = arms.ForgeFromWorld(axe, axe.Defaults(), 199, 218, 14, out string why);
            Assert.IsTrue(w != null, why);
            Assert.IsTrue(r.Count(Mat.Iron) < cells, "không lấy ô nào");
            void Same(string when)
            {
                Assert.AreEqual(iron, Micro(r, Mat.Iron), "sắt " + when);
                Assert.AreEqual(wood, Micro(r, Mat.Wood), "gỗ " + when);
            }
            r.Step(60, _ => Same("khi rìu rơi"));
            arms.Destroy(w);
            r.Step(60, _ => Same("khi rìu vỡ vụn"));
            Assert.AreEqual(cells, r.Count(Mat.Iron), "ô sắt phải về đủ");
        }

        [Test]
        public void ForgingUnderSomeonesFeet_GivesBackWhatItTook()
        {
            var r = new BodyRig("thach", 100, m => TestKit.Fill(m, 200, 220, 203, 221, Mat.Wood));
            WeaponWorld arms = Arms(r).Weapons;
            WeaponRecipe spear = arms.Catalog.Recipe("thuong_go");
            int need = 0;
            foreach (ForgeNeed n in arms.Needs(spear.Plan, spear.Slots))
                if (n.Mat == Mat.Wood) need = n.Cells;
            Assert.IsTrue(need > 8, "bài thử cần một vũ khí tốn hơn 8 ô gỗ, cái này tốn " + need);
            TestKit.Fill(r.Matter, 200, 216, 203, 221, Mat.Wood);       // đủ gỗ, nhưng 16 ô nằm trong một thân người
            for (int y = 216; y <= 219; y++) for (int x = 200; x <= 203; x++) r.Matter.Cells.Pocc[y * GridSpec.GW + x] = 1;
            TestKit.Fill(r.Matter, 206, 219, 209, 221, Mat.Stone);
            int wood = r.Count(Mat.Wood), stone = r.Count(Mat.Stone);
            Assert.IsTrue(arms.ForgeFromWorld(spear.Plan, spear.Slots, 203, 219, 14, out string why) == null, "phải từ chối");
            Assert.IsTrue(why.Contains("bị chiếm"), why);
            Assert.AreEqual(wood, r.Count(Mat.Wood));
            Assert.AreEqual(stone, r.Count(Mat.Stone));
            Assert.AreEqual(0, arms.All.Count);
        }

        // ================================================================ bàn rèn
        [Test]
        public void Bench_ChangesMaterials_AndExplainsWhatItRefuses()
        {
            var r = new BodyRig("thach", 150);
            var bench = new ForgeBench(Arms(r));
            bench.Choose(Arms(r).Weapons.Catalog.Plan("kiem"));
            int blade = bench.Plan.SlotOf("blade");
            double iron = bench.Preview.MassKg;
            Assert.IsTrue(!bench.Set(blade, Mat.Dirt) && !bench.Good);
            Assert.IsTrue(bench.Message.StartsWith("Lưỡi: Đất quá mềm"), bench.Message);
            Assert.AreEqual(Mat.Iron, bench.Slots[blade], "bị từ chối thì giữ chất cũ");
            Assert.IsTrue(bench.Set(blade, Mat.Stone) && bench.Message == "");
            Assert.AreEqual("Kiếm Đá", bench.Preview.Name);
            Assert.IsTrue(bench.Preview.MassKg < iron);
            Assert.IsTrue(bench.Needs().Contains("đá "), bench.Needs());
            foreach (Blueprint plan in bench.Plans)
            {
                bench.Choose(plan);
                for (int s = 0; s < plan.Slots.Length; s++)
                {
                    int usable = 0;
                    foreach (byte m in bench.Offered) usable += bench.WhyNot(s, m) == null ? 1 : 0;
                    Assert.IsTrue(usable > 0 && usable < bench.Offered.Length, plan.Name + ", " + plan.Slots[s].Name + ": " + usable);
                }
            }
            Assert.AreEqual(0, Arms(r).Weapons.All.Count, "mới chọn thôi, chưa rèn gì");
        }

        [Test]
        public void Bench_MakesWeapons_FromAirAndFromTheGround()
        {
            var r = new BodyRig("thach", 150, m => TestKit.Fill(m, 160, 222, 164, 228, Mat.Iron));
            var bench = new ForgeBench(Arms(r));
            WeaponRecipe spear = Recipe(r, "thuong_sat");
            Weapon made = bench.Make(spear, r.Me, 0, 0);
            Assert.IsTrue(bench.Good && bench.Message.Contains("Thương Sắt"), bench.Message);
            Assert.AreEqual(spear.Plan, bench.Plan);
            Assert.IsTrue(Math.Abs(made.X - r.Box.Cx) < 10);
            Assert.IsTrue(bench.MakeFromGround(r.Me, 0, 0) == null && !bench.Good);
            Assert.IsTrue(bench.Message.Contains("Gỗ cần") && bench.Message.Contains("có 0"), bench.Message);

            TestKit.Fill(r.Matter, 150, 222, 159, 226, Mat.Wood);
            int iron = r.Count(Mat.Iron);
            Weapon real = bench.MakeFromGround(r.Me, 0, 0);
            Assert.IsTrue(real != null && bench.Message.Contains("quanh chân"), bench.Message);
            Assert.IsTrue(r.Count(Mat.Iron) < iron, "sắt dưới chân phải vơi đi");
            bench.Clear();
            Assert.AreEqual(0, Arms(r).Weapons.All.Count);
            Assert.IsTrue(bench.Message.Contains("2 món"), bench.Message);

            r.Bodies.Mode = AttachMode.Nobody;
            r.Step();
            bench.Make(r.Me, 0, 0);
            Assert.IsTrue(bench.Message.Contains("Thân thật"), "võ sĩ hộp không cầm được vũ khí thì phải nhắc: " + bench.Message);
            Weapon loose = bench.Make(Entity.None, 300, 100);           // Sandbox: không có người chơi
            Assert.IsTrue(loose.X == 300 && !bench.Message.Contains("Thân thật"));
        }

        [Test]
        public void Bench_TurnsTheSupplyOneStepAtATime()
        {
            var r = new BodyRig("thach", 150);
            var bench = new ForgeBench(Arms(r));
            var seen = new List<int>();
            for (int k = 0; k < 5; k++)
            {
                bench.TurnSupply(1);
                seen.Add(bench.Supply);
            }
            bench.TurnSupply(-1);
            seen.Add(bench.Supply);
            Assert.AreEqual("2 4 6 0 2 0", string.Join(" ", seen));
        }

        // ================================================================ ném trúng
        [Test]
        public void ThrownSpear_HitsABoxFighter_SticksInWood_BouncesOffStone()
        {
            var r = new BodyRig("thach", 60);
            Entity foe = r.Dummy(220);
            Throw(r, "thuong_sat", 180, r.Actors.Bodies.Get(foe).Cy, 260, -8, 0, r.Me);
            r.Step(60);
            Assert.IsTrue(r.Actors.Vitals.Get(foe).Taken > 3, "bia mất " + r.Actors.Vitals.Get(foe).Taken);
            foreach (byte wall in new[] { Mat.Wood, Mat.Stone })
            {
                var q = new BodyRig("thach", 60, m => TestKit.Fill(m, 200, 180, 210, 221, wall));
                Weapon w = Throw(q, "thuong_sat", 160, 200, 230, -10);
                int before = Micro(q, wall);
                q.Step(200);
                Assert.AreEqual(wall == Mat.Wood ? WeaponState.Lodged : WeaponState.Rest, w.State);
                Assert.AreEqual(before, Micro(q, wall), "tường mất vật chất");
            }
        }

        [Test]
        public void ThrownBlade_WoundsTheRealBody_AndHurtsItOnce()
        {
            var r = new BodyRig("thach", 60);
            Entity foe = r.Dummy(220);
            r.Bodies.Attach(foe);
            r.Step(5);
            LivingBody b = r.Bodies.Embodied.Get(foe).Body;
            int Tissue()
            {
                int n = 0;
                foreach (BodyPart p in b.Parts.Order)
                    foreach (byte cell in p.Layer) n += cell != 0 ? 1 : 0;
                return n;
            }
            int whole = Tissue();
            Throw(r, "dao_sat", 190, b.Y - 2, 250, -6, 14, r.Me);
            var taken = new HashSet<double>();
            r.Step(60, _ => taken.Add(r.Actors.Vitals.Get(foe).Taken));
            Assert.IsTrue(Tissue() < whole, "lưỡi dao không cắt vào mô nào");
            Assert.IsTrue(r.Actors.Vitals.Get(foe).Taken > 2, "máu không mất");
            Assert.IsTrue(taken.Count <= 5, "một cú ném mà mất máu " + (taken.Count - 1) + " lần");
        }

        [Test]
        public void ThrownSpear_HitsABoss()
        {
            Engine e = TestKit.NewFullGame(7, BodyRig.Content);
            var m = e.World.Resource<Match>();
            m.Setup.Mode = MatchMode.Boss;
            m.Setup.Boss = "dan-giac-phong";
            m.Start();
            TestKit.Run(e, 20);
            var bosses = e.World.Resource<BossWorld>();
            var actors = e.World.Resource<ActorWorld>();
            var arms = e.World.Resource<WieldWorld>();
            Entity boss = bosses.Bosses[0];
            double before = actors.Vitals.Get(boss).Hp;
            Body at = actors.Bodies.Get(boss);
            Weapon w = arms.Weapons.Forge(arms.Weapons.Catalog.Recipe("thuong_sat"), at.X - 12, at.Y + at.H * .5);
            arms.Weapons.Throw(w, 260, -8, 0, m.Player);
            TestKit.Run(e, 30);
            Assert.IsTrue(arms.Weapons.Stats.Hits > 0 && actors.Vitals.Get(boss).Hp < before, "boss không mất máu");
        }

        // ================================================================ trong tay người chơi
        [Test]
        public void LeftButton_PicksUpASword_AndSwingsIt()
        {
            var r = new BodyRig("thach", 150);
            Entity foe = r.Dummy(168);
            int uses = r.Uses(KitStats.Control.Primary);
            Weapon w = PickUp(r, "kiem_sat");
            Assert.AreEqual(HandOwner.Body, r.Share.Hands.Front.Claim.Owner);
            Assert.AreEqual(w, Arms(r).InHand(r.Me, r.Holds(Side.Front) ? Side.Front : Side.Back));
            Swing(r, 120);
            Assert.AreEqual(uses, r.Uses(KitStats.Control.Primary), "đang vung kiếm mà kit vẫn ra chiêu");
            Assert.IsTrue(Arms(r).Weapons.Stats.Hits > 0 && r.Actors.Vitals.Get(foe).Taken > 0, "chém không trúng");
        }

        [Test]
        public void LettingGoMidSwing_ThrowsIt()
        {
            var r = new BodyRig("thach", 150);
            Weapon w = PickUp(r, "kiem_sat");
            Swing(r, 33);
            for (int k = 0; k < 3; k++)
            {
                r.Aim(r.Body.X + 6 + k * 8, r.Body.Y - 6);
                r.Step();
            }
            r.Lift(BodyKey.FrontHand);
            r.Step();
            Assert.IsTrue(w.Holder.IsNone && w.State == WeaponState.Free);
            Assert.AreEqual(r.Me, w.Thrower);
            double x = w.X;
            r.Step(20);
            Assert.IsTrue(w.X - x > 8, "chỉ bay được " + (w.X - x));
        }

        [Test]
        public void Lock_KeepsTheWeaponWithoutTheButton_AndAClickThrowsIt()
        {
            var r = new BodyRig("thach", 150);
            Weapon w = PickUp(r, "riu_sat");
            r.Tap(BodyKey.Lock);
            r.Lift(BodyKey.FrontHand);
            Swing(r, 60);
            Assert.AreEqual(r.Me, w.Holder, "đã khoá tay thì nhả chuột vẫn phải còn cầm");
            r.Tap(BodyKey.FrontHand);
            r.Step(5);
            Assert.IsTrue(w.Holder.IsNone, "bấm lại thì buông ra");
        }

        [Test]
        public void SecondHand_HoldsTheSameWeapon_AndKeepsItWhenTheFirstLetsGo()
        {
            var r = new BodyRig("thach", 150);
            Weapon w = PickUp(r, "bua_sat");
            r.Step(20, _ => r.Aim(r.Body.X + 9, r.Body.Y));
            r.Press(BodyKey.BackHand);
            for (int f = 0; f < 70 && Arms(r).InHand(r.Me, Side.Back) != w; f++)
            {
                w.ToWorld(w.Front.Lx, w.Front.Ly, out double x, out double y);
                r.Aim(x, y);
                r.Step();
            }
            Assert.IsTrue(Arms(r).InHand(r.Me, Side.Front) == w && Arms(r).InHand(r.Me, Side.Back) == w, "hai tay chưa cùng cầm búa");
            r.Lift(BodyKey.FrontHand);
            r.Step(30);
            Assert.AreEqual(r.Me, w.Holder, "buông một tay thì tay kia vẫn giữ");
        }

        [Test]
        public void DroppingAWeapon_DoesNotHurtTheOneWhoDropsIt()
        {
            foreach (string key in new[] { "kiem_sat", "bua_sat", "thuong_sat" })
                foreach (int up in new[] { 2, 12 })
                {
                    var r = new BodyRig("thach", 150);
                    Weapon w = PickUp(r, key, 5);
                    r.Step(60, _ => r.Aim(r.Body.X + 14 - up, r.Body.Y - up));
                    r.Lift(BodyKey.FrontHand);
                    r.Step(90);
                    Assert.IsTrue(w.Holder.IsNone);
                    Assert.AreEqual(0, r.Actors.Vitals.Get(r.Me).Taken, w.Name + " rơi trúng người vừa buông nó");
                }
        }

        [Test]
        public void Axe_ChopsAWoodenWall_LosingNothing()
        {
            var r = new BodyRig("thach", 150);
            PickUp(r, "riu_sat", 5);
            TestKit.Fill(r.Matter, 162, 190, 172, 221, Mat.Wood);
            int Wood() => Micro(r, Mat.Wood) + Micro(r, Mat.Gravel);    // dăm gỗ rơi rời ra thì hoá thành sỏi: luật của thế giới pixel
            int wood = Wood(), iron = Micro(r, Mat.Iron);
            Swing(r, 240, () => {
                Assert.AreEqual(wood, Wood(), "gỗ");
                Assert.AreEqual(iron, Micro(r, Mat.Iron), "sắt");
            });
            Assert.IsTrue(Arms(r).Weapons.Stats.TerrainCut > 5, "bổ 12 nhát mà tường chỉ mất " + Arms(r).Weapons.Stats.TerrainCut + " ô");
        }

        /// <summary>Bản JS: mảnh vụn bổ ra rơi trúng người là nhấc cả người lên, vừa bổ vừa đi tới thì trôi lên tận đỉnh tường.</summary>
        [Test]
        public void ChoppingAWall_KeepsTheFeetOnTheGround()
        {
            foreach (byte wall in new[] { Mat.Wood, Mat.Stone })
            {
                var r = new BodyRig("thach", 100);
                PickUp(r, "riu_sat");
                int x = (int)r.Body.X + 12;
                TestKit.Fill(r.Matter, x, Floor - 70, x + 7, Floor - 1, wall);
                double stand = r.Body.Y;
                r.Press(BodyKey.Right);
                // vụn đọng dưới chân thành đống cao sáu, bảy ô: đứng lên đó là đúng
                Swing(r, 420,
                    () => Assert.IsTrue(stand - r.Body.Y < 8, "chất " + wall + ": người bị nhấc lên " + (stand - r.Body.Y) + " ô"));
                Assert.IsTrue(Arms(r).Weapons.Stats.TerrainCut > 0, "chất " + wall + ": bổ mãi mà tường không mẻ");
            }
        }

        [Test]
        public void WalkingAwayFromAStuckWeapon_LetsGoOfIt()
        {
            var r = new BodyRig("thach", 150, m => TestKit.Fill(m, 4, 222, 475, 230, Mat.Wood));
            Weapon w = Throw(r, "thuong_sat", 158, 200, 0, 230, 0, r.Me);
            w.Ang = Math.PI / 2;
            for (int f = 0; f < 60 && w.Lodged == null; f++) r.Step();
            Assert.IsTrue(w.Lodged != null, "thương không cắm xuống sàn gỗ");
            w.ToWorld(w.Front.Lx, w.Front.Ly, out double x, out double y);
            r.Aim(x, y);
            r.Step(2);
            r.Press(BodyKey.FrontHand);
            for (int f = 0; f < 70 && w.Holder.IsNone; f++) r.Step();
            Assert.AreEqual(r.Me, w.Holder, "không nắm được thương đang cắm");
            r.Press(BodyKey.Left);
            r.Step(120);
            Assert.IsTrue(w.Holder.IsNone, "người đã cách thương " + (w.X - r.Body.X) + " ô mà tay vẫn còn giữ");
            Assert.IsTrue(r.Body.X < 135, "bị thương giữ lại ở " + r.Body.X);
        }

        [Test]
        public void HolderDies_TheWeaponFalls()
        {
            var r = new BodyRig("thach", 150);
            Weapon w = PickUp(r, "kiem_sat");
            r.Aim(r.Body.X + 8, r.Body.Y - 8);
            r.Step(20);
            r.Actors.Vitals.Get(r.Me).Hp = 0;
            r.Step(120);
            Assert.IsTrue(w.Holder.IsNone && w.State == WeaponState.Rest, "kiếm ở trạng thái " + w.State + ", hàng " + w.Y);
            Assert.IsTrue(w.Y > Floor - 4, "kiếm treo ở hàng " + w.Y);
        }

        [Test]
        public void SwappingCharacter_LeavesNoWeaponInTheAir()
        {
            var r = new BodyRig("thach", 150);
            Weapon w = PickUp(r, "dao_sat");
            r.SwapTo = 1;
            r.Step(150);
            bool mine = Arms(r).InHand(r.Me, Side.Front) == w || Arms(r).InHand(r.Me, Side.Back) == w;
            Assert.AreEqual(mine, !w.Holder.IsNone);
            Assert.IsTrue(mine || w.Y > Floor - 6, "dao treo ở hàng " + w.Y);
        }

        [Test]
        public void SaveAndLoad_KeepsTheWeaponInTheHand()
        {
            var a = new BodyRig("thach", 150);
            a.Dummy(168);
            PickUp(a, "kiem_sat");
            Arms(a).LayAt(Recipe(a, "bua_da"), 200);
            Throw(a, "thuong_go", 260, 190, -120, -20, 2);
            Swing(a, 17);
            byte[] saved = a.Engine.Save();
            uint Run(BodyRig r, int frame)
            {
                r.Frame = frame;
                Swing(r, 60);
                return r.Engine.Hash();
            }
            uint first = Run(a, 1000);
            a.Engine.Load(saved);
            Assert.AreEqual(a.Me, Arms(a).Weapons.All[0].Holder, "nạp xong thì kiếm phải còn trong tay");
            Assert.AreEqual(first, Run(a, 1000));
        }

        [Test]
        public void NewRound_StartsWithoutOldWeapons()
        {
            var r = new BodyRig("thach", 150);
            PickUp(r, "kiem_sat");
            Arms(r).LayAt(Recipe(r, "bua_sat"), 200);
            r.Match.RequestRestart();
            TestKit.Run(r.Engine, 2);
            Assert.AreEqual(0, Arms(r).Weapons.All.Count);
        }
    }
}
