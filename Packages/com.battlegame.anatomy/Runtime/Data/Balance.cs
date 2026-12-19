using System;
using System.Collections.Generic;
using Battle.State;

namespace Battle.Anatomy
{
    /// <summary>Một mẫu cảm giác thăng bằng. Não nhận mẫu cũ vài khung: phản xạ luôn trễ một chút.</summary>
    public struct SensorSample
    {
        public double ComErr, Disturb, RootAngle;

        internal void Sync(StateSync s)
        {
            s.F64(ref ComErr, "ring.comErr");
            s.F64(ref Disturb, "ring.disturb");
            s.F64(ref RootAngle, "ring.rootAngle");
        }
    }

    /// <summary>Phản xạ giữ thăng bằng: cảm nhận trễ, rồi chỉnh cổ chân, hông, tay, bước cứu, ôm đầu, chống tay khi ngã.</summary>
    public sealed class Reflex
    {
        public const int RingLength = 16;
        public readonly SensorSample[] Ring = new SensorSample[RingLength];
        public int RingIdx;
        /// <summary>Thứ não ĐANG tin: lệch bao nhiêu, đang bị xô bao nhiêu, mình nghiêng bao nhiêu.</summary>
        public double SensedComErr, SensedDisturb, SensedTilt, PerceivedCaptureX;
        /// <summary>Choáng đầu: cảm giác bị nhiễu.</summary>
        public double VestibularNoise, Concussion;
        public int HeadImpactDir;
        public double HeadGuardTimer;
        public Side HeadGuardSide;
        /// <summary>Nghiêng hông bù lại, mô-men hông, chùng gối, vung tay lấy thăng bằng.</summary>
        public double HipLean, HipTorque, CrouchBias, ArmWindmill;
        public double StanceHalfWidth = .95, StrideScale = 1;
        /// <summary>Chân đau: né dồn trọng lượng lên bên này.</summary>
        public Side? AntalgicSide;
        public double AntalgicBias, ComShiftX;
        public int RecoverySteps;
        public double GaitPerturb;
        public int GaitPerturbDir;
        public bool FallBreak;

        internal Reflex(LivingBody b) { PerceivedCaptureX = b.X; }

        internal void Sync(StateSync s, string name)
        {
            s.Enter(name);
            foreach (ref SensorSample x in Ring.AsSpan()) x.Sync(s);
            s.I32(ref RingIdx, "ringIdx");
            s.F64(ref SensedComErr, "sensedComErr");
            s.F64(ref SensedDisturb, "sensedDisturb");
            s.F64(ref SensedTilt, "sensedTilt");
            s.F64(ref PerceivedCaptureX, "perceivedCaptureX");
            s.F64(ref VestibularNoise, "vestibularNoise");
            s.F64(ref Concussion, "concussion");
            s.I32(ref HeadImpactDir, "headImpactDir");
            s.F64(ref HeadGuardTimer, "headGuardTimer");
            s.Enum(ref HeadGuardSide, "headGuardSide");
            s.F64(ref HipLean, "hipLean");
            s.F64(ref HipTorque, "hipTorque");
            s.F64(ref CrouchBias, "crouchBias");
            s.F64(ref ArmWindmill, "armWindmill");
            s.F64(ref StanceHalfWidth, "stanceHalfWidth");
            s.F64(ref StrideScale, "strideScale");
            s.Maybe(ref AntalgicSide, "antalgicSide");
            s.F64(ref AntalgicBias, "antalgicBias");
            s.F64(ref ComShiftX, "comShiftX");
            s.I32(ref RecoverySteps, "recoverySteps");
            s.F64(ref GaitPerturb, "gaitPerturb");
            s.I32(ref GaitPerturbDir, "gaitPerturbDir");
            s.Bool(ref FallBreak, "fallBreak");
            s.Leave();
        }
    }

