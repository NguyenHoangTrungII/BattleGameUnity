namespace Battle.Embody
{
    // Sự kiện HIỂN THỊ của cơ thể: mô phỏng chỉ ghi, phần vẽ đọc. Không cái nào là vật chất thật của thế giới.

    /// <summary>Giọt máu, giọt nước, vụn áo, vụn da bay theo trọng lực.</summary>
    public struct BodyBitFx
    {
        public double X, Y, Vx, Vy, Life, Size;
        public int Rgb;
    }

    /// <summary>Một tia lửa có vận tốc riêng (chùm tia của kit dùng SparkFx).</summary>
    public struct BodySparkFx
    {
        public double X, Y, Vx, Vy, Life;
        public int Rgb;
    }

    /// <summary>Vệt chém. Blocked = lưỡi bị chặn giữa đường.</summary>
    public struct BodySlashFx
    {
        public double X0, Y0, X1, Y1;
        public bool Blocked;
    }

    /// <summary>Chữ nổi cạnh chỗ va chạm.</summary>
    public struct BodyNoteFx
    {
        public string Text;
        public double X, Y;
        public int Rgb;
    }
}
