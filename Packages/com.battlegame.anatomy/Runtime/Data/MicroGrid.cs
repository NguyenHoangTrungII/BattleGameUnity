using System;
using System.Collections.Generic;
using Battle.Numerics;
using Battle.State;

namespace Battle.Anatomy
{
    /// <summary>Một ô nằm trên đường viền.</summary>
    public struct HullPoint
    {
        public int X, Y;

        public HullPoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>Vị trí và góc của một lưới tại thời điểm này, đã tính sẵn sin và cos: dùng khi phải đổi toạ độ cho nhiều ô.</summary>
    public readonly struct GridFrame
    {
        readonly double _wx, _wy, _cos, _sin, _pivX, _pivY, _dens, _face;

        internal GridFrame(MicroGrid g)
        {
            _wx = g.Wx;
            _wy = g.Wy;
            _cos = DMath.Cos(g.Ang);
            _sin = DMath.Sin(g.Ang);
            _pivX = g.PivX;
            _pivY = g.PivY;
            _dens = g.Dens;
            _face = g.Face;
        }

        public Point ToWorld(double lx, double ly)
        {
            double ux = (lx - _pivX) / _dens * _face;
            double uy = (ly - _pivY) / _dens;
            return new Point(_wx + ux * _cos - uy * _sin, _wy + ux * _sin + uy * _cos);
        }
    }

    /// <summary>
    /// Lưới vi điểm ảnh: mỗi ô là một mẩu mô có nhiệt, độ ướt, mệt mỏi, ứng suất riêng. Đặt trong thế giới bằng một điểm chốt và một góc.
    /// </summary>
    public class MicroGrid
    {
        public readonly int W, H, Len, PivX, PivY, Dens;
        public double Wx, Wy, Ang, FacingWorldAngle;
        public int Face = 1;
        public readonly byte[] Layer, R, G, B;
        /// <summary>Tải đang đè lên ô, ứng suất (0..255) và độ mệt tích luỹ.</summary>
        public readonly float[] Load, Fatigue;
        public readonly byte[] Stress;
        public readonly float[] Heat, Wet, Soot, Bleed;
        /// <summary>Lộ ra ở vết thương · tiếp xúc không khí ngoài · mặt cắt của chi cụt.</summary>
        public readonly byte[] Exposed, ExtAir, StumpOpen;
        public bool AirDirty = true;
        public int LiveCount, LiveStone;
        public double DryWeight, WetWeight, StoneWeight, MuscleWeight, FatWeight, BoneWeight, LiveWeight, OrigWeight = 1;
        /// <summary>Trọng tâm trong lưới.</summary>
        public double ComLx, ComLy;
        public int OverloadedCount;
        public double AvgFatigue;
        /// <summary>Còn nóng, ướt hay chảy máu thì phải tính mỗi khung; nguội hẳn thì ngủ.</summary>
        public bool Awake;
        /// <summary>Tăng mỗi khi hình đổi, để phần vẽ biết lúc nào phải tô lại.</summary>
        public int Version;

        public MicroGrid(int w, int h, int pivX, int pivY, int dens)
        {
            W = w;
            H = h;
            Len = w * h;
            PivX = pivX;
            PivY = pivY;
            Dens = dens;
            ComLx = pivX;
            ComLy = pivY;
            Layer = new byte[Len];
            R = new byte[Len];
            G = new byte[Len];
            B = new byte[Len];
            Load = new float[Len];
            Stress = new byte[Len];
            Fatigue = new float[Len];
            Heat = new float[Len];
            Wet = new float[Len];
            Soot = new float[Len];
            Bleed = new float[Len];
            Exposed = new byte[Len];
            ExtAir = new byte[Len];
            StumpOpen = new byte[Len];
        }

        public GridFrame Frame => new GridFrame(this);
        public Point ToWorld(double lx, double ly) => Frame.ToWorld(lx, ly);

        public LocalPoint ToLocal(double wx, double wy)
        {
            double dx = wx - Wx;
            double dy = wy - Wy;
            double cs = DMath.Cos(-Ang);
            double sn = DMath.Sin(-Ang);
            return new LocalPoint((dx * cs - dy * sn) * Face * Dens + PivX, (dx * sn + dy * cs) * Dens + PivY);
        }

        /// <summary>Ghi, đọc và băm trạng thái bằng cùng một hàm.</summary>
        internal virtual void Sync(StateSync s)
        {
            s.F64(ref Wx, "wx");
            s.F64(ref Wy, "wy");
            s.F64(ref Ang, "ang");
            s.F64(ref FacingWorldAngle, "facingWorldAngle");
            s.I32(ref Face, "face");
            s.Array(Layer, "layer");
            s.Array(R, "r");
            s.Array(G, "g");
            s.Array(B, "b");
            s.Array(Load, "load");
            s.Array(Fatigue, "fatigue");
            s.Array(Stress, "stress");
            s.Array(Heat, "heat");
            s.Array(Wet, "wet");
            s.Array(Soot, "soot");
            s.Array(Bleed, "bleed");
            s.Array(Exposed, "exposed");
            s.Array(ExtAir, "extAir");
            s.Array(StumpOpen, "stumpOpen");
            s.Bool(ref AirDirty, "airDirty");
            s.I32(ref LiveCount, "liveCount");
            s.I32(ref LiveStone, "liveStone");
            s.F64(ref DryWeight, "dryWeight");
            s.F64(ref WetWeight, "wetWeight");
            s.F64(ref StoneWeight, "stoneWeight");
            s.F64(ref MuscleWeight, "muscleWeight");
            s.F64(ref FatWeight, "fatWeight");
            s.F64(ref BoneWeight, "boneWeight");
            s.F64(ref LiveWeight, "liveWeight");
            s.F64(ref OrigWeight, "origWeight");
            s.F64(ref ComLx, "comLx");
            s.F64(ref ComLy, "comLy");
            s.I32(ref OverloadedCount, "overloadedCount");
            s.F64(ref AvgFatigue, "avgFatigue");
            s.Bool(ref Awake, "awake");
        }
    }

