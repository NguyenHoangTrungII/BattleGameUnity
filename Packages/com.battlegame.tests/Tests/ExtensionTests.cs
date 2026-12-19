using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Game;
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
    /// Những điều kiến trúc này hứa, viết thành bài thử: thêm nội dung chỉ bằng JSON, thêm cơ chế chỉ bằng một module mới,
    /// không sửa module có sẵn. Cũng là ví dụ mẫu cho docs/ARCHITECTURE.md.
    /// </summary>
    public class ExtensionTests
    {
        [Test]
        public void NewMaterial_NeedsOnlyJson()
        {
            // DẦU: nhẹ hơn nước nên nổi lên trên, quá 90 độ thì bốc cháy
            const string oil = "{ \"key\": \"OIL\", \"name\": \"Dầu\", \"kind\": \"liquid\", \"color\": \"#3a2f1c\", \"weight\": 0.3, "
                + "\"cond\": 0.2, \"cool\": 0.4, \"dens\": 8, \"disp\": 3, \"movep\": 1 }";
            const string burns = "{ \"id\": \"oil-ignite\", \"material\": \"OIL\", \"above\": 90, \"chance\": 0.1, \"to\": \"FIRE\", "
                + "\"life\": [40, 80], \"text\": \"Dầu > 90° → Lửa\" }";
            GameModel model = TestKit.LoadModel((name, text) => name != "materials" ? text : text
                .Replace("\n  ],\n  \"reactions\"", ",\n    " + oil + "\n  ],\n  \"reactions\"")
                .Replace("\"transitions\": [", "\"transitions\": [\n    " + burns + ","));
            Engine e = TestKit.NewWorldOnly("empty", model);
            var m = e.World.Resource<MatterWorld>();
            byte oilId = m.Table.IdOf("OIL");
            for (int wall = 196; wall <= 220; wall += 24) TestKit.Fill(m, wall, 170, wall + 3, 213, Mat.Stone);
            TestKit.Fill(m, 200, 190, 219, 199, oilId);
            TestKit.Fill(m, 200, 180, 219, 189, Mat.Water);
            TestKit.Run(e, 600);
            Assert.AreEqual(200, TestKit.Count(m, oilId), "dầu phải còn nguyên");
            Assert.IsTrue(AverageRow(m, oilId) < AverageRow(m, Mat.Water), "dầu phải nổi lên trên nước");

            for (int i = 0; i < GridSpec.N; i++)
                if (m.Cells.Mat[i] == oilId) m.Cells.SetHeat(i, 200);
            TestKit.Run(e, 60);
            Assert.IsTrue(TestKit.Count(m, oilId) < 190, "dầu nóng mà không cháy");
        }

        [Test]
        public void NewWeapon_NeedsOnlyJson()
        {
            // GẬY: hai đầu nện được, nắm đâu trên thân cũng được
            const string staff = "{ \"key\": \"gay\", \"name\": \"Gậy\", \"flight\": \"spin\", \"sharp\": 0.2, \"mass\": 1.1, "
                + "\"art\": [\"FFHHHHHHHHHHHHHHHHFF\"], \"legend\": { \"F\": \"FACE:staff\", \"H\": \"HANDLE:staff\" }, "
                + "\"slots\": { \"staff\": [\"Thân gậy\", \"WOOD\"] }, \"main\": \"staff\", "
                + "\"grip\": { \"front\": [12, 0], \"back\": [6, 0] }, \"twoHands\": true, \"gripAnywhere\": true }";
            GameContent content = TestKit.LoadGame((name, text) => name != "Weapons/weapons" ? text : text
                .Replace("\"blueprints\": [", "\"blueprints\": [\n    " + staff + ",")
                .Replace("\"recipes\": [", "\"recipes\": [\n    { \"key\": \"gay_go\", \"blueprint\": \"gay\" },"));
            Engine e = TestKit.NewFullGame(7, content);
            var match = e.World.Resource<Match>();
            match.Setup.Mode = MatchMode.Sandbox;
            match.Start();
            var arms = e.World.Resource<WieldWorld>();
            var bench = new ForgeBench(arms);
            bench.Choose(Array.Find(bench.Plans, p => p.Key == "gay"));
            Assert.IsTrue(Math.Abs(bench.Preview.MassKg - 1.1) < .03 && bench.Preview.Name == "Gậy Gỗ", bench.Preview.Name);
            Assert.IsTrue(bench.Set(0, Mat.Iron) && bench.Preview.MassKg > 8, "gậy sắt nặng " + bench.Preview.MassKg);
            Assert.AreEqual(content.Weapons.Recipes[0].Name, bench.Make(content.Weapons.Recipes[0], Entity.None, 240, 100).Name);
            TestKit.Run(e, 200);
            Assert.AreEqual(WeaponState.Rest, arms.Weapons.All[0].State);
        }

        static double AverageRow(MatterWorld m, byte material)
        {
            double sum = 0;
            int n = 0;
            for (int i = 0; i < GridSpec.N; i++)
                if (m.Cells.Mat[i] == material)
                {
                    sum += i / GridSpec.GW;
                    n++;
                }
            return sum / Math.Max(1, n);
        }

        [Test]
        public void NewCharacter_NeedsOnlyJson()
        {
            const string giant = "{ \"key\": \"nui\", \"name\": \"Núi\", \"title\": \"Hộ pháp\", \"element\": \"earth\", "
                + "\"color\": \"#8d6b4a\", \"accent\": \"#e0c9a6\", "
                + "\"stats\": { \"hp\": 180, \"mana\": 80, \"manaRegen\": 10, \"move\": 80, \"jump\": 230, \"airJump\": 200 } }";
            GameModel model = TestKit.LoadModel((name, text) =>
                name != "characters" ? text : text.Replace("\"characters\": [", "\"characters\": [\n    " + giant + ","));
            Engine e = TestKit.NewGame(5, model);
            var match = e.World.Resource<Match>();
            match.Setup.Player = "nui";
            match.Start();
            Assert.AreEqual(180, e.World.Resource<ActorWorld>().Vitals.Get(match.Player).MaxHp);
            for (int k = 0; k < 300; k++)
            {
                TestKit.Press(e, k);
                TestKit.Run(e, 1);
            }
            Assert.IsTrue(e.World.Resource<ActorWorld>().Characters.Count >= 2);
        }

        // ---------------------------------------------------------------- một module cắm thêm
        /// <summary>
        /// Mưa đá: cứ nửa giây rơi một viên sỏi. Có trạng thái riêng, có phần lưu/nạp riêng, không module nào biết tới nó.
        /// </summary>
        sealed class HailModule : IEngineModule
        {
            public string Name => "hail";
            public IReadOnlyList<string> Requires { get; } = new[] { "matter" };

            public void Install(ModuleContext ctx)
            {
                Hail hail = ctx.Provide(new Hail());
                ctx.AddSystem(Phase.Projectile, new HailSystem(hail, ctx.Resource<MatterWorld>()));
                ctx.AddState(StateOrder.Rules + 10, new HailSection(hail));
            }
        }

        sealed class Hail
        {
            public double Wait;
            public int Dropped;
        }

        sealed class HailSystem : ISystem
        {
            readonly Hail _h;
            readonly MatterWorld _m;

            public HailSystem(Hail h, MatterWorld m)
            {
                _h = h;
                _m = m;
            }

            public void Update(in Tick tick)
            {
                _h.Wait -= tick.Dt;
                if (_h.Wait > 0) return;
                _h.Wait = .5;
                _h.Dropped++;
                _m.Spawn(_m.Random.Range(20, 460), 6, Mat.Gravel, 0, 120);
            }
        }

        sealed class HailSection : IStateSection
        {
            readonly Hail _h;
            public HailSection(Hail h) { _h = h; }
            public string Name => "hail";

            public void Write(StateWriter w)
            {
                w.F64(_h.Wait, "wait");
                w.I32(_h.Dropped, "dropped");
            }

            public void Read(StateReader r)
            {
                _h.Wait = r.F64();
                _h.Dropped = r.I32();
            }
        }

        [Test]
        public void NewModule_PlugsInWithoutTouchingTheOthers()
        {
            Engine NewMatch()
            {
                Engine e = BattleEngine.Create(TestKit.LoadModel(), new HailModule());
                e.World.Resource<MatterWorld>().Random.State = 9;
                e.World.Resource<Match>().Setup.Mode = MatchMode.BotArena;
                e.World.Resource<Match>().Start();
                return e;
            }
            Engine a = NewMatch();
            TestKit.Run(a, 200);
            byte[] saved = a.Save();
            TestKit.Run(a, 100);
            Assert.AreEqual(10, a.World.Resource<Hail>().Dropped);

            Engine b = NewMatch();                                      // lưu và nạp gồm luôn phần của module mới
            b.Load(saved);
            TestKit.Run(b, 100);
            Assert.AreEqual(a.Hash(), b.Hash());
        }
    }
}
