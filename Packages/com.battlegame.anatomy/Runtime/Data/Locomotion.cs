using Battle.State;

namespace Battle.Anatomy
{
    /// <summary>Một chỗ cơ thể chạm vào địa hình và lực ở đó (bàn chân, bàn tay chống, thân nằm).</summary>
    public sealed class Contact
    {
        public readonly ContactKind Kind;
        /// <summary>null = thân mình.</summary>
        public readonly Side? Side;
        public bool Grounded, Slipping;
        public double Wx, Wy;
        /// <summary>Pháp tuyến, tiếp tuyến của mặt đất tại chỗ chạm.</summary>
        public double Nx, Ny = -1, Tx = 1, Ty;
        /// <summary>Lực ép, lực ma sát, và lực tổng tách theo hai trục.</summary>
        public double Fn, Ft, Fx, Fy;
        public double Mu = .9, Sink;
        /// <summary>Chỗ này gánh bao nhiêu phần trọng lượng.</summary>
        public double Weight;

        internal Contact(ContactKind kind, Side? side, double wx, double wy)
        {
            Kind = kind;
            Side = side;
            Wx = wx;
            Wy = wy;
        }

        internal void Sync(StateSync s, string name)
        {
            s.Enter(name);
            s.Bool(ref Grounded, "grounded");
            s.Bool(ref Slipping, "slipping");
            s.F64(ref Wx, "wx");
            s.F64(ref Wy, "wy");
            s.F64(ref Nx, "nx");
            s.F64(ref Ny, "ny");
            s.F64(ref Tx, "tx");
            s.F64(ref Ty, "ty");
            s.F64(ref Fn, "fn");
            s.F64(ref Ft, "ft");
            s.F64(ref Fx, "fx");
            s.F64(ref Fy, "fy");
            s.F64(ref Mu, "mu");
            s.F64(ref Sink, "sink");
            s.F64(ref Weight, "weight");
            s.Leave();
        }
    }

    /// <summary>Dấu chân: khi trụ thì bàn chân bị KHOÁ tại chỗ, khi vung thì bay theo cung tới chỗ đặt mới.</summary>
    public sealed class FootTrack
    {
        public FootPhase State;
        public double Wx, Wy, StartX, TargetX;
        /// <summary>Đã vung bao lâu, một lần vung dài bao lâu, nhấc cao bao nhiêu.</summary>
        public double T, Dur = .16, LiftH;
        public double SlipAccum;

        internal FootTrack(double x, double y)
        {
            Wx = StartX = TargetX = x;
            Wy = y;
        }

        internal void Sync(StateSync s, string name)
        {
            s.Enter(name);
            s.Enum(ref State, "state");
            s.F64(ref Wx, "wx");
            s.F64(ref Wy, "wy");
            s.F64(ref StartX, "startX");
            s.F64(ref TargetX, "targetX");
            s.F64(ref T, "t");
            s.F64(ref Dur, "dur");
            s.F64(ref LiftH, "liftH");
            s.F64(ref SlipAccum, "slipAccum");
            s.Leave();
        }
    }

    /// <summary>Bộ điều khiển bước chân.</summary>
    public sealed class Gait
    {
        public GaitMode Mode;
        public bool WantSprint, Braking;
        public double SprintFrac;
        /// <summary>Chân nào đang ở trên không, chân nào vừa bước xong.</summary>
        public Side? ActiveSwing;
        public Side LastSwung = Side.Back;
        public double StanceSlipAccum;
        /// <summary>Độ nhún còn lại sau khi đặt chân.</summary>
        public Pair<double> StepShock;
        public readonly Pair<FootTrack> Feet;

        internal Gait(LivingBody b)
        {
            Feet = new Pair<FootTrack>(new FootTrack(b.X + .9, b.Y + 18), new FootTrack(b.X - .9, b.Y + 18));
        }

        internal void Sync(StateSync s, string name)
        {
            s.Enter(name);
            s.Enum(ref Mode, "mode");
            s.Bool(ref WantSprint, "wantSprint");
            s.Bool(ref Braking, "braking");
            s.F64(ref SprintFrac, "sprintFrac");
            s.Maybe(ref ActiveSwing, "activeSwing");
            s.Enum(ref LastSwung, "lastSwung");
            s.F64(ref StanceSlipAccum, "stanceSlipAccum");
            s.Pair(ref StepShock, "stepShock");
            Feet.Front.Sync(s, "feet.front");
            Feet.Back.Sync(s, "feet.back");
            s.Leave();
        }
    }

