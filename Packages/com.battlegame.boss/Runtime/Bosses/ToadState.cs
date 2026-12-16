using Battle.Ecs;
using Battle.Matter;
using Battle.State;

namespace Battle.Bosses
{
    /// <summary>Thứ chiếm nhiều nhất trong bụng cóc: quyết định nó khạc ra gì.</summary>
    public enum Belly { Air, Fire, Water, Stone }

    /// <summary>Trí nhớ của Cóc Hút Khí Áp: cái bụng và con mồi đang ngậm.</summary>
    public sealed class ToadMemory : BossMemory
    {
        /// <summary>Nước, lửa (gồm dung nham) và đá (gồm sỏi, bùn) đã nuốt, mỗi thứ 0..115.</summary>
        public double Water, Fire, Stone;
        /// <summary>Đang há mồm hút: lúc này đút gì vào cũng trôi thẳng xuống bụng, và gió thì làm nó sặc.</summary>
        public bool Inhaling;
        /// <summary>Đã sặc gió tới đâu (1 = ngạt, lật bụng) · vừa lật dậy thì một lúc chưa lật lại được.</summary>
        public double Choke, ImmuneTime;
        /// <summary>Lưỡi còn thò ra ở khung trước: để biết nó vừa bị chặt.</summary>
        public bool TongueOut;
        /// <summary>Con mồi đang bị ngậm và còn bao lâu thì nhổ ra.</summary>
        public Entity Swallowed;
        public double SwallowTime;
        /// <summary>Chỉ để vẽ: độ há mồm, loé khi da chặn đòn, chỗ miệng.</summary>
        public double Jaw, GuardFlash, MouthX, MouthY;

        public double Total => Water + Fire + Stone;

        public Belly Most => Total < 12 ? Belly.Air
            : Fire >= Water && Fire >= Stone ? Belly.Fire
            : Water >= Fire && Water >= Stone ? Belly.Water
            : Belly.Stone;

        public static void Add(ref double part, double amount)
        {
            if (amount > 0) part = System.Math.Min(115, part + amount);
        }

        public override void Sync(StateSync s, StateRefs r)
        {
            s.F64(ref Water, "water");
            s.F64(ref Fire, "fire");
            s.F64(ref Stone, "stone");
            s.Bool(ref Inhaling, "inhaling");
            s.F64(ref Choke, "choke");
            s.F64(ref ImmuneTime, "immune");
            s.Bool(ref TongueOut, "tongueOut");
            r.Body(s, ref Swallowed, "swallowed");
            s.F64(ref SwallowTime, "swallowT");
            s.F64(ref Jaw, "jaw");
            s.F64(ref GuardFlash, "guardFlash");
            s.F64(ref MouthX, "mouthX");
            s.F64(ref MouthY, "mouthY");
        }
    }

    /// <summary>Trí nhớ của đòn đang ra.</summary>
    public sealed class ToadMove : MoveMemory
    {
        /// <summary>Đã ngắm xong · đã khạc hay đã nổ.</summary>
        public bool Ready, Fired;
        public int Dir = 1;
        /// <summary>Đích của lưỡi.</summary>
        public double X, Y;
        /// <summary>Nhảy nện: vận tốc bay ngang, và còn nhảy tiếp mấy cú.</summary>
        public double Speed;
        public int Hops;
        public Belly Load;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.Bool(ref Ready, "ready");
            s.Bool(ref Fired, "fired");
            s.I32(ref Dir, "dir");
            s.F64(ref X, "x");
            s.F64(ref Y, "y");
            s.F64(ref Speed, "speed");
            s.I32(ref Hops, "hops");
            int load = (int)Load;
            s.I32(ref load, "load");
            Load = (Belly)load;
        }
    }
}
