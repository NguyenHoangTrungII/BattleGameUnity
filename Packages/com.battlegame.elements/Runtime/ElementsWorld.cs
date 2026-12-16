using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;

namespace Battle.Elements
{
    /// <summary>Đếm số lần dùng từng nút của từng hệ (cân bằng, kiểm thử).</summary>
    public sealed class KitStats
    {
        public enum Control { Primary, Secondary, Melee, Mobility }
        public readonly int[,] Uses = new int[7, 4];
        internal void Count(Element e, Control c) => Uses[(int)e, (int)c]++;
    }

    /// <summary>CỬA VÀO của module Nguyên tố: bàn tay, khối đang bay, đạn, bot và các kit.</summary>
    public sealed class ElementsWorld
    {
        public readonly World World;
        public readonly ActorWorld Actors;
        public readonly MatterWorld Matter;
        public readonly GameModel Model;
        public readonly SimClock Clock;
        public readonly KitStats Stats = new KitStats();
        public readonly StateRefs Refs;
        public readonly ComponentPool<Hand> HandPool;
        public readonly ComponentPool<PlayerInput> Inputs;
        public readonly ComponentPool<BotMind> Minds;
        public readonly ComponentPool<ChunkGrip> Grips;
        public readonly ComponentPool<Shot> ShotPool;
        public readonly ComponentPool<RecentPunch> Punches;
        public readonly HandOps Hands;
        public readonly GripOps Grip;
        public readonly ShotOps Shots;
        public readonly BotOps Bots;
        /// <summary>Cơ chế dây leo của hệ Mộc; boss dùng lại để mọc chi.</summary>
        public VineOps Vines { get; internal set; }
        readonly ElementKit[] _kits = new ElementKit[7];
        readonly List<ElementKit> _all = new List<ElementKit>();

        internal ElementsWorld(World w, ActorWorld a, SimClock clock, StateRefs refs)
        {
            Refs = refs;
            World = w;
            Actors = a;
            Matter = a.Matter;
            Model = a.Model;
            Clock = clock;
            HandPool = w.Pool<Hand>();
            Inputs = w.Pool<PlayerInput>();
            Minds = w.Pool<BotMind>();
            Grips = w.Pool<ChunkGrip>();
            ShotPool = w.Pool<Shot>();
            Punches = w.Pool<RecentPunch>();
            Hands = new HandOps(this);
            Grip = new GripOps(this);
            Shots = new ShotOps(this);
            Bots = new BotOps(this);
        }

        public void Register(ElementKit kit)
        {
            _kits[(int)kit.Element] = kit;
            _all.Add(kit);
        }

        public IReadOnlyList<ElementKit> Kits => _all;
        public ElementKit KitOf(Element e) => _kits[(int)e];
        public ElementKit KitOf(Entity p) => _kits[(int)Actors.ElementOf(p)];

        /// <summary>Trao bàn tay cho nhân vật (bia tập thì không có tay).</summary>
        public void GiveHand(Entity p, double radius = 11)
        {
            ref Body b = ref Actors.Bodies.Get(p);
            double cx = b.X + b.W / 2 + Actors.Motors.Get(p).Face * 24;
            double cy = b.Y + b.H / 2;
            HandPool.Add(p, Hand.At(cx, cy, radius));
            if (Actors.Brains.Get(p).IsBot) Minds.Add(p, Bots.NewMind(cx, cy));
            KitOf(p)?.Attach(p);
        }

        /// <summary>Đổi nhân vật tại chỗ: buông mọi thứ đang cầm, thay kit.</summary>
        public void SwapCharacter(Entity p, CharacterDef to)
        {
            if (Actors.Characters.Get(p).Def == to) return;
            Hands.LetGo(p, true);
            KitOf(p)?.Detach(p);
            Actors.ChangeCharacter(p, to);
            KitOf(p)?.Attach(p);
            ElementDef el = Model.ElementOf(to.Element);
            Body b = Actors.Bodies.Get(p);
            Matter.Fx.Ring(b.Cx, b.Cy, 22, el.Color);
            Matter.Fx.Spark(b.Cx, b.Cy, 12, el.Glow, -30);
        }
    }
}
