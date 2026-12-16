namespace Battle.Bosses
{
    /// <summary>Số chỉnh được của Bách Túc Cổ Xương (mục "numbers" trong Bosses/bach-tuc-co-xuong.json).</summary>
    public sealed class CentipedeNumbers : BossNumbers
    {
        /// <summary>Mỗi lần hở Lõi chỉ mất tối đa ngần này máu rồi gặm sàn nối đốt.</summary>
        public readonly double WinCap;
        /// <summary>Số đốt thân (ngoài Hộp Sọ).</summary>
        public readonly double SegCount;
        /// <summary>Còn ngần này đốt trở xuống thì đứt cột sống, hở Lõi.</summary>
        public readonly double DropSegs;
        /// <summary>Đốt xương gỗ nóng tới mức này thì cháy đứt khớp.</summary>
        public readonly double WoodBurnAt;
        /// <summary>Đốt xương đá nóng tới mức này thì chảy đứt khớp.</summary>
        public readonly double StoneMeltAt;
        /// <summary>Sát thương Đớp Ngoạm.</summary>
        public readonly double LungeDmg;
        /// <summary>Sát thương Bánh Xe Cổ Xương.</summary>
        public readonly double WheelDmg;
        /// <summary>Sát thương Cuộn Lồng Xương Sườn.</summary>
        public readonly double TrapDmg;

        public CentipedeNumbers(NumberTable t, ArmorRule armor) : base(t, armor)
        {
            WinCap = t["winCap"];
            SegCount = t["segCount"];
            DropSegs = t["dropSegs"];
            WoodBurnAt = t["woodBurnAt"];
            StoneMeltAt = t["stoneMeltAt"];
            LungeDmg = t["lungeDmg"];
            WheelDmg = t["wheelDmg"];
            TrapDmg = t["trapDmg"];
        }
    }
}
