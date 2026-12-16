using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.State;

namespace Battle.Bosses
{
    /// <summary>Trí nhớ của Cự Thú Cổ Thành.</summary>
    public sealed class TitanMemory : BossMemory
    {
        /// <summary>Đầu sừng hướng về đâu; TurnX xoay chậm theo nó để cả khối thân không lật giật (chỉ để vẽ).</summary>
        public int Facing = -1;
        public double TurnX = -1;
        public bool Built;
        /// <summary>Tâm Lõi khung trước: để biết các mặt sàn trên lưng vừa dời đi bao nhiêu.</summary>
        public double LastX, LastY;
        /// <summary>Có người trên lưng bao lâu rồi · còn bao lâu mới rũ thân lại được · còn bao lâu mới nứt chân lại được.</summary>
        public double RiderTime, ShakeCooldown, CrackCooldown;
        public readonly List<Rider> Riders = new List<Rider>();
        public readonly List<RoofFall> Falls = new List<RoofFall>();
        /// <summary>Rêu leo thật trên mạn sườn (hệ Mộc móc vào được); vừa cháy thì một lúc không mọc lại.</summary>
        public readonly List<int> Moss = new List<int>();
        public double MossBurn;
        /// <summary>Nằm trên đất mà chưa hở Lõi được bao lâu · bao lâu nữa thì thử đứng dậy.</summary>
        public double DownTime, RiseTime;
        /// <summary>Vừa đạp sập ở StompX: chân trụ gần đó mọc lại ngay, vì chính nó đào mất chỗ đứng của mình.</summary>
        public double StompGrace, StompX;
        /// <summary>Chỉ để vẽ: giáp chặn đòn, Ấn Lõi trúng đòn trực diện, cả thân rung.</summary>
        public double GuardFlash, SealFlash, Shudder;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.I32(ref Facing, "facing");
            s.F64(ref TurnX, "turn");
            s.Bool(ref Built, "built");
            s.F64(ref LastX, "lastX");
            s.F64(ref LastY, "lastY");
            s.F64(ref RiderTime, "riderT");
            s.F64(ref ShakeCooldown, "shakeCd");
            s.F64(ref CrackCooldown, "crackCd");
            s.List(Riders, q => q.Sync(s, r), "riders");
            s.List(Falls, f => f.Sync(s), "falls");
            s.Cells(Moss, "moss");
            s.F64(ref MossBurn, "mossBurn");
            s.F64(ref DownTime, "downT");
            s.F64(ref RiseTime, "riseT");
            s.F64(ref StompGrace, "grace");
            s.F64(ref StompX, "stompX");
            s.F64(ref GuardFlash, "guardFlash");
            s.F64(ref SealFlash, "sealFlash");
            s.F64(ref Shudder, "shudder");
        }
    }

    /// <summary>Trí nhớ của đòn đang ra.</summary>
    public sealed class TitanMove : MoveMemory
    {
        public bool Ready;
        public int Dir = 1;
        /// <summary>Đạp: chỗ giáng. Quét: đầu và cuối đường quét, độ cao Y. Húc: đích X1.</summary>
        public double X0, X1, Y;
        public EntitySet Hit;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.Bool(ref Ready, "ready");
            s.I32(ref Dir, "dir");
            s.F64(ref X0, "x0");
            s.F64(ref X1, "x1");
            s.F64(ref Y, "y");
            r.Bodies(s, ref Hit, "hit");
        }
    }
}
