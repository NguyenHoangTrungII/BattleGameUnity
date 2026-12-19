using System;
using System.Collections.Generic;
using System.IO;
using Battle.Actors;
using Battle.Bosses;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using Battle.State;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>
    /// So boss với bản JS. Khác các vết kia ở chỗ trận được dựng LẠI TỪ ĐẦU bằng chế độ Đánh boss của bản C# (cùng hạt giống), rồi phải
    /// giống hệt bản JS sau từng khung: lưới, nhân vật, khối, hạt, và thế, đòn, chân, tay của boss.
    /// </summary>
    public class BossGoldenTests
    {
        static BossCatalog _bosses;

        public static IEnumerable<string> Names()
        {
            if (!Directory.Exists(TestKit.GoldenFolder)) yield break;
            string[] files = Directory.GetFiles(TestKit.GoldenFolder, "boss-*.trace.gz");
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string f in files) yield return Path.GetFileName(f).Replace(".trace.gz", "");
        }

        public static GoldenReplay NewReplay(GoldenTrace t)
        {
            Engine e = TestKit.NewBossGame(t.Boss.Seed, _bosses = _bosses ?? TestKit.LoadFrozenBosses());
            e.World.Resource<MatterWorld>().Fx.Enabled = false;
            var match = e.World.Resource<Match>();
            var bosses = e.World.Resource<BossWorld>();
            match.Setup.Mode = MatchMode.Boss;
            match.Setup.Boss = t.Boss.Boss;
            match.Setup.Difficulty = t.Boss.Difficulty;
            match.Setup.Player = t.Boss.Hero;
            match.Setup.PilotBoss = t.Boss.Bot;
            match.Start();
            match.Setup.Mode = MatchMode.Sandbox;                       // vết không có luật thắng thua: ai gục thì trận vẫn chạy tiếp
            Entity hero = e.World.Resource<StateRefs>().Body(1);
            Entity boss = bosses.Bosses[0];
            e.World.Resource<ActorWorld>().Vitals.Get(hero).Immortal = t.Boss.Immortal;
            if (t.Boss.Bot && !t.Boss.Pilot) bosses.SetPilot(boss, false);
            var replay = new GoldenReplay(e) { Input = f => Feed(e, bosses, boss, f) };
            replay.Extra.Add(("boss", w => Write(w, e, bosses.Of(boss))));
            return replay;
        }

        static void Feed(Engine e, BossWorld bosses, Entity boss, GoldenTrace.Frame f)
        {
            GoldenTests.Feed(e, f);
            foreach (GoldenTrace.BossOp o in f.Ops)
                switch (o.Op)
                {
                    case 0:
                        ref Vitals v = ref e.World.Resource<ActorWorld>().Vitals.Get(boss);
                        v.Hp = v.MaxHp * o.Value;
                        break;
                    case 1: bosses.CutLeg(boss); break;
                    case 2: bosses.CutToDrop(boss); break;
                    case 3: bosses.RegrowAll(boss); break;
                    case 4: bosses.Trigger(boss, bosses.Of(boss).Def.Moves[(int)o.Value]); break;
                    case 5: Pour(e, boss, Pourable[(int)o.Value]); break;
                    case 6: Pull(e, boss, o.Value); break;
                    case 7: Block(e, boss, o.Value); break;
                    case 8: e.World.Resource<ActorWorld>().Hit(boss, new Blow(16, Blows[(int)o.Value], 150, -60, .3)); break;
                    case 9: Feed((ToadMemory)bosses.Of(boss).Own, (int)o.Value / 1000, o.Value % 1000); break;
                    case 10: HeatHeld(e, boss, (byte)o.Value); break;
                    case 11: Burn(e, boss, o.Value); break;
                    case 12: HeatLegs(e, boss, bosses.Of(boss), o.Value != 0); break;
                    default: e.World.Resource<ActorWorld>().Apply(e.World.Resource<StateRefs>().Body(1), Status.Burning, o.Value); break;
                }
            if (f.Pilot == null) return;
            ref BossPilot p = ref bosses.Pilots.Get(boss);
            p.DirX = f.Pilot.DirX;
            p.DirY = f.Pilot.DirY;
            p.AimX = f.Pilot.AimX;
            p.AimY = f.Pilot.AimY;
            p.Radius = f.Pilot.Radius;
            p.Primary = (f.Pilot.Buttons & 1) != 0;
            p.Secondary = (f.Pilot.Buttons & 2) != 0;
            p.Melee = (f.Pilot.Buttons & 4) != 0;
            p.Mobility = (f.Pilot.Buttons & 8) != 0;
            p.Cancel = (f.Pilot.Buttons & 16) != 0;
        }

        static readonly byte[] Pourable = { Mat.Water, Mat.Lava, Mat.Fire, Mat.Gravel };

        /// <summary>Đổ một thứ vào khối boss đang giữ; không giữ gì thì vào giữa thân.</summary>
        static void Pour(Engine e, Entity boss, byte mat)
        {
            var m = e.World.Resource<MatterWorld>();
            var held = new List<Entity>();
            for (int k = 0; k < m.Chunks.Pool.Count; k++)
                if (m.Chunks.Alive(m.Chunks.Pool[k]) && m.Chunks.Get(m.Chunks.Pool[k]).HeldBy == boss) held.Add(m.Chunks.Pool[k]);
            Body b = e.World.Resource<ActorWorld>().Bodies.Get(boss);
            double x = b.Cx, y = b.Cy;
            if (held.Count > 0)
            {
                Chunk c = m.Chunks.Get(held[e.World.Resource<SimClock>().Frame % held.Count]);
                x = c.Cx;
                y = c.Cy;
            }
            e.World.Resource<ActorWorld>().Effects.Place(x, y, mat, 70, 12, new LifeRange(60, 90));
        }

        static readonly Element[] Blows = { Element.Earth, Element.Wind, Element.Water, Element.Fire, Element.Neutral };

        /// <summary>Đá hiện ra ngay trước mặt boss theo chiều nó đang chạy, cách tâm <paramref name="ahead"/> ô.</summary>
        static void Block(Engine e, Entity boss, double ahead) =>
            Place(e, boss, e.World.Resource<ActorWorld>().Bodies.Get(boss).Vx >= 0 ? ahead : -ahead, 0, Mat.Stone, 400, default);

        static void Place(Engine e, Entity boss, double dx, double dy, byte mat, int count, LifeRange life)
        {
            Body b = e.World.Resource<ActorWorld>().Bodies.Get(boss);
            e.World.Resource<ActorWorld>().Effects.Place(b.Cx + dx, b.Cy + dy, mat, count, 13, life);
        }

        /// <summary>Đặt sẵn lượng nước, lửa hay đá trong bụng Cóc.</summary>
        static void Feed(ToadMemory belly, int kind, double amount)
        {
            if (kind == 0) belly.Water = amount;
            else if (kind == 1) belly.Fire = amount;
            else belly.Stone = amount;
        }

        /// <summary>Lửa bám vào sườn boss, cách tâm <paramref name="dx"/> ô.</summary>
        static void Burn(Engine e, Entity boss, double dx)
        {
            Body b = e.World.Resource<ActorWorld>().Bodies.Get(boss);
            e.World.Resource<ActorWorld>().Effects.Heat(b.Cx + dx, b.Cy + 37, 13, 230);
            Place(e, boss, dx, 37, Mat.Fire, 120, new LifeRange(60, 90));
        }

        /// <summary>Nung gối của chân đầu tiên còn sống, hoặc gốc các chân quanh Lõi.</summary>
        static void HeatLegs(Engine e, Entity boss, BossState b, bool roots)
        {
            Effects fx = e.World.Resource<ActorWorld>().Effects;
            if (roots)
            {
                Body p = e.World.Resource<ActorWorld>().Bodies.Get(boss);
                fx.Heat(p.Cx, p.Cy, 16, 130);
                return;
            }
            foreach (Leg l in b.Legs)
            {
                if (!l.Alive) continue;
                fx.Heat(l.KneeX, l.KneeY, 9, 130);
                fx.Place(l.KneeX, l.KneeY, Mat.Fire, 60, 9, new LifeRange(60, 90));
                return;
            }
        }

        static void HeatHeld(Engine e, Entity boss, byte heat)
        {
            ChunkOps chunks = e.World.Resource<MatterWorld>().Chunks;
            for (int k = 0; k < chunks.Pool.Count; k++)
            {
                ref Chunk c = ref chunks.Pool.Get(chunks.Pool[k]);
                if (c.Dead || c.HeldBy != boss) continue;
                c.Hot = heat;
                for (int q = 0; q < c.N; q++) c.Heats[q] = heat;
            }
        }

        /// <summary>Đặt người chơi sát boss, lệch ngang <paramref name="dx"/> tính từ tâm boss.</summary>
        static void Pull(Engine e, Entity boss, double dx)
        {
            var a = e.World.Resource<ActorWorld>();
            Body b = a.Bodies.Get(boss);
            Entity hero = e.World.Resource<StateRefs>().Body(1);
            ref Body p = ref a.Bodies.Get(hero);
            p.X = Math.Max(8, Math.Min(GridSpec.GW - 8 - p.W, b.X + b.W / 2 + dx - p.W / 2));
            p.Y = Math.Max(8, b.Y + b.H / 2 - p.H / 2);
            p.Vx = p.Vy = 0;
        }

        /// <summary>Cùng thứ tự với sections.boss trong tools/golden-recorder/state.js.</summary>
        internal static void Write(StateWriter w, Engine e, BossState b)
        {
            var refs = e.World.Resource<StateRefs>();
            w.Bool(true, "boss");
            w.Bool(b.Suspended, "suspended");
            w.F64(b.Stagger, "stagger");
            w.F64(b.Threat, "threat");
            w.F64(b.Lift, "lift");
            w.F64(b.LandImmune, "landImmune");
            w.F64(b.Cooldown, "cd");
            w.F64(b.GoalX, "goalX");
            w.F64(b.GoalY, "goalY");
            w.I32(b.Phase, "phase");
            w.Str(b.Tell);
            w.Bool(b.Move != null, "move");
            if (b.Move != null)
            {
                w.I32(b.Move.Def.Index, "move.id");
                w.I32(b.Move.Sub, "move.sub");
                w.F64(b.Move.T, "move.t");
                w.F64(b.Move.X, "move.x");
                w.F64(b.Move.Y, "move.y");
                w.F64(b.Move.Ring, "move.ring");
                w.I32(b.Move.Button, "move.btn");
            }
            w.I32(refs.Body(b.Foe), "foe");
            w.F64(b.FoeX, "fx");
            w.F64(b.FoeY, "fy");
            w.F64(b.HandX, "ax");
            w.F64(b.HandY, "ay");
            w.F64(b.Cx, "cx");
            w.F64(b.Cy, "cy");
            w.F64(b.FoeDistance, "foeDist");
            w.F64(b.Tempo, "tempo");
            w.F64(b.HandR, "handR");
            for (int k = 0; k < b.Legs.Length; k++)
            {
                Leg l = b.Legs[k];
                w.Enter("legs" + k);
                w.Bool(l.Alive, "alive");
                w.Bool(l.Fertile, "fertile");
                w.F64(l.FootX, "footX");
                w.F64(l.FootY, "footY");
                w.F64(l.StartX, "startX");
                w.F64(l.StartY, "startY");
                w.F64(l.KneeX, "kneeX");
                w.F64(l.KneeY, "kneeY");
                w.F64(l.RegrowTime, "regrowT");
                w.F64(l.HoldTime, "rootHoldT");
                w.F64(l.StretchTime, "stretchT");
                Limb(w, l);
                w.Leave();
            }
            for (int k = 0; k < b.Arms.Length; k++)
            {
                Arm a = b.Arms[k];
                w.Enter("arms" + k);
                w.Bool(a.Active, "active");
                w.F64(a.RootX, "rootX");
                w.F64(a.RootY, "rootY");
                w.I32(refs.Chunk(a.Chunk), "chunk");
                w.I32(refs.Body(a.Bound), "bound");
                Limb(w, a);
                w.Leave();
            }
        }

        static void Limb(StateWriter w, Limb v)
        {
            w.F64(v.TipX, "tipX");
            w.F64(v.TipY, "tipY");
            w.F64(v.Heat, "heat");
            w.F64(v.Width, "width");
            w.I32(v.Cells.Count, "cells#");
            foreach (int i in v.Cells) w.I32(i, "cell");
        }

        [TestCaseSource(nameof(Names)), Category("Golden")]
        public void Replay_MatchesJavaScript(string name)
        {
            GoldenTrace t = GoldenTests.Read(name);
            GoldenReplay replay = NewReplay(t);
            var start = new List<string>();
            replay.Compare(t.Boss.StartHash, start);
            Assert.IsTrue(start.Count == 0, name + ": trận dựng ra đã khác bản JS: " + string.Join(" ", start));
            GoldenReplay.Result r = replay.Run(t);
            Assert.IsTrue(r.Ok, name + " lệch ở khung " + r.FailFrame + "/" + r.Frames + ": " + string.Join(" ", r.Bad));
        }
    }
}
