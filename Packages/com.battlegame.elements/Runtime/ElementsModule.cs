using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;
using Battle.State;

namespace Battle.Elements
{
    /// <summary>
    /// MODULE NGUYÊN TỐ — bàn tay, năm kit, đạn, giành giật khối, bot. Cài cổng hạt được lái và cổng khối rắn cho module Vật
    /// chất, cổng bàn tay cho module Nhân vật. Thêm một hệ: viết lớp kit, thêm mục vào kits.json, đăng ký ở đây.
    /// </summary>
    public sealed class ElementsModule : IEngineModule
    {
        public string Name => "elements";
        public IReadOnlyList<string> Requires { get; } = new[] { "matter", "actors" };

        public void Install(ModuleContext ctx)
        {
            var a = ctx.Resource<ActorWorld>();
            ElementsWorld e = ctx.Provide(new ElementsWorld(ctx.World, a, ctx.Resource<SimClock>(), ctx.Resource<StateRefs>()));
            HandCommands commands = ctx.Provide(new HandCommands());
            ctx.Provide(e.Stats);
            var fire = new FireKit(e);
            var wood = new WoodKit(e);
            e.Vines = wood.Vines;
            e.Register(new EarthKit(e));
            e.Register(new WaterKit(e));
            e.Register(fire);
            e.Register(new WindKit(e));
            e.Register(wood);
            e.Shots.Register(new Fireball(e, fire));
            e.Shots.Register(new WindBlade(e));
            e.Shots.Register(new SeedPod(e, wood));
            foreach (ElementKit k in e.Kits)
                foreach (string unread in k.Def.Unread())
                    throw new ContentException("kits.json ▸ " + k.Element, "không ai đọc tới '" + unread + "' (gõ nhầm tên?)");

            e.Matter.Ports.Grain = new HandGrainPort(e);
            e.Matter.Ports.Chunk = new GripChunkPort(e);
            a.Ports.Hand = new HandPort(e);
            ctx.Resource<EntityPipeline<Character>>().Add(ActorOrder.Intent, new BotWalkStage(e));
            EntityPipeline<Hand> hands = ctx.Provide(new EntityPipeline<Hand>(ctx.World))
                .Add(HandOrder.Fight, new FightingStage(a.Bout))
                .Add(HandOrder.Player, new PlayerStage(e))
                .Add(HandOrder.Bot, new BotStage(e))
                .Add(HandOrder.Aim, new AimStage(e))
                .Add(HandOrder.Keys, new KeysStage(e))
                .Add(HandOrder.Cooldown, new CooldownStage(e))
                .Add(HandOrder.Kit, new KitStage(e));
            ctx.AddSystem(Phase.Command, new CommandSystem(e, commands));
            ctx.AddSystem(Phase.Ability, hands);
            ctx.AddSystem(Phase.Ability, new GripSystem(e), 100);
            ctx.AddSystem(Phase.Projectile, new ShotSystem(e));
            ctx.AddSystem(Phase.Field, new WindShotSystem(e), FieldOrder.OnShots);
            ctx.AddState(StateOrder.Grips, new GripsSection(e));
            ctx.AddState(StateOrder.Hands, new HandsSection(e));
            ctx.AddState(StateOrder.Hands + 1, new PunchesSection(e));
            ctx.AddState(StateOrder.Shots, new ShotsSection(e));
        }
    }

    // ---------------------------------------------------------------- cổng
    sealed class HandGrainPort : IGrainPort
    {
        readonly ElementsWorld _e;
        public HandGrainPort(ElementsWorld e) { _e = e; }
        public bool SteerTarget(ref Grain grain, out double x, out double y) => _e.Hands.SteerTarget(ref grain, out x, out y);
        public void SteerThrough(in Grain grain, int j, byte mat) => _e.Hands.SteerThrough(grain, j, mat);
        public void Moved(ref Grain grain) => _e.Shots.Touch(ref grain);
    }

    sealed class GripChunkPort : IChunkPort
    {
        readonly ElementsWorld _e;
        public GripChunkPort(ElementsWorld e) { _e = e; }
        public void Created(Entity chunk) => _e.Grips.Add(chunk, new ChunkGrip { Grip = _e.Matter.Chunks.Get(chunk).Owner.IsNone ? 0 : 1 });

        public bool IsHolder(Entity chunk, Entity body)
        {
            if (_e.Matter.Chunks.Get(chunk).HeldBy == body) return true;
            ref ChunkGrip g = ref _e.Grips.Get(chunk);
            return g.OrbitBy == body || (g.Tug && g.Challenger == body);
        }

        public void Removed(Entity chunk) => _e.Grip.ReleaseHands(chunk);
    }

    sealed class HandPort : IHandPort
    {
        readonly ElementsWorld _e;
        public HandPort(ElementsWorld e) { _e = e; }
        public void KnockedLoose(Entity actor) => _e.Hands.LetGo(actor, true);
    }

