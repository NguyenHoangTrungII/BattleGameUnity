using Battle.State;

namespace Battle.Anatomy
{
    /// <summary>Một chỗ trên mặt địa hình mà tay chạm tới: ô, pháp tuyến, điểm, ma sát.</summary>
    public struct Surface
    {
        public int Sx, Sy;
        public double Nx, Ny, X, Y, Mu;
    }

    /// <summary>Bàn tay đang bám vào địa hình. Kéo chuột khi bám = kéo cả người đi.</summary>
    public sealed class Grip
    {
        public double X, Y;
        public int Sx, Sy;
        public double Nx, Ny, Mu;
        /// <summary>Con trỏ ở khung trước, chỗ muốn đưa thân tới, và chỗ thân lúc bắt đầu kéo.</summary>
        public double LastCurX, LastCurY, DesBodyX, DesBodyY, StartBodyX, StartBodyY;
        /// <summary>Đã kéo được bao nhiêu phần của một sải; đã hết tầm chưa.</summary>
        public double StrokeProg;
        public bool HitClamp;
        /// <summary>Tay tự bám lấy chỗ kế tiếp (không phải do người chơi bấm) và còn tự giữ bao lâu.</summary>
        public bool AutoLatched;
        public double AutoHoldTimer;
        public double PullVx, PullVy, PeakPullVx, PeakPullVy, PeakPullTimer;
        public double PulledUpDist, UpSweepDist, DownStrokeDist, UpStrokeClearDist;
        public bool UpHopArmed, DownHopArmed, AwaitingDownStroke, AwaitingUpStroke, UpSweepMode;
        public double SlipAccum;
        /// <summary>Đỉnh đầu vướng trần; tay đang chống nền lúc nằm.</summary>
        public bool ClampUp, ProneGrip;

        internal void Sync(StateSync s)
        {
            s.F64(ref X, "x");
            s.F64(ref Y, "y");
            s.I32(ref Sx, "sx");
            s.I32(ref Sy, "sy");
            s.F64(ref Nx, "nx");
            s.F64(ref Ny, "ny");
            s.F64(ref Mu, "mu");
            s.F64(ref LastCurX, "lastCurX");
            s.F64(ref LastCurY, "lastCurY");
            s.F64(ref DesBodyX, "desBodyX");
            s.F64(ref DesBodyY, "desBodyY");
            s.F64(ref StartBodyX, "startBodyX");
            s.F64(ref StartBodyY, "startBodyY");
            s.F64(ref StrokeProg, "strokeProg");
            s.Bool(ref HitClamp, "hitClamp");
            s.Bool(ref AutoLatched, "autoLatched");
            s.F64(ref AutoHoldTimer, "autoHoldTimer");
            s.F64(ref PullVx, "pullVx");
            s.F64(ref PullVy, "pullVy");
            s.F64(ref PeakPullVx, "peakPullVx");
            s.F64(ref PeakPullVy, "peakPullVy");
            s.F64(ref PeakPullTimer, "peakPullTimer");
            s.F64(ref PulledUpDist, "pulledUpDist");
            s.F64(ref UpSweepDist, "upSweepDist");
            s.F64(ref DownStrokeDist, "downStrokeDist");
            s.F64(ref UpStrokeClearDist, "upStrokeClearDist");
            s.Bool(ref UpHopArmed, "upHopArmed");
            s.Bool(ref DownHopArmed, "downHopArmed");
            s.Bool(ref AwaitingDownStroke, "awaitingDownStroke");
            s.Bool(ref AwaitingUpStroke, "awaitingUpStroke");
            s.Bool(ref UpSweepMode, "upSweepMode");
            s.F64(ref SlipAccum, "slipAccum");
            s.Bool(ref ClampUp, "clampUp");
            s.Bool(ref ProneGrip, "proneGrip");
        }
    }

    /// <summary>Đầu một chi: theo dõi vị trí, vận tốc, tụ lực, đòn và chỗ đang bám.</summary>
    public sealed class LimbTrack
    {
        public readonly Side Side;
        public bool Active, Holding, WasHolding;
        public Point? Target;
        public double Wx, Wy, PrevWx, PrevWy, Vx, Vy, Speed;
        /// <summary>Tụ lực 0..1 và thời gian còn lại của cú bung.</summary>
        public double Charge, ReleaseTimer;
        public double ReleaseDirX = 1, ReleaseDirY;
        /// <summary>Đà tay sau khi ném.</summary>
        public double ThrowFollowTimer, ThrowFollowDirX = 1, ThrowFollowDirY;
        public double HitCooldown, KickTimer, VaultCooldown;
        public bool DynoLockout;
        public Grip Grip;
        /// <summary>Chỗ bám kế tiếp mà tay rảnh đang với tới khi leo hoặc đang bay.</summary>
        public Surface? Reach;
        /// <summary>Đang nằm và đầu tay vừa chạm mặt rắn: bấm là bám.</summary>
        public Surface? Touch;
        /// <summary>Đang với xuống dưới: người phải khuỵu theo.</summary>
        public Point? ReachDown;

