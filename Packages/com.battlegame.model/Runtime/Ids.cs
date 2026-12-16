namespace Battle.Model
{
    /// <summary>Mã các chất mà MÃ NGUỒN gọi đích danh. Phải trùng thứ tự trong materials.json (bộ nạp kiểm; lệch là báo lỗi).</summary>
    public static class Mat
    {
        public const byte Empty = 0, Bed = 1, Stone = 2, Dirt = 3, Wood = 4, Gravel = 5, Water = 6, Lava = 7, Fire = 8, Steam = 9,
            Smoke = 10, Iron = 11, Mud = 12, Vine = 13;

        internal static readonly string[] Keys = { "EMPTY", "BED", "STONE", "DIRT", "WOOD", "GRAVEL", "WATER", "LAVA", "FIRE", "STEAM",
            "SMOKE", "IRON", "MUD", "VINE" };
    }

    /// <summary>Thể của vật chất (kind). Số lớn dần theo độ "lỏng": mã so sánh được (&gt;= Liquid nghĩa là chiếm chỗ được).</summary>
    public enum MaterialKind : byte { Empty = 0, Bedrock = 1, Solid = 2, Powder = 3, Liquid = 4, Gas = 5, Fire = 6 }

    public enum Element : byte { Neutral = 0, Earth = 1, Water = 2, Fire = 3, Wind = 4, Wood = 5, Lightning = 6, None = 255 }

    public enum Status : byte { Burning = 0, Wet = 1, Submerged = 2, Slowed = 3, Armored = 4, Entangled = 5 }
}
