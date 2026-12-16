using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>Trận đấu trọn vẹn: dựng ván, thắng thua, tất định, lưu và nạp, ghép engine thân thể.</summary>
    public class MatchTests
    {
        static Match Start(Engine e, MatchMode mode = MatchMode.Duel)
        {
            var match = e.World.Resource<Match>();
            match.Setup.Mode = mode;
            match.Start();
            return match;
        }

        [Test]
        public void Duel_StartsOnDryGround()
        {
            Engine e = TestKit.NewGame();
            Match match = Start(e);
            var actors = e.World.Resource<ActorWorld>();
            var matter = e.World.Resource<MatterWorld>();
            Assert.AreEqual(2, actors.Characters.Count);
            for (int k = 0; k < 2; k++)
            {
                ref Body b = ref actors.Bodies.Get(actors.Characters[k]);
                Assert.IsFalse(matter.Blocked(b, b.X, b.Y), match.NameOf(actors.Characters[k]) + " bị kẹt trong đất");
                int under = (int)(b.Y + b.H) * GridSpec.GW + (int)b.Cx;
                Assert.AreEqual(MaterialKind.Solid, (MaterialKind)matter.Table.Kind[matter.Cells.Mat[under]],
                    match.NameOf(actors.Characters[k]) + " không đứng trên đất cứng");
            }
        }

        [Test]
        public void KnockOut_EndsTheRoundAndStartsANewOne()
        {
            Engine e = TestKit.NewGame();
            Match match = Start(e);
            var actors = e.World.Resource<ActorWorld>();
            int serial = match.Serial;
            Entity foe = actors.Brains.Get(match.Player).Opponent;
            actors.Vitals.Get(foe).Invulnerable = 0;
            actors.Hit(foe, new Blow(10000));
            TestKit.Run(e, 1);
            Assert.IsFalse(match.Fighting);
            Assert.AreEqual("Chiến thắng!", match.Banner);
            TestKit.Run(e, (int)(60 * e.World.Resource<GameModel>().Modes.DuelRestartSeconds) + 30);
            Assert.IsTrue(match.Fighting);
            Assert.AreEqual(serial + 1, match.Serial);
            Assert.AreEqual("", match.Banner);
        }

        [Test]
        public void BotArena_TeamsNeverTargetEachOther()
        {
            Engine e = TestKit.NewGame();
            e.World.Resource<Match>().Setup.Teams = true;
            Start(e, MatchMode.BotArena);
            var actors = e.World.Resource<ActorWorld>();
            for (int f = 0; f < 240; f++)
            {
                TestKit.Run(e, 1);
                for (int k = 0; k < actors.Characters.Count; k++)
                {
                    Entity p = actors.Characters[k];
                    Entity foe = actors.Brains.Get(p).Opponent;
                    if (actors.IsAlive(p) && !foe.IsNone) Assert.IsTrue(actors.IsHostile(p, foe), "bot nhắm đồng đội ở khung " + f);
                }
            }
        }

        [Test]
        public void SameSeedAndInput_GiveTheSameFight()
        {
            Engine a = TestKit.NewGame(), b = TestKit.NewGame();
            Start(a);
            Start(b);
            for (int f = 0; f < 900; f++)
            {
                TestKit.Press(a, f);
                TestKit.Press(b, f);
                TestKit.Run(a, 1);
                TestKit.Run(b, 1);
                if (f % 30 == 0) Assert.AreEqual(a.Hash(), b.Hash(), "hai máy lệch nhau ở khung " + f);
            }
        }

        [Test]
        public void SaveThenLoad_ContinuesExactlyTheSame()
        {
            Engine a = TestKit.NewGame(), b = TestKit.NewGame(99);      // b khác hạt giống, khác ván: nạp xong phải quên sạch
            Start(a);
            Start(b, MatchMode.BotArena);
            TestKit.Run(b, 77);
            for (int f = 0; f < 400; f++)
            {
                TestKit.Press(a, f);
                TestKit.Run(a, 1);
            }
            b.Load(a.Save());
            Assert.AreEqual(a.Hash(), b.Hash());
            for (int f = 400; f < 900; f++)
            {
                TestKit.Press(a, f);
                TestKit.Press(b, f);
                TestKit.Run(a, 1);
                TestKit.Run(b, 1);
                if (f % 20 == 0) Assert.AreEqual(a.Hash(), b.Hash(), "sau khi nạp, lệch ở khung " + f);
            }
        }

        [Test]
        public void SwapCharacter_KeepsTheShareOfHealth()
        {
            Engine e = TestKit.NewGame();
            Match match = Start(e);
            var actors = e.World.Resource<ActorWorld>();
            var elements = e.World.Resource<ElementsWorld>();
            actors.Vitals.Get(match.Player).Hp = actors.Vitals.Get(match.Player).MaxHp / 2;
            for (int k = 0; k < 5; k++)
            {
                elements.SwapCharacter(match.Player, elements.Model.Characters[k]);
                ref Vitals v = ref actors.Vitals.Get(match.Player);
                Assert.IsTrue(System.Math.Abs(v.Hp / v.MaxHp - .5) < 1e-9, elements.Model.Characters[k].Name);
                TestKit.Run(e, 1);
                if (actors.Vitals.Get(match.Player).Hp != v.MaxHp / 2) break;    // đã ăn đòn thì thôi, phần sau không còn ý nghĩa
            }
        }

        /// <summary>Thân giải phẫu và boss sẽ ghép vào qua IActorDriver: thử hợp đồng đó bằng một bản giả.</summary>
        sealed class HalfDamage : IActorDriver
        {
            public int Moves, Hits;
            public bool UpdateAll(Entity e, in Tick tick) => false;

            public bool Move(Entity e, in Tick tick, in MoveIntent intent, bool canAct)
            {
                Moves++;
                return true;
            }

            public void TakeHit(Entity e, in Blow blow, ref HitResult result)
            {
                Hits++;
                result.Damage *= .5;
            }

            public void TakeChip(Entity e, Element element, ref double damage) { }
            public void AfterHit(Entity e, in Blow blow, double damage, Element element) { }
            public void Release(Entity e) { }
        }

        [Test]
        public void ActorDriver_TakesOverMovementAndDamage()
        {
            Engine e = TestKit.NewGame();
            Match match = Start(e);
            match.Setup.Foe = DuelFoe.Dummy;
            match.Start();
            var actors = e.World.Resource<ActorWorld>();
            Entity foe = actors.Brains.Get(match.Player).Opponent;
            actors.Hit(foe, new Blow(20));
            double plain = actors.Vitals.Get(foe).Taken;

            match.Start();
            foe = actors.Brains.Get(match.Player).Opponent;
            var driver = new HalfDamage();
            actors.Drivers.Add(foe, new Driver { By = driver });
            actors.Hit(foe, new Blow(20));
            Assert.AreEqual(plain / 2, actors.Vitals.Get(foe).Taken);
            TestKit.Run(e, 10);
            Assert.AreEqual(10, driver.Moves);
            Assert.AreEqual(1, driver.Hits);
        }
    }
}
