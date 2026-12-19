using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
using Battle.Numerics;
using Battle.State;
using Battle.Weapons;
using Battle.Wield;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>
    /// Vết một trận có thân giải phẫu: cách dựng trận, rồi từng khung việc từ ngoài, phím chuột và mã băm mọi phần trạng thái.
    /// </summary>
    public sealed class EmbodyTrace
    {
        public struct Fighter
        {
            public int Character, Face, Team, Slot;
            public double X;
            public bool Human, Bot, Immortal, HasBody;
        }

        public struct Op
        {
            public int Kind, Fighter;
            public double Value;
        }

        public sealed class Frame
        {
            public Op[] Ops;
            /// <summary>1 trái, 2 phải, 4 nhảy, 8 giữ lên, 16 cận thân, 32 lướt. −1 = không có người chơi.</summary>
            public int Moves = -1;
            public BodyControls Controls;
            public uint[] Hash;
        }

        public readonly string Name, Map, Boss;
        public readonly int Seed;
        public readonly Fighter[] Fighters;
        public readonly uint[] StartHash;
        public readonly Frame[] Frames;
        /// <summary>Trận có vũ khí: trạng thái thêm hai phần.</summary>
        public bool Armed => Name.StartsWith("wield-");

        public EmbodyTrace(Stream gz)
        {
            byte[] raw;
            using (var z = new GZipStream(gz, CompressionMode.Decompress)) using (var ms = new MemoryStream())
            {
                z.CopyTo(ms);
                raw = ms.ToArray();
            }
            var r = new StateReader(raw);
            if (r.I32() != ('B' | 'G' << 8 | 'E' << 16 | '1' << 24)) throw new InvalidDataException("không phải vết BGE1");
            Name = r.Str();
            Seed = r.I32();
            Map = r.Str();
            Boss = r.Str();
            bool detail = r.U8() != 0;
            Fighters = new Fighter[r.U8()];
            for (int k = 0; k < Fighters.Length; k++)
            {
                var f = new Fighter { Character = r.U8(), X = r.F64(), Face = r.I32(), Team = r.I32(), Slot = r.I32() };
                int how = r.U8();
                f.Human = (how & 1) != 0;
                f.Bot = (how & 2) != 0;
                f.Immortal = (how & 4) != 0;
                f.HasBody = (how & 8) != 0;
                Fighters[k] = f;
            }
            Frames = new Frame[r.I32()];
            int hashes = !detail ? 1 : 22 + (Armed ? 2 : 0) + (Boss == "" ? 0 : 1);
            StartHash = Hashes(r, hashes);
            for (int k = 0; k < Frames.Length; k++) Frames[k] = ReadFrame(r, hashes);
        }

        static Frame ReadFrame(StateReader r, int hashes)
        {
            var f = new Frame { Ops = new Op[r.U8()] };
            for (int k = 0; k < f.Ops.Length; k++) f.Ops[k] = new Op { Kind = r.U8(), Fighter = r.U8(), Value = r.F64() };
            if (r.Bool())
            {
                f.Moves = r.U8();
                f.Controls = new BodyControls
                {
                    Held = (BodyKey)r.I32(),
                    Pressed = (BodyKey)r.I32(),
                    Released = (BodyKey)r.I32(),
                    AimX = r.F64(),
                    AimY = r.F64()
                };
                int how = r.U8();
                f.Controls.AimInside = (how & 1) != 0;
                f.Controls.Sprint = (how & 2) != 0;
                f.Controls.Wheel = r.I32();
            }
            f.Hash = Hashes(r, hashes);
            return f;
        }

        static uint[] Hashes(StateReader r, int n)
        {
            var h = new uint[n];
            for (int k = 0; k < n; k++) h[k] = (uint)r.I32();
            return h;
        }
    }

    /// <summary>
    /// So trận có thân giải phẫu với bản JS: cơ thể đi, ngã, leo, đấm, đá, bốc đất ném nhau giữa lưới pixel đang đổ vỡ, hai nút chuột chia
    /// cho tay thật và phép; và những trận có vũ khí nằm trên sân để nhặt, vung, ném, rút. Trận dựng lại từ đầu; sau từng khung mọi ô
    /// lưới, võ sĩ, vi điểm ảnh của thân và của vũ khí, và trí nhớ của trọng tài phải giống hệt.
    /// </summary>
    public class EmbodyGoldenTests
    {
        static readonly string[] Keys = { "viem", "lam", "thach", "phong", "diep", "bia" };
        static BossCatalog _bosses;
        static EmbodyDef _def;
        static WeaponCatalog _weapons;

        public static IEnumerable<string> Names()
        {
            if (!Directory.Exists(TestKit.GoldenFolder)) yield break;
            foreach (string kind in new[] { "embody-*.trace.gz", "wield-*.trace.gz" })
            {
                string[] files = Directory.GetFiles(TestKit.GoldenFolder, kind);
                Array.Sort(files, StringComparer.Ordinal);
                foreach (string f in files) yield return Path.GetFileName(f).Replace(".trace.gz", "");
            }
        }

        public static EmbodyTrace Read(string name)
        {
            using (FileStream s = File.OpenRead(Path.Combine(TestKit.GoldenFolder, name + ".trace.gz"))) return new EmbodyTrace(s);
        }

        // ---------------------------------------------------------------- dựng trận
        public static GoldenReplay NewReplay(EmbodyTrace t)
        {
            _bosses = _bosses ?? TestKit.LoadFrozenBosses();
            _def = _def ?? TestKit.LoadFrozenEmbody(_bosses.Model);
            _weapons = _weapons ?? TestKit.LoadFrozenWeapons(_bosses.Model);
            var modules = new List<IEngineModule> { new BossModule(_bosses), new BossFightModule(), new EmbodyModule(_def) };
            if (t.Armed) modules.Add(new WieldModule(_weapons));
            Engine e = BattleEngine.Create(_bosses.Model, modules.ToArray());
            e.World.Resource<MatterWorld>().Random.State = t.Seed;
            e.World.Resource<MatterWorld>().Fx.Enabled = false;
            var match = e.World.Resource<Match>();
            var actors = e.World.Resource<ActorWorld>();
            var embody = e.World.Resource<EmbodyWorld>();
            embody.Mode = AttachMode.Manual;
            match.Setup.Player = Keys[t.Fighters[0].Character];
            if (t.Boss != "")
            {
                match.Setup.Mode = MatchMode.Boss;
                match.Setup.Boss = t.Boss;
                match.Start();
            }
            else
            {
                match.Setup.Mode = MatchMode.Sandbox;
                match.Setup.Scene = t.Map;
                match.Start();
                foreach (EmbodyTrace.Fighter f in t.Fighters) Place(match, actors, f);
                Entity first = actors.Characters[0];
                if (actors.Characters.Count > 1) actors.Brains.Get(first).Opponent = actors.Characters[1];
                for (int k = 0; k < t.Fighters.Length; k++)
                    if (t.Fighters[k].Bot) actors.PickTarget(actors.Characters[k]);
            }
            match.Setup.Mode = MatchMode.Sandbox;                       // vết không có luật thắng thua
            for (int k = 0; k < t.Fighters.Length; k++)
            {
                actors.Vitals.Get(actors.Characters[k]).Immortal = t.Fighters[k].Immortal;
                if (t.Fighters[k].HasBody) embody.Attach(actors.Characters[k]);
            }
            if (t.Fighters[0].Human) embody.Controls.Add(actors.Characters[0], default);
            var replay = new GoldenReplay(e);
            replay.Extra.Add(("bodies", w => embody.Anatomy.Sync(new StateSync(w))));
            replay.Extra.Add(("embody", w => Write(w, e, embody)));
            if (t.Armed)
                foreach (IStateSection s in e.Sections)
                    if (s.Name == "weapons" || s.Name == "wield") replay.Extra.Add((s.Name == "wield" ? "carry" : s.Name, s.Write));
            if (t.Boss != "")
            {
                var bosses = e.World.Resource<BossWorld>();
                Entity boss = bosses.Bosses[0];
                replay.Extra.Add(("boss", w => BossGoldenTests.Write(w, e, bosses.Of(boss))));
            }
            return replay;
        }

        static void Place(Match match, ActorWorld actors, in EmbodyTrace.Fighter f)
        {
            CharacterDef def = actors.Model.Character(Keys[f.Character]);
            if (f.Human) match.PlacePlayer(f.X);
            else if (f.Bot) match.Bot(def, f.X, f.Face, f.Team, f.Slot, "BOT", 0xffffff);
            else match.StandOnGround(actors.Spawn(def, f.X, f.Face, f.Team, f.Slot, immortal: f.Immortal));
        }

        static readonly byte[] Pours = { Mat.Gravel, Mat.Dirt, Mat.Mud, Mat.Wood, Mat.Stone, Mat.Iron };
        static readonly Element[] Blows = { Element.Neutral, Element.Earth, Element.Water, Element.Fire, Element.Wind };

        /// <summary>Một người ném một vũ khí vào người chơi.</summary>
        static void Hurl(ActorWorld a, WieldWorld arms, Entity by, double value)
        {
            Body me = a.Bodies.Get(a.Characters[0]);
            Body from = a.Bodies.Get(by);
            int whole = DMath.Floor(value);
            int dir = me.Cx >= from.Cx ? 1 : -1;
            double off = value - whole;
            double speed = whole % 1000;
            double x = from.X + from.W / 2 + dir * 8;
            double y = from.Y + 5;
            double ang = DMath.Atan2(me.Y + me.H / 2 - y, me.X + me.W / 2 - x) + (off - .5) * .5;
            Weapon w = arms.Weapons.Forge(arms.Weapons.Catalog.Recipes[whole / 1000], x, y, ang);
            arms.Weapons.Throw(w, DMath.Cos(ang) * speed, DMath.Sin(ang) * speed, (off - .5) * 18, by);
        }

        /// <summary>Cùng thứ tự với OPS trong tools/golden-recorder/record-embody.js.</summary>
        static void Apply(Engine engine, ActorWorld a, in EmbodyTrace.Op o)
        {
            if (o.Kind == 6 || o.Kind > 7)                              // các việc này không của riêng ai: Fighter là số thứ tự công thức
            {
                var arms = engine.World.Resource<WieldWorld>();
                WeaponRecipe recipe = arms.Weapons.Catalog.Recipes[o.Fighter];
                Body by = a.Bodies.Get(a.Characters[0]);
                double x = by.X + by.W / 2 + o.Value;
                if (o.Kind == 6) arms.LayAt(recipe, o.Value);
                else if (o.Kind == 8) arms.Weapons.Forge(recipe, x, by.Y - 8);
                else if (o.Kind == 10)
                {
                    double down = Math.PI / 2 + o.Value * .04;
                    Weapon w = arms.Weapons.Forge(recipe, x, by.Y + 2, down);
                    arms.Weapons.Throw(w, DMath.Cos(down) * 210, DMath.Sin(down) * 210, 0, a.Characters[0]);
                }
                else arms.Weapons.ForgeFromWorld(recipe.Plan, recipe.Slots, x, by.Y + by.H, 14, out _);
                return;
            }
            Entity e = a.Characters[o.Fighter];
            if (o.Kind == 7)
            {
                Hurl(a, engine.World.Resource<WieldWorld>(), e, o.Value);
                return;
            }
            if (o.Kind == 0) a.Hit(e, new Blow(9, Blows[(int)Math.Abs(o.Value) % 10], o.Value < 0 ? -160 : 160, -70, .25));
            else if (o.Kind == 1) a.Bodies.Get(e).X += o.Value;
            else if (o.Kind == 2) a.Apply(e, Status.Entangled, o.Value);
            else if (o.Kind == 3) a.Vitals.Get(e).Hp = a.Vitals.Get(e).MaxHp * o.Value;
            else if (o.Kind == 5)
            {
                Body at = a.Bodies.Get(e);
                a.Effects.Place(at.Cx, at.Y + at.H - 2, Pours[(int)o.Value], 90, 9, default);
            }
            else
            {
                Body me = a.Bodies.Get(a.Characters[0]);
                ref Body b = ref a.Bodies.Get(e);
                b.X = me.X + me.W / 2 + o.Value - b.W / 2;
                b.Y = me.Y + me.H - b.H - 1;
                b.Vx = b.Vy = 0;
            }
        }

        static void Feed(Engine e, EmbodyTrace.Frame f)
        {
            var actors = e.World.Resource<ActorWorld>();
            var elements = e.World.Resource<ElementsWorld>();
            foreach (EmbodyTrace.Op o in f.Ops) Apply(e, actors, o);
            if (f.Moves < 0) return;
            Entity me = actors.Characters[0];
            ref PlayerInput i = ref elements.Inputs.Get(me);
            i.Left = (f.Moves & 1) != 0;
            i.Right = (f.Moves & 2) != 0;
            i.Jump = (f.Moves & 4) != 0;
            i.Up = (f.Moves & 8) != 0;
            i.Melee = (f.Moves & 16) != 0;
            i.Mobility = (f.Moves & 32) != 0;
            i.SwapTo = -1;
            i.FastMana = true;
            e.World.Resource<EmbodyWorld>().Controls.Get(me) = f.Controls;
        }

        // ---------------------------------------------------------------- phần trạng thái của cầu nối
        static void Write(StateWriter w, Engine e, EmbodyWorld m)
        {
            foreach (byte mat in new[] { Mat.Gravel, Mat.Dirt, Mat.Mud })
                w.I32(m.HeldCells(mat), "held." + m.Def.Model.Materials.Defs[mat].Key);
            ComponentPool<Character> all = m.Actors.Characters;
            for (int n = 0; n < all.Count; n++)
            {
                w.Enter("fighter" + n);
                bool has = m.Embodied.Has(all[n]);
                w.Bool(has, "body");
                if (has)
                {
                    Embodied b = m.Embodied.Get(all[n]);
                    w.F64(b.X, "_bx");
                    w.F64(b.Y, "_by");
                    w.F64(b.Vx, "_bvx");
                    w.F64(b.Vy, "_bvy");
                    w.F64(b.HandWait.Front, "hand:front");
                    w.F64(b.HandWait.Back, "hand:back");
                    w.F64(b.FootWait.Front, "foot:front");
                    w.F64(b.FootWait.Back, "foot:back");
                    At(w, b.Casting.Front, "cast.front");
                    At(w, b.Casting.Back, "cast.back");
                }
                w.Leave();
            }
            HandShare s = m.Shares.Count > 0 ? m.Shares.Get(m.Shares[0]) : new HandShare { Radius = 11 };
            w.Bool(s.On, "on");
            w.I32((int)s.Mode, "mode");
            foreach (Side side in Sides.All)
            {
                string label = side == Side.Front ? "lmb" : "rmb";
                w.I32((int)s.Hands[side].Claim.Owner, label + ".owner");
                w.I32((int)s.Hands[side].Claim.Reason, label + ".reason");
                w.F64(s.Hands[side].CastLeft, label + ".castT");
            }
            At(w, s.HeldCursor, "holdCur");
            At(w, s.LastCursor, "lastCur");
            w.F64(s.Radius, "radius");
        }

        static void At(StateWriter w, Point? p, string label)
        {
            w.Bool(p != null, label);
            if (p == null) return;
            w.F64(p.Value.X, label + ".x");
            w.F64(p.Value.Y, label + ".y");
        }

        // ---------------------------------------------------------------- phát lại
        /// <summary>Khung lệch đầu tiên (−1 = lệch ngay lúc dựng, −2 = khớp hết) và tên những phần lệch.</summary>
        public static int Run(EmbodyTrace t, GoldenReplay replay, List<string> bad)
        {
            replay.Compare(t.StartHash, bad);
            if (bad.Count > 0) return -1;
            for (int f = 0; f < t.Frames.Length; f++)
            {
                Feed(replay.Engine, t.Frames[f]);
                replay.Engine.Tick();
                replay.Engine.World.ClearEvents();
                replay.Compare(t.Frames[f].Hash, bad);
                if (bad.Count > 0) return f;
            }
            return -2;
        }

        [TestCaseSource(nameof(Names)), Category("Golden")]
        public void Replay_MatchesJavaScript(string name)
        {
            EmbodyTrace t = Read(name);
            var bad = new List<string>();
            int at = Run(t, NewReplay(t), bad);
            Assert.IsTrue(at == -2, name + " lệch ở khung " + at + "/" + t.Frames.Length + ": " + string.Join(" ", bad));
        }
    }
}
