namespace Battle.Model
{
    /// <summary>Các hằng số vật lý chung (rules.json).</summary>
    public sealed class PhysicsRules
    {
        public double Gravity, MaxFall, GrainGravity, HotGroundDps, ChunkDamageMax, CrushDamage;
        public int HotGroundAt;
        /// <summary>
        /// true = giữ cả những lỗi đã biết của bản JS để kết quả khớp từng khung; false = chạy bản đã sửa (danh sách ở
        /// MIGRATION.md).
        /// </summary>
        public bool JsParity;

        internal static PhysicsRules From(Json j)
        {
            var r = new PhysicsRules
            {
                Gravity = j.Num("gravity"),
                MaxFall = j.Num("maxFall"),
                GrainGravity = j.Num("grainGravity"),
                HotGroundDps = j.Num("hotGroundDps"),
                HotGroundAt = j.Int("hotGroundAt"),
                ChunkDamageMax = j.Num("chunkDamageMax"),
                CrushDamage = j.Num("crushDamage"),
                JsParity = j.Bool("jsParity")
            };
            j.Done();
            return r;
        }
    }
}
