using System;
using System.Collections.Generic;
using Battle.State;

namespace Battle.Anatomy
{
    /// <summary>Điều kiện của một khung cho các phần gọi sau bước thân (đòn tay chân, vũ khí…).</summary>
    public interface IBodyExtension
    {
        /// <summary>Sau khi tay chân đã có đích, trước khi tính tư thế: đổi đích của tay (giơ tay niệm phép, cầm vũ khí…).</summary>
        void Aim(LivingBody body, in BodyInput input, double dt);
        /// <summary>Sau khi tay chân đã tới nơi: gây đòn lên những thứ module này không biết.</summary>
        void Struck(LivingBody body, in BodyInput input, double dt);
    }

    /// <summary>
    /// Engine cơ thể: giữ mọi thân, mảnh rời, nắm vật chất và mọi lớp tính toán. Ngoài <see cref="IBodyHost"/> ra không cần gì khác.
    /// <para>Mỗi khung: <see cref="StepWorld"/> một lần, rồi <see cref="Step"/> cho từng thân.</para>
    /// </summary>
    public sealed class BodyWorld
    {
        public const double RefMassKg = 68, RefMuscleKg = 20, Gravity = 260;

        public readonly BodyDef Def;
        public readonly IBodyHost Host;
        /// <summary>Mọi cơ thể đang ở trong trận, theo thứ tự cố định.</summary>
        public readonly List<LivingBody> Bodies = new List<LivingBody>();
        /// <summary>Chi đứt, xác, mảnh vỡ.</summary>
        public readonly List<RigidPiece> Pieces = new List<RigidPiece>();
        /// <summary>Nắm đất, sỏi, bùn đang cầm hoặc đang bay.</summary>
        public readonly List<Clump> Clumps = new List<Clump>();
        public readonly List<IBodyExtension> Extensions = new List<IBodyExtension>();
        /// <summary>Những loại vật bàn tay cầm được, xếp theo độ ưu tiên.</summary>
        public readonly List<HoldKind> Holdables = new List<HoldKind> { ClumpKind.Instance, RigidKind.Instance, BodyKind.Instance };
        public int Frame;
        /// <summary>Khung mà các vật rời đã bước gần nhất.</summary>
        internal int WorldFrame;
        /// <summary>Khung thế giới mà cơ thể được phép ở trong (ô lưới).</summary>
        public int Width = 480, Height = 256;

        internal readonly HullOps Hull;
        internal readonly TissueOps Tissue;
        internal readonly ConnectivityOps Connectivity;
        internal readonly SkeletonOps Skeleton;
        internal readonly BiologyOps Biology;
        internal readonly LoadOps Load;
        internal readonly SlashOps Slashes;
        internal readonly CrushOps Crushes;
        internal readonly ContactOps Contacts;
        internal readonly CollisionOps Collision;
        internal readonly LocomotionOps Locomotion;
        internal readonly PoseOps Pose;
        internal readonly ClimbOps Climb;
        internal readonly ReflexOps Reflex;
        internal readonly BalanceOps Balance;
        internal readonly GripOps Grips;
        internal readonly ArmPoseOps ArmPose;
        internal readonly LimbOps Limbs;
        internal readonly HandOps Hands;
        internal readonly GraspOps Grasp;
        internal readonly LiftOps Lift;
        internal readonly DragOps Drag;
        internal readonly LooseOps Loose;
        internal readonly PieceOps Fallen;
        readonly LivingBody[] _one = new LivingBody[1];
        readonly List<LivingBody> _others = new List<LivingBody>();

