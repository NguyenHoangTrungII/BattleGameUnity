using System;

namespace Battle.Anatomy
{
    /// <summary>Hai bên của cơ thể khi nhìn nghiêng: bên trước (gần người xem) và bên sau.</summary>
    public enum Side : byte { Front, Back }

    /// <summary>15 đoạn thân, xếp theo thứ tự vẽ từ sau ra trước.</summary>
    public enum PartId : byte
    {
        Cloak, BackUpperArm, BackForearm, BackHand, BackThigh, BackShin, BackFoot, Torso, Head, FrontThigh, FrontShin, FrontFoot,
        FrontUpperArm, FrontForearm, FrontHand
    }

    public enum JointId : byte
    {
        Cloak, Neck, BackShoulder, BackElbow, BackWrist, FrontShoulder, FrontElbow, FrontWrist, BackHip, BackKnee, BackAnkle, FrontHip,
        FrontKnee, FrontAnkle
    }

    /// <summary>Chuỗi khớp: gãy ở gốc thì cả chuỗi phía ngoài yếu theo.</summary>
    public enum Chain : byte { Cloak, Head, BackArm, FrontArm, BackLeg, FrontLeg }

    /// <summary>Tình trạng một khớp, từ lành tới đứt lìa.</summary>
    public enum JointHealth : byte { Ok, Strained, Weak, Limp, Severed }

    /// <summary>Cách thân còn đi lại được: đứng, què một chân, bò, nằm bất động, chết.</summary>
    public enum Posture : byte { Stand, Limp, Crawl, Immobile, Dead }

    /// <summary>Thăng bằng: vững, loạng choạng, đã ngã, đang đứng dậy.</summary>
    public enum Footing : byte { Balanced, Stumble, Fallen, Getup }

    public enum JumpPhase : byte { None, Crouch, Extend }
    public enum GaitMode : byte { Idle, Walk, Sprint, Brake }
    public enum FootPhase : byte { Stance, Swing }
    public enum ContactKind : byte { Foot, Hand, Body }

    /// <summary>Sáu pha đứng dậy: chạm đất, tìm điểm tựa, dồn trọng lượng, đặt bàn chân, đẩy người lên, đưa trọng tâm về giữa.</summary>
    public enum GetupPhase : byte { None, GroundContact, FindSupport, ShiftWeight, PlantFoot, PushUp, CenterCom }
    public enum GetupMethod : byte { HandsAndLegs, OneArm, KneeRoll, OneLeg }

    /// <summary>Đang tựa trên gì.</summary>
    public enum SupportKind : byte { Feet, SingleFoot, HandsAndFeet, Knees, Body }

    public enum ClimbSurface : byte { Wall, Floor, Ceiling }
    public enum MantlePhase : byte { PullUp, PushOver }
    public enum HopPhase : byte { Drop, Hop }
    public enum HopWay : byte { Up, Down }

    /// <summary>Lớp độ sâu của thân, từ người xem vào trong. Nhát chém có thể chỉ nhắm một lớp.</summary>
    public enum DepthLayer : byte { Auto, Front, Core, Back }

    /// <summary>Mã mô trong lưới vi điểm ảnh của thân. Số liệu từng loại ở body.json.</summary>
    public static class Tissue
    {
        public const byte Empty = 0, Bone = 1, Spine = 2, Cartilage = 3, Tendon = 4, Brain = 5, Heart = 6, Lung = 7, Flesh = 8, Fat = 9,
            Skin = 10,
            Cloth = 11, Stone = 12;

        public const int Count = 13;

        internal static readonly string[] Keys = { "empty", "bone", "spine", "cartilage", "tendon", "brain", "heart", "lung", "flesh",
            "fat",
            "skin", "cloth", "stone" };
    }

    /// <summary>Một cặp trước/sau.</summary>
    public struct Pair<T>
    {
        public T Front, Back;

        public Pair(T front, T back)
        {
            Front = front;
            Back = back;
        }

        public T this[Side side]
        {
            readonly get => side == Side.Front ? Front : Back;
            set
            {
                if (side == Side.Front) Front = value; else Back = value;
            }
        }
    }

    public static class Sides
    {
        public static readonly Side[] All = { Side.Front, Side.Back };
        public static Side Other(this Side s) => s == Side.Front ? Side.Back : Side.Front;

        public static PartId Hand(this Side s) => s == Side.Front ? PartId.FrontHand : PartId.BackHand;
        public static PartId Foot(this Side s) => s == Side.Front ? PartId.FrontFoot : PartId.BackFoot;
        public static PartId Thigh(this Side s) => s == Side.Front ? PartId.FrontThigh : PartId.BackThigh;
        public static PartId Shin(this Side s) => s == Side.Front ? PartId.FrontShin : PartId.BackShin;

        public static bool IsUpperArm(PartId p) => p == PartId.FrontUpperArm || p == PartId.BackUpperArm;
        public static bool IsArm(PartId p) => p >= PartId.FrontUpperArm || p >= PartId.BackUpperArm && p <= PartId.BackHand;
        public static bool IsShin(PartId p) => p == PartId.FrontShin || p == PartId.BackShin;
        public static bool IsFoot(PartId p) => p == PartId.FrontFoot || p == PartId.BackFoot;

        /// <summary>Đoạn thân thuộc chuỗi tay chân bên nào; đầu, mình, áo choàng thì không thuộc bên nào.</summary>
        public static Side? Of(PartId part)
        {
            if (part >= PartId.BackUpperArm && part <= PartId.BackFoot) return Side.Back;
            return part >= PartId.FrontThigh ? Side.Front : (Side?)null;
        }
    }

    /// <summary>Một điểm trong thế giới (đơn vị: ô lưới).</summary>
    public struct Point
    {
        public double X, Y;

        public Point(double x, double y)
        {
            X = x;
            Y = y;
        }
    }
}
