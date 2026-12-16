namespace Battle.Bosses
{
    /// <summary>Số chỉnh được của Đàn Đao Trùng (mục "numbers" trong Bosses/dan-dao-trung.json).</summary>
    public sealed class BladeSwarmNumbers : BossNumbers
    {
        /// <summary>Đang khoá chuôi vũ khí thì ăn ngần này phần sát thương, thay vì guard.</summary>
        public readonly double WeaponGuard;
        /// <summary>Mỗi lần hở Lõi chỉ mất tối đa ngần này máu rồi tản đàn.</summary>
        public readonly double WinCap;
        /// <summary>Vũ khí gỗ nóng tới mức này thì cháy ngược cả đàn.</summary>
        public readonly double WoodBurnAt;
        /// <summary>Vũ khí đá nóng tới mức này thì bỏng, phải buông.</summary>
        public readonly double StoneHotAt;
        /// <summary>Sát thương lướt qua người lúc đi gặm.</summary>
        public readonly double GnawDmg;
        /// <summary>Người lái giữ vũ khí được tối đa ngần này giây.</summary>
        public readonly double HoldMax;
        /// <summary>Xác suất nối Song Đao sang Đại Búa.</summary>
        public readonly double ChainChance;

        public BladeSwarmNumbers(NumberTable t, ArmorRule armor) : base(t, armor)
        {
            WeaponGuard = t["weaponGuard"];
            WinCap = t["winCap"];
            WoodBurnAt = t["woodBurnAt"];
            StoneHotAt = t["stoneHotAt"];
            GnawDmg = t["gnawDmg"];
            HoldMax = t["holdMax"];
            ChainChance = t["chainChance"];
        }
    }
}