        internal LimbTrack(Side side) { Side = side; }

        internal void Sync(StateSync s, string name)
        {
            s.Enter(name);
            s.Bool(ref Active, "active");
            s.Bool(ref Holding, "holding");
            s.Bool(ref WasHolding, "wasHolding");
            s.Maybe(ref Target, "target");
            s.F64(ref Wx, "wx");
            s.F64(ref Wy, "wy");
            s.F64(ref PrevWx, "prevWx");
            s.F64(ref PrevWy, "prevWy");
            s.F64(ref Vx, "vx");
            s.F64(ref Vy, "vy");
            s.F64(ref Speed, "speed");
            s.F64(ref Charge, "charge");
            s.F64(ref ReleaseTimer, "releaseTimer");
            s.F64(ref ReleaseDirX, "releaseDirX");
            s.F64(ref ReleaseDirY, "releaseDirY");
            s.F64(ref ThrowFollowTimer, "throwFollowTimer");
            s.F64(ref ThrowFollowDirX, "throwFollowDirX");
            s.F64(ref ThrowFollowDirY, "throwFollowDirY");
            s.F64(ref HitCooldown, "hitCooldown");
            s.F64(ref KickTimer, "kickTimer");
            s.F64(ref VaultCooldown, "vaultCooldown");
            s.Bool(ref DynoLockout, "dynoLockout");
            s.Maybe(ref Grip, x => x.Sync(s), "grip");
            s.Maybe(ref Reach, "reach");
            s.Maybe(ref Touch, "touch");
            s.Maybe(ref ReachDown, "reachDown");
            s.Leave();
        }
    }

    /// <summary>Vận tốc bật người và lực kéo của tay trong một cú búng đà.</summary>
    public struct Launch { public double Vx, Vy, HandFn; }

    /// <summary>Đang trèo qua mép: kéo người lên rồi đẩy qua.</summary>
    public sealed class Mantle
    {
        public MantlePhase Phase;
        public double T, PhaseT, EdgeX, LedgeX, LedgeY, StandX, StandY, HandX, HandY;
        public int Dir;

        internal void Sync(StateSync s)
        {
            s.Enum(ref Phase, "phase");
            s.F64(ref T, "t");
            s.F64(ref PhaseT, "phaseT");
            s.F64(ref EdgeX, "edgeX");
            s.F64(ref LedgeX, "ledgeX");
            s.F64(ref LedgeY, "ledgeY");
            s.F64(ref StandX, "standX");
            s.F64(ref StandY, "standY");
            s.F64(ref HandX, "handX");
            s.F64(ref HandY, "handY");
            s.I32(ref Dir, "dir");
        }
    }

    /// <summary>Một tay tự nhảy lên chỗ bám cao hơn (hoặc tụt xuống chỗ thấp hơn) khi tay kia không bám.</summary>
    public sealed class HandHop
    {
        public Side Side;
        public HopWay Way;
        public HopPhase Phase;
        public double T, PhaseT, StartY, MaxDropY, OldGripY, WallX;
        public int WallDir;
        public double WallNx, Mu;
        /// <summary>Chỗ định chụp, null = chưa thấy chỗ nào.</summary>
        public Surface? Hold;
        public bool Fired;

        internal void Sync(StateSync s)
        {
            s.Enum(ref Side, "side");
            s.Enum(ref Way, "way");
            s.Enum(ref Phase, "phase");
            s.F64(ref T, "t");
            s.F64(ref PhaseT, "phaseT");
            s.F64(ref StartY, "startY");
            s.F64(ref MaxDropY, "maxDropY");
            s.F64(ref OldGripY, "oldGripY");
            s.F64(ref WallX, "wallX");
            s.I32(ref WallDir, "wallDir");
            s.F64(ref WallNx, "wallNx");
            s.F64(ref Mu, "mu");
            s.Maybe(ref Hold, "hold");
            s.Bool(ref Fired, "fired");
        }
    }