        public BodyWorld(BodyDef def, IBodyHost host)
        {
            Def = def;
            Host = host;
            Hull = new HullOps();
            Tissue = new TissueOps(this);
            Connectivity = new ConnectivityOps(this);
            Skeleton = new SkeletonOps(this);
            Biology = new BiologyOps(this);
            Load = new LoadOps(this);
            Slashes = new SlashOps(this);
            Crushes = new CrushOps(this);
            Contacts = new ContactOps(this);
            Collision = new CollisionOps(this);
            Locomotion = new LocomotionOps(this);
            Pose = new PoseOps(this);
            Climb = new ClimbOps(this);
            Reflex = new ReflexOps(this);
            Balance = new BalanceOps(this);
            Grips = new GripOps(this);
            ArmPose = new ArmPoseOps(this);
            Limbs = new LimbOps(this);
            Hands = new HandOps(this);
            Grasp = new GraspOps(this);
            Lift = new LiftOps(this);
            Drag = new DragOps(this);
            Loose = new LooseOps(this);
            Fallen = new PieceOps(this);
        }

        /// <summary>Tạo một cơ thể đứng ở (x, y) = giữa thân, mép trên đầu. Chưa thêm vào <see cref="Bodies"/>.</summary>
        public LivingBody Create(int id, string build, double x, double y, int face)
        {
            var b = new LivingBody(id, Def.Plan(build), x, y, face);
            Connectivity.Refresh(b);
            SkeletonOps.SolveForward(b);
            Locomotion.ComputeCom(b);
            return b;
        }

        public void Clear()
        {
            Bodies.Clear();
            Pieces.Clear();
            Clumps.Clear();
        }

        // ------------------------------------------------------------------------------------------------ mỗi khung
        /// <summary>Vật vừa ném và nắm đất đang bay. Gọi một lần mỗi khung, trước khi bước các thân.</summary>
        public void StepWorld(double dt)
        {
            WorldFrame = Frame;
            Loose.Step(dt);
        }

        /// <summary>Chi đứt và xác rơi, lăn, nằm xuống. Tách khỏi <see cref="StepWorld"/> vì bản JS trong trận không có phần này.</summary>
        public void StepPieces(double dt) => Fallen.Step(dt);

        /// <summary>Một khung của một cơ thể: đi đứng và tay chân, rồi máu và lửa, rồi (bốn khung một lần) chịu tải.</summary>
        public void Step(LivingBody b, in BodyInput input, double dt)
        {
            Move(b, input, dt);
            Live(b, dt);
        }

        public void Move(LivingBody b, in BodyInput input, double dt) => Locomotion.Step(b, input, dt);

        public void Live(LivingBody b, double dt)
        {
            Biology.Step(b, dt);
            if ((Frame + b.Id) % 4 == 0) Load.Step(b, dt);
        }

        // ------------------------------------------------------------------------------------------------ lưu và nạp
        /// <summary>
        /// Toàn bộ trạng thái của mọi cơ thể và vật rời, ghi và đọc bằng cùng một hàm. Mảnh và nắm đã hỏng thì bỏ qua.
        /// </summary>
        public void Sync(StateSync s)
        {
            s.I32(ref WorldFrame, "worldFrame");
            MakeBodies(s);
            MakePieces(s);
            int clumps = s.Count(Clumps.FindAll(c => !c.Dead).Count, "clumps");
            if (s.Reading)
            {
                Clumps.Clear();
                for (int k = 0; k < clumps; k++) Clumps.Add(new Clump());
            }
            foreach (LivingBody b in Bodies) Section(s, "b" + b.Id, () => b.Sync(s, this));
            foreach (RigidPiece r in Pieces)
                if (!r.Dead) Section(s, "piece", () => r.Sync(s, this));
            foreach (Clump c in Clumps)
                if (!c.Dead) Section(s, "clump", () => c.Sync(s, this));
        }

        static void Section(StateSync s, string name, Action body)
        {
            s.Enter(name);
            body();
            s.Leave();
        }

