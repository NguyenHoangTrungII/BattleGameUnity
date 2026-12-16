namespace Battle.Bosses
{
    /// <summary>Số chỉnh được của Cự Thú Cổ Thành (mục "numbers" trong Bosses/cu-thu-co-thanh.json).</summary>
    public sealed class TitanNumbers : BossNumbers
    {
        /// <summary>Leo lên sát Ấn Lõi mà đánh thì ăn ngần này phần sát thương, thay vì guard.</summary>
        public readonly double ClimbVuln;
        /// <summary>Mỗi lần đổ sập chỉ mất tối đa ngần này máu rồi gầm dậy.</summary>
        public readonly double WinCap;
        /// <summary>Đòn trên đỉnh nặng từ mức này thì nứt gãy một chân.</summary>
        public readonly double CrackDmg;
        /// <summary>Có người trên lưng quá ngần này giây thì rũ thân.</summary>
        public readonly double ShakeHold;
        /// <summary>Đạp Sập: sát thương, bán kính.</summary>
        public readonly double StompDmg, StompR;
        /// <summary>Sát thương Quét Tay.</summary>
        public readonly double SweepDmg;
        /// <summary>Sát thương Húc San Bằng.</summary>
        public readonly double RamDmg;
        /// <summary>Sát thương Rũ Thân.</summary>
        public readonly double ShakeDmg;
        /// <summary>Số chân dựng lại ngay khi gầm dậy.</summary>
        public readonly double BurstRegrow;
        /// <summary>Người lái cầm phiến đá được tối đa ngần này giây.</summary>
        public readonly double HoldMax;
        /// <summary>Đang nằm trên đất mà còn ngần này chân trở xuống thì coi như đổ sập, hở Lõi.</summary>
        public readonly double CrashAt;

        public TitanNumbers(NumberTable t, ArmorRule armor) : base(t, armor)
        {
            ClimbVuln = t["climbVuln"];
            WinCap = t["winCap"];
            CrackDmg = t["crackDmg"];
            ShakeHold = t["shakeHold"];
            StompDmg = t["stompDmg"];
            StompR = t["stompR"];
            SweepDmg = t["sweepDmg"];
            RamDmg = t["ramDmg"];
            ShakeDmg = t["shakeDmg"];
            BurstRegrow = t["burstRegrow"];
            HoldMax = t["holdMax"];
            CrashAt = t["crashAt"];
        }
    }
}
