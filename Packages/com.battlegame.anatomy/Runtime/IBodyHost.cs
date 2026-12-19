using System.Collections.Generic;

namespace Battle.Anatomy
{
    /// <summary>Một ô địa hình dưới mắt cơ thể.</summary>
    public struct CellSample
    {
        public bool Solid;
        public byte Mat;
        public double Mu, Sink;
    }

    /// <summary>Mặt đất dưới một điểm: cao độ, pháp tuyến, ma sát, độ lún.</summary>
    public struct GroundSample
    {
        public double SurfaceY, Nx, Ny, Mu, Sink;
        public byte Mat;
        public bool Solid;
    }

    /// <summary>Vật chất vừa bốc khỏi địa hình.</summary>
    public struct TakenMatter
    {
        public byte Mat;
        public int Cells, Color;
        public double X, Y;
    }

    /// <summary>Giọt và bụi văng ra từ cơ thể.</summary>
    public enum Spray : byte { Blood, Water, Oil, Gravel, Fire, Smoke, Steam }

    /// <summary>Chiêu tung từ chính bàn tay khi chập hai lòng bàn tay hoặc khi bật niệm bằng tay.</summary>
    public struct PalmCast
    {
        public double X, Y, DirX, DirY, Power;
    }

    /// <summary>
    /// Cổng ra thế giới: mọi thứ cơ thể cần hỏi và mọi thứ nó để lại. Module này không biết gì về lưới pixel hay võ sĩ, nên chạy một
    /// mình trên một thế giới mẫu cũng được (xem bài kiểm thử).
    /// </summary>
    public interface IBodyHost
    {
        /// <summary>Số ngẫu nhiên 0..1 của trận đấu. Thứ tự gọi là một phần của kết quả.</summary>
        double Random();
        /// <summary>Số ngẫu nhiên cho hình ảnh, tách khỏi trận đấu: vẽ nhiều hay ít không đổi kết quả.</summary>
        double FxRandom();
        bool IsSolid(double x, double y);
        CellSample Cell(double x, double y);
        /// <summary>Mặt nền ở cột x quanh hàng yHint, cao hơn hàng đó nhiều nhất 18 ô. Không có thì dò tiếp xuống dưới.</summary>
        double SurfaceY(double x, double yHint);
        GroundSample Ground(double x, double yHint);
        bool IsWater(double x, double y);
        /// <summary>Lấy tối đa maxCells ô liền nhau quanh (x, y) thuộc các chất được phép (theo mã chất). False = không lấy được.</summary>
        bool Take(double x, double y, int maxCells, bool[] allowed, out TakenMatter taken);
        /// <summary>Trả một ô đã bốc về thế giới.</summary>
        void GiveBack(byte mat, double x, double y, double vx, double vy);

        // ---- dấu vết để nhìn, không ảnh hưởng kết quả
        void Splash(Spray kind, double x, double y, double vx, double vy);
        void Debris(double x, double y, byte r, byte g, byte b, double vx, double vy, int dens);
        void Spark(double x, double y, double vx, double vy, double life, int color);
        void Slash(double x0, double y0, double x1, double y1, bool blocked);
        /// <summary>Chữ nổi ngắn cạnh chỗ va chạm.</summary>
        void Note(string text, double x, double y, int color);
        void Cast(LivingBody body, in PalmCast cast);
    }
}
