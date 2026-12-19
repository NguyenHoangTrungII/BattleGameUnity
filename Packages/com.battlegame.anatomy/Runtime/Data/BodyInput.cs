using Battle.State;

namespace Battle.Anatomy
{
    /// <summary>Ý định giữ thăng bằng.</summary>
    public struct BalanceInput
    {
        /// <summary>−1..1: ngả người; −1 = thụp xuống.</summary>
        public int LeanX, Pitch;
        /// <summary>Bước một bước cứu · gồng · khoá thế · giữ để đứng dậy · nằm im · lăn.</summary>
        public bool StepTrigger, Brace, StanceLock, Manual, RiseHold, StayLow;
        public int RollDir;

        internal void Sync(StateSync s)
        {
            s.I32(ref LeanX, "leanX");
            s.I32(ref Pitch, "pitch");
            s.Bool(ref StepTrigger, "stepTrigger");
            s.Bool(ref Brace, "brace");
            s.Bool(ref StanceLock, "stanceLock");
            s.Bool(ref Manual, "manual");
            s.Bool(ref RiseHold, "riseHold");
            s.Bool(ref StayLow, "stayLow");
            s.I32(ref RollDir, "rollDir");
        }
    }

    /// <summary>Ý định của bốn chi. Con trỏ tính theo ô thế giới.</summary>
    public struct LimbInput
    {
        public bool Enabled;
        public double CursorX, CursorY;
        /// <summary>Tay trước khẽ hướng theo con trỏ khi rảnh.</summary>
        public bool HoverAim;
        public bool FrontArm, BackArm, FrontKick, BackKick, FrontFootAim, BackFootAim, Stomp, Grab, Lock;
        /// <summary>Niệm nguyên tố bằng chính bàn tay (kit của game đã lo việc này nên thường tắt).</summary>
        public bool ElementCast;
    }

    /// <summary>Mọi thứ người chơi hoặc bot muốn cơ thể làm trong một khung.</summary>
    public struct BodyInput
    {
        public int MoveDir;
        public bool Jump, Sprint;
        /// <summary>1 = máy tự giữ thăng bằng hoàn toàn.</summary>
        public double Assist;
        /// <summary>Đang nằm, giữ nút là cơ thể tự chống tay gượng dậy. Tắt = phải tự bấm tay xuống nền để chống như bản JS.</summary>
        public bool RiseAlone;
        public BalanceInput Balance;
        public LimbInput Limbs;

        public static BodyInput Idle => new BodyInput { Assist = .88 };
    }
}
