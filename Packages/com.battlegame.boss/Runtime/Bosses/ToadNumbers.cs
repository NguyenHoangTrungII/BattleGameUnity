namespace Battle.Bosses
{
    /// <summary>Số chỉnh được của Cóc Hút Khí Áp (mục "numbers" trong Bosses/coc-hut-khi-ap.json).</summary>
    public sealed class ToadNumbers : BossNumbers
    {
        /// <summary>Mỗi lần lật bụng chỉ mất tối đa ngần này máu rồi lật dậy.</summary>
        public readonly double WinCap;
        /// <summary>Tầm phễu hút chân không.</summary>
        public readonly double VacRange;
        /// <summary>Trong bụng có cả nước lẫn lửa từ mức này thì nổ hơi nước.</summary>
        public readonly double SteamAt;
        /// <summary>Lửa trong bụng tới mức này thì bụng tự bục.</summary>
        public readonly double FirePopAt;
        /// <summary>Đá trong bụng tới mức này thì quá nặng: nhảy nện bụng là tự lật ngửa.</summary>
        public readonly double StonePopAt;
        /// <summary>Nặng hơn mức này thì không nuốt nổi (giáp đá dày).</summary>
        public readonly double GulpMaxMass;
        /// <summary>Giây ngậm con mồi; đổi phím liên tục để thoát sớm.</summary>
        public readonly double GulpTime;
        /// <summary>Nhảy nện bụng: sát thương, bán kính.</summary>
        public readonly double SlamDmg, SlamR;
        /// <summary>Sát thương pháo khí áp (bụng rỗng).</summary>
        public readonly double SpitAirDmg;

        public ToadNumbers(NumberTable t, ArmorRule armor) : base(t, armor)
        {
            WinCap = t["winCap"];
            VacRange = t["vacRange"];
            SteamAt = t["steamAt"];
            FirePopAt = t["firePopAt"];
            StonePopAt = t["stonePopAt"];
            GulpMaxMass = t["gulpMaxMass"];
            GulpTime = t["gulpTime"];
            SlamDmg = t["slamDmg"];
            SlamR = t["slamR"];
            SpitAirDmg = t["spitAirDmg"];
        }
    }
}
