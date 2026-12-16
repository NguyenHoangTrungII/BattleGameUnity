namespace Battle.Bosses
{
    /// <summary>Số chỉnh được của Lò Cổ Nham Tượng (mục "numbers" trong Bosses/lo-co-nham-tuong.json).</summary>
    public sealed class FurnaceNumbers : BossNumbers
    {
        /// <summary>Mỗi lần hở Lõi chỉ mất tối đa ngần này máu rồi đóng vỏ.</summary>
        public readonly double WinCap;
        /// <summary>Vỏ nóng từ mức này thì đỏ rực và giòn: gặp nước hay đòn nặng là nứt.</summary>
        public readonly double HotAt;
        /// <summary>Vỏ nóng tới mức này thì tự chảy.</summary>
        public readonly double MeltAt;
        /// <summary>Nguội bao nhiêu độ mỗi giây.</summary>
        public readonly double CoolRate;
        /// <summary>Pha cuối: vỏ không nguội dưới mức này.</summary>
        public readonly double OverloadMin;
        /// <summary>Đòn nặng từ mức này thì đập nứt được vỏ đỏ rực.</summary>
        public readonly double CrackDmg;
        /// <summary>Đứng trên đất, sỏi thì hồi ngần này máu mỗi giây.</summary>
        public readonly double EatRate;
        /// <summary>Vừa mất máu thì ngừng hồi ngần này giây.</summary>
        public readonly double EatPause;
        /// <summary>Số chân mọc lại ngay khi vá vỏ.</summary>
        public readonly double BurstRegrow;
        /// <summary>Cú hất lúc vá vỏ: sát thương, bán kính.</summary>
        public readonly double BurstDmg, BurstR;
        /// <summary>Sát thương Húc Lò Rèn.</summary>
        public readonly double ChargeDmg;
        /// <summary>Búa Đe: sát thương, bán kính.</summary>
        public readonly double SlamDmg, SlamR;
        /// <summary>Báo trước Đúc Vòm Lò bao nhiêu giây.</summary>
        public readonly double KilnTell;
        /// <summary>Pha cuối: cứ ngần này giây rụng một mảng trần nóng.</summary>
        public readonly double TremorEvery;
        /// <summary>Người lái giữ khối đá nung được tối đa ngần này giây.</summary>
        public readonly double HoldMax;

        public FurnaceNumbers(NumberTable t, ArmorRule armor) : base(t, armor)
        {
            WinCap = t["winCap"];
            HotAt = t["hotAt"];
            MeltAt = t["meltAt"];
            CoolRate = t["coolRate"];
            OverloadMin = t["overloadMin"];
            CrackDmg = t["crackDmg"];
            EatRate = t["eatRate"];
            EatPause = t["eatPause"];
            BurstRegrow = t["burstRegrow"];
            BurstDmg = t["burstDmg"];
            BurstR = t["burstR"];
            ChargeDmg = t["chargeDmg"];
            SlamDmg = t["slamDmg"];
            SlamR = t["slamR"];
            KilnTell = t["kilnTell"];
            TremorEvery = t["tremorEvery"];
            HoldMax = t["holdMax"];
        }
    }
}
