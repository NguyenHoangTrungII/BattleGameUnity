using System;

namespace Battle.Model
{
    public enum ArenaOpKind { Box, Heat, Mound, Cone }

    /// <summary>Một nét dựng sân. Sân đấu là danh sách nét trong arenas.json, không phải mã.</summary>
    public sealed class ArenaOp
    {
        public ArenaOpKind Kind;
        public byte Material;
        public int X0, Y0, X1, Y1, Heat;
        /// <summary>Gò/đống: cột giữa, nửa bề rộng, chiều cao, hàng đáy.</summary>
        public int Center, Half, Height, Base;
        public bool OnlyEmpty;
    }

    public sealed class ArenaDef
    {
        public string Key, Name;
        /// <summary>Dựng tiếp lên sân này ("" = bắt đầu từ lưới trống).</summary>
        public string From;
        /// <summary>Sân vào trận ở trạng thái đã lắng: không đánh thức ô nào.</summary>
        public bool Settled;
        /// <summary>Cảnh thử kết cấu của Sandbox, không đưa vào danh sách chọn sân đấu.</summary>
        public bool Practice;
        public ArenaOp[] Ops = Array.Empty<ArenaOp>();
    }
}
