using System.Collections.Generic;
using Battle.Model;
using Battle.State;

namespace Battle.Anatomy
{
    /// <summary>Vật mà bàn tay cầm được: mảnh thân rời, nắm đất, đối thủ; module khác thêm loại mới bằng cách cài interface này.</summary>
    public interface IHoldable
    {
        HoldKind Kind { get; }
        /// <summary>Trạng thái lúc bị cầm. null = chưa ai cầm bao giờ.</summary>
        Carry Carry { get; set; }
        LivingBody HeldBy { get; set; }
    }

    public enum HoldMode : byte { None, Lift, Drag }
    public enum SlotMode : byte { Reach, Lift, Drag }

    /// <summary>Tay nắm bằng phím nắm riêng hay bằng chính nút chuột của tay đó.</summary>
    public enum GrabVia : byte { Api, Grab, Button }

    /// <summary>Khối lượng và kích thước của vật đang xét.</summary>
    public struct HoldPhys
    {
        public double MassKg, Inertia;
        /// <summary>Trọng tâm trong toạ độ riêng của vật.</summary>
        public double ComLx, ComLy;
        /// <summary>Hai tay cầm cách nhau bao nhiêu, và bán kính bao.</summary>
        public double Span, Radius;
    }

    /// <summary>Khối lượng của một mảnh rời đã tính sẵn, dùng lại trong tối đa nửa giây.</summary>
    sealed class RigidPhys
    {
        public HoldPhys Value;
        public int Live, Frame;

        internal void Sync(StateSync s)
        {
            s.I32(ref Live, "live");
            s.I32(ref Frame, "frame");
            s.F64(ref Value.MassKg, "massKg");
            s.F64(ref Value.Inertia, "inertia");
            s.F64(ref Value.ComLx, "comLx");
            s.F64(ref Value.ComLy, "comLy");
            s.F64(ref Value.Span, "span");
            s.F64(ref Value.Radius, "radius");
        }
    }

    public struct LocalPoint
    {
        public double Lx, Ly;

        public LocalPoint(double lx, double ly)
        {
            Lx = lx;
            Ly = ly;
        }
    }

    /// <summary>Một bàn tay đang đặt ở đâu trên vật.</summary>
    public sealed class HandHold
    {
        public double Lx, Ly;
        /// <summary>Người chơi xoay cổ tay (lăn chuột).</summary>
        public double WristOffset;

        internal void Sync(StateSync s)
        {
            s.F64(ref Lx, "lx");
            s.F64(ref Ly, "ly");
            s.F64(ref WristOffset, "wristOffset");
        }
    }

    /// <summary>Một mẫu chuyển động của vật đang cầm, để lúc thả biết ném theo hướng nào, mạnh bao nhiêu.</summary>
    public struct KinSample
    {
        public double ComVx, ComVy, ArmRelVx, ArmRelVy, Vang, GripWx, GripWy, ComWx, ComWy;

        internal void Sync(StateSync s)
        {
            s.F64(ref ComVx, "kin.comVx");
            s.F64(ref ComVy, "kin.comVy");
            s.F64(ref ArmRelVx, "kin.armRelVx");
            s.F64(ref ArmRelVy, "kin.armRelVy");
            s.F64(ref Vang, "kin.vang");
            s.F64(ref GripWx, "kin.gripWx");
            s.F64(ref GripWy, "kin.gripWy");
            s.F64(ref ComWx, "kin.comWx");
            s.F64(ref ComWy, "kin.comWy");
        }
    }

    /// <summary>Trạng thái của một vật từ lúc có tay chạm vào.</summary>
    public sealed class Carry
    {
        public LivingBody Holder;
        public Pair<HandHold> Hands;
        public HoldMode Mode;
        public double GripQ = .7;
        /// <summary>Vừa buông một trong hai tay: cú ném vẫn tính sức hai tay trong chốc lát.</summary>
        public double TwoHandGrace;
        public readonly List<KinSample> Kin = new List<KinSample>();
        public double? PrevPinX, PrevPinY, PrevShX, PrevShY;
        public double PrevWx, PrevWy, PrevAng, Vx, Vy, Vang;
        public bool JustPicked;
        public double HitCooldown;
        public LivingBody ThrownBy;
        public double ThrowIgnore, StretchT, Windup, WindupPeak, WindupHold;

        internal void Sync(StateSync s, BodyWorld w)
        {
            w.Ref(s, ref Holder, "holder");
            s.Maybe(ref Hands.Front, x => x.Sync(s), "hands.front");
            s.Maybe(ref Hands.Back, x => x.Sync(s), "hands.back");
            s.Enum(ref Mode, "mode");
            s.F64(ref GripQ, "gripQ");
            s.F64(ref TwoHandGrace, "twoHandGrace");
            s.Kin(Kin);
            s.Maybe(ref PrevPinX, "prevPinX");
            s.Maybe(ref PrevPinY, "prevPinY");
            s.Maybe(ref PrevShX, "prevShX");
            s.Maybe(ref PrevShY, "prevShY");
            s.F64(ref PrevWx, "prevWx");
            s.F64(ref PrevWy, "prevWy");
            s.F64(ref PrevAng, "prevAng");
            s.F64(ref Vx, "vx");
            s.F64(ref Vy, "vy");
            s.F64(ref Vang, "vang");
            s.Bool(ref JustPicked, "justPicked");
            s.F64(ref HitCooldown, "hitCooldown");
            w.Ref(s, ref ThrownBy, "thrownBy");
            s.F64(ref ThrowIgnore, "throwIgnore");
            s.F64(ref StretchT, "stretchT");
            s.F64(ref Windup, "windup");
            s.F64(ref WindupPeak, "windupPeak");
            s.F64(ref WindupHold, "windupHold");
        }
    }

