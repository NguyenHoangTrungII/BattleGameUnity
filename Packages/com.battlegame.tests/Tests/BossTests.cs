using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Bosses;
using Battle.BossView;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using Battle.View;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>
    /// Module Boss, phần mà vết so với bản JS không canh: lưu và nạp giữa trận, đòn nào cũng ra được, chết sạch sẽ, dữ liệu sai
    /// báo đúng chỗ.
    /// </summary>
    public class BossTests
    {
        static BossCatalog _catalog;
        static BossCatalog Catalog => _catalog = _catalog ?? TestKit.LoadBosses();

        public static IEnumerable<string> Bosses()
        {
            foreach (BossDef d in Catalog.Bosses) yield return d.Id;
        }

        static Engine Start(string boss, int seed = 7, bool pilot = false, string difficulty = "normal")
        {
            Engine e = TestKit.NewBossGame(seed, Catalog);
            var match = e.World.Resource<Match>();
            match.Setup.Mode = MatchMode.Boss;
            match.Setup.Boss = boss;
            match.Setup.Difficulty = difficulty;
            match.Setup.PilotBoss = pilot;
            match.Start();
            return e;
        }

        static BossWorld World(Engine e) => e.World.Resource<BossWorld>();
        static Entity Boss(Engine e) => World(e).Bosses[0];
        static ref Vitals Life(Engine e, Entity who) => ref e.World.Resource<ActorWorld>().Vitals.Get(who);

        /// <summary>Không ai chết: trận kéo dài đủ lâu để mọi thứ xảy ra.</summary>
        static void MakeImmortal(Engine e)
        {
            var a = e.World.Resource<ActorWorld>();
            for (int k = 0; k < a.Characters.Count; k++) a.Vitals.Get(a.Characters[k]).Immortal = true;
        }

        /// <summary>Người lái giả: cùng số thứ tự khung thì luôn làm cùng một việc.</summary>
        static void Steer(Engine e, int frame)
        {
            BossWorld w = World(e);
            if (w.Pilots.Count == 0) return;
            ref BossPilot p = ref w.Pilots.Get(Boss(e));
            p.AimX = 200 + 120 * Math.Sin(frame * .023);
            p.AimY = 150 + 60 * Math.Cos(frame * .031);
            p.DirX = frame / 70 % 3 - 1;
            p.DirY = frame / 110 % 3 - 1;
            int beat = frame % 60, turn = frame / 60 % 4;
            bool down = beat > 5 && beat < 40;
            p.Primary = down && turn == 0;
            p.Secondary = down && turn == 1 || turn == 0 && beat > 30;
            p.Melee = down && turn == 2;
            p.Mobility = down && turn == 3;
        }

        static void Play(Engine e, int from, int to)
        {
            for (int f = from; f < to; f++)
            {
                TestKit.Press(e, f);
                Steer(e, f);
                TestKit.Run(e, 1);
            }
        }

        // ================================================================ dữ liệu
        [Test]
        public void EveryBoss_IsComplete()
        {
            Assert.IsTrue(Catalog.Bosses.Length >= 8, "thiếu boss: chỉ có " + Catalog.Bosses.Length);
            var picture = new BossOverlay(TestKit.NewBossGame(7, Catalog));
            foreach (BossDef d in Catalog.Bosses)
            {
                Assert.IsTrue(picture.HasPicture(d.Id), d.Id + " chưa có hình");
                Assert.IsTrue(d.Difficulties.Length >= 2, d.Id + ": cần ít nhất hai độ khó");
                Assert.IsTrue(d.Moves.Length >= 5 && d.Rules.Length > 0 && d.Controls.Length == 4,
                    d.Id + " thiếu đòn, luật AI hoặc nút lái");
                foreach (RuleDef r in d.Rules) Assert.IsTrue(Array.IndexOf(d.Moves, r.Move) >= 0, d.Id);
                foreach (CharacterDef c in Catalog.Model.Characters)
                    if (!c.Hidden) Assert.IsTrue(d.Tips.ContainsKey(c.Element), d.Id + " chưa có mẹo cho hệ " + c.Element);
            }
        }

        static string ErrorWhen(string find, string replace)
        {
            bool touched = false;
            string Edit(string name, string text)
            {
                if (name != "Bosses/nhen-re-co-thu") return text;
                touched = text.Contains(find);
                int at = text.IndexOf(find, StringComparison.Ordinal);
                return touched ? text.Substring(0, at) + replace + text.Substring(at + find.Length) : text;
            }
            string message = Assert.Throws<ContentException>(() => TestKit.NewBossGame(7, TestKit.LoadBosses(Edit))).Message;
            Assert.IsTrue(touched, "bài thử không tìm thấy '" + find + "'");
            return message;
        }

        [Test]
        public void MistypedBossNumber_IsReportedByName()
        {
            StringAssert.Contains("spikeTel", ErrorWhen("\"spikeTell\"", "\"spikeTel\""));
            StringAssert.Contains("dropAtt", ErrorWhen("\"numbers\": {", "\"numbers\": { \"dropAtt\": 3,"));
        }

        [Test]
        public void UnknownMoveOrCondition_IsReportedByName()
        {
            StringAssert.Contains("twinSnapp", ErrorWhen("\"move\": \"twinSnap\"", "\"move\": \"twinSnapp\""));
            StringAssert.Contains("khiNaoDo", ErrorWhen("\"when\": \"", "\"when\": \"khiNaoDo"));
        }

        // ================================================================ trận đấu
        [TestCaseSource(nameof(Bosses))]
        public void SaveThenLoad_ContinuesExactlyTheSame(string id)
        {
            foreach (bool pilot in new[] { false, true })
            {
                Engine a = Start(id, pilot: pilot);
                Engine b = Start(id == "nhen-re-co-thu" ? "coc-hut-khi-ap" : "nhen-re-co-thu", 99);
                MakeImmortal(a);
                Play(b, 0, 50);                                         // b đang đánh con boss khác: nạp xong phải quên sạch
                int f = 0;
                foreach (double share in new[] { 1, .55, .25 })         // mỗi pha máu nạp lại hai lần, rơi vào giữa những đòn khác nhau
                {
                    Life(a, Boss(a)).Hp = Life(a, Boss(a)).MaxHp * share;
                    for (int round = 0; round < 2; round++)
                    {
                        Play(a, f, f += 97);
                        byte[] saved = a.Save();
                        b.Load(saved);
                        Assert.AreEqual(a.Hash(), b.Hash(), id + ": vừa nạp xong đã khác, khung " + f);
                        Play(a, f, f + 40);
                        Play(b, f, f + 40);
                        Assert.AreEqual(a.Hash(), b.Hash(),
                            id + (pilot ? " (người lái)" : "") + ": sau khi nạp ở khung " + f + " thì lệch dần");
                        f += 40;
                    }
                }
            }
        }

        /// <summary>Gọi lần lượt từng đòn ở cả ba pha: đòn nào cũng phải tự kết thúc, thân không văng khỏi sân, số không hỏng.</summary>
        [TestCaseSource(nameof(Bosses))]
        public void EveryMove_StartsAndEnds(string id)
        {
            var used = new HashSet<string>();
            foreach (double share in new[] { 1, .55, .25 })
            {
                Engine e = Start(id, 11);
                MakeImmortal(e);
                BossWorld w = World(e);
                Entity boss = Boss(e);
                BossState b = w.Of(boss);
                w.AiEnabled = false;
                Life(e, boss).Hp = Life(e, boss).MaxHp * share;
                foreach (MoveDef m in b.Def.Moves)
                {
                    bool started = false;
                    for (int attempt = 0; attempt < 6 && !started; attempt++)
                    {
                        for (int k = 0; k < 600 && (b.Move != null || !b.CanAct); k++) Watch(e, id, 1);    // chờ nó rảnh tay
                        w.Trigger(boss, m);
                        Watch(e, id, 2);
                        started = b.Move != null && b.Move.Def == m;
                        if (!started) Watch(e, id, 40);                 // chưa đủ điều kiện (hết đá trong tầm, hết ong…)
                    }
                    if (!started) continue;
                    used.Add(m.Id);
                    int ran = 0;
                    while (b.Move != null && b.Move.Def == m && ran < 900)
                    {
                        Watch(e, id, 1);
                        ran++;
                    }
                    Assert.IsTrue(ran < 900, id + ": đòn " + m.Id + " chạy mãi không dứt");
                }
            }
            foreach (MoveDef m in Catalog.Find(id).Moves)
                Assert.IsTrue(used.Contains(m.Id), id + ": đòn " + m.Id + " không ra được ở pha nào");
        }

        static void Watch(Engine e, string id, int frames)
        {
            for (int k = 0; k < frames; k++)
            {
                TestKit.Run(e, 1);
                ref Body p = ref e.World.Resource<ActorWorld>().Bodies.Get(Boss(e));
                double all = p.X + p.Y + p.Vx + p.Vy;
                Assert.IsTrue(!double.IsNaN(all) && !double.IsInfinity(all) && p.Cx > -60 && p.Cx < GridSpec.GW + 60 && p.Cy > -120
                    && p.Cy < GridSpec.GH + 10, id + " văng ra ngoài sân: " + p.Cx + ", " + p.Cy);
            }
        }

        [TestCaseSource(nameof(Bosses))]
        public void DeadBoss_LetsEverythingGo(string id)
        {
            Engine e = Start(id, 5);
            Play(e, 0, 160);
            Entity boss = Boss(e);
            var actors = e.World.Resource<ActorWorld>();
            Life(e, boss).Hp = .01;
            actors.Chip(boss, 50, Element.Fire, true);
            Assert.IsTrue(!actors.IsAlive(boss), id + " chưa chết");
            TestKit.Run(e, 3);
            MatterWorld m = e.World.Resource<MatterWorld>();
            for (int k = 0; k < m.Chunks.Pool.Count; k++)
                Assert.IsTrue(m.Chunks.Get(m.Chunks.Pool[k]).HeldBy != boss, id + " chết rồi mà còn giữ khối đá");
            Assert.AreEqual(0, World(e).Captives.Count, id + " chết rồi mà còn giam người");
            TestKit.Run(e, 60);
            StringAssert.Contains(World(e).Of(boss).Def.Text.Defeated, e.World.Resource<Match>().Banner);
        }

        // ================================================================ hiển thị
        [TestCaseSource(nameof(Bosses))]
        public void Drawing_NeverChangesTheFight(string id)
        {
            Engine seen = Start(id, 3), unseen = Start(id, 3);
            var view = new BattleView(seen, new BossOverlay(seen));
            foreach (Engine e in new[] { seen, unseen })
            {
                MakeImmortal(e);
                Life(e, Boss(e)).Hp *= .55;
            }
            for (int f = 0; f < 300; f++)
            {
                TestKit.Press(seen, f);
                TestKit.Press(unseen, f);
                seen.Tick();
                view.AfterTick();
                if (f % 2 == 0) view.Draw();
                TestKit.Run(unseen, 1);
                if (f % 30 == 0) Assert.AreEqual(unseen.Hash(), seen.Hash(), id + ": vẽ làm lệch trận ở khung " + f);
            }
        }
    }
}
