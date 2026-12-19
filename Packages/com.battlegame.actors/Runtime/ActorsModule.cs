using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;
using Battle.State;

namespace Battle.Actors
{
    /// <summary>
    /// MODULE NHÂN VẬT — võ sĩ: chỉ số, phe, trạng thái, sát thương, vận động, giáp đá, nhắm mục tiêu.
    /// Cài cổng thân thể cho module Vật chất. Không biết gì về bàn tay hay chiêu của từng hệ.
    /// </summary>
    public sealed class ActorsModule : IEngineModule
    {
        public string Name => "actors";
        public IReadOnlyList<string> Requires { get; } = new[] { "matter" };

        public void Install(ModuleContext ctx)
        {
            var m = ctx.Resource<MatterWorld>();
            ActorWorld a = ctx.Provide(new ActorWorld(ctx.World, m, ctx.Resource<GameModel>()));
            ctx.Provide(a.Bout);
            ctx.Provide(a.Ports);
            m.Ports.Body = new FighterBodyPort(a);

            IEntityStage regen = a.Steps.Recover = new RegenStage(a);
            IEntityStage status = a.Steps.Status = new StatusStage(a);
            var collide = new CollideStage(a);
            a.Steps.Collide = collide;
            IEntityStage ground = a.Steps.Ground = new GroundStage(a);
            EntityPipeline<Character> pipeline = ctx.Provide(new EntityPipeline<Character>(ctx.World))
                .Add(ActorOrder.Alive, new AliveStage(a))
                .Add(ActorOrder.Driver, new DriverStage(a))
                .Add(ActorOrder.Target, new TargetStage(a))
                .Add(ActorOrder.Regen, regen)
                .Add(ActorOrder.Status, status)
                .Add(ActorOrder.Intent + 5, new RestStage(a))
                .Add(ActorOrder.DrivenMove, new DrivenMoveStage(a, collide, ground))
                .Add(ActorOrder.Walk, new WalkStage(a))
                .Add(ActorOrder.Collide, collide)
                .Add(ActorOrder.Ground, ground);
            ctx.AddSystem(Phase.Actor, pipeline);
            ctx.AddState(StateOrder.Actors, new ActorsSection(a, ctx.Resource<StateRefs>(), ctx.World));
        }
    }

    /// <summary>Trả lời các câu hỏi của module Vật chất về thân thể.</summary>
    sealed class FighterBodyPort : IBodyPort
    {
        readonly ActorWorld _a;
        public FighterBodyPort(ActorWorld a) { _a = a; }
        public bool IsAlive(Entity body) => _a.IsAlive(body);
        public bool IsHostile(Entity owner, Entity body) => _a.IsEnemy(owner, body);
        public bool Hit(Entity body, in Blow blow) => _a.Hit(body, blow);
        public void Chip(Entity body, double damage, Element element) => _a.Chip(body, damage, element, true);
        public void Ignite(Entity body, double seconds) => _a.Apply(body, Status.Burning, seconds);
        public void GrainHit(in Grain grain, Entity body) => _a.GrainHit(grain, body);
        public double WindFactor(Entity body) => _a.Characters.Get(body).Def.Knock;
        public bool CombatOn => _a.Bout.Fighting;
    }

    sealed class ActorsSection : IStateSection
    {
        readonly ActorWorld _a;
        readonly StateRefs _refs;
        readonly World _w;
        readonly List<int> _opponents = new List<int>();

        public ActorsSection(ActorWorld a, StateRefs refs, World w)
        {
            _a = a;
            _refs = refs;
            _w = w;
        }

        public string Name => "actors";