    /// <summary>Một nắm đất, sỏi hay bùn đã bốc khỏi địa hình. Ném trúng gì thì vỡ, đúng số ô đã bốc trở về thế giới.</summary>
    public sealed class Clump : IHoldable
    {
        public byte Mat;
        public int Cells;
        public double MassKg, Radius, Wx, Wy, Vx, Vy, Ang, Vang;
        public int Color;
        public bool Dead;
        public HoldKind Kind => ClumpKind.Instance;
        public Carry Carry { get; set; }
        public LivingBody HeldBy { get; set; }

        internal void Sync(StateSync s, BodyWorld w)
        {
            s.U8(ref Mat, "mat");
            s.I32(ref Cells, "cells");
            s.F64(ref MassKg, "massKg");
            s.F64(ref Radius, "radius");
            s.F64(ref Wx, "wx");
            s.F64(ref Wy, "wy");
            s.F64(ref Vx, "vx");
            s.F64(ref Vy, "vy");
            s.F64(ref Ang, "ang");
            s.F64(ref Vang, "vang");
            s.I32(ref Color, "color");
            s.Bool(ref Dead, "dead");
            Carry = s.Maybe(Carry, x => x.Sync(s, w), "carry");
            LivingBody holder = HeldBy;
            w.Ref(s, ref holder, "heldBy");
            HeldBy = holder;
        }
    }

    /// <summary>Một bàn tay đang với tới hoặc đang cầm gì.</summary>
    public sealed class HandSlot
    {
        public SlotMode Mode;
        public GrabVia Via;
        public bool Locked, Joined;
        public double T;
        /// <summary>null = đang với tới một ô địa hình (Tx, Ty, Mat).</summary>
        public IHoldable Obj;
        public double Tx, Ty, Lx, Ly;
        public byte Mat;

        internal void Sync(StateSync s, BodyWorld w)
        {
            s.Enum(ref Mode, "mode");
            s.Enum(ref Via, "via");
            s.Bool(ref Locked, "locked");
            s.Bool(ref Joined, "joined");
            s.F64(ref T, "t");
            w.Ref(s, ref Obj, "obj");
            s.F64(ref Tx, "tx");
            s.F64(ref Ty, "ty");
            s.F64(ref Lx, "lx");
            s.F64(ref Ly, "ly");
            s.U8(ref Mat, "mat");
        }
    }

    /// <summary>Hai bàn tay cầm nắm của một cơ thể.</summary>
    public sealed class Grasp
    {
        public Pair<HandSlot> Hands;
        public Pair<bool> PrevButton;
        public bool PrevGrab, PrevLock;
        public Point Cursor;
        /// <summary>Tay đang bận cầm: không đấm, không va vào địa hình.</summary>
        public Pair<bool> Busy;
        /// <summary>Vật đang nhấc nặng bao nhiêu và trọng tâm của nó ở đâu: người phải ngả ra sau bù lại. Kg = 0 là tay không.</summary>
        public double LoadKg, LoadX, LoadY;

        internal Grasp(LivingBody b) { Cursor = new Point(b.X, b.Y + 7); }

        public HandSlot this[Side side] => Hands[side];

        internal void Sync(StateSync s, BodyWorld w, string name)
        {
            s.Enter(name);
            s.Maybe(ref Hands.Front, x => x.Sync(s, w), "hands.front");
            s.Maybe(ref Hands.Back, x => x.Sync(s, w), "hands.back");
            s.Pair(ref PrevButton, "prevButton");
            s.Bool(ref PrevGrab, "prevGrab");
            s.Bool(ref PrevLock, "prevLock");
            s.Point(ref Cursor, "cursor");
            s.Pair(ref Busy, "busy");
            s.F64(ref LoadKg, "loadKg");
            s.F64(ref LoadX, "loadX");
            s.F64(ref LoadY, "loadY");
            s.Leave();
        }
    }

    /// <summary>Số liệu chung của việc cầm nắm (grasp.json).</summary>
    public sealed class GraspRules
    {
        /// <summary>Người chuẩn nhấc được bao nhiêu kg bằng một tay, hai tay.</summary>
        public readonly double OneHandKg, TwoHandKg;
        /// <summary>Kéo lê được gấp mấy lần sức nhấc.</summary>
        public readonly double PullScale;
        /// <summary>Lòng bàn tay cách chỗ nắm bao nhiêu ô thì nắm được; với tối đa bao lâu; kéo quá tầm bao nhiêu ô thì tuột.</summary>
        public readonly double AttachDistance, ReachSeconds, SlipStretch;
        /// <summary>Một nắm bao nhiêu ô với một tay, hai tay.</summary>
        public readonly int ScoopOne, ScoopTwo;
        /// <summary>Nóng hơn mức này thì bỏng tay.</summary>
        public readonly double HotHeat;
        public readonly int MaxClumps;

        internal GraspRules(Json j)
        {
            OneHandKg = j.Num("oneHandKg");
            TwoHandKg = j.Num("twoHandKg");
            PullScale = j.Num("pullScale");
            AttachDistance = j.Num("attachDistance");
            ReachSeconds = j.Num("reachSeconds");
            SlipStretch = j.Num("slipStretch");
            ScoopOne = j.Int("scoopOneHand");
            ScoopTwo = j.Int("scoopTwoHands");
            HotHeat = j.Num("hotHeat");
            MaxClumps = j.Int("maxClumps");
            j.Done();
        }
    }
}
