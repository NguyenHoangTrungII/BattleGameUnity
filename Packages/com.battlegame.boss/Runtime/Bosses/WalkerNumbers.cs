namespace Battle.Bosses
{
    /// <summary>Số chỉnh được của Cự Hành Cổ Cơ (mục "numbers" trong Bosses/cu-hanh-co-co.json).</summary>
    public sealed class WalkerNumbers : BossNumbers
    {
        /// <summary>Leo lên tới sát Lõi mà đánh thì ăn ngần này phần sát thương, thay vì guard.</summary>
        public readonly double TopVuln;
        /// <summary>Mỗi lần quỳ chỉ mất tối đa ngần này máu rồi đứng dậy.</summary>
        public readonly double WinCap;
        /// <summary>Độ bền mỗi khớp gối.</summary>
        public readonly double LegHp;
        /// <summary>Gãy ngần này chân thì quỳ rạp, hở Lõi.</summary>
        public readonly double KneelAt;
        /// <summary>Có người bám cao quá ngần này giây thì xả khí áp.</summary>
        public readonly double VentHold;
        /// <summary>Giáng Trụ: sát thương, bán kính.</summary>
        public readonly double StompDmg, StompR;
        /// <summary>Sát thương Quét Ống Chân.</summary>
        public readonly double SweepDmg;
        /// <summary>Sát thương mỗi nhịp Tia Quét Gầm.</summary>
        public readonly double BeamDmg;
        /// <summary>Sát thương Xả Khí Áp.</summary>
        public readonly double VentDmg;

        public WalkerNumbers(NumberTable t, ArmorRule armor) : base(t, armor)
        {
            TopVuln = t["topVuln"];
            WinCap = t["winCap"];
            LegHp = t["legHp"];
            KneelAt = t["kneelAt"];
            VentHold = t["ventHold"];
            StompDmg = t["stompDmg"];
            StompR = t["stompR"];
            SweepDmg = t["sweepDmg"];
            BeamDmg = t["beamDmg"];
            VentDmg = t["ventDmg"];
        }
    }
}
