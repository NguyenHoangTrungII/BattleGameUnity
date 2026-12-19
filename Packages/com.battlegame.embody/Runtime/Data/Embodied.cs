using Battle.Anatomy;

namespace Battle.Embody
{
    /// <summary>Nhân vật này có một cơ thể giải phẫu. Hộp thân của thế giới pixel chỉ là cái bao quanh cơ thể đó.</summary>
    public struct Embodied
    {
        public LivingBody Body;
        /// <summary>
        /// Hộp thân đúng lúc cơ thể vừa bước xong. Khung sau so lại: chênh lệch chính là phần thế giới đã dời (khối chở, boss kéo) và
        /// đã đẩy (gió, đòn hất).
        /// </summary>
        public double X, Y, Vx, Vy;
        /// <summary>Phần vận tốc mà chính kit của nhân vật vừa cho nó từ khung trước: tự lao đi, không phải bị xô.</summary>
        public double OwnVx, OwnVy;
        /// <summary>Đang lướt: tốc độ ngang còn lại của cú lướt. 0 = chân tự lo.</summary>
        public double DashVx;
        /// <summary>Vận tốc lúc kit sắp chạy (chỉ dùng trong một khung, không lưu).</summary>
        internal double MarkVx, MarkVy;
        /// <summary>Bot đang muốn đi mà cứ quanh quẩn ở <see cref="StuckX"/> đã bao nhiêu giây.</summary>
        public double Stuck, StuckX;
        /// <summary>Thời gian chờ giữa hai đòn của từng chi.</summary>
        public Pair<double> HandWait, FootWait;
        /// <summary>Chỗ mỗi tay đang giơ tới vì kit đang dùng tay đó để niệm. null = tay không niệm.</summary>
        public Pair<Point?> Casting;
        /// <summary>Thân của bia tập đã nát bao nhiêu khung rồi.</summary>
        public int GoneFrames;
    }
}
