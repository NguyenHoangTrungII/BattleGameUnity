using System;
using Battle.Anatomy;

namespace Battle.Embody
{
    /// <summary>Hành động của người chơi có thân giải phẫu. Phím nào ứng với hành động nào là việc của client.</summary>
    [Flags]
    public enum BodyKey : ushort
    {
        None = 0,
        Left = 1 << 0, Right = 1 << 1,
        /// <summary>Nhảy, leo, đứng dậy, bước cứu khi lảo đảo.</summary>
        Up = 1 << 2,
        /// <summary>Thụp người, đạp chân, gồng; đang nằm thì nằm im.</summary>
        Down = 1 << 3,
        /// <summary>Hai nút chuột là hai bàn tay. Trọng tài quyết mỗi lần bấm là tay thật hay phép.</summary>
        FrontHand = 1 << 4, BackHand = 1 << 5,
        /// <summary>Chụp, bốc, cạy, túm (nhả là ném) · khoá tay đang cầm.</summary>
        Grab = 1 << 6, Lock = 1 << 7,
        FrontKick = 1 << 8, BackKick = 1 << 9,
        /// <summary>Đưa bàn chân theo con trỏ.</summary>
        FrontFoot = 1 << 10, BackFoot = 1 << 11,
        /// <summary>Đổi thế: tự động, luôn tay thật, luôn phép.</summary>
        Mode = 1 << 12,
        Sprint = 1 << 13
    }

    /// <summary>
    /// Ý điều khiển của người chơi trong một khung mô phỏng. Là dữ liệu thuần: chuột phím, mạng hay file phát lại đều điền vào đây.
    /// Nhân vật có component này và có thân giải phẫu thì hai nút chuột đi qua trọng tài, không đi thẳng vào kit.
    /// </summary>
    public struct BodyControls
    {
        /// <summary>Con trỏ theo ô thế giới, giữ cả phần lẻ: kéo tay khi leo, bò cần những nhịp nhỏ hơn một ô.</summary>
        public double AimX, AimY;
        public bool AimInside;
        /// <summary>Đang giữ · vừa bấm · vừa nhả trong khung này.</summary>
        public BodyKey Held, Pressed, Released;
        /// <summary>Số nấc lăn chuột, dương = lăn lên.</summary>
        public int Wheel;
        public bool Sprint;

        public readonly bool Is(BodyKey k) => (Held & k) != 0;
        public static BodyKey KeyOf(Side hand) => hand == Side.Front ? BodyKey.FrontHand : BodyKey.BackHand;
    }
}