    // ---------------------------------------------------------------- bản chụp
    sealed class PunchesSection : IStateSection
    {
        readonly ElementsWorld _e;
        public PunchesSection(ElementsWorld e) { _e = e; }
        public string Name => "punches";

        public void Write(StateWriter w)
        {
            w.I32(_e.Punches.Count, "#");
            for (int n = 0; n < _e.Punches.Count; n++)
            {
                RecentPunch p = _e.Punches.Get(_e.Punches[n]);
                w.I32(_e.Refs.Body(_e.Punches[n]), "by");
                w.F64(p.X, "x");
                w.F64(p.Y, "y");
                w.F64(p.Left, "left");
            }
        }

        public void Read(StateReader r)
        {
            for (int n = r.I32(); n > 0; n--)
                _e.Punches.Add(_e.Refs.Body(r.I32()), new RecentPunch { X = r.F64(), Y = r.F64(), Left = r.F64() });
        }
    }

    sealed class GripsSection : IStateSection
    {
        readonly ElementsWorld _e;
        public GripsSection(ElementsWorld e) { _e = e; }
        public string Name => "grips";

        public void Write(StateWriter w)
        {
            ComponentPool<Chunk> chunks = _e.Matter.Chunks.Pool;
            for (int n = 0; n < chunks.Count; n++)
            {
                ref ChunkGrip g = ref _e.Grips.Get(chunks[n]);
                w.Enter("grip" + n);
                w.I32(_e.Refs.Body(g.OrbitBy), "orbitBy");
                w.F64(g.Grip, "grip");
                w.Bool(g.Tug, "tug");
                if (g.Tug)
                {
                    w.I32(_e.Refs.Body(g.Holder), "a");
                    w.I32(_e.Refs.Body(g.Challenger), "b");
                    w.F64(g.HolderPull.X, "fa.x");
                    w.F64(g.HolderPull.Y, "fa.y");
                    w.F64(g.HolderPull.Strength, "fa.str");
                    w.F64(g.ChallengerPull.X, "fb.x");
                    w.F64(g.ChallengerPull.Y, "fb.y");
                    w.F64(g.ChallengerPull.Strength, "fb.str");
                    w.F64(g.Balance, "bal");
                    w.F64(g.TugTime, "t");
                }
                w.Bool(g.Caught, "caught");
                if (g.Caught)
                {
                    w.I32(_e.Refs.Body(g.CaughtBy), "by");
                    w.I32(g.CaughtFrame, "f");
                    w.F64(g.CaughtSpeed, "v");
                }
                w.Leave();
            }
        }

        public void Read(StateReader r)
        {
            ComponentPool<Chunk> chunks = _e.Matter.Chunks.Pool;
            for (int n = 0; n < chunks.Count; n++)
            {
                var g = new ChunkGrip { OrbitBy = _e.Refs.Body(r.I32()), Grip = r.F64(), Tug = r.Bool() };
                if (g.Tug)
                {
                    g.Holder = _e.Refs.Body(r.I32());
                    g.Challenger = _e.Refs.Body(r.I32());
                    g.HolderPull = new Pull { X = r.F64(), Y = r.F64(), Strength = r.F64() };
                    g.ChallengerPull = new Pull { X = r.F64(), Y = r.F64(), Strength = r.F64() };
                    g.Balance = r.F64();
                    g.TugTime = r.F64();
                }
                g.Caught = r.Bool();
                if (g.Caught)
                {
                    g.CaughtBy = _e.Refs.Body(r.I32());
                    g.CaughtFrame = r.I32();
                    g.CaughtSpeed = r.F64();
                }
                _e.Grips.Add(chunks[n], g);
            }
        }
    }

    sealed class HandsSection : IStateSection
    {
        readonly ElementsWorld _e;
        public HandsSection(ElementsWorld e) { _e = e; }
        public string Name => "hands";

        public void Write(StateWriter w)
        {
            ComponentPool<Character> all = _e.Actors.Characters;
            for (int n = 0; n < all.Count; n++)
            {
                Entity p = all[n];
                w.Enter("hand" + n);
                bool has = _e.HandPool.Has(p);
                w.Bool(has, "hand");
                if (!has)
                {
                    w.Leave();
                    continue;
                }
                ref Hand h = ref _e.HandPool.Get(p);
                w.F64(h.Cx, "cx");
                w.F64(h.Cy, "cy");
                w.F64(h.Px, "px");
                w.F64(h.Py, "py");
                w.F64(h.Mx, "mx");
                w.F64(h.My, "my");
                w.F64(h.R, "r");
                w.Bool(h.Primary, "lmb");
                w.Bool(h.Secondary, "rmb");
                w.I32(_e.Refs.Chunk(h.Chunk), "chunk");
                w.I32(h.TrailCount, "trail#");
                for (int k = 0; k < h.TrailCount; k++)
                {
                    w.F64(h.Trail[k].X, "trail.x");
                    w.F64(h.Trail[k].Y, "trail.y");
                    w.I32(h.Trail[k].Frame, "trail.f");
                }
                w.I32(h.RibbonCount, "ribbon#");
                for (int k = 0; k < h.RibbonCount; k++)
                {
                    w.F64(h.Ribbon[k].X, "ribbon.x");
                    w.F64(h.Ribbon[k].Y, "ribbon.y");
                }
                w.F64(h.MeleeCooldown, "meleeCd");
                w.F64(h.MobilityCooldown, "shiftCd");
                w.F64(h.TugCooldown, "tugCd");
                bool ai = _e.Minds.Has(p);
                w.Bool(ai, "ai");
                if (ai)
                {
                    ref BotMind a = ref _e.Minds.Get(p);
                    w.U8((int)a.Act, "act");
                    w.F64(a.T, "ai.t");
                    w.F64(a.MaxT, "ai.maxT");
                    w.F64(a.Tx, "ai.tx");
                    w.F64(a.Ty, "ai.ty");
                    w.F64(a.Wait, "ai.wait");
                    w.I32(a.Sub, "ai.sub");
                    w.I32(a.Finish, "ai.fin");
                }
                _e.KitOf(p)?.WriteState(w, p);
                w.Leave();
            }
        }

