using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.State;

namespace Battle.Bosses
{
    /// <summary>Trí nhớ của Lò Cổ Nham Tượng.</summary>
    public sealed class FurnaceMemory : BossMemory
    {
        /// <summary>Nhiệt của vỏ lò, 0..255.</summary>
        public double Heat = 85;
        public bool Built;
        /// <summary>Vừa vá vỏ: một lúc chưa vỡ lại được.</summary>
        public double ImmuneTime;
        /// <summary>Còn bao lâu mới: xả hơi đuổi nước · xả nhiệt đốt dây leo · gãy thêm một chân vì sốc nhiệt.</summary>
        public double SteamCooldown, VineCooldown, LegCooldown;
        /// <summary>Vừa mất máu thì ngừng nuốt đất một lúc; LastHp để biết vừa mất máu.</summary>
        public double EatPause, LastHp;
        /// <summary>Pha cuối: còn bao lâu thì rụng mảng trần kế tiếp.</summary>
        public double TremorTime = 4.5;
        public readonly List<RoofFall> Falls = new List<RoofFall>();
        public double GuardFlash;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.F64(ref Heat, "heat");
            s.Bool(ref Built, "built");
            s.F64(ref ImmuneTime, "immune");
            s.F64(ref SteamCooldown, "steamCd");
            s.F64(ref VineCooldown, "vineCd");
            s.F64(ref LegCooldown, "legCd");
            s.F64(ref EatPause, "eatPause");
            s.F64(ref LastHp, "lastHp");
            s.F64(ref TremorTime, "tremorT");
            s.List(Falls, f => f.Sync(s), "falls");
            s.F64(ref GuardFlash, "guardFlash");
        }
    }

    /// <summary>Trí nhớ của đòn đang ra.</summary>
    public sealed class FurnaceMove : MoveMemory
    {
        public int Dir = 1;
        /// <summary>Đúc đá: khối đã nung tới đâu (0..1, để vẽ thước đo).</summary>
        public double Glow;
        /// <summary>Húc: đã đạt tốc độ bao nhiêu, và bị tường chặn bao lâu rồi.</summary>
        public double PeakSpeed, Stalled;
        /// <summary>Vòm lò: đã dựng bao nhiêu ô vách.</summary>
        public int Grown;
        public EntitySet Hit;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.I32(ref Dir, "dir");
            s.F64(ref Glow, "glow");
            s.F64(ref PeakSpeed, "peak");
            s.F64(ref Stalled, "stalled");
            s.I32(ref Grown, "grown");
            r.Bodies(s, ref Hit, "hit");
        }
    }
}
