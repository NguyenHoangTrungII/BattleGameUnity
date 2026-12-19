using System;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Một bước của cơ thể: đo trọng tâm, đặt bàn chân, tính lực đất đẩy lên, nhảy, nổi trên nước, leo, rồi dời cả người theo F = ma.
    /// Chân trụ bị khoá tại chỗ; bị xô thì phải bước cứu tới đúng chỗ, không kịp thì ngã.
    /// </summary>
    sealed class LocomotionOps
    {
        readonly BodyWorld _w;
        public LocomotionOps(BodyWorld w) { _w = w; }

        Balance _bal;
        bool _stanceLocked, _allowStepper, _stumbling, _playerStepNow;
        Contact _c;
        double _dt, _power, _maxSpeed, _vTarget, _halfWidth, _strideScale, _antalgicBias, _comShiftX, _feltCaptureX, _stepAssist;
        double _lead, _maxReach, _supMin, _supMax, _forceX, _forceY, _dragSum, _slipTorque, _handTorque, _wantedVx, _share, _tx, _vn;
        double _vt, _gInto, _gTan, _press, _drag, _buoyancy, _waterX, _waterY, _climbX, _climbY;
        FootTrack _ft;
        Gait _gait;
        Limbs _limbs;
        LivingBody _b;
        Locomotion _loc;
        Reflex _reflex;
        Side _sw;
        Side? _antalgicSide;
        Skeleton _sk;

        readonly StepFacts _facts = new StepFacts();

        /// <summary>Một khung đi đứng và tay chân của một cơ thể.</summary>
        public void Step(LivingBody b, in BodyInput input, double dt)
        {
            if (!b.Alive) return;
            if (!input.Limbs.Enabled) _w.Grasp.LetGo(b, dt);
            Walk(b, dt, input);
        }

        void Walk(LivingBody b, double dt, in BodyInput input)
        {
            _b = b;
            _dt = dt;
            _facts.Input = input;
            _loc = _b.Locomotion;
            if (!_b.Alive) return;
            _sk = _b.Skeleton;
            _gait = _loc.Gait;
            _facts.MoveDir = _facts.Input.MoveDir;
            _facts.WantJump = _facts.Input.Jump;
            _facts.Sprint = _facts.Input.Sprint;
            ComputeCom(_b);
            _facts.MassRatio = _loc.MassRatio;
            FadeShocks();
            MeasureLimbs();
            ChooseGait();
            TrackExpectedSpeed();
            FindCapturePoint();
            _reflex = _b.Reflex;
            _bal = _b.Balance;
            _limbs = _b.Limbs;
            _w.Reflex.Step(_b, _dt, _facts);
            AimLimbs();
            _w.Balance.Prepare(_b, _dt, _facts);
            _allowStepper = _b.Ground && _b.Posture == Posture.Stand
                && (_loc.Footing == Footing.Balanced || _loc.Footing == Footing.Stumble) && _loc.Jump == JumpPhase.None;
            if (!_allowStepper) ResetFeet(_b);
            else PlaceFeet();
            _w.Contacts.Find(_b, _facts, _allowStepper);
            MeasureError();
            UpdateFooting();
            StepJump();
            PushGround();
            BurnBreath();
            FloatInWater();
            PullWithHands();
            Integrate();
            _w.Collision.Resolve(_b, _dt);
            TiltTrunk();
            _w.Pose.StepJoints(_b, _dt);
            ComputeCom(_b);
            _w.Balance.Measure(_b, _dt, _facts);
            FinishLimbs();
        }

        /// <summary>Chấn động của lần tiếp đất và của từng bước chân tan dần.</summary>
        void FadeShocks()
        {
            if (_loc.LandingShock > 0) _loc.LandingShock = Max(0, _loc.LandingShock - 280 * _dt);
            _gait.StepShock.Front = Max(0, _gait.StepShock.Front - 420 * _dt);
            _gait.StepShock.Back = Max(0, _gait.StepShock.Back - 420 * _dt);
        }

        /// <summary>Từng chi còn đỡ được bao nhiêu.</summary>
        void MeasureLimbs()
        {
            _facts.FrontLeg = _w.Skeleton.LegSupport(_b, Side.Front);
            _facts.BackLeg = _w.Skeleton.LegSupport(_b, Side.Back);
            _facts.FrontArm = _w.Skeleton.ArmSupport(_b, Side.Front);
            _facts.BackArm = _w.Skeleton.ArmSupport(_b, Side.Back);
            _facts.LegSum = _facts.FrontLeg + _facts.BackLeg;
            _facts.ArmSum = _facts.FrontArm + _facts.BackArm;
            _facts.Crawling = _b.Posture == Posture.Crawl || _b.Posture == Posture.Immobile;
        }

        /// <summary>Đi, chạy hay phanh, quay mặt về đâu, và tốc độ muốn đạt theo sức chân, cơ và cân nặng.</summary>
        void ChooseGait()
        {
            _facts.Braking = _b.Ground && !_facts.Crawling && _loc.Footing == Footing.Balanced && _loc.Jump == JumpPhase.None
                && Abs(_b.Vx) > 22 && (_facts.MoveDir != 0 && _facts.MoveDir * _b.Vx < 0 || _facts.MoveDir == 0 && Abs(_b.Vx) > 36);
            _gait.Braking = _facts.Braking;
            _stanceLocked = _facts.Input.Balance.StanceLock && _b.Ground && !_facts.Crawling && _loc.Footing != Footing.Fallen
                && _loc.Footing != Footing.Getup;
            if (_facts.MoveDir != 0 && !_stanceLocked && _loc.Footing == Footing.Balanced && (!_facts.Braking || Abs(_b.Vx) < 26))
                _b.Face = _facts.MoveDir > 0 ? 1 : -1;
            bool canSprint = !_stanceLocked && _facts.Sprint && _facts.MoveDir != 0 && !_facts.Braking && !_facts.Crawling
                && _b.Posture == Posture.Stand && _b.Oxygen > 14;
            _gait.WantSprint = canSprint;
            _gait.SprintFrac = Lerp(_gait.SprintFrac, canSprint ? 1.0 : 0.0, Min(1, _dt * 7.5));
            _gait.Mode = _facts.Braking ? GaitMode.Brake
                : _gait.SprintFrac > 0.45 && Abs(_b.Vx) > 34 ? GaitMode.Sprint
                : Abs(_b.Vx) > 3 || _facts.MoveDir != 0 ? GaitMode.Walk
                : GaitMode.Idle;
            double baseWalk = _facts.Crawling ? 38 : _stanceLocked ? 18 : Lerp(48, 82, _gait.SprintFrac);
            _power = _loc.MusclePower;
            _maxSpeed = baseWalk * _b.MoveCap * Sqrt(_power / Max(0.5, _facts.MassRatio));
            _vTarget = _loc.Footing == Footing.Balanced && _b.Ground ? (_facts.Braking ? 0 : _facts.MoveDir * _maxSpeed) : 0;
        }

        /// <summary>
        /// Vận tốc mà dáng đi ĐANG cố giữ. Vận tốc thật lệch khỏi số này chính là phần bị xô, nên ở trên không thì giữ nguyên.
        /// </summary>
        void TrackExpectedSpeed()
        {
            double refAccel = (_facts.Crawling ? 120 : _facts.Braking ? 260 : 220) * _dt;
            if (_facts.Braking)
            {
                double brakeTrack = _loc.ActiveMu <= 0.18
                    ? 220 * _dt
                    : Min(refAccel, Max(95, _loc.ActiveMu * BodyWorld.Gravity * 0.92) * _dt);
                _loc.ExpectedVx += Clamp(_vTarget - _loc.ExpectedVx, -brakeTrack, brakeTrack);
            }
            else if (_facts.MoveDir != 0 && _loc.Footing == Footing.Balanced && _b.Ground)
            {
                double along = _b.Vx * _facts.MoveDir;
                if (along >= -1.0 && along <= Abs(_vTarget) + 2.5) _loc.ExpectedVx += Clamp(_b.Vx - _loc.ExpectedVx, -refAccel, refAccel);
                else
                {
                    double turnAccel = _loc.ActiveMu <= 0.18
                        ? refAccel
                        : Min(refAccel, Max(95, _loc.ActiveMu * BodyWorld.Gravity * 0.9) * _dt);
                    _loc.ExpectedVx += Clamp(_vTarget - _loc.ExpectedVx, -turnAccel, turnAccel);
                }
            }
            else if (!(!_b.Ground && !_facts.Crawling && _loc.Footing != Footing.Fallen))
            {
                if (_loc.Footing == Footing.Stumble && _b.Ground && !_facts.Crawling)
                {
                    bool keepGoing = _facts.MoveDir != 0 && _facts.MoveDir * _loc.ExpectedVx > 0 && _facts.MoveDir * _b.Vx > 0;
                    double vSt = keepGoing ? _facts.MoveDir * _maxSpeed * 0.7 : 0;
                    double stTrack = Clamp(_loc.ActiveMu * BodyWorld.Gravity * 0.55, 80, 220) * _dt;
                    _loc.ExpectedVx += Clamp(vSt - _loc.ExpectedVx, -stTrack, stTrack);
                }
                else _loc.ExpectedVx += Clamp(_vTarget - _loc.ExpectedVx, -refAccel, refAccel);
            }
        }

        /// <summary>Điểm bắt: phải đặt chân tới đó mới dừng được phần bị xô.</summary>
        void FindCapturePoint()
        {
            _facts.Ground = _w.Host.Ground(_b.X, _b.Y + 8);
            _facts.ComHeight = Clamp(_facts.Ground.SurfaceY - _loc.ComY, 4.5, 13.0);
            _facts.Omega = Sqrt(BodyWorld.Gravity / _facts.ComHeight);
            _facts.Disturb = _b.Vx - _loc.ExpectedVx;
            _loc.CaptureX = _loc.ComX + _facts.Disturb / _facts.Omega;
        }

        /// <summary>Bề rộng và độ dài bước theo phản xạ, thế đứng và ý người chơi.</summary>
        void ReadStride()
        {
            _stumbling = _loc.Footing == Footing.Stumble;
            double braceExtraHW = _bal.Brace * 0.58 + (_bal.StanceLock ? 0.55 : 0);
            _halfWidth = Clamp(_reflex.StanceHalfWidth + braceExtraHW, 0.95, 2.35);
            _strideScale = _stanceLocked ? 0.55 : !_gait.WantSprint ? _reflex.StrideScale : 1.0;
            _antalgicSide = _reflex.AntalgicSide;
            _antalgicBias = _reflex.AntalgicBias;
            _comShiftX = _reflex.ComShiftX + _bal.ComShift;
            _feltCaptureX = _reflex.PerceivedCaptureX;
            _playerStepNow = _bal.StepPulse;
            _stepAssist = 0.42 + 0.58 * _bal.Assist;
        }

        /// <summary>Khoá chân trụ, đưa chân vung tới đích, rồi chọn chân bước tiếp theo.</summary>
        void PlaceFeet()
        {
            ReadStride();
            PinStanceFeet();
            _lead = _stumbling ? _loc.ExpectedVx * (0.040 + 0.018 * _gait.SprintFrac) : 0;
            if (_gait.ActiveSwing != null)
            {
                _sw = _gait.ActiveSwing.Value;
                SwingFoot();
            }
            LiftNextFoot();
        }

        /// <summary>Chân trụ bám mặt đất tại chỗ, không rời thân quá tầm chân.</summary>
        void PinStanceFeet()
        {
            foreach (Side sd in Sides.All)
            {
                FootTrack ft = _gait.Feet[sd];
                if (ft.State == FootPhase.Stance)
                {
                    double rel = ft.Wx - _b.X;
                    if (Abs(rel) > 4.35) ft.Wx = _b.X + Sign(rel) * 4.35;
                    ft.Wy = _w.Host.Ground(ft.Wx, _b.Y + 8).SurfaceY;
                    ft.LiftH = 0;
                }
            }
        }

        /// <summary>Chân vung bay theo cung tới điểm đặt; đích dời theo người trong lúc bay.</summary>
        void SwingFoot()
        {
            _ft = _gait.Feet[_sw];
            double support = _facts.Leg(_sw);
            _maxReach = 2.0 + 1.85 * support;
            _ft.T += _dt / Max(0.08, _ft.Dur);
            RetargetSwing();
            if (_ft.T >= 1.0) LandFoot();
            else
            {
                double u = _ft.T, sm = u * u * (3 - 2 * u);
                _ft.Wx = Lerp(_ft.StartX, _ft.TargetX, sm);
                _ft.Wy = _w.Host.Ground(_ft.Wx, _b.Y + 8).SurfaceY;
                double pertLift = _reflex.GaitPerturb > 0.1 ? 1 + 0.32 * _reflex.GaitPerturb : 1.0;
                _ft.LiftH = Sin(u * Pi) * (_stumbling ? 1.15 : _stanceLocked ? 0.65 : (1.30 + 1.05 * _gait.SprintFrac) * pertLift);
            }
        }

        /// <summary>
        /// Đích của chân vung: đuổi theo điểm bắt khi loạng choạng, chống ra trước khi phanh, đi trước thân một sải khi bước thường.
        /// </summary>
        void RetargetSwing()
        {
            if (_stumbling)
            {
                double capOff = Clamp(_lead + _feltCaptureX - _b.X + Sign(Or(Or(_facts.Disturb, _feltCaptureX - _b.X), 1)) * 0.9,
                    -_maxReach, _maxReach);
                _ft.TargetX = _b.X + Lerp(_ft.TargetX - _b.X, capOff, Min(1, _dt * 18));
            }
            else if (_facts.Braking)
                _ft.TargetX = Lerp(_ft.TargetX, _b.X + Sign(Or(_b.Vx, _b.Face)) * Clamp(2.55, 1.5, _maxReach), Min(1, _dt * 16));
            else if (Abs(_b.Vx) > 3 || _facts.MoveDir != 0)
            {
                int dMov = Abs(_b.Vx) > 2 ? Sign(_b.Vx) : _facts.MoveDir != 0 ? _facts.MoveDir : _b.Face;
                double sore = _sw == _antalgicSide ? 1 - 0.35 * _antalgicBias : 1.0;
                double stagger = _reflex.GaitPerturb > 0.08
                    ? _reflex.GaitPerturbDir * _reflex.GaitPerturb * (_sw == Side.Front ? 1.35 : -0.75)
                    : 0;
                double capLead =
                    Clamp((_b.Vx * (0.040 + 0.018 * _gait.SprintFrac) + dMov * (1.20 + 0.65 * _gait.SprintFrac)) * _strideScale * sore
                    + stagger, -_maxReach, _maxReach);
                _ft.TargetX = Lerp(_ft.TargetX, _b.X + capLead, Min(1, _dt * 14));
            }
        }

        /// <summary>Bàn chân chạm đất: thành chân trụ, dội chấn động lên chân đó.</summary>
        void LandFoot()
        {
            _ft.T = 1.0;
            _ft.State = FootPhase.Stance;
            _ft.Wx = _ft.TargetX;
            _ft.LiftH = 0;
            _ft.Wy = _w.Host.Ground(_ft.Wx, _b.Y + 8).SurfaceY;
            _gait.ActiveSwing = null;
            _gait.LastSwung = _sw;
            if (_stumbling || Abs(_facts.Disturb) > 22) _reflex.RecoverySteps++;
            double shock = Clamp(_facts.MassRatio * Abs(_b.Vx) * (1.15 + 1.15 * _gait.SprintFrac), 0, 260);
            if (shock > 22) _gait.StepShock[_sw] = Max(_gait.StepShock[_sw], shock);
        }

        /// <summary>
        /// Chọn bước tiếp: bước cứu của người chơi, bước bắt khi loạng choạng, chống phanh, bước thường, hay chỉnh thế đứng yên.
        /// </summary>
        void LiftNextFoot()
        {
            if (_gait.ActiveSwing == null)
            {
                if (_playerStepNow && (_stumbling || _bal.EdgeProximity > 0.45 || Abs(_facts.Disturb) > 10)) PlayerCatchStep();
                else if (_stumbling) CatchStep();
                else if (_facts.Braking) BrakeStep();
                else if (Abs(_b.Vx) > 3.0 || _facts.MoveDir != 0) WalkStep();
                else SettleFeet();
            }
        }

        /// <summary>Người chơi bấm đúng lúc: một bước rộng về phía đang đổ.</summary>
        void PlayerCatchStep()
        {
            int dirStep =
                Sign(Or(Or(Or(Math.Abs(_bal.Input.LeanX) > 0.1 ? _bal.Input.LeanX : 0, _facts.Disturb), _feltCaptureX - _b.X), _b.Face));
            Side cand = _gait.LastSwung.Other();
            double support = _facts.Leg(cand);
            double maxReach = (2.15 + 2.15 * support) * Clamp(0.55 + 0.45 * _bal.StepAbility, 0.55, 1.05);
            double wantX = _b.X + Clamp(_feltCaptureX - _b.X + dirStep * 1.45, -maxReach, maxReach);
            StartSwing(cand, wantX, 0.085);
            _bal.StepPulse = false;
        }

        /// <summary>Loạng choạng: hai chân thay nhau bước nhanh về phía điểm bắt.</summary>
        void CatchStep()
        {
            int dirPush = Sign(Or(Or(_facts.Disturb, _feltCaptureX - _b.X), 1));
            Side cand = _gait.LastSwung.Other();
            FootTrack ft = _gait.Feet[cand];
            double support = _facts.Leg(cand);
            double maxReach = (2.0 + 1.95 * support) * (0.72 + 0.28 * _stepAssist);
            double wantX = _b.X + Clamp(_lead + (_feltCaptureX - _b.X) + dirPush * (1.15 * _stepAssist), -maxReach, maxReach);
            if (Abs(ft.Wx - wantX) > 0.65)
                StartSwing(cand, wantX, Clamp((0.115 - Min(0.03, Abs(_facts.Disturb) * 0.0005)) / Max(0.60, _stepAssist), 0.082, 0.17));
        }

        /// <summary>Phanh: chống chân trước ra.</summary>
        void BrakeStep()
        {
            Side lead = _b.Vx * _b.Face >= 0 ? Side.Front : Side.Back;
            FootTrack ft = _gait.Feet[lead];
            double wantX = _b.X + Sign(_b.Vx) * 2.65;
            if (Abs(ft.Wx - wantX) > 1.05) StartSwing(lead, wantX, 0.10);
        }

        /// <summary>Đi, chạy: chân nào tụt lại sau đủ xa thì bước.</summary>
        void WalkStep()
        {
            int dMov = Abs(_b.Vx) > 2 ? Sign(_b.Vx) : _facts.MoveDir != 0 ? _facts.MoveDir : _b.Face;
            double fRel = (_gait.Feet.Front.Wx - _b.X) * dMov;
            double bRel = (_gait.Feet.Back.Wx - _b.X) * dMov;
            double trig = -(1.10 + 0.90 * _gait.SprintFrac) * _strideScale;
            Side cand = _gait.LastSwung.Other();
            double candRel = cand == Side.Front ? fRel : bRel;
            double othRel = cand == Side.Front ? bRel : fRel;
            if (candRel < trig || candRel < -0.35 && othRel < 0.35 || Abs(candRel) > 3.2)
            {
                double support = _facts.Leg(cand);
                double maxReach = 2.0 + 1.85 * support;
                double sore = cand == _antalgicSide ? 1 - 0.35 * _antalgicBias : 1.0;
                double stagger = _reflex.GaitPerturb > 0.08
                    ? _reflex.GaitPerturbDir * _reflex.GaitPerturb * (cand == Side.Front ? 1.35 : -0.75)
                    : 0;
                double stepAhead =
                    Clamp((_b.Vx * (0.042 + 0.018 * _gait.SprintFrac) + dMov * (1.20 + 0.65 * _gait.SprintFrac)) * _strideScale * sore
                    + stagger, -maxReach, maxReach);
                double soreTime = cand == _antalgicSide ? 1 - 0.20 * _antalgicBias : 1.0;
                StartSwing(cand, _b.X + stepAhead, Clamp((0.19 - Abs(_b.Vx) * 0.0011) * soreTime, 0.09, 0.20));
            }
        }

        /// <summary>Đứng yên: dang chân theo độ trơn của nền, dồn người về chân lành.</summary>
        void SettleFeet()
        {
            double settleTol = _halfWidth > 1.15 ? 0.38 : 0.85;
            foreach (Side sd in Sides.All)
            {
                FootTrack ft = _gait.Feet[sd];
                int sideSign = sd == Side.Front ? 1 : -1;
                double restX = _b.X + _b.Face * sideSign * _halfWidth + _comShiftX;
                if (Abs(ft.Wx - restX) > settleTol)
                {
                    StartSwing(sd, restX, 0.13);
                    break;
                }
            }
        }

        /// <summary>Điểm bắt và trọng tâm lệch khỏi chỗ tựa bao nhiêu. Chân đang vung tới cũng tính là chỗ tựa sắp có.</summary>
        void MeasureError()
        {
            _supMin = _loc.SupportMin;
            _supMax = _loc.SupportMax;
            WidenByNextStep();
            if (_loc.CaptureX < _supMin) _loc.ComErr = _loc.CaptureX - _supMin;
            else if (_loc.CaptureX > _supMax) _loc.ComErr = _loc.CaptureX - _supMax;
            else _loc.ComErr = 0;
            MeasureCatch();
            MeasureOverhang();
        }

        /// <summary>Đang đi vững: chỗ chân sắp đặt cũng là chỗ tựa.</summary>
        void WidenByNextStep()
        {
            if (_b.Ground && _loc.Footing == Footing.Balanced && _b.Posture == Posture.Stand && !_facts.Crawling && !_bal.OneLeg
                && (Abs(_b.Vx) > 3 || _facts.MoveDir != 0))
            {
                double? footTgt = null;
                if (_allowStepper && _gait.ActiveSwing != null) footTgt = _gait.Feet[_gait.ActiveSwing.Value].TargetX;
                else if (_loc.Jump != JumpPhase.None && Abs(_loc.ExpectedVx) > 3)
                {
                    int dP = Sign(_loc.ExpectedVx);
                    footTgt = _b.X
                        + Clamp(_loc.ExpectedVx * (0.042 + 0.018 * _gait.SprintFrac) + dP * (1.20 + 0.65 * _gait.SprintFrac), -3.85, 3.85);
                }
                if (footTgt != null)
                {
                    _supMin = Min(_supMin, footTgt.Value - 1.35);
                    _supMax = Max(_supMax, footTgt.Value + 1.35);
                }
            }
        }

        /// <summary>Nếu bước hết tầm thì còn thiếu bao nhiêu.</summary>
        void MeasureCatch()
        {
            _loc.CatchErr = _loc.ComErr;
            if (_allowStepper && _loc.Footing == Footing.Stumble && _gait.ActiveSwing != null && !_bal.OneLeg)
            {
                FootTrack csw = _gait.Feet[_gait.ActiveSwing.Value];
                double cMin = Min(_supMin, csw.TargetX - 1.35);
                double cMax = Max(_supMax, csw.TargetX + 1.35);
                _loc.CatchErr = _loc.CaptureX < cMin ? _loc.CaptureX - cMin : _loc.CaptureX > cMax ? _loc.CaptureX - cMax : 0;
            }
            {
                double saB = 0.42 + 0.58 * _bal.Assist;
                double reachBest = (2.0 + 1.95 * Max(_facts.FrontLeg, _facts.BackLeg)) * (0.72 + 0.28 * saB) + 1.35;
                double bMin = Min(_supMin, _b.X - reachBest);
                double bMax = Max(_supMax, _b.X + reachBest);
                _loc.CatchBestErr = _loc.CaptureX < bMin ? _loc.CaptureX - bMin : _loc.CaptureX > bMax ? _loc.CaptureX - bMax : 0;
            }
        }

        /// <summary>Trọng tâm thật nằm ngoài chỗ tựa bao nhiêu: đó là tay đòn để trọng lực lật người.</summary>
        void MeasureOverhang()
        {
            double outMin = _supMin, outMax = _supMax;
            if (_allowStepper && _loc.Footing == Footing.Stumble && _gait.ActiveSwing != null && !_bal.OneLeg)
            {
                FootTrack osw = _gait.Feet[_gait.ActiveSwing.Value];
                outMin = Min(outMin, osw.TargetX - 1.35);
                outMax = Max(outMax, osw.TargetX + 1.35);
            }
            if (_loc.ComX < outMin) _loc.ComOutside = _loc.ComX - outMin;
            else if (_loc.ComX > outMax) _loc.ComOutside = _loc.ComX - outMax;
            else _loc.ComOutside = 0;
        }

        /// <summary>Vững, loạng choạng, ngã hay đứng dậy. Đang leo thì không ngã.</summary>
        void UpdateFooting()
        {
            if (_limbs.Active
                && (_limbs.Climbing || _limbs.Mantle != null || _limbs.DynoTimer > 0 || _limbs.Launch != null || _limbs.Hop != null))
            {
                _loc.Footing = Footing.Balanced;
                _loc.FallTimer = 0;
                _loc.Jump = JumpPhase.None;
                _loc.JumpTimer = 0;
                _loc.JumpBudget.Front = 0;
                _loc.JumpBudget.Back = 0;
                _bal.Phase = GetupPhase.None;
            }
            else _w.Balance.Transition(_b, _dt, _facts);
        }

        /// <summary>Nhảy: khuỵu gối rất ngắn rồi duỗi; lực duỗi đi qua bàn chân đang chạm đất.</summary>
        void StepJump()
        {
            if (_facts.WantJump && _w.Contacts.FeetDown > 0 && !_facts.Crawling && _loc.Footing == Footing.Balanced && _facts.LegSum > 0.25
                && _loc.Jump == JumpPhase.None)
            {
                _loc.Jump = JumpPhase.Crouch;
                _loc.JumpTimer = 0.05;
                _loc.JumpBudget.Front = 0;
                _loc.JumpBudget.Back = 0;
            }
            else if (_loc.Jump == JumpPhase.Crouch)
            {
                _loc.CrouchComp = Min(2.4, _loc.CrouchComp + 48 * _dt);
                _loc.JumpTimer -= _dt;
                if (_w.Contacts.FeetDown == 0 || _facts.Crawling || _loc.Footing != Footing.Balanced)
                {
                    _loc.Jump = JumpPhase.None;
                    _loc.JumpTimer = 0;
                    _loc.JumpBudget.Front = 0;
                    _loc.JumpBudget.Back = 0;
                }
                else if (_loc.JumpTimer <= 0)
                {
                    _loc.Jump = JumpPhase.Extend;
                    _loc.JumpTimer = 0.065;
                    _loc.JumpBudget.Front = 60.0 * _facts.FrontLeg * _power;
                    _loc.JumpBudget.Back = 60.0 * _facts.BackLeg * _power;
                }
            }
            else if (_loc.Jump == JumpPhase.Extend)
            {
                _loc.CrouchComp = Max(0, _loc.CrouchComp - 52 * _dt);
                _loc.JumpTimer -= _dt;
                if (_loc.JumpTimer <= 0)
                {
                    _loc.Jump = JumpPhase.None;
                    _loc.JumpTimer = 0;
                    _loc.JumpBudget.Front = 0;
                    _loc.JumpBudget.Back = 0;
                }
            }
            else _loc.CrouchComp = Max(0, _loc.CrouchComp - (_w.Contacts.Touching > 0 ? 14 : 10) * _dt);
        }

        /// <summary>Lực đất tác dụng lên từng chỗ chạm: ép theo trọng lượng, ma sát không bao giờ vượt quá μ lần lực ép.</summary>
        void PushGround()
        {
            _forceX = 0;
            _forceY = 0;
            _dragSum = 0;
            double handPress = 0;
            _slipTorque = 0;
            _handTorque = 0;
            _facts.AnySlip = false;
            double muWeighted = 0, fnWeightSum = 0;
            if (_w.Contacts.Touching > 0)
            {
                _wantedVx = _loc.Footing == Footing.Fallen || _loc.Footing == Footing.Getup ? 0
                    : _loc.Footing == Footing.Stumble ? _loc.ExpectedVx
                    : _vTarget;
                double wTot = 0;
                for (int ci = 0; ci < _loc.Contacts.Length; ci++)
                {
                    if (_loc.Contacts[ci].Grounded) wTot += _loc.Contacts[ci].Weight;
                }
                wTot = Max(0.01, wTot);
                foreach (Contact c in _loc.Contacts)
                {
                    _c = c;
                    if (!_c.Grounded) continue;
                    _share = _c.Weight / wTot;
                    double nx = _c.Nx, ny = _c.Ny;
                    _tx = _c.Tx;
                    double ty = _c.Ty;
                    _vn = _b.Vx * nx + _b.Vy * ny;
                    _vt = _b.Vx * _tx + _b.Vy * ty;
                    _gInto = -BodyWorld.Gravity * ny;
                    _gTan = BodyWorld.Gravity * nx;
                    PressDown();
                    DragAlong();
                    double pushX = _press * nx + _drag * _tx;
                    double pushY = _press * ny + _drag * ty;
                    _c.Fn = _press;
                    _c.Ft = _drag;
                    _c.Fx = pushX;
                    _c.Fy = pushY;
                    _forceX += pushX;
                    _forceY += pushY;
                    _dragSum += _drag;
                    if (_c.Kind == ContactKind.Hand) handPress += _press;
                    muWeighted += _c.Mu * _press;
                    fnWeightSum += _press;
                }
            }
            _loc.HandFn = handPress;
            if (_loc.Footing == Footing.Fallen || _loc.Footing == Footing.Getup)
                _loc.PeakGetupHandFn = Max(_loc.PeakGetupHandFn, handPress);
            _loc.Slipping = _facts.AnySlip;
            _loc.ActiveMu = fnWeightSum > 0 ? muWeighted / fnWeightSum : _facts.Ground.Mu;
        }

        /// <summary>Lực ép: phần trọng lượng của chỗ chạm, cộng sức duỗi chân khi nhảy hoặc sức chống tay khi đứng dậy.</summary>
        void PressDown()
        {
            _press = _share * Max(0,
                _facts.MassRatio * _gInto + Min(_facts.MassRatio * _gInto * 0.45, -_facts.MassRatio * Min(0, _vn) / 0.12));
            if (_loc.Jump == JumpPhase.Extend && _c.Kind == ContactKind.Foot)
            {
                double remBud = _loc.JumpBudget[_c.Side.Value];
                if (remBud > 0.01)
                {
                    double sup = _facts.Leg(_c.Side.Value);
                    double grip = (0.62 + 0.38 * Clamp(_c.Mu, 0.1, 1.0)) * (1.0 - _c.Sink * 0.35);
                    double fCap = 0.50 * sup * grip * 6800.0 * _power;
                    double impReq = Min(remBud * grip, fCap * _dt);
                    if (impReq > 0.01)
                    {
                        _press += impReq / _dt;
                        _loc.JumpBudget[_c.Side.Value] = Max(0, remBud - impReq / Max(0.1, grip));
                    }
                }
            }
            else if (_loc.Footing == Footing.Getup && _c.Kind == ContactKind.Hand)
            {
                double sup = _facts.Arm(_c.Side.Value);
                GetupPhase ph = _bal.Phase;
                double phaseMul = ph == GetupPhase.FindSupport ? 0.55
                    : ph == GetupPhase.ShiftWeight ? 1.18
                    : ph == GetupPhase.PushUp ? 1.32
                    : ph == GetupPhase.PlantFoot ? 0.92
                    : ph == GetupPhase.GroundContact ? 0.85
                    : 0.20;
                double activeEffort = _bal.Manual
                    ? Clamp((_bal.RiseHold ? 0.65 : 0) + _bal.HandPush * 0.95 + (_bal.StepPulse ? 0.45 : 0), 0, 1.55)
                    : 1.0;
                _press += 74.0 * sup * phaseMul * activeEffort * (1.0 - _c.Sink * 0.3);
                int rightDir = -Sign(Or(_sk.RootAngle, -_b.Face * _loc.FallDir));
                _handTorque += rightDir * _press * (0.35 + 0.65 * Clamp(_c.Mu / 0.70, 0.08, 1.0)) * (ph == GetupPhase.PushUp ? 1.35 : 0.95);
            }
        }

        /// <summary>Lực dọc mặt đất để đạt vận tốc mong muốn; vượt quá ma sát thì trượt thật.</summary>
        void DragAlong()
        {
            bool isPassiveBody = _c.Kind == ContactKind.Body;
            bool isProneCrawling = _limbs.Active && _limbs.ProneGripping && _loc.Footing == Footing.Fallen;
            double vContactDes = isPassiveBody ? 0 : _wantedVx;
            double tauDrive = isPassiveBody ? (isProneCrawling ? 0.58 : 0.24)
                : _facts.Braking ? 0.11
                : _loc.Footing == Footing.Balanced ? (_gait.SprintFrac > 0.3 ? 0.085 : 0.09)
                : _loc.Footing == Footing.Fallen ? (isProneCrawling ? 0.42 : 0.16)
                : 0.13;
            double effStr = Clamp(_c.Weight, 0.25, 1.0);
            double wantedVt = isPassiveBody ? 0 : vContactDes * Clamp(1 / Max(0.75, _tx), 1.0, 1.25);
            double mudDrag = 1.0 - _c.Sink * (0.35 + 0.22 * _gait.SprintFrac);
            double wanted =
                _share * (_facts.MassRatio * (wantedVt - _vt) / tauDrive * (0.4 + 0.6 * effStr) * mudDrag - _facts.MassRatio * _gTan);
            double limit = _c.Mu * _press;
            _drag = wanted;
            if (Abs(wanted) > limit)
            {
                _drag = Sign(wanted) * limit;
                _c.Slipping = true;
                _facts.AnySlip = true;
                if (_c.Kind == ContactKind.Foot && _gait.Feet[_c.Side.Value].State == FootPhase.Stance)
                {
                    double excess = Abs(wanted) - limit;
                    double slipV = Sign(-wanted) * Clamp(excess * 0.045, 3.5, 58.0);
                    double slipDx = slipV * _dt;
                    _gait.Feet[_c.Side.Value].Wx += slipDx;
                    _gait.Feet[_c.Side.Value].SlipAccum += Abs(slipDx);
                    _gait.StanceSlipAccum += Abs(slipDx);
                }
                if (_c.Mu <= 0.26 && (Abs(_wantedVx - _vt) > 16 || _c.Mu <= 0.10 && Abs(_vt) > 18) && _loc.Footing != Footing.Fallen)
                {
                    double slickGain = Clamp((0.30 - _c.Mu) / 0.22, 0.35, 1.35);
                    _slipTorque += -_b.Face * Sign(Or(Or(wanted, _vt), 1)) * 34.0 * slickGain;
                }
            }
        }

        /// <summary>Chạy nhanh đốt hơi thở theo công cơ học thật.</summary>
        void BurnBreath()
        {
            if (_gait.SprintFrac > 0.25 && Abs(_b.Vx) > 26 && _b.Ground)
            {
                double mechPower = Abs(_dragSum * _b.Vx) / Max(0.5, _facts.MassRatio);
                double oxyBurn = (4.8 + mechPower * 0.00055) * (0.55 + 0.45 * _facts.MassRatio) * _dt;
                _b.Oxygen = Max(2, _b.Oxygen - oxyBurn);
            }
        }

        /// <summary>Lực đẩy Archimedes theo phần thân ngập nước (phổi và mỡ nổi thêm), và lực cản của nước.</summary>
        void FloatInWater()
        {
            _buoyancy = 0;
            _waterX = 0;
            _waterY = 0;
            double subFrac = 0;
            Submersion sub = WaterOps.Measure(_b, _w.Host);
            if (sub.Fraction > 0.01)
            {
                subFrac = Clamp(sub.Fraction, 0, 1);
                double lungExtra = (_w.Def.Tissues[Tissue.Lung].Buoyancy - 0.50) * sub.LungArea;
                double fatExtra = Max(0, _w.Def.Tissues[Tissue.Fat].Buoyancy - 0.50) * sub.FatArea;
                double displacedKg = sub.Area * 0.50 + lungExtra + fatExtra;
                _buoyancy = -(displacedKg / BodyWorld.RefMassKg) * BodyWorld.Gravity;
                _waterX = -_b.Vx * subFrac * 2.8 * _facts.MassRatio;
                _waterY = -_b.Vy * subFrac * 6.5 * _facts.MassRatio;
            }
        }

        /// <summary>Tay bám địa hình kéo người đi, hoặc bật khỏi tường.</summary>
        void PullWithHands()
        {
            _climbX = 0;
            _climbY = 0;
            if (_limbs.Active && (_limbs.Climbing || _limbs.ProneGripping || _limbs.Mantle != null || _limbs.DynoTimer > 0
                || _limbs.Launch != null || _limbs.Hop != null))
            {
                ClimbForce cf = _w.Climb.Pull(_b, _dt, _facts);
                _climbX = cf.Fx;
                _climbY = cf.Fy;
                if (cf.HandFn > 0) _loc.HandFn += cf.HandFn;
                if (cf.Jumped)
                {
                    _b.Vx = Clamp(cf.JumpVx, -220, 220);
                    _b.Vy = Clamp(cf.JumpVy, -220, 180);
                }
            }
        }

        /// <summary>F = ma. Phần trọng tâm thò ra ngoài chỗ tựa còn bị trọng lực kéo đổ ra ngoài.</summary>
        void Integrate()
        {
            double toppleAX = 0;
            if (_b.Ground && !_facts.Crawling && (_loc.Footing == Footing.Balanced || _loc.Footing == Footing.Stumble)
                && Abs(_loc.ComOutside) > 0.05)
                toppleAX = _facts.Omega * _facts.Omega * Clamp(_loc.ComOutside, -4, 4);
            double ax = (_forceX + _climbX + _waterX) / _facts.MassRatio + toppleAX;
            double ay = BodyWorld.Gravity + (_forceY + _climbY + _buoyancy + _waterY) / _facts.MassRatio;
            _b.Vx = Clamp(_b.Vx + ax * _dt, -260, 260);
            _b.Vy = Clamp(_b.Vy + ay * _dt, -240, 185);
        }

        /// <summary>Mô-men làm mình nghiêng: trượt chân, chống tay, phản xạ hông, ý người chơi và trọng lực.</summary>
        void TiltTrunk()
        {
            double assistScale = 0.35 + 0.65 * _bal.Assist;
            double rxHipT = _reflex.HipTorque * assistScale;
            double playerBalT = _bal.PlayerTorque;
            double rootTorque = _slipTorque + _handTorque + rxHipT + playerBalT;
            if (_b.Ground && (_loc.Footing == Footing.Balanced || _loc.Footing == Footing.Stumble) && Abs(_loc.ComOutside) > 0.05)
                rootTorque += -_b.Face * _loc.ComOutside * 28.0 * _facts.MassRatio;
            if (Abs(rootTorque) > 0.1) _sk.RootExtTorque = Clamp(_sk.RootExtTorque + rootTorque, -300, 300);
        }

        /// <summary>
        /// Tay chân theo ý người chơi. Tay đang cầm vật thì việc cầm nắm lo trước, module ngoài (giơ tay niệm phép, vũ khí) lo
        /// sau.
        /// </summary>
        void AimLimbs()
        {
            _facts.Ctrl = _facts.Input.Limbs;
            if (_facts.Ctrl.Enabled) _w.Grasp.ReadButtons(_b, _dt, _facts);
            _w.Limbs.Prepare(_b, _dt, _facts);
            _w.Grasp.AimHands(_b, _dt, _facts);
            foreach (IBodyExtension e in _w.Extensions) e.Aim(_b, _facts.Input, _dt);
        }

        void FinishLimbs()
        {
            if (_b.Limbs.Active) _w.Limbs.Finish(_b, _dt, _facts);
            _w.Grasp.Carry(_b, _dt, _facts);
            foreach (IBodyExtension e in _w.Extensions) e.Struck(_b, _facts.Input, _dt);
        }

        /// <summary>Trọng tâm và khối lượng thật, cộng từ từng đoạn thân. Vật đang nhấc kéo trọng tâm về phía nó.</summary>
        public void ComputeCom(LivingBody b)
        {
            Locomotion loc = b.Locomotion;
            double total = 0;
            double muscle = 0;
            double x = 0;
            double y = 0;
            double d2 = b.Plan.Dens * b.Plan.Dens;
            foreach (BodyPart p in b.Parts.Order)
            {
                if (p.LiveCount == 0 || p.LiveWeight <= 0) continue;
                Point at = p.ToWorld(p.ComLx, p.ComLy);
                total += p.LiveWeight;
                muscle += p.MuscleWeight;
                x += at.X * p.LiveWeight;
                y += at.Y * p.LiveWeight;
            }
            if (b.Grasp.LoadKg > 0 && total > 0.1)
            {
                double load = b.Grasp.LoadKg * d2;
                total += load;
                x += b.Grasp.LoadX * load;
                y += b.Grasp.LoadY * load;
            }
            if (total <= 0.1)
            {
                loc.ComX = b.X;
                loc.ComY = b.Y + 9;
                return;
            }
            loc.Mass = total;
            loc.MassKg = total / d2;
            loc.MuscleKg = muscle / d2;
            loc.MusclePower = Clamp(0.62 + 0.38 * (loc.MuscleKg / BodyWorld.RefMuscleKg), 0.55, 1.55);    // mỡ, xương, đá chỉ là tải
            loc.MassRatio = Clamp(loc.MassKg / BodyWorld.RefMassKg, 0.25, 3.8);
            loc.ComX = x / total;
            loc.ComY = y / total;
        }

        /// <summary>Bị đẩy từ ngoài. Người nặng và người đang gồng thì bị dời ít hơn.</summary>
        public void Push(LivingBody b, double dvx, double dvy, double spin)
        {
            if (!b.Alive) return;
            _w.Balance.Absorb(b, dvx, dvy, spin, out double push, out double twist);
            double mass = Max(0.45, b.Locomotion.MassRatio);
            double vx = dvx * push / mass;
            double vy = dvy * push / mass;
            b.Vx = Clamp(b.Vx + vx, -260, 260);
            b.Vy = Clamp(b.Vy + vy, -220, 220);
            b.Skeleton.RootAngVel = Clamp(b.Skeleton.RootAngVel + spin * twist / mass, -15, 15);
            _w.Reflex.OnImpulse(b, vx);
        }

        /// <summary>Nhấc chân này lên, bay tới <paramref name="target"/> trong <paramref name="duration"/> giây.</summary>
        void StartSwing(Side side, double target, double duration)
        {
            FootTrack foot = _gait.Feet[side];
            foot.State = FootPhase.Swing;
            foot.StartX = foot.Wx;
            foot.TargetX = target;
            foot.T = 0;
            foot.Dur = duration;
            _gait.ActiveSwing = side;
        }

        /// <summary>Không đi bộ được (đang bay, nằm, bò): đặt lại hai dấu chân ngay dưới người.</summary>
        void ResetFeet(LivingBody b)
        {
            b.Locomotion.Gait.ActiveSwing = null;
            foreach (Side side in Sides.All)
            {
                FootTrack foot = b.Locomotion.Gait.Feet[side];
                foot.State = FootPhase.Stance;
                foot.Wx = foot.StartX = foot.TargetX = b.X + b.Face * (side == Side.Front ? 0.95 : -0.95);
                foot.Wy = _w.Host.Ground(foot.Wx, b.Y + 8).SurfaceY;
                foot.T = foot.LiftH = 0;
            }
        }
    }
}
