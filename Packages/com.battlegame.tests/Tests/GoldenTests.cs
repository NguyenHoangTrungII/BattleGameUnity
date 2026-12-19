using System;
using System.Collections.Generic;
using System.IO;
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
    /// <summary>
    /// So với bản JS: mỗi vết là một trận do engine JS ghi lại. Engine C# phải cho ra trạng thái giống HỆT sau từng khung, tính cả
    /// từng ô lưới, từng số thực. Lệch một bit là đỏ, kèm số khung và phần bị lệch.
    /// </summary>
    public class GoldenTests
    {
        static GameModel _model;
        static GameModel Frozen => _model = _model ?? TestKit.LoadFrozenModel();
        /// <summary>Những vết có định dạng riêng, đọc ở BossGoldenTests, BodyGoldenTests, EmbodyGoldenTests và WeaponGoldenTests.</summary>
        static readonly string[] OwnReaders = { "boss-", "body-", "embody-", "wield-", "weapon-" };

        public static IEnumerable<string> Names()
        {
            if (!Directory.Exists(TestKit.GoldenFolder)) yield break;
            string[] files = Directory.GetFiles(TestKit.GoldenFolder, "*.trace.gz");
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string f in files)
            {
                string name = Path.GetFileName(f).Replace(".trace.gz", "");
                if (Array.TrueForAll(OwnReaders, p => !name.StartsWith(p))) yield return name;
            }
        }

        public static GoldenTrace Read(string name)
        {
            using (FileStream s = File.OpenRead(Path.Combine(TestKit.GoldenFolder, name + ".trace.gz"))) return GoldenTrace.Load(s);
        }

        /// <summary>Phát lại một vết: trận thường chép trạng thái đầu từ vết, trận boss tự dựng lại từ đầu.</summary>
        public static GoldenReplay For(GoldenTrace t) => t.Boss == null ? NewReplay() : BossGoldenTests.NewReplay(t);

        /// <summary>Engine đúng bằng phần mà vết ghi lại: không có module Chế độ chơi vì vết đã chứa sẵn cách xếp ván.</summary>
        public static GoldenReplay NewReplay()
        {
            Engine e = new EngineBuilder().Add(new MatterModule(Frozen)).Add(new ActorsModule()).Add(new ElementsModule()).Build();
            e.World.Resource<MatterWorld>().Fx.Enabled = false;
            return new GoldenReplay(e) { Input = f => Feed(e, f) };
        }

        internal static void Feed(Engine e, GoldenTrace.Frame f)
        {
            var elements = e.World.Resource<ElementsWorld>();
            var refs = e.World.Resource<StateRefs>();
            foreach (GoldenTrace.Intent i in f.Intents)
            {
                Entity p = refs.Body(i.Actor);
                if (!elements.Inputs.Has(p)) elements.Inputs.Add(p, default);
                elements.Inputs.Get(p) = new PlayerInput
                {
                    PointerX = i.Mx,
                    PointerY = i.My,
                    Radius = i.R,
                    Left = (i.Move & 1) != 0,
                    Right = (i.Move & 2) != 0,
                    Jump = (i.Move & 4) != 0,
                    Up = (i.Move & 8) != 0,
                    Melee = (i.Keys & 1) != 0,
                    Mobility = (i.Keys & 2) != 0,
                    FastMana = (i.Keys & 4) != 0,
                    SwapTo = i.Swap - 1
                };
            }
            foreach (GoldenTrace.Command c in f.Commands)
            {
                HandButton button = c.Op == 1 || c.Op == 3 ? HandButton.Primary : HandButton.Secondary;
                e.World.Resource<HandCommands>().Add(refs.Body(c.Actor), button, c.Op <= 2, c.X, c.Y);
            }
        }

        [Test, Category("Golden")]
        public void Folder_HasTraces()
        {
            int n = 0;
            foreach (string _ in Names()) n++;
            Assert.IsTrue(n > 0, "không thấy vết nào trong " + TestKit.GoldenFolder);
        }

        [TestCaseSource(nameof(Names)), Category("Golden")]
        public void Replay_MatchesJavaScript(string name)
        {
            GoldenReplay.Result r = NewReplay().Run(Read(name));
            Assert.IsTrue(r.Ok, name + " lệch ở khung " + r.FailFrame + "/" + r.Frames + ": " + string.Join(" ", r.Bad));
        }

        /// <summary>Module Chế độ chơi phải dựng ván 4 bot giống hệt startAuto4Round của bản JS.</summary>
        [Test, Category("Golden")]
        public void BotArena_IsSetUpLikeJavaScript()
        {
            GoldenReplay js = NewReplay();
            js.Restore(Read("bots-elem-1").Frames[0]);

            Engine mine = TestKit.NewGame(11, Frozen);
            var match = mine.World.Resource<Match>();
            match.Setup.Mode = MatchMode.BotArena;
            match.Setup.BotArena = "elem";
            match.Start();

            var wanted = new Dictionary<string, uint>();
            foreach (KeyValuePair<string, uint> s in Hashes(js.Engine)) wanted[s.Key] = s.Value;
            foreach (KeyValuePair<string, uint> s in Hashes(mine))
                if (s.Key != "clock" && wanted.TryGetValue(s.Key, out uint h))
                    Assert.AreEqual(h, s.Value, "phần '" + s.Key + "' dựng khác bản JS");
            Assert.AreEqual(js.Engine.World.Resource<MatterWorld>().Random.State, mine.World.Resource<MatterWorld>().Random.State);
        }

        static IEnumerable<KeyValuePair<string, uint>> Hashes(Engine e)
        {
            var w = new Battle.State.StateWriter();
            foreach (Battle.State.IStateSection s in e.Sections)
            {
                w.Clear();
                s.Write(w);
                yield return new KeyValuePair<string, uint>(s.Name, w.Hash());
            }
        }
    }
}