        public void Read(StateReader r)
        {
            ComponentPool<Character> all = _e.Actors.Characters;
            for (int n = 0; n < all.Count; n++)
            {
                if (!r.Bool()) continue;
                Entity p = all[n];
                var h = new Hand
                {
                    Trail = new TrailPoint[Hand.TrailMax],
                    Ribbon = new TrailPoint[Hand.RibbonMax],
                    Cx = r.F64(),
                    Cy = r.F64(),
                    Px = r.F64(),
                    Py = r.F64(),
                    Mx = r.F64(),
                    My = r.F64(),
                    R = r.F64(),
                    Primary = r.Bool(),
                    Secondary = r.Bool(),
                    Chunk = _e.Refs.Chunk(r.I32())
                };
                h.TrailCount = r.I32();
                for (int k = 0; k < h.TrailCount; k++) h.Trail[k] = new TrailPoint { X = r.F64(), Y = r.F64(), Frame = r.I32() };
                h.RibbonCount = r.I32();
                for (int k = 0; k < h.RibbonCount; k++) h.Ribbon[k] = new TrailPoint { X = r.F64(), Y = r.F64() };
                h.MeleeCooldown = r.F64();
                h.MobilityCooldown = r.F64();
                h.TugCooldown = r.F64();
                _e.HandPool.Add(p, h);
                if (r.Bool())
                    _e.Minds.Add(p, new BotMind
                    {
                        Act = (BotAct)r.U8(),
                        T = r.F64(),
                        MaxT = r.F64(),
                        Tx = r.F64(),
                        Ty = r.F64(),
                        Wait = r.F64(),
                        Sub = r.I32(),
                        Finish = r.I32()
                    });
                ElementKit kit = _e.KitOf(p);
                if (kit != null)
                {
                    kit.Attach(p);
                    kit.ReadState(r, p);
                }
            }
        }
    }

    sealed class ShotsSection : IStateSection
    {
        readonly ElementsWorld _e;
        public ShotsSection(ElementsWorld e) { _e = e; }
        public string Name => "shots";

        public void Write(StateWriter w)
        {
            w.I32(_e.ShotPool.Count, "#");
            for (int n = 0; n < _e.ShotPool.Count; n++)
            {
                ref Shot s = ref _e.ShotPool.Get(_e.ShotPool[n]);
                w.Enter("shot" + n);
                w.U8((int)s.Kind, "kind");
                w.I32(_e.Refs.Body(s.Owner), "owner");
                w.F64(s.X, "x");
                w.F64(s.Y, "y");
                w.F64(s.Vx, "vx");
                w.F64(s.Vy, "vy");
                w.F64(s.R, "r");
                w.F64(s.Life, "life");
                w.F64(s.Age, "t");
                w.I32(s.Dir, "dir");
                w.F64(s.Charge, "charge");
                w.F64(s.Power, "power");
                w.Bool(s.Amplified, "amplified");
                w.Bool(s.Dead, "dead");
                _e.Refs.Write(w, s.Hit, "hit");
                w.Leave();
            }
        }

        public void Read(StateReader r)
        {
            int count = r.I32();
            for (int n = 0; n < count; n++)
            {
                var s = new Shot
                {
                    Kind = (ShotKind)r.U8(),
                    Owner = _e.Refs.Body(r.I32()),
                    X = r.F64(),
                    Y = r.F64(),
                    Vx = r.F64(),
                    Vy = r.F64(),
                    R = r.F64(),
                    Life = r.F64(),
                    Age = r.F64(),
                    Dir = r.I32(),
                    Charge = r.F64(),
                    Power = r.F64(),
                    Amplified = r.Bool(),
                    Dead = r.Bool()
                };
                _e.Refs.Read(r, ref s.Hit);
                _e.ShotPool.Add(_e.World.Create(), s);
            }
        }
    }
}