    /// <summary>Khối lượng, trọng tâm, chỗ tựa, lực chạm đất, nhảy và ngã.</summary>
    public sealed class Locomotion
    {
        /// <summary>Tổng trọng lượng vi điểm ảnh, và khối lượng quy ra kg (cả nước thấm và giáp đá).</summary>
        public double Mass, MassKg = BodyWorld.RefMassKg, MuscleKg = BodyWorld.RefMuscleKg;
        /// <summary>Sức cơ trên mỗi kg, và khối lượng so với người chuẩn.</summary>
        public double MusclePower = 1, MassRatio = 1;
        public double ComX, ComY;
        /// <summary>Điểm bắt: phải đặt chân tới đây thì mới dừng được đà.</summary>
        public double CaptureX;
        public double SupportMin, SupportMax, SupportY;
        /// <summary>Điểm bắt lệch khỏi chỗ tựa bao nhiêu; lệch khỏi vùng chân còn với tới; mức lệch nhỏ nhất kể từ cú đẩy.</summary>
        public double ComErr, CatchErr, CatchBestErr;
        /// <summary>Trọng tâm thật nằm ngoài chỗ tựa bao nhiêu (có tính chỗ sắp đặt chân).</summary>
        public double ComOutside;
        public Footing Footing;
        public int FallDir = 1;
        public double FallTimer;
        public JumpPhase Jump;
        public double JumpTimer;
        public Pair<double> JumpBudget;
        public double CrouchComp, LandingShock;
        /// <summary>Vận tốc ngang mà dáng đi đang cố giữ. Vận tốc thật lệch khỏi số này nghĩa là đang bị xô.</summary>
        public double ExpectedVx;
        public double HandFn, PeakGetupHandFn;
        public bool Slipping;
        public double ActiveMu = .9;
        public double GroundNx, GroundNy = -1;
        public readonly Gait Gait;
        public readonly Contact FrontFoot, BackFoot, FrontHand, BackHand, Torso;
        public readonly Contact[] Contacts;

        internal Locomotion(LivingBody b)
        {
            Mass = b.Plan.Weight;
            ComX = CaptureX = b.X;
            ComY = b.Y + 9;
            SupportMin = b.X - 1.5;
            SupportMax = b.X + 1.5;
            SupportY = b.Y + 18;
            Gait = new Gait(b);
            FrontFoot = new Contact(ContactKind.Foot, Side.Front, b.X, b.Y + 18);
            BackFoot = new Contact(ContactKind.Foot, Side.Back, b.X, b.Y + 18);
            FrontHand = new Contact(ContactKind.Hand, Side.Front, b.X, b.Y + 12);
            BackHand = new Contact(ContactKind.Hand, Side.Back, b.X, b.Y + 12);
            Torso = new Contact(ContactKind.Body, null, b.X, b.Y + 16);
            Contacts = new[] { FrontFoot, BackFoot, FrontHand, BackHand, Torso };
        }

        internal void Sync(StateSync s, string name)
        {
            s.Enter(name);
            s.F64(ref Mass, "mass");
            s.F64(ref MassKg, "massKg");
            s.F64(ref MuscleKg, "muscleKg");
            s.F64(ref MusclePower, "musclePower");
            s.F64(ref MassRatio, "massRatio");
            s.F64(ref ComX, "comX");
            s.F64(ref ComY, "comY");
            s.F64(ref CaptureX, "captureX");
            s.F64(ref SupportMin, "supportMin");
            s.F64(ref SupportMax, "supportMax");
            s.F64(ref SupportY, "supportY");
            s.F64(ref ComErr, "comErr");
            s.F64(ref CatchErr, "catchErr");
            s.F64(ref CatchBestErr, "catchBestErr");
            s.F64(ref ComOutside, "comOutside");
            s.Enum(ref Footing, "footing");
            s.I32(ref FallDir, "fallDir");
            s.F64(ref FallTimer, "fallTimer");
            s.Enum(ref Jump, "jump");
            s.F64(ref JumpTimer, "jumpTimer");
            s.Pair(ref JumpBudget, "jumpBudget");
            s.F64(ref CrouchComp, "crouchComp");
            s.F64(ref LandingShock, "landingShock");
            s.F64(ref ExpectedVx, "expectedVx");
            s.F64(ref HandFn, "handFn");
            s.F64(ref PeakGetupHandFn, "peakGetupHandFn");
            s.Bool(ref Slipping, "slipping");
            s.F64(ref ActiveMu, "activeMu");
            s.F64(ref GroundNx, "groundNx");
            s.F64(ref GroundNy, "groundNy");
            Gait.Sync(s, "gait");
            foreach (Contact c in Contacts) c.Sync(s, "contact");
            s.Leave();
        }
    }
}