    /// <summary>Một trong 15 đoạn thân. Nhớ cả hình lúc lành để biết đã mất bao nhiêu và để hồi phục.</summary>
    public sealed class BodyPart : MicroGrid
    {
        public readonly PartPlan Plan;
        public readonly PartId Id;
        public int LiveBone, LiveFlesh, LiveTendon;
        /// <summary>Phần xa khớp nhất còn cứng (xương, đá) so với lúc lành: cụt tay thì ngắn lại.</summary>
        public double RigidReach = 1, StoneReach;
        /// <summary>Các điểm trên viền dùng để dò va chạm với địa hình.</summary>
        public readonly List<HullPoint> Hull = new List<HullPoint>();

        internal BodyPart(PartPlan plan) : base(plan.W, plan.H, plan.PivX, plan.PivY, plan.Dens)
        {
            Plan = plan;
            Id = plan.Def.Id;
            Array.Copy(plan.Layer, Layer, Len);
            Array.Copy(plan.R, R, Len);
            Array.Copy(plan.G, G, Len);
            Array.Copy(plan.B, B, Len);
            LiveCount = plan.Cells;
            OrigWeight = LiveWeight = plan.Weight;
        }

        public int Idx => (int)Id;
        public PartDef Def => Plan.Def;
        public byte[] OrigLayer => Plan.Layer;

        internal override void Sync(StateSync s)
        {
            base.Sync(s);
            s.I32(ref LiveBone, "liveBone");
            s.I32(ref LiveFlesh, "liveFlesh");
            s.I32(ref LiveTendon, "liveTendon");
            s.F64(ref RigidReach, "rigidReach");
            s.F64(ref StoneReach, "stoneReach");
            s.Hull(Hull, "hull");
        }
    }

    /// <summary>15 đoạn thân, gọi theo tên hoặc theo bên.</summary>
    public sealed class PartSet
    {
        public readonly BodyPart[] Order;
        public readonly BodyPart Cloak, Torso, Head;
        public readonly Pair<BodyPart> UpperArm, Forearm, Hand, Thigh, Shin, Foot;

        internal PartSet(BodyPart[] order)
        {
            Order = order;
            Cloak = this[PartId.Cloak];
            Torso = this[PartId.Torso];
            Head = this[PartId.Head];
            UpperArm = new Pair<BodyPart>(this[PartId.FrontUpperArm], this[PartId.BackUpperArm]);
            Forearm = new Pair<BodyPart>(this[PartId.FrontForearm], this[PartId.BackForearm]);
            Hand = new Pair<BodyPart>(this[PartId.FrontHand], this[PartId.BackHand]);
            Thigh = new Pair<BodyPart>(this[PartId.FrontThigh], this[PartId.BackThigh]);
            Shin = new Pair<BodyPart>(this[PartId.FrontShin], this[PartId.BackShin]);
            Foot = new Pair<BodyPart>(this[PartId.FrontFoot], this[PartId.BackFoot]);
        }

        public BodyPart this[PartId id] => Order[(int)id];
    }

    /// <summary>Mảnh đã rời khỏi thân: chi đứt, xác. Là một vật rắn nhỏ, nhặt và ném được.</summary>
    public sealed class RigidPiece : MicroGrid, IHoldable
    {
        public double Vx, Vy, Vang;
        public bool Dead;
        /// <summary>Viền thô theo 16 hướng, tính từ điểm chốt.</summary>
        public readonly List<HullPoint> Rim = new List<HullPoint>();
        public HoldKind Kind => RigidKind.Instance;
        public Carry Carry { get; set; }
        public LivingBody HeldBy { get; set; }
        /// <summary>Khối lượng và hình dạng đã tính sẵn cho việc cầm nắm, tính lại khi mảnh thay đổi.</summary>
        internal RigidPhys Phys;

        public RigidPiece(int w, int h, int pivX, int pivY, int dens) : base(w, h, pivX, pivY, dens) { }

        internal void Sync(StateSync s, BodyWorld w)
        {
            base.Sync(s);
            s.F64(ref Vx, "vx");
            s.F64(ref Vy, "vy");
            s.F64(ref Vang, "vang");
            s.Bool(ref Dead, "dead");
            s.Hull(Rim, "rim");
            Carry = s.Maybe(Carry, x => x.Sync(s, w), "carry");
            LivingBody holder = HeldBy;
            w.Ref(s, ref holder, "heldBy");
            HeldBy = holder;
            s.Maybe(ref Phys, x => x.Sync(s), "phys");
        }
    }
}
