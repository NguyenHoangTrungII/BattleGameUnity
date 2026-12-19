using Battle.State;

namespace Battle.Anatomy
{
    /// <summary>
    /// Một khớp: lò xo có cản kéo góc hiện tại về góc mong muốn. Gân, cơ, sụn quanh khớp hỏng bao nhiêu thì lò xo yếu bấy nhiêu.
    /// Góc 0 = đoạn thân thẳng theo đoạn cha; dương = đưa ra trước mặt.
    /// </summary>
    public sealed class Joint
    {
        public readonly JointDef Def;
        public double Angle, TargetAngle, AngVel;
        /// <summary>Quán tính hiện tại của đoạn thân (cả nước và giáp đá) và phần cộng thêm do tay đang cầm vật.</summary>
        public double Inertia, CarryInertia;
        /// <summary>0..1: cơ còn kéo được bao nhiêu, và khớp còn nguyên bao nhiêu.</summary>
        public double MotorStrength = 1, Integrity = 1;
        public JointHealth Health;
        /// <summary>Số mối nối giữa hai đoạn hiện còn.</summary>
        public int LiveSeams = 1;
        /// <summary>Mô-men từ ngoài trong khung này (cú đánh, phản lực).</summary>
        public double ExtTorque;
        /// <summary>Vị trí khớp và góc của đoạn con trong thế giới. FacingWorldAngle chưa lật theo hướng mặt.</summary>
        public double Wx, Wy, WorldAngle, FacingWorldAngle;

        internal Joint(JointDef def)
        {
            Def = def;
            Inertia = def.BaseInertia;
        }

        public double Len => Def.Len;
        public double MinAngle => Def.MinAngle;
        public double MaxAngle => Def.MaxAngle;

        internal void Sync(StateSync s, string name)
        {
            s.Enter(name);
            s.F64(ref Angle, "angle");
            s.F64(ref TargetAngle, "targetAngle");
            s.F64(ref AngVel, "angVel");
            s.F64(ref Inertia, "inertia");
            s.F64(ref CarryInertia, "carryInertia");
            s.F64(ref MotorStrength, "motorStrength");
            s.F64(ref Integrity, "integrity");
            s.Enum(ref Health, "health");
            s.I32(ref LiveSeams, "liveSeams");
            s.F64(ref ExtTorque, "extTorque");
            s.F64(ref Wx, "wx");
            s.F64(ref Wy, "wy");
            s.F64(ref WorldAngle, "worldAngle");
            s.F64(ref FacingWorldAngle, "facingWorldAngle");
            s.Leave();
        }
    }

    /// <summary>14 khớp, gọi theo tên hoặc theo bên.</summary>
    public sealed class JointSet
    {
        /// <summary>Thứ tự tính động học: cha trước, con sau.</summary>
        public readonly Joint[] Order;
        public readonly Joint Cloak, Neck;
        public readonly Pair<Joint> Shoulder, Elbow, Wrist, Hip, Knee, Ankle;
        readonly Joint[] _byChild = new Joint[BodyDef.PartCount];

        internal JointSet(JointDef[] defs)
        {
            Order = new Joint[defs.Length];
            for (int k = 0; k < defs.Length; k++)
            {
                Order[k] = new Joint(defs[k]);
                _byChild[(int)defs[k].Child] = Order[k];
            }
            Cloak = this[JointId.Cloak];
            Neck = this[JointId.Neck];
            Shoulder = new Pair<Joint>(this[JointId.FrontShoulder], this[JointId.BackShoulder]);
            Elbow = new Pair<Joint>(this[JointId.FrontElbow], this[JointId.BackElbow]);
            Wrist = new Pair<Joint>(this[JointId.FrontWrist], this[JointId.BackWrist]);
            Hip = new Pair<Joint>(this[JointId.FrontHip], this[JointId.BackHip]);
            Knee = new Pair<Joint>(this[JointId.FrontKnee], this[JointId.BackKnee]);
            Ankle = new Pair<Joint>(this[JointId.FrontAnkle], this[JointId.BackAnkle]);
        }

        public Joint this[JointId id] => Order[(int)id];
        /// <summary>Khớp nối đoạn <paramref name="part"/> vào đoạn cha. Mình là gốc nên không có.</summary>
        public Joint Of(PartId part) => _byChild[(int)part];
    }

    /// <summary>Đích của bàn chân và lòng bàn tay trong khung này, để vẽ và để các bước sau biết đang với đi đâu.</summary>
    public sealed class Skeleton
    {
        public readonly JointSet Joints;
        /// <summary>Góc nghiêng của mình (gốc khung xương): hiện tại, mong muốn, vận tốc, mô-men từ ngoài.</summary>
        public double RootAngle, RootTargetAngle, RootAngVel, RootExtTorque;
        /// <summary>Mình hạ thấp bao nhiêu so với lúc đứng thẳng.</summary>
        public double RootYOffset;
        /// <summary>
        /// Độ nghiêng người CÓ CHỦ Ý khi đi, chạy, phanh, lên dốc. Loạng choạng = lệch khỏi góc này, không phải lệch khỏi phương
        /// đứng.
        /// </summary>
        public double GaitLean;
        /// <summary>Khuỵu người để tay với xuống: tổng độ hạ, phần do gối, phần do gập hông, và phần gập hông đang nhả dần.</summary>
        public double ReachBend, ReachSquat, ReachHinge, ReachHingeHold;
        /// <summary>Thụp người theo ý người chơi (giữ S).</summary>
        public double StanceSquat;
        /// <summary>Khi bò sàn: còn hạ được bao nhiêu. null = không bò.</summary>
        public double? FloorCrawlLow;
        /// <summary>Đích của tay trong khung này, null = tay thả tự do.</summary>
        public Pair<Point?> HandGoal, FootGoal;

        internal Skeleton(BodyDef def) { Joints = new JointSet(def.Joints); }

        internal void Sync(StateSync s, string name)
        {
            s.Enter(name);
            foreach (Joint j in Joints.Order) j.Sync(s, j.Def.Id.ToString());
            s.F64(ref RootAngle, "rootAngle");
            s.F64(ref RootTargetAngle, "rootTargetAngle");
            s.F64(ref RootAngVel, "rootAngVel");
            s.F64(ref RootExtTorque, "rootExtTorque");
            s.F64(ref RootYOffset, "rootYOffset");
            s.F64(ref GaitLean, "gaitLean");
            s.F64(ref ReachBend, "reachBend");
            s.F64(ref ReachSquat, "reachSquat");
            s.F64(ref ReachHinge, "reachHinge");
            s.F64(ref ReachHingeHold, "reachHingeHold");
            s.F64(ref StanceSquat, "stanceSquat");
            s.Maybe(ref FloorCrawlLow, "floorCrawlLow");
            s.Maybe(ref HandGoal.Front, "handGoal.front");
            s.Maybe(ref HandGoal.Back, "handGoal.back");
            s.Maybe(ref FootGoal.Front, "footGoal.front");
            s.Maybe(ref FootGoal.Back, "footGoal.back");
            s.Leave();
        }
    }
}
