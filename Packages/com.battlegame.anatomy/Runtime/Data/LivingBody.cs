using Battle.State;

namespace Battle.Anatomy
{
    /// <summary>
    /// Một cơ thể sống: khung xương có lò xo, 15 đoạn thân bằng vi điểm ảnh, máu, hơi thở, dáng đi, thăng bằng, bốn chi và hai bàn tay.
    /// Chỉ giữ trạng thái; mọi cách tính nằm ở các lớp *Ops của <see cref="BodyWorld"/>.
    /// </summary>
    public sealed class LivingBody : IHoldable
    {
        /// <summary>Khung đứng chuẩn, tính từ đỉnh đầu xuống gót (ô lưới).</summary>
        public const double StandWidth = 9, StandHeight = 18;

        public readonly int Id;
        public readonly BodyPlan Plan;
        public readonly Skeleton Skeleton;
        public readonly PartSet Parts;
        /// <summary>Mối nối nào giữa các đoạn còn nguyên (1 = còn).</summary>
        public readonly byte[] SeamAlive;

        /// <summary>Mép trên của khung đứng, giữa thân. Chân chạm đất ở Y + 18.</summary>
        public double X, Y, Vx, Vy;
        public int Face;
        public bool Ground;

        /// <summary>Não, tim, phổi, tuỷ sống còn bao nhiêu phần so với lúc lành.</summary>
        public double BrainFrac = 1, HeartFrac = 1, LungFrac = 1, SpineFrac = 1;
        public double Blood = 100, Oxygen = 100;
        public bool Alive = true;
        /// <summary>Vì sao chết, để hiện lên màn hình.</summary>
        public string Fatal = "";
        public Posture Posture = Posture.Stand;
        /// <summary>Sức đi còn lại, 0..1.</summary>
        public double MoveCap = 1;
        /// <summary>Nhịp của dáng đi, nhảy lò cò, bò và áo choàng đung đưa.</summary>
        public double WalkCycle, HopPhase, CrawlPhase, WindSway;

        public readonly Locomotion Locomotion;
        public readonly Reflex Reflex;
        public readonly Balance Balance;
        public readonly Limbs Limbs;
        public readonly Grasp Grasp;

        // ---- khi chính cơ thể này bị người khác túm
        public HoldKind Kind => BodyKind.Instance;
        public Carry Carry { get; set; }
        public LivingBody HeldBy { get; set; }

        internal LivingBody(int id, BodyPlan plan, double x, double y, int face)
        {
            Id = id;
            Plan = plan;
            X = x;
            Y = y;
            Face = face;
            Skeleton = new Skeleton(plan.Def);
            var parts = new BodyPart[plan.Parts.Length];
            for (int k = 0; k < parts.Length; k++) parts[k] = new BodyPart(plan.Parts[k]);
            Parts = new PartSet(parts);
            SeamAlive = new byte[plan.Seams?.Length ?? 0];
            for (int k = 0; k < SeamAlive.Length; k++) SeamAlive[k] = 1;
            Locomotion = new Locomotion(this);
            Reflex = new Reflex(this);
            Balance = new Balance();
            Limbs = new Limbs(this);
            Grasp = new Grasp(this);
        }

        public bool Down => Locomotion.Footing == Footing.Fallen || Locomotion.Footing == Footing.Getup;

        internal void Sync(StateSync s, BodyWorld w)
        {
            Skeleton.Sync(s, "skeleton");
            foreach (BodyPart p in Parts.Order)
            {
                s.Enter(p.Id.ToString());
                p.Sync(s);
                s.Leave();
            }
            s.Array(SeamAlive, "seamAlive");
            s.F64(ref X, "x");
            s.F64(ref Y, "y");
            s.F64(ref Vx, "vx");
            s.F64(ref Vy, "vy");
            s.I32(ref Face, "face");
            s.Bool(ref Ground, "ground");
            s.F64(ref BrainFrac, "brainFrac");
            s.F64(ref HeartFrac, "heartFrac");
            s.F64(ref LungFrac, "lungFrac");
            s.F64(ref SpineFrac, "spineFrac");
            s.F64(ref Blood, "blood");
            s.F64(ref Oxygen, "oxygen");
            s.Bool(ref Alive, "alive");
            s.Str(ref Fatal);
            s.Enum(ref Posture, "posture");
            s.F64(ref MoveCap, "moveCap");
            s.F64(ref WalkCycle, "walkCycle");
            s.F64(ref HopPhase, "hopPhase");
            s.F64(ref CrawlPhase, "crawlPhase");
            s.F64(ref WindSway, "windSway");
            Locomotion.Sync(s, "locomotion");
            Reflex.Sync(s, "reflex");
            Balance.Sync(s, "balance");
            Limbs.Sync(s, "limbs");
            Grasp.Sync(s, w, "grasp");
            Carry = s.Maybe(Carry, x => x.Sync(s, w), "carry");
            LivingBody holder = HeldBy;
            w.Ref(s, ref holder, "heldBy");
            HeldBy = holder;
        }
    }
}
