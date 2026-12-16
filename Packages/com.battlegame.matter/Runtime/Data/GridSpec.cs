namespace Battle.Matter
{
    /// <summary>Kích thước lưới của một trận đấu. Dùng qua <c>using static Battle.Matter.GridSpec</c>.</summary>
    public static class GridSpec
    {
        public const int GW = 480, GH = 256, N = GW * GH;
        /// <summary>Ô ngủ: mô phỏng chỉ chạy ở các mảng 16×16 đang thức.</summary>
        public const int TileShift = 4, TS = 1 << TileShift, TW = GW / TS, TH = GH / TS;
        /// <summary>Trường lực thô: một ô lực phủ 4×4 px.</summary>
        public const int FS = 4, FW = GW / FS, FH = GH / FS;
        /// <summary>Số hạt bay tối đa. Đầy thì hạt lắng thẳng vào lưới, vật chất không bao giờ mất.</summary>
        public const int MaxGrains = 1800;

        public static int TileOf(int i) => (i / GW >> TileShift) * TW + (i % GW >> TileShift);
        public static bool Inside(int x, int y) => x >= 0 && x < GW && y >= 0 && y < GH;
    }
}