        /// <summary>Danh tính của từng thân ghi trước, để phần sau trỏ được tới nhau (ai đang túm ai).</summary>
        void MakeBodies(StateSync s)
        {
            int n = s.Count(Bodies.Count, "bodies");
            if (s.Reading) Bodies.Clear();
            for (int k = 0; k < n; k++)
            {
                int id = s.Reading ? 0 : Bodies[k].Id;
                string build = s.Reading ? null : Bodies[k].Plan.Build.Key;
                s.I32(ref id, "id");
                s.Str(ref build);
                if (s.Reading) Bodies.Add(new LivingBody(id, Def.Plan(build), 0, 0, 1));
            }
        }

        void MakePieces(StateSync s)
        {
            int n = s.Count(Pieces.FindAll(r => !r.Dead).Count, "pieces");
            int at = 0;
            if (s.Reading) Pieces.Clear();
            for (int k = 0; k < n; k++)
            {
                RigidPiece r = null;
                while (!s.Reading && (r = Pieces[at++]).Dead) { }
                int w = r?.W ?? 0;
                int h = r?.H ?? 0;
                int px = r?.PivX ?? 0;
                int py = r?.PivY ?? 0;
                int dens = r?.Dens ?? 1;
                s.I32(ref w, "w");
                s.I32(ref h, "h");
                s.I32(ref px, "pivX");
                s.I32(ref py, "pivY");
                s.I32(ref dens, "dens");
                if (s.Reading) Pieces.Add(new RigidPiece(w, h, px, py, dens));
            }
        }

        internal void Ref(StateSync s, ref LivingBody b, string label)
        {
            int at = b == null ? -1 : Bodies.IndexOf(b);
            s.I32(ref at, label);
            if (s.Reading) b = at < 0 ? null : Bodies[at];
        }

        /// <summary>Vật đang cầm: loại và số thứ tự. Vật đã hỏng thì coi như không có.</summary>
        internal void Ref(StateSync s, ref IHoldable o, string label)
        {
            int kind = -1, at = 0;
            if (!s.Reading && o != null && o.Kind.Alive(o))
            {
                kind = o.Kind.Code;
                at = o.Kind.IndexOf(this, o);
            }
            s.I32(ref kind, label + ".kind");
            s.I32(ref at, label + ".at");
            if (s.Reading) o = kind < 0 ? null : Holdables.Find(x => x.Code == kind).At(this, at);
        }

        /// <summary>
        /// Phần "đang ở trong tay ai" của một vật do module khác giữ (vũ khí…). Gọi sau khi <see cref="Sync"/> đã dựng xong mọi cơ thể.
        /// </summary>
        public void SyncCarry(StateSync s, IHoldable o)
        {
            o.Carry = s.Maybe(o.Carry, x => x.Sync(s, this), "carry");
            LivingBody holder = o.HeldBy;
            Ref(s, ref holder, "heldBy");
            o.HeldBy = holder;
        }

        // ------------------------------------------------------------------------------------------------ tác động từ ngoài
        IReadOnlyList<LivingBody> Only(LivingBody b)
        {
            _one[0] = b;
            return _one;
        }

        /// <summary>Mọi thân còn sống trừ thân này.</summary>
        internal IReadOnlyList<LivingBody> Others(LivingBody b)
        {
            _others.Clear();
            foreach (LivingBody e in Bodies)
                if (e != b && e.Alive) _others.Add(e);
            return _others;
        }

        /// <summary>Đẩy: đổi vận tốc, và phản xạ giữ thăng bằng sẽ phản ứng. <paramref name="spin"/> làm mình xoay.</summary>
        public void Push(LivingBody b, double dvx, double dvy = 0, double spin = 0) => Locomotion.Push(b, dvx, dvy, spin);

        public SlashResult Slash(LivingBody b, in Slash slash) => Slashes.Run(Only(b), slash);

        /// <summary>Đòn đập vào (x, y).</summary>
        public bool Crush(LivingBody b, double x, double y, double vx, double vy, double radius, double force, string label)
            => Crushes.Run(Only(b), Pieces, x, y, vx, vy, radius, force, label);

