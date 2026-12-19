using System;
using System.Collections.Generic;
using System.Linq;
using Battle.Ecs;
using Battle.Model;
using Battle.State;
using Battle.Weapons;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>
    /// Engine vũ khí chạy một mình: rèn bằng chất của thế giới, rơi, ném, cầm vung, mòn, gãy. Phần lớn là bộ kiểm thử WU của bản JS viết
    /// lại; "tay" ở đây là hàm đặt tư thế trong <see cref="WeaponLab"/>.
    /// </summary>
    public class WeaponTests
    {
        static WeaponCatalog _catalog;
        static WeaponCatalog Catalog => _catalog = _catalog ?? TestKit.LoadWeapons();

        static byte[] With(Blueprint plan, string slot, byte mat)
        {
            byte[] slots = plan.Defaults();
            slots[plan.SlotOf(slot)] = mat;
            return slots;
        }

        static string Refusal(string plan, string slot, byte mat)
        {
            Blueprint b = Catalog.Plan(plan);
            return WeaponCatalog.Explain(b, Catalog.Check(b, With(b, slot, mat)));
        }

        // ================================================================ rèn
        [Test]
        public void EveryRecipe_IsMadeOfWorldMaterials()
        {
            var lab = new WeaponLab(Catalog);
            Assert.AreEqual(12, Catalog.Recipes.Length);
            var names = new HashSet<string>();
            foreach (WeaponRecipe r in Catalog.Recipes)
            {
                Weapon w = lab.Weapons.Forge(r, 50, 40);
                Assert.IsTrue(names.Add(w.Name), "trùng tên " + w.Name);
                foreach (byte m in w.Mat)
                    Assert.IsTrue(m == 0 || Catalog.Model.Materials.Defs[m].Kind == MaterialKind.Solid, w.Name + " có ô chất số " + m);
            }
        }

        [Test]
        public void WrongMaterial_IsRefusedWithAReason()
        {
            void Says(string words, string plan, string slot, byte mat)
            {
                string why = Refusal(plan, slot, mat);
                Assert.IsTrue(why.Contains(words), plan + "." + slot + " → " + (why == "" ? "ĐƯỢC" : why));
            }
            Says("quá mềm cho", "kiem", "blade", Mat.Dirt);
            Says("đi xuyên qua được", "thuong", "shaft", Mat.Vine);
            Says("bột rời", "riu", "head", Mat.Gravel);
            Says("chất lỏng", "dao", "grip", Mat.Water);
            Says("đá nền", "bua", "haft", Mat.Bed);
            Says("quá yếu", "kiem", "grip", Mat.Dirt);
            Assert.AreEqual("", Refusal("kiem", "blade", Mat.Stone));
            Blueprint sword = Catalog.Plan("kiem");
            var lab = new WeaponLab(Catalog);
            Assert.Throws<ArgumentException>(() => lab.Weapons.Forge(sword, With(sword, "blade", Mat.Dirt), 50, 40));
            Assert.AreEqual(0, lab.Weapons.All.Count);
        }

        [Test]
        public void ContentErrors_PointAtTheSpot()
        {
            void Fails(string from, string to, string hint)
            {
                var e = Assert.Throws<ContentException>(() => TestKit.LoadWeapons((name, text) => {
                    if (name != "Weapons/weapons") return text;
                    Assert.IsTrue(text.Contains(from), "không thấy chỗ cần sửa: " + from);
                    return text.Replace(from, to);
                }));
                Assert.IsTrue(e.Message.Contains(hint), e.Message);
            }
            Fails("\"slots\": { \"blade\": \"STONE\", \"fit\": \"WOOD\" }", "\"slots\": { \"blade\": \"THÉP\" }", "THÉP");
            Fails("\"slots\": { \"blade\": \"STONE\", \"fit\": \"WOOD\" }", "\"slots\": { \"lưỡi\": \"STONE\" }", "lưỡi");
            Fails("\"PHHHGBBBBBBBTT\"", "\"PHHHGBBBBBBBT?\"", "legend");
            Fails("\"front\": [6, 2]", "\"front\": [6, 0]", "chỗ nắm");
            Fails("\"flight\": \"dart\"", "\"flight\": \"bay\"", "kiểu bay");
            Fails("\"friction\": 0.6", "\"friktion\": 0.6", "friction");
        }

        [Test]
        public void Material_DecidesWeightAndSharpness()
        {
            WeaponWorld all = new WeaponLab(Catalog).Weapons;
            foreach (Blueprint b in Catalog.Blueprints)
                Assert.IsTrue(Math.Abs(all.Preview(b, b.Defaults()).MassKg - b.MassKg) < .02 * b.MassKg, b.Name + " nặng "
                    + all.Preview(b, b.Defaults()).MassKg);
            Blueprint sword = Catalog.Plan("kiem");
            Weapon iron = all.Preview(sword, sword.Defaults());
            Weapon stone = all.Preview(sword, With(sword, "blade", Mat.Stone));
            Weapon wood = all.Preview(sword, Catalog.Recipe("kiem_go").Slots);
            Assert.IsTrue(iron.MassKg > stone.MassKg && stone.MassKg > wood.MassKg, "nặng nhẹ sai");
            Assert.IsTrue(iron.Sharp > stone.Sharp && stone.Sharp > wood.Sharp, "sắc cùn sai");
            Weapon hammer = all.Preview(Catalog.Plan("bua"), Catalog.Plan("bua").Defaults());
            Assert.AreEqual(Catalog.Plan("bua").Sharp, hammer.Sharp, "búa không có lưỡi để mẻ");
            Assert.AreEqual(0, all.All.Count, "xem trước thì không vào trận");
        }

        [Test]
        public void ForgingFromTheWorld_TakesRealCells_AndBreakingGivesThemBack()
        {
            var lab = new WeaponLab(Catalog);
            lab.Fill(30, 74, 35, 76, Mat.Iron);
            lab.Fill(37, 75, 41, 76, Mat.Wood);
            Blueprint sword = Catalog.Plan("kiem");
            int iron = lab.Micro(Mat.Iron);
            int wood = lab.Micro(Mat.Wood);
            int cells = lab.Count(Mat.Iron);
            ForgeNeed need = lab.Weapons.Needs(sword, sword.Defaults()).Find(n => n.Mat == Mat.Iron);
            Weapon w = lab.Weapons.ForgeFromWorld(sword, sword.Defaults(), 35, 75, 9, out string why);
            Assert.IsTrue(w != null, why);
            Assert.AreEqual(cells - need.Cells, lab.Count(Mat.Iron));
            Assert.AreEqual(iron, lab.Micro(Mat.Iron));
            Assert.AreEqual(wood, lab.Micro(Mat.Wood));
            lab.Weapons.Destroy(w);
            lab.Settle();
            Assert.AreEqual(cells, lab.Count(Mat.Iron), "ô sắt phải về lại đủ");
            Assert.AreEqual(wood, lab.Micro(Mat.Wood));

            byte[] before = (byte[])lab.Grid.Clone();
            Assert.IsTrue(lab.Weapons.ForgeFromWorld(sword, sword.Defaults(), 150, 75, 6, out why) == null);
            Assert.IsTrue(why.Contains("không đủ vật liệu"), why);
            Assert.IsTrue(before.SequenceEqual(lab.Grid), "thiếu chất thì không được lấy gì");
        }

        // ================================================================ rời tay
        [Test]
        public void Dropped_TurnsOverAndLiesStill()
        {
            foreach ((string key, double ang) t in new[] { ("kiem", .3), ("bua", 0), ("thuong", .2), ("riu", .5), ("chuy", -.4),
                ("dao", .1) })
            {
                var lab = new WeaponLab(Catalog);
                Blueprint plan = Catalog.Plan(t.key);
                Weapon w = lab.Weapons.Forge(plan, plan.Defaults(), 60, 60, t.ang);
                for (int f = 0; f < 300 && w.State != WeaponState.Rest; f++) lab.Step();
                Assert.AreEqual(WeaponState.Rest, w.State, plan.Name + " chưa nằm yên");
                foreach (RimPoint p in w.Rim)
                {
                    w.ToWorld(p.Lx, p.Ly, out double x, out double y);
                    Assert.IsTrue(!lab.IsSolid(x, y), plan.Name + " lún vào đất");
                }
            }
        }

        [Test]
        public void RestingWeapon_FallsWhenTheGroundIsGone()
        {
            var lab = new WeaponLab(Catalog);
            lab.Fill(40, 50, 80, 52, Mat.Stone);
            Weapon w = lab.Weapons.Forge(Catalog.Recipe("chuy_go"), 60, 44);
            for (int f = 0; f < 300 && w.State != WeaponState.Rest; f++) lab.Step();
            Assert.IsTrue(w.State == WeaponState.Rest && w.Y < 52);
            lab.Fill(40, 50, 80, 52, Mat.Empty);
            for (int f = 0; f < 120; f++) lab.Step();
            Assert.IsTrue(w.Y > 60, "vũ khí treo lơ lửng ở " + w.Y);
        }

        [Test]
        public void ThrownSpear_SticksInWood_BouncesOffStone()
        {
            foreach (byte wall in new[] { Mat.Wood, Mat.Stone })
            {
                var lab = new WeaponLab(Catalog);
                lab.Fill(110, 30, 118, 79, wall);
                Weapon w = lab.Weapons.Forge(Catalog.Recipe("thuong_sat"), 60, 50);
                lab.Weapons.Throw(w, 210, -15, 0);
                for (int f = 0; f < 240 && w.State != WeaponState.Lodged && w.State != WeaponState.Rest; f++) lab.Step();
                Assert.AreEqual(wall == Mat.Wood ? WeaponState.Lodged : WeaponState.Rest, w.State);
                if (wall == Mat.Stone) continue;
                Assert.AreEqual(Mat.Wood, w.Lodged.Mat);
                lab.Fill(110, 30, 118, 79, Mat.Empty);
                lab.Step();
                Assert.IsTrue(w.Lodged == null, "vách gỗ mất rồi mà thương vẫn cắm");
            }
        }

        [Test]
        public void ThrownWeapon_HitsOthersButNeverTheThrower()
        {
            foreach ((string key, HitKind kind) t in new[] { ("thuong_sat", HitKind.Pierce), ("bua_sat", HitKind.Blunt) })
            {
                var lab = new WeaponLab(Catalog);
                WeaponLab.Person me = lab.Stand(52, 1);
                WeaponLab.Person foe = lab.Stand(100, 2);
                Weapon w = lab.Weapons.Forge(Catalog.Recipe(t.key), 58, 66);
                lab.Weapons.Throw(w, 230, -10, t.kind == HitKind.Blunt ? 8 : 0, me.Id);
                for (int f = 0; f < 90 && foe.Hits == 0; f++) lab.Step();
                Assert.IsTrue(foe.Hits > 0 && me.Hits == 0, "trúng địch " + foe.Hits + ", trúng mình " + me.Hits);
                Assert.AreEqual(t.kind, foe.Kinds[0]);
                WeaponHit h = foe.Last.Value;
                Assert.IsTrue(h.Force >= 45 && h.Force <= 720 && h.Flying && h.By == me.Id);
            }
        }

        // ================================================================ trên tay
        static WeaponLab Swing(string plan, IEnumerable<(double x, double y, double ang)> path, out WeaponLab.Person foe)
        {
            var lab = new WeaponLab(Catalog);
            Blueprint b = Catalog.Plan(plan);
            Weapon w = lab.Weapons.Forge(b, b.Defaults(), 58, 64);
            double reach = (w.Tip.Lx - b.Front.Lx) / 2;
            WeaponLab.Person me = lab.Stand(48, 1);
            lab.Stand(56, 1);
            foe = lab.Stand(57 + reach - 3, 2);
            foreach ((double x, double y, double ang) p in path)
            {
                lab.Hold(w, me.Id, p.x, p.y, p.ang);
                lab.Step();
            }
            Assert.AreEqual(0, me.Hits + lab.People[1].Hits, b.Name + " trúng người cầm hoặc đồng đội");
            return lab;
        }

        [Test]
        public void Swings_CutStabOrPound()
        {
            var arc = new List<(double, double, double)> { (57, 64, -1.3) };
            for (int k = 0; k <= 8; k++) arc.Add((57, 64, -1.3 + k * .32));
            var thrust = new List<(double, double, double)> { (44, 70, 0) };
            for (int k = 0; k <= 6; k++) thrust.Add((44 + k * 2.6, 70, 0));
            void Expect(string plan, List<(double, double, double)> path, HitKind kind)
            {
                Swing(plan, path, out WeaponLab.Person foe);
                Assert.IsTrue(foe.Hits > 0, plan + " không trúng");
                Assert.AreEqual(kind, foe.Kinds[0]);
            }
            Expect("kiem", arc, HitKind.Cut);
            Expect("kiem", thrust, HitKind.Pierce);
            Expect("bua", arc, HitKind.Blunt);
        }

        [Test]
        public void Axe_ChopsWood_NotBedrock_AndLosesNothing()
        {
            foreach (byte wall in new[] { Mat.Wood, Mat.Bed })
            {
                var lab = new WeaponLab(Catalog);
                lab.Fill(61, 40, 70, 79, wall);
                WeaponLab.Person me = lab.Stand(150, 1);
                Weapon w = lab.Weapons.Forge(Catalog.Recipe("riu_sat"), 60, 50);
                int before = lab.Micro(wall);
                for (int rep = 0; rep < 4; rep++)
                    for (int k = 0; k < 13; k++)
                    {
                        lab.Hold(w, me.Id, k == 0 || k > 6 ? 58 : 60, 58, k <= 6 ? -1.4 + Math.Max(0, k - 1) * .3 : .4 - (k - 7) * .3);
                        lab.Step();
                    }
                lab.Settle();
                Assert.AreEqual(before, lab.Micro(wall), "vật chất phải còn đủ");
                Assert.IsTrue(wall == Mat.Wood ? lab.Weapons.Stats.TerrainCut > 0 : lab.Weapons.Stats.TerrainCut == 0,
                    "chặt được " + lab.Weapons.Stats.TerrainCut + " ô");
            }
        }

        [Test]
        public void HeldWeapon_NeverGoesThroughAWall()
        {
            var lab = new WeaponLab(Catalog);
            lab.Fill(70, 20, 75, 79, Mat.Stone);
            WeaponLab.Person me = lab.Stand(150, 1);
            Weapon w = lab.Weapons.Forge(Catalog.Recipe("chuy_go"), 50, 50);
            for (int k = 0; k < 60; k++)
            {
                lab.Hold(w, me.Id, 56 + k * .25, 55, 0);
                lab.Step();
                w.ToWorld(w.Tip.Lx, w.Tip.Ly, out double x, out _);
                Assert.IsTrue(x < 71, "đầu chùy xuyên tường tới " + x);
            }
        }

        [Test]
        public void TwoBlades_Clash()
        {
            var lab = new WeaponLab(Catalog);
            WeaponLab.Person a = lab.Stand(20, 1);
            WeaponLab.Person b = lab.Stand(170, 2);
            Weapon guard = lab.Weapons.Forge(Catalog.Recipe("kiem_sat"), 80, 60);
            Weapon sword = lab.Weapons.Forge(Catalog.Recipe("kiem_sat"), 70, 60);
            for (int k = 0; k < 12; k++)
            {
                lab.Hold(guard, a.Id, 80, 62, -1.57);
                lab.Hold(sword, b.Id, 72, 60, -1.4 + k * .28);
                lab.Step();
            }
            Assert.IsTrue(lab.Weapons.Stats.Clashes > 0, "hai lưỡi đi xuyên qua nhau");
            Assert.IsTrue(lab.Notes.Contains("KENG!"));
        }

        [Test]
        public void StuckWeapon_ComesOutWhenPulledBackHard()
        {
            var lab = new WeaponLab(Catalog);
            lab.Fill(110, 30, 118, 79, Mat.Wood);
            Weapon w = lab.Weapons.Forge(Catalog.Recipe("thuong_sat"), 60, 50);
            lab.Weapons.Throw(w, 210, -15, 0);
            for (int f = 0; f < 120 && w.Lodged == null; f++) lab.Step();
            Assert.IsTrue(w.Lodged != null);
            for (int f = 0; f < 120; f++) lab.Weapons.Pull(w, 400, 0, WeaponLab.Dt);
            Assert.IsTrue(w.Lodged != null, "ấn vào thì không thể rút ra");
            int frames = 0;
            while (w.Lodged != null && frames < 600)
            {
                lab.Weapons.Pull(w, -330, 0, WeaponLab.Dt);
                frames++;
            }
            Assert.IsTrue(w.Lodged == null && frames > 3, "rút mất " + frames + " khung");
        }

        // ================================================================ mòn, gãy
        [Test]
        public void StoneBlade_ChipsFasterThanIron_AndNothingIsLost()
        {
            var lab = new WeaponLab(Catalog);
            Weapon iron = lab.Weapons.Forge(Catalog.Recipe("dao_sat"), 40, 40);
            Weapon stone = lab.Weapons.Forge(Catalog.Recipe("dao_da"), 120, 40);
            int s0 = lab.Micro(Mat.Stone);
            int i0 = lab.Micro(Mat.Iron);
            int li = iron.Live;
            int ls = stone.Live;
            double keen = stone.Sharp;
            for (int k = 0; k < 25; k++)
                foreach (Weapon w in new[] { iron, stone })
                {
                    if (w.Dead) continue;
                    w.ToWorld(w.Tip.Lx - 1, w.Tip.Ly, out double x, out double y);
                    lab.Weapons.Grind(w, x, y, 420, 3);
                }
            lab.Settle();
            Assert.IsTrue(ls - stone.Live > li - iron.Live, "đá mất " + (ls - stone.Live) + " ô, sắt mất " + (li - iron.Live));
            Assert.IsTrue(stone.Sharp < keen, "mẻ rồi mà vẫn sắc như cũ");
            Assert.AreEqual(s0, lab.Micro(Mat.Stone));
            Assert.AreEqual(i0, lab.Micro(Mat.Iron));
        }

        [Test]
        public void WoodenShaft_Snaps_IronBladeHolds()
        {
            var lab = new WeaponLab(Catalog);
            Weapon spear = lab.Weapons.Forge(Catalog.Recipe("thuong_go"), 60, 40);
            Weapon sword = lab.Weapons.Forge(Catalog.Recipe("kiem_sat"), 60, 60);
            int whole = spear.Live;
            double kg = spear.MassKg;
            var pieces = new List<Weapon>();
            spear.ToWorld(spear.Tip.Lx - 2, spear.Tip.Ly, out double x, out double y);
            Assert.IsTrue(lab.Weapons.Bend(spear, x, y, 700, 3, pieces));
            int left = spear.Live;
            foreach (Weapon p in pieces) left += p.Live;
            Assert.IsTrue(pieces.Count > 0 && pieces[0].Fragment && pieces[0].Name.EndsWith("(mảnh)"));
            Assert.AreEqual(whole, left, "gãy thì không được mất ô nào");
            Assert.IsTrue(spear.MassKg < kg);
            sword.ToWorld(sword.Tip.Lx - 2, sword.Tip.Ly, out x, out y);
            Assert.IsTrue(!lab.Weapons.Bend(sword, x, y, 700, 3), "kiếm sắt không gãy vì cú này");
        }

        // ================================================================ lưu và nạp
        [Test]
        public void SaveAndLoad_ContinueTheSame()
        {
            void Act(WeaponLab lab, int f)
            {
                Weapon held = lab.Weapons.All[0];
                lab.Hold(held, lab.People[0].Id, 40 + f % 40, 60, f * .21);
                if (f % 50 == 20) lab.Weapons.Throw(lab.Weapons.All[1 + f / 50 % 3], 160 - f, -80, 9, lab.People[1].Id);
                lab.Step();
            }
            WeaponLab New()
            {
                var lab = new WeaponLab(Catalog, 5);
                lab.Fill(100, 60, 104, 79, Mat.Wood);
                lab.Stand(30, 0);
                lab.Stand(120, 1);
                return lab;
            }
            WeaponLab a = New();
            foreach (string key in new[] { "kiem_sat", "riu_da", "thuong_go", "dao_da" }) a.Weapons.Forge(Catalog.Recipe(key), 50, 40);
            for (int f = 0; f < 90; f++) Act(a, f);
            var saved = new StateWriter();
            void Sync(StateSync s, ref Entity e, string label)
            {
                int n = e.Id;
                s.I32(ref n, label);
                e = n == 0 ? Entity.None : new Entity(n, 1);
            }
            a.Weapons.Sync(new StateSync(saved), Sync);
            WeaponLab b = New();
            Array.Copy(a.Grid, b.Grid, a.Grid.Length);
            b.Rng.State = a.Rng.State;
            b.Weapons.Sync(new StateSync(new StateReader(saved.ToArray())), Sync);
            a.Settle();
            Array.Copy(a.Grid, b.Grid, a.Grid.Length);
            for (int f = 90; f < 240; f++)
            {
                Act(a, f);
                Act(b, f);
                StateWriter wa = new StateWriter(), wb = new StateWriter();
                a.Weapons.Sync(new StateSync(wa), Sync);
                b.Weapons.Sync(new StateSync(wb), Sync);
                Assert.AreEqual(wa.Hash(), wb.Hash(), "lệch ở khung " + f);
            }
        }
    }
}
