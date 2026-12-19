using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;
using Battle.State;

namespace Battle.Embody
{
    /// <summary>
    /// MODULE GẮN THÂN — cho võ sĩ một cơ thể giải phẫu của module Anatomy: khung xương, mô, máu, dáng đi, leo trèo, cầm nắm. Cắm
    /// vào Actors qua cổng IActorDriver; Actors, Elements và Anatomy không biết tới nhau qua đây. Bỏ module này thì game chạy như
    /// cũ với hộp thân 9 × 18.
    /// </summary>
    public sealed class EmbodyModule : IEngineModule
    {
        /// <summary>Bản chụp: đọc sau nhân vật và bàn tay, trước đạn.</summary>
        const int StateOrder = 75;
        readonly EmbodyDef _def;
        public EmbodyModule(EmbodyDef def) { _def = def; }
        public string Name => "embody";
        public IReadOnlyList<string> Requires { get; } = new[] { "elements" };

        public void Install(ModuleContext ctx)
        {
            var elements = ctx.Resource<ElementsWorld>();
            if (elements.Model.Materials != _def.Model.Materials)
                throw new InvalidOperationException("EmbodyDef phải được nạp bằng đúng bản dữ liệu game mà engine đang dùng");
            EmbodyWorld w = ctx.Provide(new EmbodyWorld(ctx.World, elements, _def));
            ctx.Provide(w.Anatomy);
            ctx.AddSystem(Phase.Command, new SettleSystem(w), -10);
            var legs = new BotLegs(w);
            var people = ctx.Resource<EntityPipeline<Character>>();
            people.Add(ActorOrder.Intent + 3, new ControlStage(w));
            people.Add(ActorOrder.Intent + 4, new BotCountStage(legs));
            var hands = ctx.Resource<EntityPipeline<Hand>>();
            hands.Add(HandOrder.Player - 5, new OwnSpeedStage(w, false));
            hands.Add(HandOrder.Bot + 5, new BotLeapStage(legs));
            hands.Add(HandOrder.Kit + 5, new OwnSpeedStage(w, true));
            ctx.AddSystem(Phase.Actor, new PieceSystem(w), 100);
            ctx.AddState(StateOrder, new EmbodySection(w, ctx.Resource<StateRefs>()));
        }
    }

    /// <summary>Đầu khung: gắn hay tháo thân cho đúng với thiết lập.</summary>
    sealed class SettleSystem : ISystem
    {
        readonly EmbodyWorld _w;
        public SettleSystem(EmbodyWorld w) { _w = w; }
        public void Update(in Tick tick) => _w.Settle();
    }

    /// <summary>Sau khi mọi người đã bước: chi đứt và xác rơi xuống.</summary>
    sealed class PieceSystem : ISystem
    {
        readonly EmbodyWorld _w;
        public PieceSystem(EmbodyWorld w) { _w = w; }
        public void Update(in Tick tick) => _w.StepPieces(tick);
    }

    /// <summary>Người chơi có thân: trọng tài hai tay chạy ngay lúc đọc ý định, sau khi đã tính trạng thái của khung này.</summary>
    sealed class ControlStage : IEntityStage
    {
        readonly EmbodyWorld _w;
        public ControlStage(EmbodyWorld w) { _w = w; }

        public bool Run(Entity e, in Tick tick)
        {
            if (_w.Controls.Has(e)) _w.Control.Read(e, tick.Dt);
            return true;
        }
    }

    /// <summary>
    /// Đo phần vận tốc mà chính kit của một nhân vật vừa cho nó (lướt, húc, bổ nhào), để cơ thể biết đó là tự lao đi chứ không phải bị xô.
    /// </summary>
    sealed class OwnSpeedStage : IEntityStage
    {
        readonly EmbodyWorld _w;
        readonly bool _after;

        public OwnSpeedStage(EmbodyWorld w, bool after)
        {
            _w = w;
            _after = after;
        }

        public bool Run(Entity e, in Tick tick)
        {
            if (_w.JsParity || !_w.Embodied.Has(e)) return true;
            ref Embodied m = ref _w.Embodied.Get(e);
            ref Body b = ref _w.Actors.Bodies.Get(e);
            if (_after)
            {
                m.OwnVx += b.Vx - m.MarkVx;
                m.OwnVy += b.Vy - m.MarkVy;
            }
            m.MarkVx = b.Vx;
            m.MarkVy = b.Vy;
            return true;
        }
    }

    sealed class EmbodySection : IStateSection
    {
        readonly EmbodyWorld _w;
        readonly StateRefs _refs;

        public EmbodySection(EmbodyWorld w, StateRefs refs)
        {
            _w = w;
            _refs = refs;
        }

        public string Name => "embody";
        public void Write(StateWriter w) => _w.Sync(new StateSync(w), _refs);
        public void Read(StateReader r) => _w.Sync(new StateSync(r), _refs);
    }
}