        /// <summary>Nung nóng quanh một điểm, power 0..255 độ nóng cộng thêm ở tâm.</summary>
        public bool Heat(LivingBody b, double x, double y, double radius, double power)
        {
            bool touched = false;
            if (b.Alive)
                foreach (BodyPart p in b.Parts.Order) touched |= Biology.Heat(p, x, y, radius, power);
            foreach (RigidPiece r in Pieces)
                if (!r.Dead) touched |= Biology.Heat(r, x, y, radius, power);
            return touched;
        }

        /// <summary>Tạt nước quanh một điểm.</summary>
        public bool Wet(LivingBody b, double x, double y, double radius, double amount)
        {
            bool touched = false;
            if (b.Alive)
                foreach (BodyPart p in b.Parts.Order) touched |= Biology.Wet(p, x, y, radius, amount);
            foreach (RigidPiece r in Pieces)
                if (!r.Dead) touched |= Biology.Wet(r, x, y, radius, amount);
            return touched;
        }

        /// <summary>Chết ngay, không cần vết thương chí mạng: cả người đổ xuống thành xác, văng theo (vx, vy).</summary>
        public void Kill(LivingBody b, double vx, double vy)
        {
            if (!b.Alive) return;
            b.Blood = 0;
            Connectivity.Solve(b, new Point(vx, vy));
        }

        public int CoatStone(LivingBody b, double x, double y, double radius) => Biology.CoatStone(b, x, y, radius);
        public bool Heal(LivingBody b, double x, double y, double radius) => Biology.Heal(b, x, y, radius);

        // ------------------------------------------------------------------------------------------------ hỏi từ ngoài
        /// <summary>Tay còn dùng được: vai chưa đứt, cổ tay chưa liệt, bàn tay còn mô và cả cánh tay còn đỡ được ít nhất 20 %.</summary>
        public bool ArmUsable(LivingBody b, Side side) => Hands.Usable(b, side);
        public Point Palm(LivingBody b, Side side) => Hands.Palm(b, side);
        /// <summary>Cánh tay còn đỡ được bao nhiêu so với lúc lành, 0..1.</summary>
        public double ArmSupport(LivingBody b, Side side) => Skeleton.ArmSupport(b, side);
        /// <summary>Đang nắm một vật kẹt cứng mà người đi ra quá tầm tay thì tuột. Gọi mỗi khung; true = vừa tuột.</summary>
        public bool SlipOff(LivingBody b, IHoldable o, double dt) => Drag.SlipOff(b, o, dt);
        /// <summary>Tay với tới điểm này không; đứng thì được khuỵu và nghiêng người.</summary>
        public bool CanReach(LivingBody b, Side side, double x, double y, double pad) => Hands.CanReach(b, side, x, y, pad);
        /// <summary>Từ vai tới lòng bàn tay khi duỗi thẳng.</summary>
        public double ArmLength(LivingBody b, Side side) => GripOps.ArmLength(b, side);
        /// <summary>Vật rời gần con trỏ mà tay này nắm được.</summary>
        public Candidate? NearestObject(LivingBody b, Side side, double x, double y) => Hands.Nearest(b, side, x, y, false);
        /// <summary>Mặt rắn gần (x, y) nhất mà tay bám được.</summary>
        public Surface? SurfaceNear(double x, double y) => Grips.SurfaceNear(x, y, 2);

        /// <summary>Chi này đang vung đủ mạnh thành một đòn không, và mạnh bao nhiêu.</summary>
        public bool StrikeForce(LivingBody b, LimbTrack limb, ContactKind kind, out double force, out bool charged)
            => Limbs.StrikeForce(b, limb, kind, out force, out charged);

        /// <summary>Phản lực của đòn dội ngược lên người đánh.</summary>
        public void Recoil(LivingBody b, LimbTrack limb, ContactKind kind, int dir, double force) =>
            Limbs.Recoil(b, limb, kind, dir, force);

        /// <summary>Nắm đất đá vỡ ra, trả đủ số ô về thế giới.</summary>
        public void Burst(Clump clump) => Loose.Burst(clump);
    }
}
