using Battle.Ecs;
using Battle.Model;

namespace Battle.Elements
{
    public struct TrailPoint
    {
        public double X, Y;
        public int Frame;
    }

    /// <summary>
    /// Bàn tay: thứ DUY NHẤT người chơi và bot điều khiển. Một con trỏ, bán kính vùng tay, hai nút. Nút nào làm gì là do kit
    /// của hệ quyết định; trạng thái riêng của từng hệ nằm ở component riêng (EarthHand, WaterHand…).
    /// </summary>
    public struct Hand
    {
        public const int TrailMax = 6, RibbonMax = 14;
        /// <summary>Vị trí tay (đã giới hạn trong tầm với) · vị trí khung trước · điểm con trỏ đang chỉ · bán kính vùng tay.</summary>
        public double Cx, Cy, Px, Py, Mx, My, R;
        public bool Primary, Secondary;
        /// <summary>Khối rắn đang cầm.</summary>
        public Entity Chunk;
        /// <summary>Vết tay vài khung gần nhất (cũ → mới): đo cú vẩy.</summary>
        public TrailPoint[] Trail;
        public int TrailCount;
        /// <summary>Đường các hạt đang cầm chạy theo (mới → cũ).</summary>
        public TrailPoint[] Ribbon;
        public int RibbonCount;
        public double MeleeCooldown, MobilityCooldown, TugCooldown;

        public static Hand At(double x, double y, double r) => new Hand
        {
            Cx = x,
            Cy = y,
            Px = x,
            Py = y,
            Mx = x,
            My = y,
            R = r,
            Trail = new TrailPoint[TrailMax],
            Ribbon = new TrailPoint[RibbonMax]
        };

        internal void PushTrail(double x, double y, int frame)
        {
            if (TrailCount == TrailMax)
            {
                System.Array.Copy(Trail, 1, Trail, 0, TrailMax - 1);
                TrailCount--;
            }
            Trail[TrailCount++] = new TrailPoint { X = x, Y = y, Frame = frame };
        }

        internal void PushRibbon(double x, double y)
        {
            if (RibbonCount < RibbonMax) RibbonCount++;
            System.Array.Copy(Ribbon, 0, Ribbon, 1, RibbonCount - 1);
            Ribbon[0] = new TrailPoint { X = x, Y = y };
        }

        internal void StartRibbon(double x, double y)
        {
            Ribbon[0] = new TrailPoint { X = x, Y = y };
            RibbonCount = 1;
        }
    }

    /// <summary>
    /// Cú đấm, cú chưởng vừa tung: chỗ trúng và còn "nóng" bao lâu. Module khác nhìn vào đây để biết ai vừa đánh vào đâu.
    /// </summary>
    public struct RecentPunch { public double X, Y, Left; }

    /// <summary>
    /// Đầu vào của một người chơi cho khung này. Client (chuột + phím), mạng hay file phát lại chỉ cần ghi component này;
    /// mô phỏng không biết tới thiết bị.
    /// </summary>
    public struct PlayerInput
    {
        public double PointerX, PointerY, Radius;
        public bool Left, Right, Jump, Up, Melee, Mobility;
        /// <summary>Đổi sang nhân vật thứ mấy trong characters.json; −1 = không đổi.</summary>
        public int SwapTo;
        /// <summary>Chế độ luyện tập: mana hồi rất nhanh.</summary>
        public bool FastMana;
    }

    public enum HandButton : byte { Primary = 0, Secondary = 2 }

    /// <summary>Một lần bấm/nhả nút, kèm vị trí con trỏ đúng lúc bấm. Thứ tự trong hàng đợi là thứ tự xảy ra.</summary>
    public struct HandCommand
    {
        public Entity Actor;
        public HandButton Button;
        public bool Down;
        public double X, Y;
    }

    public enum BotAct : byte
    {
        Idle = 0, Throw = 1, Extrude = 2, Whip = 3, Prison = 4, Jet = 5, Serpent = 6, Melt = 7, Reflect =
        8, Blade = 9, Vortex = 10, SwingBound = 11, Follow = 12, Launch = 13, Seed = 14
    }

    /// <summary>Đầu óc của bot: đang làm động tác gì, tới đâu rồi. Bot chỉ lái con trỏ và bấm nút như người chơi.</summary>
    public struct BotMind
    {
        public BotAct Act;
        public double T, MaxT, Tx, Ty, Wait;
        public int Sub, Finish;
    }

    // ------------------------------------------------------------------ trạng thái riêng của từng hệ
    public struct EarthHand
    {
        public Matter.EntitySet Orbit;
        public bool Sculpting;
        public double SculptX, SculptY;
        public Entity SculptChunk;
    }

    public struct WaterHand
    {
        public Entity Prisoner;
        public double Flow;
    }

    public struct FireHand { public double Charge, Heat, Overheat; }

    public struct WindHand
    {
        public double Vortex, CounterFlash;
        public int Caught;
    }

    // ------------------------------------------------------------------ quyền điều khiển khối đang bay
    /// <summary>
    /// Ai đang nắm quyền trên một khối. Khối trong tay: grip = 1. Ném đi rồi thì grip giảm dần, càng yếu càng dễ bị người khác
    /// chụp. Hai bàn tay cùng nắm một khối thì giằng co (Tug).
    /// </summary>
    public struct ChunkGrip
    {
        public Entity OrbitBy;
        public double Grip;
        public bool Tug;
        public Entity Holder, Challenger;
        public Pull HolderPull, ChallengerPull;
        /// <summary>Cán cân giằng co: +1 người giữ thắng, −1 kẻ giành thắng.</summary>
        public double Balance, TugTime;
        public bool Caught;
        public Entity CaughtBy;
        public int CaughtFrame;
        public double CaughtSpeed;
    }

    public struct Pull { public double X, Y, Strength; }

    // ------------------------------------------------------------------ đạn
    public enum ShotKind : byte { Fireball = 0, WindBlade = 1, SeedPod = 2 }

    public struct Shot
    {
        public ShotKind Kind;
        public Entity Owner;
        public double X, Y, Vx, Vy, R, Life, Age;
        public int Dir;
        /// <summary>Lực tích của Hoả Cầu (−1 = loại đạn không tích lực) · lực của Phong Nhận.</summary>
        public double Charge, Power;
        /// <summary>Đã bị Gió cướp và đánh trả.</summary>
        public bool Amplified, Dead;
        public Matter.EntitySet Hit;
    }
}
