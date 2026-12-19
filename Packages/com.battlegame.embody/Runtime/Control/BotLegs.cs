using System;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Elements;
using Battle.Model;

namespace Battle.Embody
{
    /// <summary>
    /// Cơ thể thật nhảy thấp và đi chậm hơn võ sĩ hộp, nên bot hay mắc lại trước tường. Muốn đi mà cứ đứng một chỗ thì bot nhảy
    /// lên rồi lướt chếch qua đầu tường. Người hệ Đất thì ở yên dưới đất mà húc hay dậm cho tường đổ.
    /// </summary>
    sealed class BotLegs
    {
        readonly EmbodyWorld _w;
        readonly ActorWorld _a;

        public BotLegs(EmbodyWorld w)
        {
            _w = w;
            _a = w.Actors;
        }

        bool Mine(Entity e) => !_w.JsParity && _w.Embodied.Has(e) && _a.Brains.Get(e).IsBot;
        static int Way(in MoveIntent i) => (i.Right ? 1 : 0) - (i.Left ? 1 : 0);

        /// <summary>Ngay sau khi bot quyết định đi đâu: đếm xem đã mắc bao lâu, sắp hết kiên nhẫn thì nhảy.</summary>
        public void Count(Entity e, double dt)
        {
            if (!Mine(e)) return;
            BotRules r = _w.Def.Bots;
            ref Embodied m = ref _w.Embodied.Get(e);
            ref MoveIntent want = ref _a.Intents.Get(e);
            if (Way(want) == 0 || m.Body.Down || Math.Abs(m.Body.X - m.StuckX) > r.SameSpot)
            {
                m.Stuck = 0;
                m.StuckX = m.Body.X;
                return;
            }
            m.Stuck += dt;
            if (m.Stuck > r.Patience - r.JumpLead && _a.ElementOf(e) != Element.Earth) want.Jump = true;
        }

        /// <summary>Trong lượt của bàn tay: hết kiên nhẫn thì dùng chiêu di chuyển.</summary>
        public void Leap(Entity e)
        {
            if (!Mine(e) || !_a.IsAlive(e)) return;
            BotRules r = _w.Def.Bots;
            ref Embodied m = ref _w.Embodied.Get(e);
            ref Hand hand = ref _w.Elements.HandPool.Get(e);
            int way = Way(_a.Intents.Get(e));
            if (m.Stuck < r.Patience || way == 0 || hand.MobilityCooldown > 0) return;
            _w.Elements.Bots.PointAt(e, ref hand, m.Body.X + way * r.AimX, m.Body.Y + 7 - r.AimY);
            _w.Elements.Hands.Mobility(e);
            m.Stuck = 0;
        }
    }

    sealed class BotCountStage : IEntityStage
    {
        readonly BotLegs _legs;
        public BotCountStage(BotLegs legs) { _legs = legs; }

        public bool Run(Entity e, in Tick tick)
        {
            _legs.Count(e, tick.Dt);
            return true;
        }
    }

    sealed class BotLeapStage : IEntityStage
    {
        readonly BotLegs _legs;
        public BotLeapStage(BotLegs legs) { _legs = legs; }

        public bool Run(Entity e, in Tick tick)
        {
            _legs.Leap(e);
            return true;
        }
    }
}
