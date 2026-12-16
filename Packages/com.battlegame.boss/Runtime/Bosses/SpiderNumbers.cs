namespace Battle.Bosses
{
    /// <summary>Số chỉnh được của Nhện Rễ Cổ Thụ (mục "numbers" trong Bosses/nhen-re-co-thu.json).</summary>
    public sealed class SpiderNumbers : BossNumbers
    {
        /// <summary>Vỏ bọc gốc chân trong bán kính này quanh Lõi: lửa sát thân không làm nóng gốc chân.</summary>
        public readonly double BarkR;
        /// <summary>Mỗi lần Lõi hở chỉ lấy tối đa ngần này máu tối đa rồi vỏ khép lại.</summary>
        public readonly double WinCap;
        /// <summary>Máu / giây mỗi chân cắm Đất ★ hút được.</summary>
        public readonly double SapRate;
        /// <summary>Giây ngưng hút nhựa sau mỗi lần mất máu.</summary>
        public readonly double SapPause;
        /// <summary>Chân nóng quá mức này: tự bứt bỏ (khi nhựa dập lửa còn hồi).</summary>
        public readonly double ShedHeat;
        /// <summary>Giây hồi của nhựa dập lửa.</summary>
        public readonly double DouseCd;
        /// <summary>Đòn vật lý / Đất ≥ popDmg (trước giáp) đập trúng thân lúc treo: bật 1 chân (hồi popCd).</summary>
        public readonly double PopDmg, PopCd;
        /// <summary>Chấn chân: vừa bị cắt đứt 1 chân thì các chân dự phòng chưa bám lại được trong chừng này giây.</summary>
        public readonly double Rebind;
        /// <summary>Rũ mồi: ai bám lên thân quá shakeHold giây bị hất văng (hồi shakeCd).</summary>
        public readonly double ShakeCd, ShakeDmg, ShakeHold;
        /// <summary>Số sợi tơ tối đa.</summary>
        public readonly double WebMax;
        /// <summary>Giây một sợi tơ tồn tại (pha Cổ thụ: không rụng).</summary>
        public readonly double WebLife;
        /// <summary>Nghỉ sau khi giăng tơ.</summary>
        public readonly double WeaveCd;
        /// <summary>Tơ chỉ nhấc / bọc kén được người nhẹ hơn mức này.</summary>
        public readonly double SnareMaxMass;
        /// <summary>Giây bọc kén.</summary>
        public readonly double KenTime;
        /// <summary>Giây kéo người bị trói trước khi bọc kén (AI).</summary>
        public readonly double KenDrag;
        /// <summary>Cọc rễ trồi (từ pha 2): sát thương.</summary>
        public readonly double SpikeDmg;
        /// <summary>Cọc rễ cao bao nhiêu ô.</summary>
        public readonly double SpikeH;
        /// <summary>Giây báo trước cọc rễ.</summary>
        public readonly double SpikeTell;
        /// <summary>Giây giữa 2 lần sập trần (pha 3).</summary>
        public readonly double CollapseEvery;
        /// <summary>Giây bụi rơi báo trước.</summary>
        public readonly double CollapseTell;
        /// <summary>Mỗi lần sập tối đa bao nhiêu ô.</summary>
        public readonly double CollapseCells;
        /// <summary>Bật Rễ: số chân mọc lại ngay khi hết hở Lõi.</summary>
        public readonly double BurstRegrow;
        /// <summary>Rễ mới sau Bật Rễ / Leo tơ: chừng ấy giây không nóng lên được (lửa phải chờ).</summary>
        public readonly double FreshTime;
        /// <summary>Cú quật khi Bật Rễ: sát thương, bán kính.</summary>
        public readonly double BurstDmg, BurstR;
        /// <summary>Khiên Đá nóng quá mức này thì bỏng tay, đánh rơi.</summary>
        public readonly double ShieldHotDrop;
        /// <summary>Người lái giữ trụ / tảng đá theo tay tối đa (giây) rồi buông.</summary>
        public readonly double HoldMax;
        /// <summary>Bẻ đôi tảng đá nhanh chậm (phần mỗi giây).</summary>
        public readonly double SnapRate;

        public SpiderNumbers(NumberTable t, ArmorRule armor) : base(t, armor)
        {
            BarkR = t["barkR"];
            WinCap = t["winCap"];
            SapRate = t["sapRate"];
            SapPause = t["sapPause"];
            ShedHeat = t["shedHeat"];
            DouseCd = t["douseCd"];
            PopDmg = t["popDmg"];
            PopCd = t["popCd"];
            Rebind = t["rebind"];
            ShakeCd = t["shakeCd"];
            ShakeDmg = t["shakeDmg"];
            ShakeHold = t["shakeHold"];
            WebMax = t["webMax"];
            WebLife = t["webLife"];
            WeaveCd = t["weaveCd"];
            SnareMaxMass = t["snareMaxMass"];
            KenTime = t["kenTime"];
            KenDrag = t["kenDrag"];
            SpikeDmg = t["spikeDmg"];
            SpikeH = t["spikeH"];
            SpikeTell = t["spikeTell"];
            CollapseEvery = t["collapseEvery"];
            CollapseTell = t["collapseTell"];
            CollapseCells = t["collapseCells"];
            BurstRegrow = t["burstRegrow"];
            FreshTime = t["freshTime"];
            BurstDmg = t["burstDmg"];
            BurstR = t["burstR"];
            ShieldHotDrop = t["shieldHotDrop"];
            HoldMax = t["holdMax"];
            SnapRate = t["snapRate"];
        }
    }
}
