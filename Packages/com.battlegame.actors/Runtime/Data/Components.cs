using Battle.Ecs;
using Battle.Matter;
using Battle.Model;

namespace Battle.Actors
{
    /// <summary>Nhân vật nào. Chỉ trỏ tới dữ liệu gốc; mọi thứ thay đổi trong trận nằm ở các component khác.</summary>
    public struct Character { public CharacterDef Def; }

    /// <summary>Phe (−1 = không phe, ai cũng là địch) và chỗ trong trận.</summary>
    public struct Allegiance { public int Team, Slot; }

    public struct Vitals
    {
        public double Hp, MaxHp, Invulnerable;
        /// <summary>Tổng sát thương đã nhận (thống kê, cân bằng).</summary>
        public double Taken;
        /// <summary>Bia tập: không bao giờ gục, cạn máu thì đầy lại.</summary>
        public bool Immortal;
    }

    /// <summary>Năng lượng và vật chất dự trữ (bình nước của Lam).</summary>
    public struct Energy { public double Mana, MaxMana, Reserve; }

    /// <summary>Trạng thái vận động: hướng mặt, số nhịp nhảy đã dùng, choáng, và mặt đất đang tác động ra sao.</summary>
    public struct Motor
    {
        public int Face, Jumps;
        public double Stun, WallCooldown;
        /// <summary>Hệ số đi/nhảy do môi trường (bùn, nước…), tính lại mỗi khung.</summary>
        public double GroundMove, GroundJump;
        public bool OnVine;
    }

    /// <summary>Muốn đi đâu trong khung này. Người chơi, bot hay kịch bản đều chỉ ghi vào đây.</summary>
    public struct MoveIntent { public bool Left, Right, Jump, Up; }

    /// <summary>Do máy điều khiển không, và đang nhắm ai.</summary>
    public struct Brain
    {
        public bool IsBot;
        public Entity Opponent;
    }

    /// <summary>Giáp đá: các pixel đá thật đã rút khỏi khối và bọc quanh người. Chỉ hệ Đất có.</summary>
    public struct StoneArmor
    {
        public const int Max = 120;
        public byte[] Heats;
        public int Count, Tier;
        public double RamTime;
        public bool DiveSlam;
        public EntitySet RamHit;
    }

    /// <summary>
    /// Thân do engine khác lái (Boss Engine nhiều chi, BodyEngine giải phẫu). Gắn component này thì module Actors nhường đúng
    /// phần việc mà bên lái nhận; mana, trạng thái, phe, nhắm mục tiêu vẫn dùng chung.
    /// </summary>
    public struct Driver { public IActorDriver By; }
}
