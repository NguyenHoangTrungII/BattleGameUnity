namespace Battle.Numerics
{
    /// <summary>
    /// Dòng số ngẫu nhiên có hạt giống (mulberry32), trùng từng số với bản JS. Mọi quyết định của mô phỏng rút từ đây, nên
    /// cùng hạt giống + cùng lệnh = cùng trận đấu. Phần hiển thị dùng một SimRandom RIÊNG, không được chạm vào dòng này.
    /// </summary>
    public sealed class SimRandom
    {
        public int State;
        public SimRandom(int seed = 1) { State = seed; }

        /// <summary>[0, 1)</summary>
        public double Next()
        {
            unchecked
            {
                State += 0x6D2B79F5;
                int t = (State ^ (int)((uint)State >> 15)) * (1 | State);
                t = (t + (t ^ (int)((uint)t >> 7)) * (61 | t)) ^ t;
                return (uint)(t ^ (int)((uint)t >> 14)) / 4294967296.0;
            }
        }

        /// <summary>Số nguyên trong [a, b], tính cả hai đầu.</summary>
        public int Range(int a, int b) => a + (int)(Next() * (b - a + 1));
        public bool Chance(double p) => Next() < p;
    }
}
