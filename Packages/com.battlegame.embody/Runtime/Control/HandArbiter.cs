using Battle.Anatomy;
using Battle.State;

namespace Battle.Embody
{
    /// <summary>Thế của hai bàn tay (đổi bằng Tab): tự phân xử, luôn là tay thật, luôn là phép.</summary>
    public enum HandMode : byte { Auto, Body, Kit }

    /// <summary>Lần bấm đang giữ thuộc về ai. Free = không bấm; Nobody = bấm mà không được gì (choáng, tay hỏng).</summary>
    public enum HandOwner : byte { Free, Body, Kit, Nobody }

    /// <summary>Vì sao lần bấm thuộc về người đó.</summary>
    public enum HandReason : byte { None, Holding, Object, Enemy, Climb, Crawl, Cast, Mode, Arm, Stun }

    /// <summary>Những gì nhìn thấy quanh bàn tay lúc bấm.</summary>
    public struct HandView
    {
        public bool CanAct, ArmOk, Holding;
        /// <summary>Vật rời ngay dưới con trỏ mà tay với tới · đối thủ dưới con trỏ và trong tầm tay · mặt rắn tay bám được.</summary>
        public Candidate? Object;
        public Ecs.Entity Enemy;
        public HandReason Grip;
        public Point GripAt;
    }

    public struct HandClaim
    {
        public HandOwner Owner;
        public HandReason Reason;

        public HandClaim(HandOwner owner, HandReason reason)
        {
            Owner = owner;
            Reason = reason;
        }
    }

    /// <summary>
    /// TRỌNG TÀI HAI BÀN TAY. Một nút chuột là một bàn tay; lúc BẤM, trọng tài quyết một lần xem lần bấm đó là tay thật (với,
    /// đấm, nắm, leo) hay là phép của kit, rồi giữ nguyên tới khi NHẢ. Chỉ có luật, không đụng tới thế giới.
    /// </summary>
    public static class HandArbiter
    {
        public static HandClaim Decide(HandMode mode, in HandView v)
        {
            if (!v.CanAct) return new HandClaim(HandOwner.Nobody, HandReason.Stun);
            if (mode == HandMode.Body) return new HandClaim(HandOwner.Body, HandReason.Mode);
            if (mode == HandMode.Auto)
            {
                if (v.Holding) return new HandClaim(HandOwner.Body, HandReason.Holding);    // đang cầm: nút đó là vung và ném
                if (v.Object != null) return new HandClaim(HandOwner.Body, HandReason.Object);
                if (!v.Enemy.IsNone) return new HandClaim(HandOwner.Body, HandReason.Enemy);
                if (v.Grip != HandReason.None) return new HandClaim(HandOwner.Body, v.Grip);
            }
            if (!v.ArmOk) return new HandClaim(HandOwner.Nobody, HandReason.Arm);
            return new HandClaim(HandOwner.Kit, mode == HandMode.Kit ? HandReason.Mode : HandReason.Cast);
        }

        public static HandMode Next(HandMode m) => m == HandMode.Kit ? HandMode.Auto : m + 1;
    }

    /// <summary>Một bàn tay đang thuộc về ai.</summary>
    public struct HandState
    {
        public HandClaim Claim;
        /// <summary>Còn giơ tay bao lâu nữa sau khi bấm một phép một lần.</summary>
        public double CastLeft;

        internal void Sync(StateSync s)
        {
            s.Enum(ref Claim.Owner, "owner");
            s.Enum(ref Claim.Reason, "reason");
            s.F64(ref CastLeft, "castT");
        }
    }

    /// <summary>Trí nhớ của lớp điều khiển cho một người chơi có thân giải phẫu.</summary>
    public struct HandShare
    {
        /// <summary>Đang thật sự điều khiển (thân còn sống).</summary>
        public bool On;
        public HandMode Mode;
        public Pair<HandState> Hands;
        /// <summary>Con trỏ cơ thể nhìn thấy: đứng yên một chỗ trong lúc tay đang bám mà người chơi ngắm phép ở xa.</summary>
        public Point? HeldCursor, LastCursor;
        public double Radius;
        public int Presses;
        /// <summary>Nếu bấm ngay bây giờ thì mỗi tay sẽ thuộc về ai (để vẽ gợi ý; không lưu).</summary>
        public Pair<HandClaim> Preview;
        public HandView FrontView;

        internal void Sync(StateSync s)
        {
            s.Bool(ref On, "on");
            s.Enum(ref Mode, "mode");
            Hands.Front.Sync(s);
            Hands.Back.Sync(s);
            s.Maybe(ref HeldCursor, "heldCursor");
            s.Maybe(ref LastCursor, "lastCursor");
            s.F64(ref Radius, "radius");
            s.I32(ref Presses, "presses");
        }
    }
}
