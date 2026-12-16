using Battle.Modes;
using Battle.Modules;
using Battle.View;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>Module Hiển thị: chỉ được đọc, không được làm đổi trận đấu.</summary>
    public class ViewTests
    {
        static Engine StartArena()
        {
            Engine e = TestKit.NewGame(3);
            var match = e.World.Resource<Match>();
            match.Setup.Mode = MatchMode.BotArena;
            match.Start();
            return e;
        }

        [Test]
        public void Drawing_NeverChangesTheFight()
        {
            Engine seen = StartArena(), unseen = StartArena();
            var view = new BattleView(seen);
            for (int f = 0; f < 600; f++)
            {
                seen.Tick();
                view.AfterTick();
                view.Layer = (ViewLayer)(f / 60 % 5);
                view.Draw();
                TestKit.Run(unseen, 1);
                if (f % 30 == 0) Assert.AreEqual(unseen.Hash(), seen.Hash(), "vẽ làm lệch trận ở khung " + f);
            }
        }

        [Test]
        public void HitStop_OnlyDelaysFrames()
        {
            Engine shown = StartArena(), plain = StartArena();
            var loop = new GameLoop(shown, new BattleView(shown));
            for (int k = 0; k < 900; k++) loop.Advance(Engine.TickSeconds);
            int ran = shown.Clock.Frame;
            Assert.IsTrue(ran > 300 && ran <= 900, "chạy được " + ran + " khung");
            TestKit.Run(plain, ran);
            Assert.AreEqual(plain.Hash(), shown.Hash());
        }

        [Test]
        public void Hud_ListsEveryFighter()
        {
            Engine e = StartArena();
            var view = new BattleView(e);
            e.Tick();
            view.AfterTick();
            view.Draw();
            int cards = 0;
            foreach (HudText t in view.Hud.Texts)
                if (t.Text.Contains(" HP · ")) cards++;
            Assert.AreEqual(4, cards);
        }
    }
}
