using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Modules;
using Battle.Numerics;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>Module Core: ECS, ráp module, toán học.</summary>
    public class CoreTests
    {
        struct Number { public int Value; }

        [Test]
        public void Entity_StaleHandleIsRejectedAfterIdIsReused()
        {
            var w = new World();
            Entity old = w.Create();
            w.Add(old, new Number { Value = 1 });
            w.Destroy(old);
            Entity fresh = w.Create();
            w.Add(fresh, new Number { Value = 2 });

            Assert.AreEqual(old.Id, fresh.Id);                          // mã được dùng lại…
            Assert.IsFalse(w.IsAlive(old));                             // …nhưng tay cầm cũ không trỏ nhầm sang thực thể mới
            Assert.IsFalse(w.Has<Number>(old));
            Assert.Throws<InvalidOperationException>(() => w.Get<Number>(old).Value++);
            Assert.AreEqual(2, w.Get<Number>(fresh).Value);
        }

        [Test]
        public void Pool_KeepsInsertionOrderAfterRemoval()
        {
            var w = new World();
            var all = new List<Entity>();
            for (int k = 0; k < 200; k++)
            {
                Entity e = w.Create();
                w.Add(e, new Number { Value = k });
                all.Add(e);
            }
            for (int k = 0; k < 200; k += 3) w.Destroy(all[k]);

            ComponentPool<Number> pool = w.Pool<Number>();
            int last = -1;
            for (int k = 0; k < pool.Count; k++)
            {
                int v = pool.Get(pool[k]).Value;
                Assert.IsTrue(v > last, "thứ tự duyệt bị xáo tại " + v);
                Assert.IsTrue(v % 3 != 0);
                last = v;
            }
            Assert.AreEqual(200 - 67, pool.Count);
        }

        sealed class FakeModule : IEngineModule
        {
            public string Name { get; set; }
            public IReadOnlyList<string> Requires { get; set; } = Array.Empty<string>();
            public List<string> Log;
            public void Install(ModuleContext ctx) => Log?.Add(Name);
        }

        [Test]
        public void Builder_InstallsDependenciesFirst()
        {
            var log = new List<string>();
            new EngineBuilder()
                .Add(new FakeModule { Name = "trên", Requires = new[] { "giữa", "dưới" }, Log = log })
                .Add(new FakeModule { Name = "giữa", Requires = new[] { "dưới" }, Log = log })
                .Add(new FakeModule { Name = "dưới", Log = log })
                .Build();
            Assert.AreEqual("dưới giữa trên", string.Join(" ", log));
        }

        [Test]
        public void Builder_ReportsMissingDuplicateAndCircularModules()
        {
            string Message(params FakeModule[] modules)
            {
                var b = new EngineBuilder();
                foreach (FakeModule m in modules) b.Add(m);
                return Assert.Throws<InvalidOperationException>(() => b.Build()).Message;
            }
            StringAssert.Contains("cần module 'b'", Message(new FakeModule { Name = "a", Requires = new[] { "b" } }));
            StringAssert.Contains("thêm hai lần", Message(new FakeModule { Name = "a" }, new FakeModule { Name = "a" }));
            StringAssert.Contains("vòng",
                Message(new FakeModule { Name = "a", Requires = new[] { "b" } }, new FakeModule { Name = "b", Requires = new[] { "a" } }));
        }

        [Test]
        public void Random_GivesTheSameSequenceAsTheJavaScriptEngine()
        {
            var r = new SimRandom(1);
            Assert.AreEqual(0.6270739405881613, r.Next());
            Assert.AreEqual(0.002735721180215478, r.Next());
            Assert.AreEqual(0.5274470399599522, r.Next());
        }

        [Test]
        public void Math_FollowsJavaScriptRules()
        {
            Assert.AreEqual(-2, DMath.Round(-2.5));                     // JS làm tròn .5 lên phía dương, C# thì về số chẵn
            Assert.AreEqual(3, DMath.Round(2.5));
            Assert.AreEqual(-1, DMath.Floor(-.5));
            Assert.AreEqual(5.0, DMath.Hypot(3, 4));
            Assert.AreEqual(1.0, DMath.Or(double.NaN, 1));
            Assert.AreEqual(1.0, DMath.Or(0, 1));
        }
    }
}
