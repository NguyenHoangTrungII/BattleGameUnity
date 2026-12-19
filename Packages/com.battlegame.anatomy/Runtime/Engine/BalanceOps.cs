using System;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Thăng bằng có chủ ý: gồng, ngả người, đứng một chân, lúc nào thì loạng choạng, lúc nào thì ngã, lăn, và tự nâng mình dậy.
    /// </summary>
    sealed class BalanceOps
    {
        readonly BodyWorld _w;
        public BalanceOps(BodyWorld w) { _w = w; }

        Balance _bal;
        bool _wantStance, _hasFloorGrip, _noArms, _oneArm, _toppled;
        double _dt, _bioVital, _power, _effMu, _stanceWhip, _gripFactor, _armCap, _legCap, _vitalFac, _massPen, _effort, _outAbs;
        int _face;
        Limbs _lcT;
        LivingBody _b;
        Locomotion _loc;
        Reflex _reflex;
        Skeleton _sk;
        StepFacts _facts;

        /// <summary>Bật tắt thế đứng một chân (tự bật khi đá hoặc nhấc chân ngắm).</summary>
        public void StandOnOneLeg(LivingBody b, bool enabled, Side supportSide)
        {
            Balance bal = b.Balance;
            bal.OneLeg = enabled;
            if (enabled)
            {
                bal.StandSide = supportSide;
                bal.LiftSide = supportSide.Other();
                bal.OneLegTime = 0;
            }
            else
            {
                bal.StandSide = null;
                bal.LiftSide = null;
                bal.OneLegTime = 0;
                bal.OneLegLean = 0;
                bal.OneLegArms = 0;
                bal.OneLegWobble = 0;
            }
        }

        /// <summary>Đầu khung: đọc ý người chơi, đo sức còn lại, rồi gồng, đứng một chân, ngả người.</summary>
        public void Prepare(LivingBody b, double dt, StepFacts facts)
        {
            _b = b;
            _dt = dt;
            _facts = facts;
            _bal = _b.Balance;
            _loc = _b.Locomotion;
            _sk = _b.Skeleton;
            if (!_b.Alive) return;
            _face = _b.Face;
            ReadIntent(_bal, _facts.Input, _dt);
            FeelHandSupport();
            MeasureStrength();
            BraceUp();
            BalanceOnOneLeg();
            LeanByWill();
        }

        /// <summary>Đang nằm: hai tay chống xuống nền được bao nhiêu lực.</summary>
        void FeelHandSupport()
        {
            double hPush = 0;
            if (_loc.Footing == Footing.Fallen || _loc.Footing == Footing.Getup)
            {
                double gYFloor = _facts.Ground.SurfaceY;
                Limbs lcB = _b.Limbs.Active ? _b.Limbs : null;
                if (lcB != null)
                {
                    foreach (Side sd in Sides.All)
                    {
                        LimbTrack arm = lcB.Arms[sd];
                        double aSup = _facts.Arm(sd);
                        if (aSup < 0.20) continue;
                        if (arm.Grip != null)
                        {
                            double gripMuFac = Clamp(0.35 + 0.65 * Clamp(arm.Grip.Mu / 0.75, 0.1, 1.0), 0.30, 1.0);
                            hPush += 0.72 * aSup * gripMuFac;
                        }
                        else if (arm.Holding)
                        {
                            Point? tgt = arm.Target;
                            Point? tip = _w.Grips.TipOf(_b, ContactKind.Hand, sd);
                            bool nearFloor = tgt != null && tgt.Value.Y >= gYFloor - 3.6 || tip != null && tip.Value.Y >= gYFloor - 2.6;
                            if (nearFloor) hPush += 0.42 * aSup;
                        }
                    }
                }
            }
            _bal.HandPush = Clamp(hPush, 0, 1.35);
        }

        /// <summary>Sức gượng lại và sức bước cứu, từ máu, hơi, cơ, độ mệt của chân và nền đang đứng.</summary>
        void MeasureStrength()
        {
            double legAvg = Clamp((_facts.FrontLeg + _facts.BackLeg) * 0.5, 0, 1);
            double armAvg = Clamp((_facts.FrontArm + _facts.BackArm) * 0.5, 0, 1);
            _bioVital = Clamp(_b.Blood / 100, 0.2, 1) * _w.Def.Stamina(_b.Oxygen, 0.25);
            double legFatigue = (_b.Parts.Shin.Front.AvgFatigue + _b.Parts.Shin.Back.AvgFatigue + _b.Parts.Thigh.Front.AvgFatigue
                + _b.Parts.Thigh.Back.AvgFatigue) * 0.25;
            double fatFactor = 1 - 0.50 * Clamp(legFatigue / 200, 0, 1);
            _power = _loc.MusclePower;
            double massFactor = Clamp(1.12 - (_loc.MassRatio - 1.0) * 0.20, 0.62, 1.18);
            _bal.RecoveryStrength =
                Clamp((0.68 * legAvg + 0.17 * armAvg + 0.15) * _bioVital * fatFactor * Clamp(_power, 0.6, 1.35) * massFactor, 0.05, 1.0);
            _effMu = Min(_loc.ActiveMu, _facts.Ground.Mu);
            double gripFactor = Clamp(0.28 + 0.72 * Clamp(_effMu / 0.85, 0.08, 1.0), 0.22, 1.0) * (1 - 0.45 * _facts.Ground.Sink);
            _bal.StepAbility = Clamp(legAvg * _bioVital * fatFactor * gripFactor, 0, 1.0);
        }

        /// <summary>Gồng cứng người, hoặc thụp xuống khoá thế. Gồng thường đốt hơi thở.</summary>
        void BraceUp()
        {
            bool wantBrace = _bal.Input.Brace && _b.Ground && !_facts.Crawling && _loc.Footing != Footing.Fallen && _b.Oxygen > 8;
            _wantStance = _bal.Input.StanceLock && _b.Ground && !_facts.Crawling && _loc.Footing != Footing.Fallen
                && _loc.Footing != Footing.Getup;
            _bal.StanceLock = _wantStance;
            double targetBrace = wantBrace || _wantStance
                ? Clamp((0.35 + 0.65 * _bal.RecoveryStrength) * Clamp(0.45 + 0.55 * (_effMu / 0.85), 0.35, 1.0), 0.15, 1.0)
                : 0;
            _bal.Brace = Lerp(_bal.Brace, targetBrace, Min(1, _dt * 14));
            if (wantBrace && !_wantStance) _b.Oxygen = Max(4, _b.Oxygen - 3.2 * _dt);
        }

        /// <summary>Đứng một chân (què hoặc cố ý): chân càng yếu, đứng càng lâu thì càng lắc.</summary>
        void BalanceOnOneLeg()
        {
            bool activeOneLeg = !_facts.Crawling && _b.Ground && _loc.Footing != Footing.Fallen && _loc.Footing != Footing.Getup
                && (_b.Posture == Posture.Limp || _bal.OneLeg);
            if (activeOneLeg)
            {
                Side supSide = (_bal.OneLeg && _bal.StandSide != null ? _bal.StandSide
                    : _facts.FrontLeg >= _facts.BackLeg ? Side.Front
                    : Side.Back).Value;
                _bal.StandSide = supSide;
                _bal.LiftSide = supSide.Other();
                double supLegVal = _facts.Leg(supSide);
                double hipAnchorX = _b.Skeleton.Joints.Hip[supSide].Def.AnchorX;
                _bal.OneLegTime += _dt;
                _bal.OneLegLoad = Clamp(_loc.MassRatio * 0.72 / Max(0.18, supLegVal * _power * _bioVital), 0.25, 2.5);
                double holdFatigue = Clamp(_bal.OneLegTime * 0.045 * _bal.OneLegLoad, 0, 0.55);
                double wobbleAmp = Clamp((_bal.OneLegLoad - 0.55) * 0.24 + holdFatigue * 0.22 + (1 - _effMu) * 0.14, 0.015, 0.42);
                _bal.OneLegWobble = wobbleAmp * (0.68 * Sin(_w.Frame * 0.17 + _b.Id * 1.3) + 0.32 * Cos(_w.Frame * 0.31 + _b.Id * 2.1));
                _bal.OneLegLean = Clamp(-hipAnchorX * 0.16, -0.22, 0.22);
                _bal.OneLegArms = Clamp(0.28 + wobbleAmp * 1.9 + Abs(_loc.ComErr) * 0.25, 0.25, 1.0);
                if (_bal.OneLegLoad > 0.90) _b.Oxygen = Max(4, _b.Oxygen - (_bal.OneLegLoad - 0.80) * 3.8 * _dt);
                if (_bal.OneLeg && (supLegVal < 0.32 || _bal.OneLegLoad > 1.85))
                    _sk.RootExtTorque = Clamp(_sk.RootExtTorque + _bal.OneLegWobble * 95, -240, 240);
            }
            else if (!_bal.OneLeg)
            {
                _bal.OneLegTime = 0;
                _bal.OneLegLoad = 0;
                _bal.OneLegLean = Lerp(_bal.OneLegLean, 0, Min(1, _dt * 10));
                _bal.OneLegArms = Lerp(_bal.OneLegArms, 0, Min(1, _dt * 10));
                _bal.OneLegWobble = 0;
            }
        }

        /// <summary>Ngả người theo ý: ngả NGƯỢC chiều cú đẩy thì gượng lại nhanh, ngả xuôi theo thì ngã nhanh hơn.</summary>
        void LeanByWill()
        {
            int lx = _bal.Input.LeanX;
            int py = _bal.Input.Pitch;
            WhipTrunk();
            double wantLean = -lx * _face * 0.32 + (_wantStance ? _stanceWhip : -py * 0.18);
            _bal.LeanOffset = Lerp(_bal.LeanOffset, wantLean, Min(1, _dt * (_wantStance ? 14 : 13)));
            _bal.ComShift = Lerp(_bal.ComShift, lx * 0.95, Min(1, _dt * 10));
            double pTorque = 0;
            if (_b.Ground && !_facts.Crawling && _loc.Footing != Footing.Fallen && _loc.Footing != Footing.Getup)
            {
                if (_bal.Brace > 0.05)
                {
                    double refAng = _wantStance ? _bal.LeanOffset : 0;
                    pTorque += Clamp(((refAng - _sk.RootAngle) * 82 - _sk.RootAngVel * 12) * _bal.Brace * _power, -125, 125);
                }
                if (Math.Abs(lx) > 0.05)
                {
                    int leanIntoTilt = -lx * _face;
                    if ((wantLean - _sk.RootAngle) * leanIntoTilt > 0) pTorque += leanIntoTilt * 58 * _bal.RecoveryStrength;
                    if (Abs(_facts.Disturb) > 12 || Abs(_loc.ComErr) > 0.8)
                    {
                        int pushSign = Sign(Or(_facts.Disturb, _loc.ComErr));
                        if (lx * pushSign < 0)
                        {
                            pTorque += Clamp((-_sk.RootAngle * 52 - _loc.ComErr * _face * 24) * _bal.RecoveryStrength, -105, 105);
                            _b.Vx *= 1 - Clamp(1.6 * _bal.RecoveryStrength * _effMu * _dt, 0, 0.08);
                        }
                        else pTorque += -_face * pushSign * 42;
                    }
                }
            }
            _bal.PlayerTorque = pTorque;
        }

        /// <summary>Đang thụp: tay kéo ra sau thì thân ngả theo lấy đà, tay quất ra trước thì gập người đổ đà.</summary>
        void WhipTrunk()
        {
            _stanceWhip = -0.05;
            if (_wantStance)
            {
                Limbs lcS = _b.Limbs.Active ? _b.Limbs : null;
                Grasp gSt = _b.Grasp;
                double? hx = null;
                if (gSt.Hands.Front != null && gSt.Hands.Front.Mode == SlotMode.Lift
                    || gSt.Hands.Back != null && gSt.Hands.Back.Mode == SlotMode.Lift)
                    hx = gSt.Cursor.X;
                else if (lcS != null)
                {
                    LimbTrack aF = lcS.Arms.Front, aB = lcS.Arms.Back;
                    if ((aF.Holding || aF.ThrowFollowTimer > 0) && aF.Target != null) hx = aF.Target.Value.X;
                    else if ((aB.Holding || aB.ThrowFollowTimer > 0) && aB.Target != null) hx = aB.Target.Value.X;
                    else if (aF.Target != null) hx = aF.Target.Value.X;
                }
                if (hx != null)
                {
                    double rel = Clamp((hx.Value - _b.X) * _face / 7.5, -1, 1);
                    _stanceWhip = rel < 0 ? -rel * 0.26 : -0.05 - rel * 0.19;
                }
            }
        }

        /// <summary>Chuyển giữa vững, loạng choạng, ngã và đứng dậy.</summary>
        public void Transition(LivingBody b, double dt, StepFacts facts)
        {
            _b = b;
            _dt = dt;
            _facts = facts;
            _bal = _b.Balance;
            _loc = _b.Locomotion;
            _sk = _b.Skeleton;
            _reflex = _b.Reflex;
            if (_facts.Crawling)
            {
                StayDown();
                return;
            }
            _effMu = Clamp(Min(_loc.ActiveMu, _facts.Ground.Mu), 0.05, 1.0);
            double effSink = _facts.Ground.Sink != 0 ? _facts.Ground.Sink : 0;
            _gripFactor = Clamp(0.18 + 0.82 * Clamp(_effMu / 0.78, 0.06, 1.0), 0.16, 1.0) * (1 - 0.35 * effSink);
            if (_bal.RollTimer > 0)
            {
                _bal.RollTimer = Max(0, _bal.RollTimer - _dt);
                if (_bal.RollTimer == 0) _bal.RollDir = 0;
            }
            if (_loc.Footing == Footing.Fallen)
            {
                LieFallen();
                return;
            }
            if (_loc.Footing == Footing.Getup)
            {
                Rise();
                return;
            }
            JudgeFall();
        }

        /// <summary>lăn</summary>
        bool TryStartRoll()
        {
            if (!_bal.Manual || _bal.WantRoll == 0 || _bal.RollCooldown > 0 || _bal.RollTimer > 0 || _b.Oxygen <= 8) return false;
            int rDir = Sign(_bal.WantRoll);
            _bal.RollDir = rDir;
            _bal.RollTimer = 0.38;
            _bal.RollCooldown = 0.56;
            _bal.Rise = 0;
            _bal.RiseVel = 0;
            _bal.Kneeling = false;
            _loc.Footing = Footing.Fallen;
            _loc.FallDir = rDir;
            _b.Face = rDir;
            double rollSpd = Clamp(76 * (0.45 + 0.55 * _gripFactor) / Pow(Max(0.55, _facts.MassRatio), 0.55), 34, 96);
            _b.Vx = Clamp(_b.Vx * 0.35 + rDir * rollSpd, -130, 130);
            _b.Oxygen = Max(4, _b.Oxygen - Clamp(3.6 * _facts.MassRatio, 2.4, 7.5));
            double sy = _facts.Ground.SurfaceY;
            for (int k = 0; k < 5; k++)
                _w.Host.Spark(_b.X, sy, -rDir * (14 + _w.Host.FxRandom() * 20), -10 - _w.Host.FxRandom() * 14, 0.25, 0x9ff0e4);
            _w.Host.Note("LĂN NÉ", _b.X, _b.Y + 12, 0x3fd6c3);
            return true;
        }

        /// <summary>Không còn chân: luôn bò, không có chuyện ngã.</summary>
        void StayDown()
        {
            _loc.Footing = Footing.Balanced;
            _loc.FallTimer = 0;
            _loc.Jump = JumpPhase.None;
            _loc.JumpTimer = 0;
            _loc.JumpBudget.Front = 0;
            _loc.JumpBudget.Back = 0;
            _bal.Phase = GetupPhase.None;
            _bal.Rise = 0;
            _bal.RiseVel = 0;
            _bal.Kneeling = false;
            _bal.RollTimer = 0;
        }

        /// <summary>Đang nằm. Hết choáng thì lăn né, nằm im, bò, hoặc gượng dậy khi người chơi muốn. True = còn nằm.</summary>
        void LieFallen()
        {
            _loc.FallTimer += _dt;
            _bal.Phase = GetupPhase.GroundContact;
            _bal.Rise = 0;
            _bal.RiseVel = 0;
            _bal.Kneeling = false;
            _bal.GetupSlipping = false;
            _loc.ExpectedVx = 0;
            _lcT = _b.Limbs.Active ? _b.Limbs : null;
            _hasFloorGrip = _lcT != null && _lcT.ProneGripping;
            if (!_hasFloorGrip && _loc.FallTimer >= 0.22 && TryStartRoll()) return;
            bool stunOver = _loc.FallTimer >= _bal.FallStun;
            if (!stunOver) return;
            if (_bal.Manual)
            {
                if (WaitForWill()) return;
            }
            BeginGetup();
        }

        /// <summary>
        /// Người chơi tự đứng dậy: phải giữ nút; còn tay thì tay phải chống nền trước, trừ khi được miễn. True = chưa dậy.
        /// </summary>
        bool WaitForWill()
        {
            bool wantRiseKey = _bal.RiseHold || _bal.StepPulse;
            if (_lcT != null)
            {
                bool canRiseHere = wantRiseKey
                    && (_facts.Input.RiseAlone || _hasFloorGrip || _bal.HandPush > 0.25 || _facts.ArmSum < 0.25);
                if (_bal.StayLow || !canRiseHere || _bal.RollTimer > 0)
                {
                    _bal.StepPulse = false;
                    return true;
                }
            }
            else
            {
                bool playerWantsRise = wantRiseKey || _bal.HandPush > 0.14;
                if (_bal.StayLow || !playerWantsRise || _bal.RollTimer > 0)
                {
                    _bal.StepPulse = false;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Bắt đầu gượng dậy: chọn chân khoẻ hơn để đặt, chọn cách theo số tay chân còn lành.</summary>
        void BeginGetup()
        {
            if (_bal.RollTimer <= 0 && (_facts.LegSum > 0.2 || _facts.ArmSum > 0.2))
            {
                _loc.Footing = Footing.Getup;
                _loc.FallTimer = 0;
                _loc.PeakGetupHandFn = 0;
                _bal.PeakShiftHandFn = 0;
                _bal.Rise = 0.04;
                _bal.RiseVel = 0;
                _bal.Phase = GetupPhase.FindSupport;
                _bal.PlantFoot = _facts.FrontLeg >= _facts.BackLeg ? Side.Front : Side.Back;
                _bal.Method = _facts.ArmSum < 0.25 ? GetupMethod.KneeRoll
                    : _facts.FrontArm < 0.30 || _facts.BackArm < 0.30 ? GetupMethod.OneArm
                    : _facts.LegSum < 1.1 ? GetupMethod.OneLeg
                    : GetupMethod.HandsAndLegs;
                _bal.StepPulse = false;
            }
        }

        /// <summary>Đang gượng dậy: lực đẩy của tay chân trừ trọng lượng người. Nhả ra giữa chừng thì khuỵu xuống lại.</summary>
        void Rise()
        {
            _loc.FallTimer += _dt;
            _loc.ExpectedVx = 0;
            _noArms = _bal.Method == GetupMethod.KneeRoll || _facts.ArmSum < 0.20;
            _oneArm = _bal.Method == GetupMethod.OneArm;
            _armCap = Clamp((_facts.FrontArm + _facts.BackArm) * 0.5, 0, 1);
            _legCap = Clamp((_facts.FrontLeg + _facts.BackLeg) * 0.5, 0, 1);
            _power = _loc.MusclePower;
            _vitalFac = Clamp(_b.Blood / 100, 0.25, 1) * _w.Def.Stamina(_b.Oxygen, 0.25);
            _massPen = Clamp(1.0 / Pow(Max(0.55, _facts.MassRatio), 0.65), 0.40, 1.32);
            if (_bal.Manual && _bal.Rise < 0.34 && TryStartRoll()) return;
            ReadEffort();
            if (PushUp()) return;
            AdvancePhase();
            FinishGetup();
            _bal.StepPulse = false;
        }

        /// <summary>Người chơi đang gắng sức bao nhiêu: giữ nút, nhịp bấm, tay chống; giữ S thì quỳ lại hoặc nằm xuống.</summary>
        void ReadEffort()
        {
            _bal.Kneeling = false;
            _effort = 1.0;
            if (_bal.Manual)
            {
                if (_bal.StayLow)
                {
                    if (_bal.Rise >= 0.34 && _bal.Rise <= 0.72)
                    {
                        _bal.Kneeling = true;
                        _bal.Rise = Lerp(_bal.Rise, 0.52, Min(1, _dt * 8));
                        _bal.RiseVel = 0;
                        _effort = 0;
                    }
                    else _effort = -0.55;
                }
                else
                {
                    Limbs lcGup = _b.Limbs.Active ? _b.Limbs : null;
                    bool hasGripGup = lcGup != null && lcGup.ProneGripping;
                    if (lcGup != null)
                    {
                        if (_bal.RiseHold || _bal.StepPulse)
                        {
                            double handBoost = hasGripGup ? 0.42 + _bal.HandPush * 0.42 : _bal.HandPush * 0.55 + (_noArms ? 0.45 : 0.15);
                            double legDriveIn = (_bal.RiseHold ? 0.52 : 0) + (_bal.StepPulse ? 0.40 : 0);
                            _effort = Clamp(legDriveIn + handBoost, 0, 1.48);
                            if (_bal.StepPulse && _b.Oxygen > 6) _b.Oxygen = Max(4, _b.Oxygen - 2.0 * _facts.MassRatio);
                        }
                        else if (hasGripGup && _bal.Rise >= 0.12 && _bal.Rise <= 0.78)
                        {
                            _bal.Kneeling = _bal.Rise >= 0.34;
                            _bal.RiseVel = 0;
                            _effort = 0;
                        }
                        else _effort = 0;
                    }
                    else
                    {
                        double legDriveIn = (_bal.RiseHold ? 0.68 : 0) + (_bal.StepPulse ? 0.52 : 0);
                        double handDriveIn = _bal.HandPush * 0.85;
                        _effort = Clamp(legDriveIn + handDriveIn, 0, 1.48);
                        if (_bal.StepPulse && _b.Oxygen > 6) _b.Oxygen = Max(4, _b.Oxygen - 2.2 * _facts.MassRatio);
                    }
                    if (_facts.Input.RiseAlone && _bal.RiseHold) _effort = Max(_effort, 1);
                }
            }
        }

        /// <summary>Đẩy người lên. True = không nổi, ngã xuống lại.</summary>
        bool PushUp()
        {
            if (!_bal.Kneeling)
            {
                double mechCap = _noArms ? 0.50 * _legCap + 0.14
                    : _oneArm ? 0.28 * _armCap + 0.46 * _legCap + 0.10
                    : 0.44 * _armCap + 0.46 * _legCap + 0.10;
                double driveRate = Max(0, _effort) * 0.80 * mechCap * _gripFactor * _power * _vitalFac * _massPen;
                double gravSag = (_effort > 0.08 ? 0.085 : 0.44) * Pow(Max(0.55, _facts.MassRatio), 0.45) + (_effort < 0 ? 0.55 : 0);
                double netRate = driveRate - gravSag;
                _bal.RiseVel = Lerp(_bal.RiseVel, netRate, Min(1, _dt * 10));
                _bal.Rise = Clamp(_bal.Rise + _bal.RiseVel * _dt, 0, 1.02);
                _bal.GetupSlipping = _effort > 0.10 && _effMu <= 0.24;
                if (_bal.GetupSlipping)
                {
                    _b.Vx = Clamp(_b.Vx + _loc.FallDir * (0.26 - _effMu) * 28 * _dt, -90, 90);
                    if (Abs(_bal.RiseVel) < 0.25)
                    {
                        double sy = _facts.Ground.SurfaceY;
                        _w.Host.Spark(_b.X + _b.Face * 2, sy, -_b.Face * 18, -8, 0.20, 0xccf4ff);
                    }
                }
                if (_effort > 0.10) _b.Oxygen = Max(4, _b.Oxygen - (2.4 + 2.0 * _facts.MassRatio) * Min(1.2, _effort) * _dt);
                if (_bal.Rise <= 0.015 && _loc.FallTimer > 0.18)
                {
                    _loc.Footing = Footing.Fallen;
                    _loc.FallTimer = Max(0, _bal.FallStun - 0.18);
                    _bal.Phase = GetupPhase.GroundContact;
                    _bal.Rise = 0;
                    _bal.RiseVel = 0;
                    _bal.StepPulse = false;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Tiến độ 0..1 chia thành sáu pha của động tác đứng dậy.</summary>
        void AdvancePhase()
        {
            if (_bal.Rise >= 0.76 && _b.Limbs.ProneGripping)
            {
                foreach (Side sd in Sides.All)
                {
                    if (_b.Limbs.Arms[sd].Grip != null && _b.Limbs.Arms[sd].Grip.ProneGrip) _b.Limbs.Arms[sd].Grip = null;
                }
                _b.Limbs.ProneGripping = false;
            }
            GetupPhase prevPh = _bal.Phase;
            GetupPhase nextPh = GetupPhase.FindSupport;
            if (_bal.Rise >= 0.84) nextPh = GetupPhase.CenterCom;
            else if (_bal.Rise >= 0.58) nextPh = GetupPhase.PushUp;
            else if (_bal.Rise >= 0.38) nextPh = GetupPhase.PlantFoot;
            else if (_bal.Rise >= 0.18) nextPh = GetupPhase.ShiftWeight;
            if (nextPh != prevPh) _bal.Phase = nextPh;
            if (nextPh == GetupPhase.ShiftWeight || nextPh == GetupPhase.PlantFoot || nextPh == GetupPhase.PushUp)
                _bal.PeakShiftHandFn = Max(_bal.PeakShiftHandFn, _loc.HandFn);
        }

        /// <summary>Đã đứng hẳn. Bật dậy quá vội thì còn loạng choạng.</summary>
        void FinishGetup()
        {
            if (_bal.Rise >= 0.995)
            {
                bool rushedMessy = Abs(_b.Vx) > 22 || Abs(_sk.RootAngle) > 0.36;
                _loc.Footing = rushedMessy ? Footing.Stumble : Footing.Balanced;
                _loc.FallTimer = 0;
                _bal.Phase = GetupPhase.None;
                _bal.Rise = 0;
                _bal.RiseVel = 0;
                _bal.Kneeling = false;
                _bal.GetupSlipping = false;
            }
        }

        /// <summary>
        /// Đang đứng: còn gượng được không. Ngã khi nghiêng quá, bị xô quá tầm bước cứu, hoặc trọng tâm ở ngoài chân quá lâu.
        /// </summary>
        void JudgeFall()
        {
            double fallTiltThresh = 0.78 - (1 - _bal.RecoveryStrength) * 0.10;
            double fallErrThresh = 6.8 * Clamp(0.75 + 0.25 * _bal.RecoveryStrength, 0.75, 1.05);
            double tiltErr = Abs(_sk.RootAngle - _sk.GaitLean);
            double catchErr = _loc.CatchErr;
            double hingeAllow = Max(_sk.ReachHinge, _sk.ReachHingeHold);
            double absTilt = _sk.RootAngle < 0 ? Max(0, -_sk.RootAngle - hingeAllow) : _sk.RootAngle;
            bool beyondReach = _b.Ground && Abs(catchErr) > fallErrThresh && Abs(_facts.Disturb) > 38;
            double bestErr = _loc.CatchBestErr;
            bool overwhelmed = beyondReach && Abs(bestErr) > fallErrThresh * 2.3;
            _bal.CatchGraceMax = (0.05 + 0.08 * _bal.RecoveryStrength) * (0.55 + 0.45 * _bal.Assist);
            _bal.CatchGrace = beyondReach ? _bal.CatchGrace + _dt : Max(0, _bal.CatchGrace - 0.5 * _dt);
            _outAbs = Abs(_loc.ComOutside);
            if (_b.Ground && _outAbs > 0.35) _bal.Topple += _dt * Min(3, _outAbs);
            else _bal.Topple = Max(0, _bal.Topple - 2 * _dt);
            _toppled = _bal.Topple > 0.40;
            if (absTilt > fallTiltThresh || overwhelmed || _bal.CatchGrace > _bal.CatchGraceMax || _toppled) FallDown();
            else if (_b.Ground && (Abs(_loc.ComErr) > 2.2 || tiltErr > 0.34))
            {
                if (_loc.Footing != Footing.Stumble) _w.Host.Note("LẢO ĐẢO", _b.X, _b.Y + 4, 0xf4d35e);
                _loc.Footing = Footing.Stumble;
                _loc.Jump = JumpPhase.None;
                _loc.JumpTimer = 0;
                _loc.JumpBudget.Front = 0;
                _loc.JumpBudget.Back = 0;
            }
            else if (Abs(_loc.ComErr) < 1.2 && tiltErr < 0.22 && Abs(_sk.RootAngVel) < 2.2) _loc.Footing = Footing.Balanced;
        }

        /// <summary>Ngã: đổ về phía lệch, càng mạnh thì choáng càng lâu.</summary>
        void FallDown()
        {
            _bal.CatchGrace = 0;
            _bal.Topple = 0;
            _loc.Footing = Footing.Fallen;
            _loc.FallDir = (_toppled && _outAbs > 0.35 ? _loc.ComOutside
                : Abs(_loc.ComErr) > 0.1 ? _loc.ComErr
                : Abs(_facts.Disturb) > 0.1 ? _facts.Disturb
                : -_sk.RootAngle * _b.Face) >= 0 ? 1 : -1;
            _loc.FallTimer = 0;
            _loc.Jump = JumpPhase.None;
            _loc.JumpTimer = 0;
            _loc.JumpBudget.Front = 0;
            _loc.JumpBudget.Back = 0;
            _loc.PeakGetupHandFn = 0;
            _bal.OneLeg = false;
            _bal.Rise = 0;
            _bal.RiseVel = 0;
            _bal.Kneeling = false;
            _bal.RollTimer = 0;
            _bal.GetupSlipping = false;
            double impE = Hypot(_b.Vx, _b.Vy) * 0.50 + Abs(_sk.RootAngVel) * 4.5;
            _bal.FallStun = Clamp(0.45 + impE / 180 * 0.42 + (_facts.MassRatio - 0.85) * 0.25 + _reflex.Concussion * 0.55, 0.48, 1.45);
            _bal.Phase = GetupPhase.GroundContact;
            if (Max(_facts.FrontArm, _facts.BackArm) >= 0.35) _reflex.FallBreak = true;
            _w.Host.Note(_reflex.FallBreak ? "NGÃ, KỊP CHỐNG TAY" : "NGÃ!", _b.X, _b.Y + 6, 0xff5c6c);
        }

        /// <summary>Cuối khung: đứng sát mép tới đâu, đang trượt bao nhiêu, vững bao nhiêu.</summary>
        public void Measure(LivingBody b, double dt, StepFacts facts)
        {
            _b = b;
            _dt = dt;
            _facts = facts;
            _bal = _b.Balance;
            _loc = _b.Locomotion;
            _sk = _b.Skeleton;
            if (!_b.Alive) return;
            MeasureEdge();
            MeasureSlip();
            MeasureStability();
        }

        /// <summary>Điểm bắt cách giữa chỗ tựa bao xa. Đang đi bình thường thì tính cả chỗ sắp đặt chân.</summary>
        void MeasureEdge()
        {
            double effMin = _loc.SupportMin, effMax = _loc.SupportMax;
            bool controlledGait = _loc.Footing == Footing.Balanced && _b.Ground && !_bal.OneLeg && _b.Posture == Posture.Stand
                && Abs(_facts.Disturb) < 14 && _loc.Gait.ActiveSwing != null && (Abs(_b.Vx) > 3 || _facts.MoveDir != 0);
            if (controlledGait)
            {
                FootTrack swFt = _loc.Gait.Feet[_loc.Gait.ActiveSwing.Value];
                effMin = Min(effMin, swFt.TargetX - 1.1);
                effMax = Max(effMax, swFt.TargetX + 1.1);
            }
            double width = Max(0, effMax - effMin);
            double halfW = Max(0.4, width * 0.5);
            double midX = (effMin + effMax) * 0.5;
            double distFromCenter = Abs(_loc.CaptureX - midX);
            _bal.EdgeProximity = Clamp(distFromCenter / halfW, 0, 2.5);
        }

        /// <summary>Bàn chân đang trượt nhiều hay ít, 0..1.</summary>
        void MeasureSlip()
        {
            double curSlipAccum = _loc.Gait.StanceSlipAccum;
            double dSlip = Max(0, curSlipAccum - _bal.SlipAccum);
            _bal.SlipAccum = curSlipAccum;
            double instSlip = _facts.AnySlip
                ? Clamp(0.28 + dSlip / Max(_dt, 1e-3) * 0.045 + (1 - Clamp(_loc.ActiveMu, 0.05, 1)) * 0.35, 0, 1)
                : 0;
            _bal.SlipAmount = Lerp(_bal.SlipAmount, instSlip, Min(1, _dt * (_facts.AnySlip ? 14 : 5)));
        }

        /// <summary>Vững bao nhiêu phần, 0..1.</summary>
        void MeasureStability()
        {
            if (_loc.Footing == Footing.Fallen) _bal.Stability = 0;
            else if (_loc.Footing == Footing.Getup) _bal.Stability = Clamp(0.15 + 0.60 * (1 - Abs(_sk.RootAngle) / 1.4), 0.10, 0.78);
            else
            {
                double marginScore = Clamp(1 - Max(0, _bal.EdgeProximity - 0.35) * 0.78, 0, 1);
                double leanScore = Clamp(1 - Abs(_sk.RootAngle - _sk.GaitLean) / 0.78, 0, 1);
                double velScore = Clamp(1 - Abs(_sk.RootAngVel) / 11.0, 0, 1);
                double slipScore = Clamp(1 - _bal.SlipAmount * 0.65, 0.25, 1);
                double capScore = Clamp(0.35 + 0.65 * _bal.RecoveryStrength, 0.35, 1);
                double oneLegPen = _b.Posture == Posture.Limp || _bal.OneLeg
                    ? Clamp(1 - Max(0, _bal.OneLegLoad - 0.65) * 0.35, 0.48, 0.92)
                    : 1.0;
                double braceBoost = _bal.Brace * 0.14;
                double rawStab = (0.36 * marginScore + 0.28 * leanScore + 0.14 * velScore + 0.22 * slipScore) * capScore * oneLegPen
                    + braceBoost;
                _bal.Stability = Clamp(rawStab, 0, 1);
            }
        }

        /// <summary>Ý muốn giữ thăng bằng của khung này. Nút bước cứu bấm một lần tính một nhịp, cách nhau ít nhất 0,22 giây.</summary>
        static void ReadIntent(Balance bal, in BodyInput input, double dt)
        {
            BalanceInput i = input.Balance;
            i.LeanX = Clamp(i.LeanX, -1, 1);
            i.Pitch = Clamp(i.Pitch, -1, 1);
            i.RollDir = Clamp(i.RollDir, -1, 1);
            bal.Assist = Clamp(input.Assist, 0, 1);
            bal.Input = i;
            if (i.StepTrigger && bal.StepCooldown <= 0)
            {
                bal.StepPulse = true;
                bal.StepCooldown = 0.22;
            }
            bal.Manual = i.Manual;
            bal.RiseHold = i.RiseHold;
            bal.StayLow = i.StayLow;
            bal.WantRoll = i.RollDir;
            if (bal.StepCooldown > 0) bal.StepCooldown = Max(0, bal.StepCooldown - dt);
            if (bal.RollCooldown > 0) bal.RollCooldown = Max(0, bal.RollCooldown - dt);
        }

        /// <summary>
        /// Đang gồng thì cú đẩy bớt mạnh: trả về phần còn lại của lực đẩy và của lực xoay. Gồng kiểu thường tốn hơi, thụp người
        /// thì không.
        /// </summary>
        public void Absorb(LivingBody b, double dvx, double dvy, double spin, out double push, out double twist)
        {
            push = twist = 1;
            Balance bal = b.Balance;
            if (!b.Alive || bal.Brace <= 0.08 || !b.Ground) return;
            double force = Hypot(dvx, dvy) + Abs(spin) * 3.0;
            double less = Clamp(bal.Brace * 0.44, 0, 0.48);
            if (!bal.StanceLock) b.Oxygen = Max(4, b.Oxygen - Clamp(force * 0.08 * bal.Brace, 1.5, 9.5));
            if (force > 22) _w.Host.Note("GỒNG: −" + Round(less * 100) + "% LỰC ĐẨY", b.X, b.Y + 4, 0x3fd6c3);
            push = 1 - less;
            twist = 1 - Clamp(bal.Brace * 0.56, 0, 0.58);
        }
    }
}
