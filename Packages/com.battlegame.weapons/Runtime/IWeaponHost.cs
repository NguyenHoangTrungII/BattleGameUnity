using System.Collections.Generic;
using Battle.Ecs;

namespace Battle.Weapons
{
    /// <summary>Kẻ có thể trúng đòn và hộp thân của nó.</summary>
    public struct WeaponTarget
    {
        public Entity Who;
        public double X, Y, W, H;
    }

    public enum HitKind : byte { Cut, Pierce, Blunt }

    /// <summary>Một đòn của vũ khí, cầm tay hay ném.</summary>
    public struct WeaponHit
    {
        public HitKind Kind;
        public Weapon Weapon;
        public Entity Target, By;
        /// <summary>Chỗ chạm, và đường lưỡi đi: chém là đường quét của điểm chạm, đâm là dọc theo mũi.</summary>
        public double X, Y, X0, Y0, X1, Y1;
        /// <summary>Vận tốc mũi vũ khí, ô/giây.</summary>
        public double Vx, Vy;
        public double Force, Damage, Stun;
        public bool Flying;
    }

    public struct HitAnswer
    {
        /// <summary>False = lưỡi lọt qua khe giữa các chi: chưa tính là trúng, khung sau thử tiếp.</summary>
        public bool Hit;
        public double Damage;
        /// <summary>Thứ bị chạm cứng tới đâu, để mòn lưỡi.</summary>
        public double Hard;
    }

    /// <summary>
    /// Cổng ra thế giới: mọi thứ vũ khí cần hỏi và mọi thứ nó để lại. Module này không biết gì về lưới pixel, võ sĩ hay cơ thể.
    /// Toạ độ tính bằng ô thế giới.
    /// </summary>
    public interface IWeaponHost
    {
        int Width { get; }
        double Gravity { get; }
        /// <summary>Số ngẫu nhiên của trận đấu, và số ngẫu nhiên chỉ dùng cho hình ảnh.</summary>
        double Random();
        double FxRandom();

        // ---- địa hình
        byte MatAt(double x, double y);
        bool IsSolid(double x, double y);
        /// <summary>Lấy một ô vật chất ra khỏi lưới. False = trống, đá nền, hay đang có người đứng.</summary>
        bool Take(int x, int y, out byte mat);
        /// <summary>Trả một ô về chỗ trống trong lưới.</summary>
        bool Put(int x, int y, byte mat);
        /// <summary>Nhả một ô vật chất thành mảnh bay; rơi xuống lại thành ô. False = chưa nhả được.</summary>
        bool Emit(double x, double y, byte mat, double vx, double vy);
        void Wake(double x, double y);

        // ---- người
        /// <summary>Mọi kẻ còn sống mà đòn của <paramref name="owner"/> được phép trúng (None = trúng ai cũng được).</summary>
        void Targets(Entity owner, List<WeaponTarget> into);
        HitAnswer Deliver(in WeaponHit hit);

        // ---- dấu vết, chỉ để nhìn
        void Spark(double x, double y, double vx, double vy, double life, int color);
        void Note(string text, double x, double y, int color);
    }
}