    /// <summary>Điều khiển bốn chi: đấm, đá, leo, búng đà, trèo mép, bò.</summary>
    public sealed class Limbs
    {
        /// <summary>Người chơi đang tự lái tay chân.</summary>
        public bool Active;
        public bool DualGuard, Climbing, ProneGripping;
        public ClimbSurface Climb;
        public int ClimbWallDir;
        public double? ClimbWallX;
        public double ClimbLegPhase, ClimbSlipAccum;
        public bool ClimbSlipping;
        public double ClimbIntentX, ClimbIntentY = -1;
        /// <summary>Vừa nhả tay này, chưa kịp bấm tay kia: chưa rơi ngay.</summary>
        public double SwitchGrace;
        public double LastGripNx, LastGripNy = -1, LastClimbX, LastClimbY;

        /// <summary>Búng đà: bay khỏi tường và tự chụp chỗ bám mới.</summary>
        public double DynoTimer, DynoCooldown;
        public Side DynoCatchSide = Side.Back;
        public double? DynoWallX;
        public int DynoWallDir;
        /// <summary>Cú búng vừa ra lệnh, sẽ bật người đi ở bước tính lực.</summary>
        public Launch? Launch;

        public Mantle Mantle;
        public double MantleCooldown;

        public Side? SlowClimbSide;
        public double SlowClimbTimer, SlowGripY;
        public double? SlowWallX;
        public int SlowWallDir;
        public bool UpLocked;
        public HandHop Hop;
        public double HopCooldown, ElementCooldown;

        public readonly Pair<LimbTrack> Arms = new Pair<LimbTrack>(new LimbTrack(Side.Front), new LimbTrack(Side.Back));
        public readonly Pair<LimbTrack> Legs = new Pair<LimbTrack>(new LimbTrack(Side.Front), new LimbTrack(Side.Back));
        /// <summary>Đòn gần nhất mạnh bao nhiêu, và tổng số đòn đã trúng.</summary>
        public double LastStrikeForce;
        public int StrikeCount;

        internal Limbs(LivingBody b)
        {
            LastClimbX = b.X;
            LastClimbY = b.Y;
        }

        internal void Sync(StateSync s, string name)
        {
            s.Enter(name);
            s.Bool(ref Active, "active");
            s.Bool(ref DualGuard, "dualGuard");
            s.Bool(ref Climbing, "climbing");
            s.Bool(ref ProneGripping, "proneGripping");
            s.Enum(ref Climb, "climb");
            s.I32(ref ClimbWallDir, "climbWallDir");
            s.Maybe(ref ClimbWallX, "climbWallX");
            s.F64(ref ClimbLegPhase, "climbLegPhase");
            s.F64(ref ClimbSlipAccum, "climbSlipAccum");
            s.Bool(ref ClimbSlipping, "climbSlipping");
            s.F64(ref ClimbIntentX, "climbIntentX");
            s.F64(ref ClimbIntentY, "climbIntentY");
            s.F64(ref SwitchGrace, "switchGrace");
            s.F64(ref LastGripNx, "lastGripNx");
            s.F64(ref LastGripNy, "lastGripNy");
            s.F64(ref LastClimbX, "lastClimbX");
            s.F64(ref LastClimbY, "lastClimbY");
            s.F64(ref DynoTimer, "dynoTimer");
            s.F64(ref DynoCooldown, "dynoCooldown");
            s.Enum(ref DynoCatchSide, "dynoCatchSide");
            s.Maybe(ref DynoWallX, "dynoWallX");
            s.I32(ref DynoWallDir, "dynoWallDir");
            s.Maybe(ref Launch, "launch");
            s.Maybe(ref Mantle, x => x.Sync(s), "mantle");
            s.F64(ref MantleCooldown, "mantleCooldown");
            s.Maybe(ref SlowClimbSide, "slowClimbSide");
            s.F64(ref SlowClimbTimer, "slowClimbTimer");
            s.F64(ref SlowGripY, "slowGripY");
            s.Maybe(ref SlowWallX, "slowWallX");
            s.I32(ref SlowWallDir, "slowWallDir");
            s.Bool(ref UpLocked, "upLocked");
            s.Maybe(ref Hop, x => x.Sync(s), "hop");
            s.F64(ref HopCooldown, "hopCooldown");
            s.F64(ref ElementCooldown, "elementCooldown");
            Arms.Front.Sync(s, "arms.front");
            Arms.Back.Sync(s, "arms.back");
            Legs.Front.Sync(s, "legs.front");
            Legs.Back.Sync(s, "legs.back");
            s.F64(ref LastStrikeForce, "lastStrikeForce");
            s.I32(ref StrikeCount, "strikeCount");
            s.Leave();
        }
    }
}
