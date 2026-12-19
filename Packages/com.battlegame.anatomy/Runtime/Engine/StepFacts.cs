namespace Battle.Anatomy
{
    /// <summary>Những điều đã biết ở đầu một bước của một cơ thể, dùng chung cho mọi phần tính sau đó.</summary>
    sealed class StepFacts
    {
        public BodyInput Input;
        /// <summary>Ý của bốn chi sau khi đã bỏ ra các tay đang bận cầm vật.</summary>
        public LimbInput Ctrl;
        public int MoveDir;
        public bool WantJump, Sprint;
        /// <summary>Mặt đất ngay dưới thân.</summary>
        public GroundSample Ground;
        /// <summary>Trọng tâm cao bao nhiêu so với đất, và tần số lắc của con lắc ngược cao chừng đó.</summary>
        public double ComHeight, Omega;
        /// <summary>Vận tốc thật lệch khỏi vận tốc mà dáng đi muốn: phần bị xô.</summary>
        public double Disturb;
        /// <summary>Sức đỡ của từng chi, 0..1, và tổng hai chân, hai tay.</summary>
        public double FrontLeg, BackLeg, FrontArm, BackArm, LegSum, ArmSum;
        /// <summary>Khối lượng so với người chuẩn.</summary>
        public double MassRatio;
        public bool Crawling, Braking, AnySlip;

        public double Leg(Side side) => side == Side.Front ? FrontLeg : BackLeg;
        public double Arm(Side side) => side == Side.Front ? FrontArm : BackArm;
    }

    /// <summary>Lực kéo người khi tay bám địa hình, và cú bật khỏi tường nếu có.</summary>
    struct ClimbForce
    {
        public double Fx, Fy, HandFn, JumpVx, JumpVy;
        public bool Jumped;
    }
}
