namespace Battle.Bosses
{
    /// <summary>Số chỉnh được của Đàn Giác Phong (mục "numbers" trong Bosses/dan-giac-phong.json).</summary>
    public sealed class HornetSwarmNumbers : BossNumbers
    {
        /// <summary>Đàn rời hết đi tụ hình thì Hạch Chúa ăn tới ngần này phần sát thương, thay vì guard.</summary>
        public readonly double FlankMax;
        /// <summary>Mỗi lần hở Lõi chỉ mất tối đa ngần này máu rồi đẻ đàn mới.</summary>
        public readonly double WinCap;
        /// <summary>Đàn đông nhất bao nhiêu con (pha cuối thêm 8).</summary>
        public readonly double MaxBees;
        /// <summary>Còn ngần này con sẵn sàng trở xuống thì vỡ đàn, Hạch Chúa rơi.</summary>
        public readonly double DropBees;
        /// <summary>Yên ổn thì cứ ngần này giây đẻ thêm một con.</summary>
        public readonly double RegenEvery;
        /// <summary>Vừa có con chết thì ngừng đẻ ngần này giây.</summary>
        public readonly double RegenPause;
        /// <summary>Sát thương Cự Kiếm Giáng Trần.</summary>
        public readonly double SwordDmg;
        /// <summary>Sát thương Mũi Khoan Tam Giác.</summary>
        public readonly double DrillDmg;
        /// <summary>Sát thương mỗi nhịp Vòng Cưa.</summary>
        public readonly double SawDmg;
        /// <summary>Sát thương Lồng Kẹp.</summary>
        public readonly double ClapDmg;
        /// <summary>Sát thương mỗi mũi Tản Đàn.</summary>
        public readonly double HarassDmg;
        /// <summary>Sát thương cú hất lúc đẻ đàn.</summary>
        public readonly double RecoverDmg;

        public HornetSwarmNumbers(NumberTable t, ArmorRule armor) : base(t, armor)
        {
            FlankMax = t["flankMax"];
            WinCap = t["winCap"];
            MaxBees = t["maxBees"];
            DropBees = t["dropBees"];
            RegenEvery = t["regenEvery"];
            RegenPause = t["regenPause"];
            SwordDmg = t["swordDmg"];
            DrillDmg = t["drillDmg"];
            SawDmg = t["sawDmg"];
            ClapDmg = t["clapDmg"];
            HarassDmg = t["harassDmg"];
            RecoverDmg = t["recoverDmg"];
        }
    }
}