        public void Write(StateWriter w)
        {
            ComponentPool<Character> all = _a.Characters;
            w.I32(all.Count, "#");
            for (int n = 0; n < all.Count; n++)
            {
                Entity e = all[n];
                ref Body b = ref _a.Bodies.Get(e);
                ref Allegiance s = ref _a.Sides.Get(e);
                ref Vitals v = ref _a.Vitals.Get(e);
                ref Energy y = ref _a.Energies.Get(e);
                ref Motor m = ref _a.Motors.Get(e);
                ref Brain r = ref _a.Brains.Get(e);
                ref StatusSet st = ref _a.Statuses.Get(e);
                w.Enter("actor" + n);
                w.U8(all.Get(e).Def.Index, "char");
                w.I32(s.Team, "team");
                w.I32(s.Slot, "slot");
                w.Bool(r.IsBot, "bot");
                w.Bool(v.Immortal, "dummy");
                w.F64(b.X, "x");
                w.F64(b.Y, "y");
                w.F64(b.W, "w");
                w.F64(b.H, "h");
                w.F64(b.Vx, "vx");
                w.F64(b.Vy, "vy");
                w.I32(m.Face, "face");
                w.Bool(b.Ground, "ground");
                w.I32(m.Jumps, "jumps");
                w.Bool(b.Propping, "propping");
                w.I32(b.PropX, "propX");
                w.I32(b.PropY, "propY");
                w.F64(v.Hp, "hp");
                w.F64(v.MaxHp, "maxHp");
                w.F64(y.Mana, "mana");
                w.F64(y.MaxMana, "maxMana");
                w.F64(v.Taken, "taken");
                w.F64(v.Invulnerable, "invul");
                w.F64(m.Stun, "stun");
                w.F64(m.WallCooldown, "wallCd");
                w.F64(m.GroundMove, "envMove");
                w.F64(m.GroundJump, "envJump");
                w.Bool(m.OnVine, "onVine");
                w.I32(_refs.Body(r.Opponent), "opponent");
                w.F64(y.Reserve, "reserve");
                w.I32(st.Count, "status#");
                for (int k = 0; k < st.Count; k++)
                {
                    w.U8((int)st.IdAt(k), "status");
                    w.F64(st.SecondsAt(k), "sec");
                }
                bool armor = _a.Armors.Has(e);
                w.Bool(armor, "armor");
                if (armor)
                {
                    ref StoneArmor a = ref _a.Armors.Get(e);
                    w.I32(a.Count, "armor#");
                    for (int k = 0; k < a.Count; k++) w.U8(a.Heats[k], "armor.h");
                    w.I32(a.Tier, "tier");
                    w.F64(a.RamTime, "ramT");
                    w.Bool(a.DiveSlam, "diveSlam");
                    _refs.Write(w, a.RamHit, "ramHit");
                }
                w.Leave();
            }
        }

        public void Read(StateReader r)
        {
            int count = r.I32();
            _opponents.Clear();
            var ram = new List<(Entity, int[])>();
            for (int n = 0; n < count; n++)
            {
                CharacterDef def = _a.Model.Characters[r.U8()];
                int team = r.I32(), slot = r.I32();
                bool bot = r.Bool(), immortal = r.Bool();
                Entity e = _a.Spawn(def, 0, 1, team, slot, bot, immortal);
                ref Body b = ref _a.Bodies.Get(e);
                ref Vitals v = ref _a.Vitals.Get(e);
                ref Energy y = ref _a.Energies.Get(e);
                ref Motor m = ref _a.Motors.Get(e);
                ref StatusSet st = ref _a.Statuses.Get(e);
                b.X = r.F64();
                b.Y = r.F64();
                b.W = r.F64();
                b.H = r.F64();
                b.Vx = r.F64();
                b.Vy = r.F64();
                m.Face = r.I32();
                b.Ground = r.Bool();
                m.Jumps = r.I32();
                b.Propping = r.Bool();
                b.PropX = r.I32();
                b.PropY = r.I32();
                v.Hp = r.F64();
                v.MaxHp = r.F64();
                y.Mana = r.F64();
                y.MaxMana = r.F64();
                v.Taken = r.F64();
                v.Invulnerable = r.F64();
                m.Stun = r.F64();
                m.WallCooldown = r.F64();
                m.GroundMove = r.F64();
                m.GroundJump = r.F64();
                m.OnVine = r.Bool();
                _opponents.Add(r.I32());
                y.Reserve = r.F64();
                int statuses = r.I32();
                for (int k = 0; k < statuses; k++)
                {
                    var id = (Status)r.U8();
                    st.Set(id, r.F64());
                }
                if (_a.Armors.Has(e)) _a.Armors.Remove(e);
                if (r.Bool())
                {
                    var a = new StoneArmor { Heats = new byte[StoneArmor.Max], Count = r.I32() };
                    for (int k = 0; k < a.Count; k++) a.Heats[k] = r.U8();
                    a.Tier = r.I32();
                    a.RamTime = r.F64();
                    a.DiveSlam = r.Bool();
                    var hit = new int[r.I32()];
                    for (int k = 0; k < hit.Length; k++) hit[k] = r.I32();
                    _a.Armors.Add(e, a);
                    ram.Add((e, hit));
                }
            }
            // tham chiếu tới nhân vật khác: chỉ nối được khi mọi người đã có mặt
            for (int n = 0; n < count; n++) _a.Brains.Get(_a.Characters[n]).Opponent = _refs.Body(_opponents[n]);
            foreach ((Entity e, int[] hit) in ram)
                foreach (int h in hit) _a.Armors.Get(e).RamHit.Add(_refs.Body(h));
        }
    }
}