    /// <summary>Thăng bằng có chủ ý: gồng, nghiêng người, đứng một chân, lăn, và sáu pha đứng dậy.</summary>
    public sealed class Balance
    {
        /// <summary>Đang ở gần mép chỗ tựa tới đâu (1 = đúng mép).</summary>
        public double EdgeProximity;
        public double Stability = 1, RecoveryStrength = 1, StepAbility = 1;
        public double SlipAmount, SlipAccum;
        public double Brace;
        public bool StanceLock;
        /// <summary>Thời gian điểm bắt đã nằm ngoài tầm cứu, và mức cho phép.</summary>
        public double CatchGrace, CatchGraceMax;
        /// <summary>Trọng tâm ở ngoài chỗ tựa bao lâu và bao xa (ô·giây): đủ lớn thì đổ.</summary>
        public double Topple;

        public bool OneLeg;
        /// <summary>Chân trụ và chân nhấc.</summary>
        public Side? StandSide, LiftSide;
        public double OneLegTime, OneLegLoad, OneLegLean, OneLegArms, OneLegWobble;

        public GetupPhase Phase;
        public GetupMethod Method;
        public Side PlantFoot;
        public double PeakShiftHandFn;
        public double Rise, RiseVel;
        /// <summary>Nằm choáng bao lâu mới gượng dậy được.</summary>
        public double FallStun = .72;
        public bool Manual, RiseHold, StayLow;
        public int WantRoll;
        public double RollTimer, RollCooldown;
        public int RollDir;
        public bool Kneeling, GetupSlipping;
        public double HandPush;

        /// <summary>1 = máy lo hết thăng bằng, thấp hơn = người chơi phải tự giữ.</summary>
        public double Assist = 1;
        public BalanceInput Input;
        public double LeanOffset, ComShift, PlayerTorque, StepCooldown;
        public bool StepPulse;

        internal void Sync(StateSync s, string name)
        {
            s.Enter(name);
            s.F64(ref EdgeProximity, "edgeProximity");
            s.F64(ref Stability, "stability");
            s.F64(ref RecoveryStrength, "recoveryStrength");
            s.F64(ref StepAbility, "stepAbility");
            s.F64(ref SlipAmount, "slipAmount");
            s.F64(ref SlipAccum, "slipAccum");
            s.F64(ref Brace, "brace");
            s.Bool(ref StanceLock, "stanceLock");
            s.F64(ref CatchGrace, "catchGrace");
            s.F64(ref CatchGraceMax, "catchGraceMax");
            s.F64(ref Topple, "topple");
            s.Bool(ref OneLeg, "oneLeg");
            s.Maybe(ref StandSide, "standSide");
            s.Maybe(ref LiftSide, "liftSide");
            s.F64(ref OneLegTime, "oneLegTime");
            s.F64(ref OneLegLoad, "oneLegLoad");
            s.F64(ref OneLegLean, "oneLegLean");
            s.F64(ref OneLegArms, "oneLegArms");
            s.F64(ref OneLegWobble, "oneLegWobble");
            s.Enum(ref Phase, "phase");
            s.Enum(ref Method, "method");
            s.Enum(ref PlantFoot, "plantFoot");
            s.F64(ref PeakShiftHandFn, "peakShiftHandFn");
            s.F64(ref Rise, "rise");
            s.F64(ref RiseVel, "riseVel");
            s.F64(ref FallStun, "fallStun");
            s.Bool(ref Manual, "manual");
            s.Bool(ref RiseHold, "riseHold");
            s.Bool(ref StayLow, "stayLow");
            s.I32(ref WantRoll, "wantRoll");
            s.F64(ref RollTimer, "rollTimer");
            s.F64(ref RollCooldown, "rollCooldown");
            s.I32(ref RollDir, "rollDir");
            s.Bool(ref Kneeling, "kneeling");
            s.Bool(ref GetupSlipping, "getupSlipping");
            s.F64(ref HandPush, "handPush");
            s.F64(ref Assist, "assist");
            Input.Sync(s);
            s.F64(ref LeanOffset, "leanOffset");
            s.F64(ref ComShift, "comShift");
            s.F64(ref PlayerTorque, "playerTorque");
            s.F64(ref StepCooldown, "stepCooldown");
            s.Bool(ref StepPulse, "stepPulse");
            s.Leave();
        }
    }
}
