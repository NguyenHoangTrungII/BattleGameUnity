using System;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Tư thế mong muốn của mọi khớp trong từng hoàn cảnh (đứng, đi, chạy, loạng choạng, ngã, đứng dậy, leo, bò, một chân), rồi lò xo
    /// khớp kéo thân theo. Bàn chân và bàn tay được đặt bằng động học ngược nên chạm đúng đất thật.
    /// </summary>
    sealed class PoseOps
    {
        readonly BodyWorld _w;
        public PoseOps(BodyWorld w) { _w = w; }

        Balance _bal;
        bool _ukemi, _noArms, _isProne, _intentionalOneLeg, _stumbling, _running, _braking, _urgentReach;
        double _h, _dt, _speed, _prevReachBend, _prevStanceSquat, _gaitLeanRate, _prevGaitLean, _torsoBaseY, _slump, _rise, _legPhase;
        double _sprint, _gaitLeanCmd, _reachDrop;
        Gait _gait;
        GetupPhase _phase;
        int _face, _dirSign;
        Joint _j;
        JointSet _js;
        Limbs _limbs, _ctrl;
        LivingBody _b;
        Locomotion _loc;
        Reflex _reflex;
        Side _plantSide, _trailSide, _goodSide, _badSide;
        Skeleton _sk;

        /// <summary>Tay nghỉ thế nào khi nằm: chống xuống nền, duỗi sấp, hay duỗi ngửa.</summary>
        enum ArmRest : byte { Propped, Prone, Supine }

        /// <summary>Tính tư thế mong muốn rồi cho các lò xo khớp kéo thân tới đó (hai nhịp nhỏ mỗi khung).</summary>
        public void StepJoints(LivingBody b, double dt)
        {
            _b = b;
            _sk = _b.Skeleton;
            Aim(_b, dt);
            int sub = 2;
            _h = dt / sub;
            for (int s = 0; s < sub; s++)
            {
                SpringTrunk();
                foreach (Joint j in _sk.Joints.Order)
                {
                    _j = j;
                    if (_j.Health == JointHealth.Severed)
                    {
                        _j.AngVel = 0;
                        _j.ExtTorque = 0;
                        continue;
                    }
                    SpringJoint();
                }
                SkeletonOps.SolveForward(_b);
            }
        }

        /// <summary>Mình: lò xo có cản, mềm khi vừa ngã, cứng dần khi đứng dậy.</summary>
        void SpringTrunk()
        {
            Locomotion loc = _b.Locomotion;
            double rootMass = Max(0.55, loc.MassRatio);
            double armSupport = _w.Skeleton.ArmSupport(_b, Side.Front) + _w.Skeleton.ArmSupport(_b, Side.Back);
            Balance balJ = _b.Balance;
            double kRoot = loc.Footing == Footing.Fallen ? (balJ.RollTimer > 0 ? 88 : loc.FallTimer < 0.30 ? 38 : 54)
                : loc.Footing == Footing.Getup ? Lerp(armSupport > 0.2 ? 48 : 30, armSupport > 0.2 ? 128 : 72, Clamp(balJ.Rise, 0, 1))
                : 225;
            int cRoot = loc.Footing == Footing.Fallen ? (balJ.RollTimer > 0 ? 13 : loc.FallTimer < 0.30 ? 11 : 16)
                : loc.Footing == Footing.Getup ? 24
                : 21;
            double rootAlpha = (kRoot * (_sk.RootTargetAngle - _sk.RootAngle) - cRoot * _sk.RootAngVel + _sk.RootExtTorque) / rootMass;
            _sk.RootAngVel = Clamp(_sk.RootAngVel + rootAlpha * _h, -15, 15);
            _sk.RootAngle = Clamp(_sk.RootAngle + _sk.RootAngVel * _h, -1.55, 1.55);
            _sk.RootExtTorque *= 0.68;
        }

        /// <summary>
        /// Một khớp: cơ kéo về góc mong muốn, trọng lực kéo xuống, cú đánh làm giật. Cơ hỏng thì chỉ còn trọng lực: chi buông thõng.
        /// </summary>
        void SpringJoint()
        {
            double motor = _j.Health == JointHealth.Limp ? 0.03 : 0.10 + 0.90 * _j.MotorStrength * _j.MotorStrength;
            double boost = BoostOf(_b, _j);
            double spring = _j.Def.Stiffness * motor * boost;
            double inertiaDamp = Sqrt(Max(0.25, _j.Inertia / Max(0.12, _j.Def.BaseInertia)));
            double damp = _j.Def.Damping * inertiaDamp * (0.28 + 0.72 * _j.MotorStrength);
            double target = Clamp(_j.TargetAngle, _j.MinAngle, _j.MaxAngle);
            double motorTorque = spring * (target - _j.Angle) - damp * _j.AngVel;
            double parentFacing = _b.Parts[_j.Def.Parent].FacingWorldAngle;
            double worldFacingA = parentFacing + _j.Angle;
            int gravScale = _j.Def.Passive ? 38 : _j.Health == JointHealth.Limp ? 54 : 26;
            double gravTorque = -_j.Def.GravitySign * gravScale * _j.Inertia * Sin(worldFacingA);
            double totalTorque = motorTorque + gravTorque + _j.ExtTorque;
            double alpha = totalTorque / Max(0.12, _j.Inertia);
            _j.AngVel = Clamp(_j.AngVel + alpha * _h, -26, 26);
            _j.Angle += _j.AngVel * _h;
            if (_j.Angle < _j.MinAngle)
            {
                _j.Angle = _j.MinAngle;
                if (_j.AngVel < 0) _j.AngVel *= -0.18;
            }
            else if (_j.Angle > _j.MaxAngle)
            {
                _j.Angle = _j.MaxAngle;
                if (_j.AngVel > 0) _j.AngVel *= -0.18;
            }
            _j.ExtTorque *= 0.68;
        }

        void Aim(LivingBody b, double dt)
        {
            _b = b;
            _dt = dt;
            _sk = _b.Skeleton;
            _js = _sk.Joints;
            _speed = Abs(_b.Vx);
            _face = _b.Face;
            Reset();
            _torsoBaseY = _b.Y + BodyDef.RootRestY;
            _loc = _b.Locomotion;
            _bal = _b.Balance;
            if (_loc.Footing == Footing.Fallen)
            {
                LiePose();
                return;
            }
            if (_loc.Footing == Footing.Getup)
            {
                RisePose();
                return;
            }
            _limbs = _b.Limbs.Active && (_b.Limbs.Climbing || _b.Limbs.Mantle != null || _b.Limbs.DynoTimer > 0 || _b.Limbs.Hop != null)
                ? _b.Limbs
                : null;
            if (_limbs == null) _sk.FloorCrawlLow = null;
            if (_limbs != null && _b.Posture != Posture.Immobile)
            {
                ClimbPose();
                return;
            }
            if (_b.Posture == Posture.Crawl || _b.Posture == Posture.Immobile)
            {
                DragPose();
                return;
            }
            if (_b.Posture == Posture.Limp || _bal.OneLeg && _b.Posture == Posture.Stand)
            {
                OneLegPose();
                return;
            }
            StandPose();
        }

        /// <summary>Mặt đất dưới x, dò từ quanh thân.</summary>
        double GroundAt(double x, double y) => _w.Host.SurfaceY(x, y);

        /// <summary>Chống một tay xuống nền, cách vai xBias ô về phía trước.</summary>
        void PlantBraceArm(Side side, double xBias, double yLift = 0.65)
        {
            Joint shoulder = _js.Shoulder[side];
            Joint elbow = _js.Elbow[side];
            Joint wrist = _js.Wrist[side];
            if (shoulder.Health == JointHealth.Severed) return;
            double handWx = shoulder.Wx + _face * xBias;
            double groundY = GroundAt(handWx, _b.Y + 8) - yLift;
            double tx = (handWx - shoulder.Wx) * _face;
            double ty = Clamp(groundY - shoulder.Wy, -1.2, shoulder.Len + elbow.Len - 0.10);
            Bend bend = SkeletonOps.SolveTwoBones(shoulder.Len, elbow.Len, tx, ty, 1);
            shoulder.TargetAngle = Clamp(bend.A1 - _sk.RootAngle, shoulder.MinAngle, shoulder.MaxAngle);
            elbow.TargetAngle = Clamp(bend.A2, elbow.MinAngle, elbow.MaxAngle);
            wrist.TargetAngle = Clamp(-(bend.A1 + bend.A2) * 0.30, wrist.MinAngle, wrist.MaxAngle);
            _sk.HandGoal[side] = new Point(handWx, groundY);
        }

        /// <summary>Đưa lòng bàn tay tới đích mà khuỷu và tay không bao giờ chui xuống dưới nền.</summary>
        void SolveArmAboveFloor(Side side, double rawX, double rawY, bool isGripped)
        {
            Joint shoulder = _js.Shoulder[side];
            Joint elbow = _js.Elbow[side];
            Joint wrist = _js.Wrist[side];
            double floorY = GroundAt(rawX, _b.Y + 8);
            bool isFallenFlat = _loc.Footing == Footing.Fallen;
            double groundY = floorY - 0.35;
            double txRaw = (rawX - shoulder.Wx) * _face;
            double tgtY = Min(rawY, groundY);
            if (isFallenFlat && !isGripped && rawY >= floorY - 1.2 && Abs(txRaw) < 2.2)
            {
                int dirX = txRaw >= -0.35 ? 1 : -1;
                txRaw = dirX * (dirX > 0 ? 3.2 : 2.4);
            }
            double tgtX = shoulder.Wx + txRaw * _face;
            double dx = tgtX - shoulder.Wx, dy = tgtY - shoulder.Wy;
            double dist = Or(Hypot(dx, dy), 1e-4);
            double L1 = shoulder.Len, L2 = elbow.Len, Lhand = 0.95;
            bool nearFloor = tgtY >= floorY - 1.05;
            double wrX = tgtX - dx / dist * (nearFloor ? 0.85 : Lhand * 0.85);
            double wrY = Min(tgtY - (nearFloor ? 0.35 : dy / dist * Lhand * 0.85), floorY - 0.70);
            Bend bend = SkeletonOps.SolveTwoBones(L1, L2, (wrX - shoulder.Wx) * _face, wrY - shoulder.Wy, 1);
            double shA = SkeletonOps.WrapToRange(bend.A1 - _sk.RootAngle, shoulder.MinAngle, shoulder.MaxAngle);
            double elA = Clamp(bend.A2, elbow.MinAngle, elbow.MaxAngle);
            double elFloor = floorY - 0.35;
            double wa1 = -_face * (_sk.RootAngle + shA);
            double ex = shoulder.Wx - Sin(wa1) * L1;
            double ey = shoulder.Wy + Cos(wa1) * L1;
            if (ey > elFloor)
            {
                double maxCos1 = Clamp((elFloor - shoulder.Wy) / L1, -1, 1);
                double minAbsWa1 = Acos(maxCos1);
                double dxSh = tgtX - shoulder.Wx;
                double curWa1 = -_face * (_sk.RootAngle + shoulder.Angle);
                int turn = Abs(dxSh) < 0.85 ? (curWa1 <= 0 ? -1 : 1) : dxSh >= 0 ? -1 : 1;
                double wa1C = turn * minAbsWa1;
                shA = SkeletonOps.WrapToRange(-_face * wa1C - _sk.RootAngle, shoulder.MinAngle, shoulder.MaxAngle);
                wa1 = -_face * (_sk.RootAngle + shA);
                ex = shoulder.Wx - Sin(wa1) * L1;
                ey = shoulder.Wy + Cos(wa1) * L1;
                double aimWa2 = Atan2(-(tgtX - ex), tgtY - ey);
                elA = SkeletonOps.WrapToRange(-_face * aimWa2 - (_sk.RootAngle + shA), elbow.MinAngle, elbow.MaxAngle);
            }
            double wa2 = -_face * (_sk.RootAngle + shA + elA);
            double hy = ey + Cos(wa2) * (L2 + Lhand);
            if (hy > floorY - 0.05)
            {
                double maxCos2 = Clamp((floorY - 0.05 - ey) / (L2 + Lhand), -1, 1);
                double minAbsWa2 = Acos(maxCos2);
                double dxEl = tgtX - ex;
                double curWa2 = -_face * (_sk.RootAngle + shoulder.Angle + elbow.Angle);
                int turn2 = Abs(dxEl) < 0.55 ? (curWa2 <= 0 ? -1 : 1) : dxEl >= 0 ? -1 : 1;
                double wa2C = turn2 * Max(Abs(wa2), minAbsWa2);
                elA = SkeletonOps.WrapToRange(-_face * wa2C - (_sk.RootAngle + shA), elbow.MinAngle, elbow.MaxAngle);
                wa2 = -_face * (_sk.RootAngle + shA + elA);
            }
            shoulder.TargetAngle = shA;
            elbow.TargetAngle = elA;
            wrist.TargetAngle = Clamp(-(_sk.RootAngle + shA + elA) * 0.20, wrist.MinAngle, wrist.MaxAngle);
            _sk.HandGoal[side] = new Point(tgtX, tgtY);
        }

        /// <summary>Tay khi nằm hoặc đang đứng dậy: theo con trỏ nếu người chơi đang dùng, không thì chống hoặc duỗi.</summary>
        void ApplyGroundArmWithPlayer(Side side, double fallbackBias, ArmRest restMode)
        {
            Limbs ctrl = _b.Limbs.Active ? _b.Limbs : null;
            Joint shoulder = _js.Shoulder[side];
            Joint elbow = _js.Elbow[side];
            Joint wrist = _js.Wrist[side];
            if (shoulder.Health == JointHealth.Severed) return;
            LimbTrack arm = ctrl != null ? ctrl.Arms[side] : null;
            if (arm != null && (arm.Grip != null || arm.Holding || arm.Target != null || arm.ReleaseTimer > 0))
            {
                bool isGrip = arm.Grip != null;
                Point? raw = isGrip ? new Point(arm.Grip.X, arm.Grip.Y) : arm.Target;
                if (raw != null)
                {
                    SolveArmAboveFloor(side, raw.Value.X, raw.Value.Y, isGrip);
                    return;
                }
            }
            if (restMode == ArmRest.Prone)
            {
                shoulder.TargetAngle = Clamp(side == Side.Front ? 2.38 : 2.18, shoulder.MinAngle, shoulder.MaxAngle);
                elbow.TargetAngle = Clamp(side == Side.Front ? 0.85 : 0.70, elbow.MinAngle, elbow.MaxAngle);
                wrist.TargetAngle = -0.20;
            }
            else if (restMode == ArmRest.Supine)
            {
                shoulder.TargetAngle = Clamp(side == Side.Front ? -0.30 : -0.12, shoulder.MinAngle, shoulder.MaxAngle);
                elbow.TargetAngle = Clamp(side == Side.Front ? 0.22 : 0.16, elbow.MinAngle, elbow.MaxAngle);
                wrist.TargetAngle = 0.05;
            }
            else PlantBraceArm(side, fallbackBias, 0.65);
        }

        /// <summary>Đặt bàn chân đúng mặt nền thật khi đang đứng dậy.</summary>
        void PlantGroundFootIK(Side side, double footWx, double liftY = 0)
        {
            Joint hip = _js.Hip[side];
            Joint knee = _js.Knee[side];
            Joint ankle = _js.Ankle[side];
            if (hip.Health == JointHealth.Severed) return;
            double groundY = GroundAt(footWx, _b.Y + 8) - 1.0 - liftY;
            double tx = Clamp((footWx - hip.Wx) * _face, -5.6, 5.6);
            double ty = Clamp(groundY - hip.Wy, -1.2, hip.Len + knee.Len - 0.08);
            Bend bend = SkeletonOps.SolveTwoBones(hip.Len, knee.Len, tx, ty, -1);
            hip.TargetAngle = Clamp(bend.A1 - _sk.RootAngle, hip.MinAngle, hip.MaxAngle);
            knee.TargetAngle = Clamp(bend.A2, knee.MinAngle, knee.MaxAngle);
            double gL = GroundAt(footWx - 2, _b.Y + 8);
            double gR = GroundAt(footWx + 2, _b.Y + 8);
            double slopeFacing = Clamp(-_face * Atan2(gR - gL, 4), -0.45, 0.45);
            ankle.TargetAngle = Clamp(slopeFacing - (bend.A1 + bend.A2), ankle.MinAngle, ankle.MaxAngle);
            _sk.FootGoal[side] = new Point(footWx, groundY);
        }

        /// <summary>Một chân khi đứng: đá theo đích, buông khi ở trên không, còn lại thì đặt đúng dấu chân đang khoá.</summary>
        void SolveLeg(Side side)
        {
            Joint hip = _js.Hip[side];
            Joint knee = _js.Knee[side];
            Joint ankle = _js.Ankle[side];
            Limbs limbs = _b.Limbs.Active ? _b.Limbs : null;
            if (limbs != null && limbs.Legs[side].Target != null)
            {
                Point? goal = limbs.Legs[side].Target;
                double tx = (goal.Value.X - hip.Wx) * _face;
                double ty = goal.Value.Y - hip.Wy;
                Bend bend2 = SkeletonOps.SolveTwoBones(hip.Len, knee.Len, tx, ty, -1);
                hip.TargetAngle = Clamp(bend2.A1 - _sk.RootTargetAngle, hip.MinAngle, hip.MaxAngle);
                knee.TargetAngle = Clamp(bend2.A2, knee.MinAngle, knee.MaxAngle);
                ankle.TargetAngle = Clamp(-(bend2.A1 + bend2.A2) * 0.35 + 0.15, ankle.MinAngle, ankle.MaxAngle);
                _sk.FootGoal[side] = new Point(goal.Value.X, goal.Value.Y);
                return;
            }
            if (!_b.Ground)
            {
                int sign = side == Side.Front ? 1 : -1;
                hip.TargetAngle = sign * 0.42 - _sk.RootTargetAngle;
                knee.TargetAngle = side == Side.Front ? -0.95 : -0.58;
                ankle.TargetAngle = -0.25;
                return;
            }
            FootTrack gf = _gait.Feet[side];
            double footWx = gf.Wx;
            double lift = gf.LiftH;
            double sx = Clamp((footWx - _b.X) * _face - hip.Def.AnchorX, -4.35, 4.35);
            double groundY = GroundAt(footWx, _b.Y + 8) - 1.05;
            double hipY = _torsoBaseY + _sk.RootYOffset + hip.Def.AnchorY;
            double legMax = hip.Len + knee.Len - 0.08;
            double squatDrop = Max(_sk.ReachSquat, _sk.StanceSquat);
            double dy = Clamp(Min(groundY - hipY - lift, legMax - squatDrop), 2.0, legMax);
            Bend bend = SkeletonOps.SolveTwoBones(hip.Len, knee.Len, sx, dy, -1);
            hip.TargetAngle = bend.A1 - _sk.RootTargetAngle;
            knee.TargetAngle = bend.A2;
            double gL = GroundAt(footWx - 2, _b.Y + 8);
            double gR = GroundAt(footWx + 2, _b.Y + 8);
            double slopeFacing = Clamp(-_face * Atan2(gR - gL, 4), -0.45, 0.45);
            double brakeToeLift = _braking && (footWx - _b.X) * Sign(Or(_b.Vx, 1)) > 0.5 ? 0.28 : 0;
            ankle.TargetAngle = Clamp(slopeFacing + brakeToeLift - (bend.A1 + bend.A2), ankle.MinAngle, ankle.MaxAngle);
            _sk.FootGoal[side] = new Point(footWx, groundY - lift);
        }

        /// <summary>Xoá đích của khung trước; áo choàng đung đưa theo gió và vận tốc.</summary>
        void Reset()
        {
            _prevReachBend = _sk.ReachBend;
            _prevStanceSquat = _sk.StanceSquat;
            _sk.ReachBend = 0;
            _sk.ReachSquat = 0;
            _sk.ReachHinge = 0;
            _sk.StanceSquat = 0;
            _sk.ReachHingeHold = Max(0, _sk.ReachHingeHold - _dt * 1.6);
            _sk.FootGoal.Front = null;
            _sk.FootGoal.Back = null;
            _sk.HandGoal.Front = null;
            _sk.HandGoal.Back = null;
            for (int k = 0; k < _sk.Joints.Order.Length; k++)
                _sk.Joints.Order[k].TargetAngle = 0;
            _gaitLeanRate = Min(1, _dt * 9);
            _prevGaitLean = _sk.GaitLean;
            _sk.GaitLean = Lerp(_prevGaitLean, 0, _gaitLeanRate);
            _b.WindSway = Lerp(_b.WindSway, Clamp(-_b.Vx * .014 * _face + Sin((_w.Frame + _b.Id * 17) * .07) * .16, -1.1, .35),
                Min(1, _dt * 8));
            _js.Cloak.TargetAngle = -0.18 + _b.WindSway;
        }

        /// <summary>Đang nằm: nằm sấp, nằm ngửa, hoặc cuộn tròn lăn né.</summary>
        void LiePose()
        {
            Reflex reflex = _b.Reflex;
            bool isProne = _face * _loc.FallDir >= 0;
            bool rolling = _bal.RollTimer > 0;
            if (rolling)
            {
                RollPose();
                return;
            }
            _ukemi = reflex.FallBreak && _loc.FallTimer < 0.34;
            _slump = Clamp(_loc.FallTimer / 0.30, 0, 1);
            _sk.RootTargetAngle = -_face * _loc.FallDir * (_ukemi ? 1.32 : Lerp(1.42, 1.50, _slump));
            double yOffLying = _ukemi ? 5.1 : Lerp(5.3, 5.8, _slump);
            int tgtSign = SignOr(_sk.RootTargetAngle, 1);
            double tiltProg = Clamp(_sk.RootAngle * tgtSign / Max(0.6, Abs(_sk.RootTargetAngle)), 0, 1);
            _sk.RootYOffset = yOffLying * (1 - Cos(tiltProg * Pi * 0.5));
            if (isProne) PronePose();
            else SupinePose();
        }

        /// <summary>Co gối và khuỷu, lăn theo nền.</summary>
        void RollPose()
        {
            double rollPhase = 1 - Clamp(_bal.RollTimer / 0.38, 0, 1);
            _sk.RootTargetAngle = -_face * _bal.RollDir * Lerp(1.38, 0.82, Sin(rollPhase * Pi));
            _sk.RootYOffset = Lerp(5.4, 4.0, Sin(rollPhase * Pi));
            _js.Neck.TargetAngle = 0.52;
            SetLeg(Side.Front, 1.18, -1.96, 0.25);
            SetLeg(Side.Back, 0.88, -1.80, 0.20);
            ApplyGroundArmWithPlayer(Side.Front, 1.4, ArmRest.Prone);
            ApplyGroundArmWithPlayer(Side.Back, 0.9, ArmRest.Prone);
        }

        /// <summary>Nằm sấp; đang trườn thì chân đạp nhè nhẹ.</summary>
        void PronePose()
        {
            Limbs ctrl = _b.Limbs.Active ? _b.Limbs : null;
            bool crawlingNow = ctrl != null && ctrl.ProneGripping && Abs(_b.Vx) > 2.0;
            if (crawlingNow) _b.CrawlPhase += _dt * (4.5 + Abs(_b.Vx) * 0.14);
            double kick = crawlingNow ? Sin(_b.CrawlPhase) : 0;
            _js.Neck.TargetAngle = _ukemi ? 0.38 : ctrl != null && ctrl.ProneGripping ? 0.52 : 0.20;
            SetLeg(Side.Front, Lerp(0.18, 0.12, _slump) + kick * 0.22, Lerp(-0.28, -0.14, _slump) - Max(0, kick) * 0.42, -0.35);
            SetLeg(Side.Back, Lerp(0.28, 0.24, _slump) - kick * 0.22, Lerp(-0.34, -0.20, _slump) - Max(0, -kick) * 0.42, -0.35);
            ApplyGroundArmWithPlayer(Side.Front, 3.4, _ukemi ? ArmRest.Propped : ArmRest.Prone);
            ApplyGroundArmWithPlayer(Side.Back, 2.5, _ukemi ? ArmRest.Propped : ArmRest.Prone);
        }

        /// <summary>Nằm ngửa.</summary>
        void SupinePose()
        {
            _js.Neck.TargetAngle = _ukemi ? -0.32 : -0.12;
            SetLeg(Side.Front, Lerp(-0.22, -0.18, _slump), Lerp(-0.14, -0.05, _slump), 0.20);
            SetLeg(Side.Back, Lerp(0.02, 0.04, _slump), Lerp(-0.12, -0.05, _slump), 0.20);
            ApplyGroundArmWithPlayer(Side.Front, -2.4, _ukemi ? ArmRest.Propped : ArmRest.Supine);
            ApplyGroundArmWithPlayer(Side.Back, -1.8, _ukemi ? ArmRest.Propped : ArmRest.Supine);
        }

        /// <summary>Gượng dậy: mình nâng dần theo tiến độ, bàn chân luôn đặt trên nền thật.</summary>
        void RisePose()
        {
            _phase = _bal.Phase;
            _rise = Clamp(_bal.Rise, 0, 1);
            _plantSide = _bal.PlantFoot;
            _trailSide = _plantSide.Other();
            _noArms = _bal.Method == GetupMethod.KneeRoll;
            _dirSign = -_face * _loc.FallDir;
            _isProne = _face * _loc.FallDir >= 0;
            RaiseTrunk();
            PlaceRisingFeet();
            PlaceRisingHands();
        }

        /// <summary>Góc và độ cao của mình theo tiến độ: chống dậy, dồn trọng lượng, quỳ, đẩy lên, đứng thẳng.</summary>
        void RaiseTrunk()
        {
            double lean = 1.42, drop = 5.4;
            if (_rise < 0.18)
            {
                double u = _rise / 0.18;
                lean = Lerp(1.46, _noArms ? 1.24 : 1.26, u);
                drop = Lerp(5.60, _noArms ? 5.00 : 5.05, u);
            }
            else if (_rise < 0.38)
            {
                double u = (_rise - 0.18) / 0.20;
                lean = Lerp(_noArms ? 1.24 : 1.26, _noArms ? 0.96 : 0.92, u);
                drop = Lerp(_noArms ? 5.00 : 5.05, _noArms ? 4.25 : 4.05, u);
            }
            else if (_rise < 0.58)
            {
                double u = (_rise - 0.38) / 0.20;
                lean = Lerp(_noArms ? 0.96 : 0.92, _noArms ? 0.66 : 0.56, u);
                drop = Lerp(_noArms ? 4.25 : 4.05, _noArms ? 3.25 : 2.95, u);
            }
            else if (_rise < 0.84)
            {
                double u = (_rise - 0.58) / 0.26;
                lean = Lerp(_noArms ? 0.66 : 0.56, 0.20, u);
                drop = Lerp(_noArms ? 3.25 : 2.95, 0.95, u);
            }
            else
            {
                double u = (_rise - 0.84) / 0.16;
                lean = Lerp(0.20, 0.02, u);
                drop = Lerp(0.95, 0.12, u);
            }
            _sk.RootTargetAngle = _dirSign * lean;
            _sk.RootYOffset = drop;
            _js.Neck.TargetAngle = Clamp(-_sk.RootAngle * Lerp(0.32, 0.62, _rise), _js.Neck.MinAngle, _js.Neck.MaxAngle);
        }

        /// <summary>Sấp: chân từ phía sau kéo dần về dưới người. Ngửa: co chân lại rồi đứng lên.</summary>
        void PlaceRisingFeet()
        {
            Joint plantHip = _js.Hip[_plantSide];
            Joint trailHip = _js.Hip[_trailSide];
            if (_isProne)
            {
                double plantX = 0, trailX = 0;
                if (_rise < 0.35)
                {
                    double u = _rise / 0.35;
                    plantX = plantHip.Wx - _face * Lerp(4.8, 3.4, u);
                    trailX = trailHip.Wx - _face * Lerp(5.3, 4.2, u);
                }
                else if (_rise < 0.65)
                {
                    double u = (_rise - 0.35) / 0.30;
                    plantX = Lerp(plantHip.Wx - _face * 3.4, _b.X + _face * 2.1, u);
                    trailX = Lerp(trailHip.Wx - _face * 4.2, _b.X - _face * 2.4, u);
                }
                else
                {
                    double u = Clamp((_rise - 0.65) / 0.35, 0, 1);
                    plantX = Lerp(_b.X + _face * 2.1, _b.X + _face * 1.0, u);
                    trailX = Lerp(_b.X - _face * 2.4, _b.X - _face * 1.0, u);
                }
                PlantGroundFootIK(_plantSide, plantX, 0);
                PlantGroundFootIK(_trailSide, trailX, 0);
            }
            else
            {
                double pullU = Clamp(_rise / 0.72, 0, 1);
                double plantX = Lerp(plantHip.Wx + _face * 5.1, _b.X + _face * 1.1, pullU);
                double trailX = Lerp(trailHip.Wx + _face * 4.5, _b.X - _face * 0.9, pullU);
                PlantGroundFootIK(_plantSide, plantX, 0);
                PlantGroundFootIK(_trailSide, trailX, 0);
            }
        }

        /// <summary>Hai tay chống nền đẩy người lên, gần đứng thẳng thì rời đất.</summary>
        void PlaceRisingHands()
        {
            if (_phase == GetupPhase.CenterCom || _bal.Kneeling || _rise >= 0.76)
            {
                Limbs ctrl = _b.Limbs.Active ? _b.Limbs : null;
                if (ctrl != null && (ctrl.Arms.Front.Holding || ctrl.Arms.Back.Holding || ctrl.DualGuard)) _w.ArmPose.Apply(_b);
                else
                {
                    _js.Shoulder.Front.TargetAngle = 0.48;
                    _js.Elbow.Front.TargetAngle = 0.92;
                    _js.Shoulder.Back.TargetAngle = -0.28;
                    _js.Elbow.Back.TargetAngle = 0.78;
                }
            }
            else if (_isProne)
            {
                double armBiasF = Lerp(2.6, 1.0, Clamp(_rise / 0.76, 0, 1));
                double armBiasB = Lerp(1.8, 0.3, Clamp(_rise / 0.76, 0, 1));
                ApplyGroundArmWithPlayer(Side.Front, armBiasF, ArmRest.Propped);
                ApplyGroundArmWithPlayer(Side.Back, armBiasB, ArmRest.Propped);
            }
            else
            {
                double armBiasF = -Lerp(0.8, 2.2, Clamp(_rise / 0.76, 0, 1));
                double armBiasB = -Lerp(1.4, 2.6, Clamp(_rise / 0.76, 0, 1));
                ApplyGroundArmWithPlayer(Side.Front, armBiasF, ArmRest.Propped);
                ApplyGroundArmWithPlayer(Side.Back, armBiasB, ArmRest.Propped);
            }
        }

        /// <summary>Đang leo, trèo mép, nhảy tay hay bò sàn.</summary>
        void ClimbPose()
        {
            if (_limbs.Mantle != null)
            {
                MantlePose();
                return;
            }
            if (_limbs.Hop != null)
            {
                HopPose();
                return;
            }
            if (_limbs.DynoTimer > 0 && _limbs.Arms.Front.Grip == null && _limbs.Arms.Back.Grip == null)
            {
                LaunchPose();
                return;
            }
            ClimbSurface kind = _limbs.Climb;
            if (kind != ClimbSurface.Floor) _sk.FloorCrawlLow = null;
            _legPhase = _limbs.ClimbLegPhase;
            if (kind == ClimbSurface.Floor) CrawlPose();
            else if (kind == ClimbSurface.Ceiling) CeilingPose();
            else WallPose();
            _w.ArmPose.Apply(_b);
        }

        /// <summary>Trèo qua mép: hai tay ấn mép, gối co cao cho khỏi vướng rồi duỗi chân đứng lên.</summary>
        void MantlePose()
        {
            Mantle m = _limbs.Mantle;
            double pushFrac = m.Phase == MantlePhase.PushOver ? Clamp(m.PhaseT / 0.22, 0, 1) : 0;
            bool clearedLip = (_b.X - m.EdgeX) * m.Dir >= 1.5;
            _sk.RootTargetAngle = m.Phase == MantlePhase.PullUp ? -0.34 : Lerp(-0.46, -0.06, pushFrac);
            _sk.RootYOffset = m.Phase == MantlePhase.PullUp ? -0.65 : clearedLip ? Lerp(0.55, 0.0, pushFrac) : -0.45;
            _js.Neck.TargetAngle = m.Phase == MantlePhase.PullUp ? 0.34 : Lerp(0.32, 0.05, pushFrac);
            if (m.Phase == MantlePhase.PullUp || !clearedLip)
            {
                SetLeg(Side.Front, 1.28, -1.96, 0.25);
                SetLeg(Side.Back, 0.92, -1.82, 0.20);
            }
            else
            {
                SetLeg(Side.Front, Lerp(0.95, 0.14, pushFrac), Lerp(-1.45, -0.22, pushFrac), 0.12);
                SetLeg(Side.Back, Lerp(0.55, -0.10, pushFrac), Lerp(-1.15, -0.18, pushFrac), 0.08);
            }
            _w.ArmPose.Apply(_b);
        }

        /// <summary>Nhảy tay: nhún xuống rồi bật lên chụp chỗ cao hơn.</summary>
        void HopPose()
        {
            bool isDrop = _limbs.Hop.Phase == HopPhase.Drop;
            _sk.RootTargetAngle = isDrop ? -0.10 : -0.18;
            _sk.RootYOffset = isDrop ? 0.50 : -0.35;
            _js.Neck.TargetAngle = isDrop ? 0.28 : 0.42;
            SetLeg(Side.Front, isDrop ? 0.72 : 0.42, isDrop ? -1.45 : -0.95, isDrop ? 0.15 : -0.25);
            SetLeg(Side.Back, isDrop ? 0.42 : -0.12, isDrop ? -1.20 : -0.62, isDrop ? 0.10 : -0.28);
            _w.ArmPose.Apply(_b);
        }

        /// <summary>Búng đà: người vươn dài, một tay với cao.</summary>
        void LaunchPose()
        {
            _sk.RootTargetAngle = -0.16;
            _sk.RootYOffset = -0.35;
            _js.Neck.TargetAngle = 0.42;
            SetLeg(Side.Front, 0.45, -1.05, -0.25);
            SetLeg(Side.Back, -0.15, -0.65, -0.30);
            _w.ArmPose.Apply(_b);
        }

        /// <summary>Bò sàn: mình nằm ngang, đầu ngẩng, gối chạm đất đẩy phía sau.</summary>
        void CrawlPose()
        {
            double legPush = Sin(_legPhase);
            _sk.RootTargetAngle = -1.04 - legPush * 0.05;
            if (_sk.FloorCrawlLow == null)
                _sk.FloorCrawlLow = _b.Ground ? Clamp(_b.Y - (GroundAt(_b.X, _b.Y + 8) - 18 - 0.2) + _sk.RootYOffset, 0, 4.65) : 0;
            else _sk.FloorCrawlLow = Max(0, _sk.FloorCrawlLow.Value - _dt * 3.0);
            _sk.RootYOffset = 4.65 - _sk.FloorCrawlLow.Value - Abs(legPush) * 0.25;
            _js.Neck.TargetAngle = 0.68;
            foreach (Side sd in Sides.All)
            {
                Joint hip = _js.Hip[sd];
                Joint knee = _js.Knee[sd];
                Joint ankle = _js.Ankle[sd];
                if (hip.Health == JointHealth.Severed) continue;
                int turn = sd == Side.Front ? 1 : -1;
                double step = legPush * turn;
                double groundY = GroundAt(hip.Wx, hip.Wy + 6);
                double kneeY = groundY - 0.45;
                double h = kneeY - hip.Wy;
                if (h > 0.4)
                {
                    double th = h >= hip.Len ? 0 : Acos(Clamp(h / hip.Len, 0, 1));
                    double kneeX = hip.Wx + _face * (hip.Len * Sin(th) * 0.85 + step * 0.55);
                    double footWx = kneeX - _face * Sqrt(Max(0.5, knee.Len * knee.Len - 0.36));
                    double footWy = Min(groundY - 0.85, Max(kneeY, hip.Wy + 0.6));
                    Bend bend = SkeletonOps.SolveTwoBones(hip.Len, knee.Len, (footWx - hip.Wx) * _face, footWy - hip.Wy, -1);
                    hip.TargetAngle = Clamp(bend.A1 - _sk.RootTargetAngle, hip.MinAngle, hip.MaxAngle);
                    knee.TargetAngle = Clamp(bend.A2, knee.MinAngle, knee.MaxAngle);
                    ankle.TargetAngle = Clamp(0.35, ankle.MinAngle, ankle.MaxAngle);
                    _sk.FootGoal[sd] = new Point(footWx, footWy);
                }
                else
                {
                    hip.TargetAngle = Clamp(-0.22 + step * 0.42, hip.MinAngle, hip.MaxAngle);
                    knee.TargetAngle = Clamp(-1.18 - Max(0, step) * 0.45, knee.MinAngle, knee.MaxAngle);
                    ankle.TargetAngle = Clamp(0.35, ankle.MinAngle, ankle.MaxAngle);
                }
            }
        }

        /// <summary>Đu trần.</summary>
        void CeilingPose()
        {
            double sw = Sin(_legPhase) * 0.22;
            _sk.RootTargetAngle = Clamp(-_b.Vx * _face * 0.004, -0.35, 0.35);
            _sk.RootYOffset = -0.35;
            _js.Neck.TargetAngle = 0.38;
            SetLeg(Side.Front, 0.55 + sw, -1.15, -0.25);
            SetLeg(Side.Back, 0.28 - sw, -0.95, -0.25);
        }

        /// <summary>Bám tường: mình áp gần tường, hai chân thay nhau đạp lên.</summary>
        void WallPose()
        {
            _sk.RootTargetAngle = -0.22;
            _sk.RootYOffset = 0.35;
            _js.Neck.TargetAngle = 0.36;
            double wallX = _limbs.ClimbWallX ?? _b.X + _face * 3.0;
            foreach (Side sd in Sides.All)
            {
                Joint hip = _js.Hip[sd];
                Joint knee = _js.Knee[sd];
                Joint ankle = _js.Ankle[sd];
                if (hip.Health == JointHealth.Severed) continue;
                bool isF = sd == Side.Front;
                double cycle = Sin(_legPhase + (isF ? 0 : Pi));
                double footWx = Clamp(wallX - _face * 2.1, hip.Wx - 4.0, hip.Wx + 4.0);
                double footWy = hip.Wy + (isF ? 2.85 : 3.75) + cycle * 1.25;
                double tx = (footWx - hip.Wx) * _face;
                double ty = Clamp(footWy - hip.Wy, 1.4, hip.Len + knee.Len - 0.12);
                Bend bend = SkeletonOps.SolveTwoBones(hip.Len, knee.Len, tx, ty, -1);
                hip.TargetAngle = Clamp(bend.A1 - _sk.RootTargetAngle, hip.MinAngle, hip.MaxAngle);
                knee.TargetAngle = Clamp(Min(bend.A2, -0.68), knee.MinAngle, knee.MaxAngle);
                ankle.TargetAngle = Clamp(-(bend.A1 + bend.A2) * 0.35 + 0.22, ankle.MinAngle, ankle.MaxAngle);
                _sk.FootGoal[sd] = new Point(footWx, footWy);
            }
        }

        /// <summary>Không còn chân: hai tay thay nhau vươn ra kéo thân đi.</summary>
        void DragPose()
        {
            if (_speed > 1.2) _b.CrawlPhase += _dt * 7.2;
            double pull = _b.Posture == Posture.Crawl && _speed > 1.2 ? Sin(_b.CrawlPhase) : 0;
            _sk.RootTargetAngle = -1.18 - pull * 0.06;
            _sk.RootYOffset = 5.1 - Abs(pull) * 0.3;
            _js.Neck.TargetAngle = 0.72;
            SetLeg(Side.Front, -0.15, -0.25, 0);
            SetLeg(Side.Back, -0.25, -0.20, 0);
            // Với tay ra trước chừng đó thì nền thấp hơn vai bao nhiêu.
            double floorDrop(Side side, double reach)
            {
                Joint shoulder = _js.Shoulder[side];
                Joint elbow = _js.Elbow[side];
                double groundY = GroundAt(shoulder.Wx + _face * reach, _b.Y + 8) - 0.35;
                return Clamp(groundY - shoulder.Wy - 0.95, 1.2, shoulder.Len + elbow.Len - 0.12);
            }
            double reachF = 3.2 + pull * 1.45;
            double liftF = floorDrop(Side.Front, reachF) - Max(0, pull) * 0.65;
            double reachB = 3.2 - pull * 1.45;
            double liftB = floorDrop(Side.Back, reachB) - Max(0, -pull) * 0.65;
            Bend ikF = SkeletonOps.SolveTwoBones(_js.Shoulder.Front.Len, _js.Elbow.Front.Len, reachF, liftF, 1);
            Bend ikB = SkeletonOps.SolveTwoBones(_js.Shoulder.Back.Len, _js.Elbow.Back.Len, reachB, liftB, 1);
            SetArm(Side.Front, ikF.A1 - _sk.RootTargetAngle, ikF.A2, -0.35);
            SetArm(Side.Back, ikB.A1 - _sk.RootTargetAngle, ikB.A2, -0.35);
        }

        /// <summary>Đứng hoặc nhảy lò cò một chân.</summary>
        void OneLegPose()
        {
            _intentionalOneLeg = _bal.OneLeg && _b.Posture == Posture.Stand;
            if (_speed > 2 && _b.Ground) _b.HopPhase += _dt * 8.2;
            else _b.HopPhase += _dt * 1.6;
            double hop = !_intentionalOneLeg && _speed > 2 && _b.Ground ? Abs(Sin(_b.HopPhase)) * 1.6 : 0;
            double crouchY = _loc.CrouchComp + (_bal.Input.Brace ? 0.55 : 0);
            double slLean = _bal.OneLegLean + _bal.OneLegWobble + _bal.LeanOffset;
            _sk.RootTargetAngle = Clamp((_intentionalOneLeg ? -0.10 : -0.14) + slLean - (_speed > 2 ? Sin(_b.HopPhase) * 0.08 : 0)
                - (_loc.Jump == JumpPhase.Crouch ? 0.14 : 0), -0.58, 0.58);
            _sk.RootYOffset = (_b.Ground ? (_intentionalOneLeg ? 0.25 : 0.45) - hop : -0.35) + crouchY;
            _js.Neck.TargetAngle = Clamp(-_sk.RootTargetAngle * 0.65, _js.Neck.MinAngle, _js.Neck.MaxAngle);
            double frontUp = _w.Skeleton.LegSupport(_b, Side.Front);
            double backUp = _w.Skeleton.LegSupport(_b, Side.Back);
            _goodSide = _bal.StandSide ?? (frontUp >= backUp ? Side.Front : Side.Back);
            _badSide = _goodSide.Other();
            PlantGoodLeg();
            PoseLiftedLeg();
            PoseArmsForBalance();
        }

        /// <summary>Chân trụ đặt ngay dưới trọng tâm.</summary>
        void PlantGoodLeg()
        {
            Joint hip = _js.Hip[_goodSide];
            Joint knee = _js.Knee[_goodSide];
            Joint ankle = _js.Ankle[_goodSide];
            if (!_b.Ground)
            {
                hip.TargetAngle = 0.36 - _sk.RootTargetAngle;
                knee.TargetAngle = -0.82;
                ankle.TargetAngle = -0.22;
            }
            else
            {
                double stride = _speed > 2 ? Sin(_b.HopPhase) * 1.6 : _intentionalOneLeg ? -hip.Def.AnchorX * 0.55 : 0;
                double footWx = _b.X + _face * (hip.Def.AnchorX + stride);
                double groundY = GroundAt(footWx, _b.Y + 8) - 1.05;
                double hipY = _torsoBaseY + _sk.RootYOffset + hip.Def.AnchorY;
                double footLift = !_intentionalOneLeg && _speed > 2 && _b.Ground ? Max(0, -Cos(_b.HopPhase)) * 1.3 : 0;
                Bend bend = SkeletonOps.SolveTwoBones(hip.Len, knee.Len, stride,
                    Clamp(groundY - hipY - footLift, 2.0, hip.Len + knee.Len - 0.08), -1);
                hip.TargetAngle = bend.A1 - _sk.RootTargetAngle;
                knee.TargetAngle = bend.A2;
                ankle.TargetAngle = Clamp(-(bend.A1 + bend.A2), ankle.MinAngle, ankle.MaxAngle);
                _sk.FootGoal[_goodSide] = new Point(footWx, groundY - footLift);
            }
        }

        /// <summary>Chân kia: đá tới đích, co lên giữ thế, hoặc buông vì đau.</summary>
        void PoseLiftedLeg()
        {
            _limbs = _b.Limbs.Active ? _b.Limbs : null;
            if (_limbs != null && _limbs.Legs[_badSide].Target != null)
            {
                Joint kHip = _js.Hip[_badSide];
                Joint kKnee = _js.Knee[_badSide];
                Joint kAnk = _js.Ankle[_badSide];
                Point? goal = _limbs.Legs[_badSide].Target;
                double tx = (goal.Value.X - kHip.Wx) * _face;
                double ty = goal.Value.Y - kHip.Wy;
                Bend bend = SkeletonOps.SolveTwoBones(kHip.Len, kKnee.Len, tx, ty, -1);
                kHip.TargetAngle = Clamp(bend.A1 - _sk.RootTargetAngle, kHip.MinAngle, kHip.MaxAngle);
                kKnee.TargetAngle = Clamp(bend.A2, kKnee.MinAngle, kKnee.MaxAngle);
                kAnk.TargetAngle = Clamp(-(bend.A1 + bend.A2) * 0.4 + 0.18, kAnk.MinAngle, kAnk.MaxAngle);
                _sk.FootGoal[_badSide] = new Point(goal.Value.X, goal.Value.Y);
            }
            else if (_intentionalOneLeg)
            {
                _js.Hip[_badSide].TargetAngle = 1.28 - _sk.RootTargetAngle * 0.5;
                _js.Knee[_badSide].TargetAngle = -0.58;
                _js.Ankle[_badSide].TargetAngle = 0.15;
            }
            else
            {
                _js.Hip[_badSide].TargetAngle = 0.25;
                _js.Knee[_badSide].TargetAngle = -0.65;
                _js.Ankle[_badSide].TargetAngle = -0.25;
            }
        }

        /// <summary>Dang tay giữ thăng bằng, trừ khi tay đang theo con trỏ.</summary>
        void PoseArmsForBalance()
        {
            if (_limbs != null && (_limbs.Arms.Front.Target != null || _limbs.Arms.Back.Target != null || _limbs.DualGuard))
                _w.ArmPose.Apply(_b);
            else
            {
                double spread = Clamp(0.55 + _bal.OneLegArms * 0.95, 0.55, 1.55);
                double wBias = Clamp(_bal.OneLegWobble * 2.4 + _bal.LeanOffset * 0.8, -0.6, 0.6);
                _js.Shoulder.Front.TargetAngle = Clamp(spread + wBias + (_speed > 2 ? Cos(_b.HopPhase) * 0.28 : 0),
                    _js.Shoulder.Front.MinAngle, _js.Shoulder.Front.MaxAngle);
                _js.Elbow.Front.TargetAngle = Lerp(0.68, 0.25, _bal.OneLegArms);
                _js.Shoulder.Back.TargetAngle = Clamp(-spread * 0.90 + wBias - (_speed > 2 ? Cos(_b.HopPhase) * 0.28 : 0),
                    _js.Shoulder.Back.MinAngle, _js.Shoulder.Back.MaxAngle);
                _js.Elbow.Back.TargetAngle = Lerp(0.65, 0.28, _bal.OneLegArms);
            }
        }

        /// <summary>Đứng, đi, chạy, phanh, loạng choạng: cùng một cách tính, không có ranh giới cứng.</summary>
        void StandPose()
        {
            _gait = _loc.Gait;
            _reflex = _b.Reflex;
            _stumbling = _loc.Footing == Footing.Stumble && _b.Ground;
            _running = _speed > 4 && _b.Ground;
            _sprint = _gait.SprintFrac;
            _braking = _gait.Braking && _b.Ground;
            _b.WalkCycle += _dt * (_running ? 5.2 + _speed * 0.1 : 1.6);
            LeanTrunk();
            BendToReach();
            SteadyHead();
            SolveLeg(Side.Front);
            SolveLeg(Side.Back);
            ChooseArms();
        }

        /// <summary>Độ nghiêng và độ hạ của mình: theo tốc độ, dốc, phanh, phản xạ, gồng và trượt.</summary>
        void LeanTrunk()
        {
            double wantStanceSquat = _bal.StanceLock && _b.Ground && _loc.Jump == JumpPhase.None ? 1.85 : 0;
            _sk.StanceSquat = Lerp(_prevStanceSquat, wantStanceSquat, Min(1, _dt * 12));
            double braceCrouch = _b.Ground && _loc.Jump == JumpPhase.None
                ? _bal.Brace * 0.88 + Math.Max(0, -(!_bal.StanceLock ? _bal.Input.Pitch : 0)) * 0.75
                : 0;
            double crouchY = _loc.CrouchComp + (_b.Ground && _loc.Jump == JumpPhase.None ? _reflex.CrouchBias : 0) + braceCrouch;
            double strideSpread = 0;
            if (_b.Ground) strideSpread = Abs(_gait.Feet.Front.Wx - _gait.Feet.Back.Wx);
            double dynamicDip = _b.Ground
                ? Clamp((strideSpread - 1.5) * 0.24, 0, 1.15) + (_braking ? 0.55 : 0) + (_stumbling ? 0.35 : 0)
                : -0.4;
            double idleBreath = !_running && _b.Ground && !_stumbling ? Sin(_b.WalkCycle) * 0.16 : 0;
            double gAhead = _b.Ground ? GroundAt(_b.X + _face * 2.4, _b.Y + 8) : _b.Y + 18;
            double gBehind = _b.Ground ? GroundAt(_b.X - _face * 2.4, _b.Y + 8) : _b.Y + 18;
            double slopeSink = _b.Ground ? Clamp(Abs(gAhead - gBehind) * 0.38, 0, 1.8) : 0;
            double slopeLean = _b.Ground ? Clamp((gBehind - gAhead) * 0.032, -0.14, 0.14) : 0;
            double driveLean = -_b.Vx * _face * (0.0036 + 0.0014 * _sprint);
            if (_braking) driveLean = Sign(Or(_b.Vx, _face)) * _face * 0.28;
            else if (_gait.WantSprint && _b.Ground) driveLean -= 0.12 * _sprint;
            double reflexLean = _reflex.HipLean;
            double stumbleLean = _stumbling ? Clamp(-_loc.ComErr * _face * 0.085, -0.52, 0.52) : 0;
            double perturbLean = _reflex.GaitPerturb > 0.08
                ? Clamp(-_reflex.GaitPerturbDir * _face * _reflex.GaitPerturb * 0.26, -0.35, 0.35)
                : 0;
            double headHunch = _reflex.HeadGuardTimer > 0 ? Clamp(_reflex.HeadImpactDir * _face * 0.18 - 0.12, -0.28, 0.22) : 0;
            double playerLean = _bal.LeanOffset;
            double slipLean = _bal.SlipAmount > 0.20 ? Clamp(-Sign(Or(_b.Vx, _face)) * _face * _bal.SlipAmount * 0.26, -0.32, 0.32) : 0;
            double maxTilt = _stumbling ? 0.62 : 0.48;
            _sk.RootTargetAngle = Clamp(driveLean - slopeLean + reflexLean + stumbleLean + perturbLean + headHunch + playerLean + slipLean
                - (_loc.Jump == JumpPhase.Crouch ? 0.16 : 0), -maxTilt, maxTilt);
            _gaitLeanCmd = _b.Ground ? Clamp(driveLean - slopeLean, -0.48, 0.48) : 0;
            _sk.GaitLean = Lerp(_prevGaitLean, _gaitLeanCmd, _gaitLeanRate);
            _sk.RootYOffset = dynamicDip - idleBreath + crouchY + slopeSink;
        }

        /// <summary>Tay phải với xuống thấp thì khuỵu gối trước, rồi gập hông. Đang nhấc vật nặng thì ngả ra sau bù lại.</summary>
        void BendToReach()
        {
            _ctrl = _b.Limbs.Active ? _b.Limbs : null;
            _reachDrop = 0;
            _urgentReach = false;
            MeasureReachDrop();
            _sk.ReachBend = Lerp(_prevReachBend, Clamp(_reachDrop, 0, 7.5), Min(1, _dt * (_urgentReach ? 17 : 9)));
            _sk.ReachSquat = _sk.ReachBend > 0.02 ? Min(_sk.ReachBend * 0.75, 4.2) : 0;
            _sk.ReachHinge = 0;
            double volLean = _bal.StanceLock ? _bal.LeanOffset : 0;
            if (_sk.ReachBend > 0.02)
            {
                double hinge = Clamp(_sk.ReachBend * 0.13, 0, 0.85);
                _sk.ReachHinge = hinge;
                _sk.ReachHingeHold = Max(_sk.ReachHingeHold, hinge);
                _sk.RootTargetAngle = Clamp(_sk.RootTargetAngle - hinge, -0.95, 0.95);
                _sk.RootYOffset += 2.35 * (1 - Cos(hinge));
                volLean -= hinge;
            }
            if (_b.Grasp.LoadKg > 0.5 && _b.Ground)
            {
                double shift = (_b.Grasp.LoadX - _b.X) * _face * _b.Grasp.LoadKg / Max(25, _b.Locomotion.MassKg);
                double back = Clamp(shift * 0.32, -0.32, 0.32);
                _sk.RootTargetAngle = Clamp(_sk.RootTargetAngle + back, -0.95, 0.95);
                volLean += back;
            }
            if (volLean != 0) _sk.GaitLean = Lerp(_prevGaitLean, _gaitLeanCmd + volLean, _gaitLeanRate);
        }

        /// <summary>Tay còn thiếu bao nhiêu nữa mới tới đích khi người đứng thẳng.</summary>
        void MeasureReachDrop()
        {
            if (_ctrl != null && _b.Ground && !_stumbling && !_gait.WantSprint)
            {
                foreach (Side sd in Sides.All)
                {
                    LimbTrack arm = _ctrl.Arms[sd];
                    Point? tgt = arm.ReachDown ?? (arm.Active && arm.Grip == null ? arm.Target : null);
                    if (tgt == null) continue;
                    Joint shoulder = _js.Shoulder[sd], elbow = _js.Elbow[sd];
                    if (shoulder.Health == JointHealth.Severed) continue;
                    double R = shoulder.Len + (elbow.Health != JointHealth.Severed ? elbow.Len : 0) + 0.85;
                    double dx = (tgt.Value.X - _b.X) * _face - shoulder.Def.AnchorX;
                    double dy = tgt.Value.Y - (GroundAt(_b.X, _b.Y + 8) - 18 - 0.2 + BodyDef.RootRestY + shoulder.Def.AnchorY);
                    if (dy <= 0 || dx < -1.5 || dx > R + 4.5) continue;
                    double dxEff = Max(0, dx - 2.0);
                    double reachY = Sqrt(Max(0, R * R - Min(dxEff * dxEff, R * R * 0.81)));
                    _reachDrop = Max(_reachDrop, dy - reachY);
                    if (tgt.Value.Y > GroundAt(tgt.Value.X, _b.Y + 8) + 1.5) _urgentReach = true;
                }
            }
        }

        /// <summary>Cổ giữ đầu thẳng; bị đánh thì rụt cằm, choáng thì lắc lư.</summary>
        void SteadyHead()
        {
            double headTuck = _reflex.HeadGuardTimer > 0
                ? 0.42 * Clamp(_reflex.HeadGuardTimer / 0.6, 0, 1) - _reflex.HeadImpactDir * _face * 0.22
                : 0;
            double dazeSway = _reflex.Concussion > 0.08 ? Sin(_w.Frame * 0.24 + _b.Id) * _reflex.Concussion * 0.22 : 0;
            _js.Neck.TargetAngle = Clamp(-_sk.RootTargetAngle * 0.58 + headTuck + dazeSway + Sin(_b.WalkCycle * 0.5) * 0.025,
                _js.Neck.MinAngle, _js.Neck.MaxAngle);
        }

        /// <summary>Tay: theo con trỏ, gồng, đỡ ngã, che đầu, vung giữ thăng bằng, hay đánh tay theo bước.</summary>
        void ChooseArms()
        {
            Limbs ctrl = _b.Limbs.Active ? _b.Limbs : null;
            if (ctrl != null && (ctrl.Arms.Front.Target != null || ctrl.Arms.Back.Target != null || ctrl.DualGuard)) _w.ArmPose.Apply(_b);
            else if (_bal.Input.Brace && !_stumbling && _bal.SlipAmount < 0.35)
            {
                SetArm(Side.Front, 0.62 - _sk.RootTargetAngle * 0.4, 1.48, 0.18);
                SetArm(Side.Back, 0.28 - _sk.RootTargetAngle * 0.4, 1.32, 0.12);
            }
            else if (_reflex.FallBreak && !_b.Ground)
            {
                PlantBraceArm(Side.Front, 1.6);
                PlantBraceArm(Side.Back, 0.9);
            }
            else if (_reflex.HeadGuardTimer > 0.05) ShieldHead();
            else if (_stumbling || _braking || _bal.SlipAmount > 0.28 || Abs(_reflex.ArmWindmill) > 0.28) Windmill();
            else SwingArms();
        }

        /// <summary>Một tay che đầu, tay kia dang ra giữ thăng bằng.</summary>
        void ShieldHead()
        {
            Side guard = _reflex.HeadGuardSide;
            Side other = guard.Other();
            Joint shoulder = _js.Shoulder[guard];
            Joint elbow = _js.Elbow[guard];
            Joint wrist = _js.Wrist[guard];
            if (shoulder.Health != JointHealth.Severed)
            {
                double shieldWx = _b.Parts.Head.Wx + (_reflex.HeadImpactDir != 0 ? _reflex.HeadImpactDir : _face) * 1.85;
                double shieldWy = _b.Parts.Head.Wy - 1.35;
                double tx = (shieldWx - shoulder.Wx) * _face;
                double ty = shieldWy - shoulder.Wy;
                Bend bend = SkeletonOps.SolveTwoBones(shoulder.Len, elbow.Len, tx, ty, 1);
                shoulder.TargetAngle = Clamp(bend.A1 - _sk.RootTargetAngle, shoulder.MinAngle, shoulder.MaxAngle);
                elbow.TargetAngle = Clamp(bend.A2, elbow.MinAngle, elbow.MaxAngle);
                wrist.TargetAngle = 0.25;
                _sk.HandGoal[guard] = new Point(shieldWx, shieldWy);
            }
            Joint otherShoulder = _js.Shoulder[other];
            Joint otherElbow = _js.Elbow[other];
            Joint otherWrist = _js.Wrist[other];
            otherShoulder.TargetAngle = Clamp(-0.75 + _reflex.ArmWindmill * 0.65 - _sk.RootTargetAngle, otherShoulder.MinAngle,
                otherShoulder.MaxAngle);
            otherElbow.TargetAngle = 0.72;
            otherWrist.TargetAngle = 0.08;
        }

        /// <summary>Vung tay ngược chiều đổ.</summary>
        void Windmill()
        {
            double whirl = _reflex.ArmWindmill;
            double spread = _stumbling ? 1.35 : _braking ? 0.95 : 0.55 + Abs(whirl) * 0.85;
            double bias = whirl * 0.55;
            SetArm(Side.Front, Clamp(spread + bias - _sk.RootTargetAngle, _js.Shoulder.Front.MinAngle, _js.Shoulder.Front.MaxAngle),
                _stumbling ? 0.42 : 0.55, 0.10);
            SetArm(Side.Back, Clamp(-spread * 0.82 + bias - _sk.RootTargetAngle, _js.Shoulder.Back.MinAngle, _js.Shoulder.Back.MaxAngle),
                0.58, 0.05);
        }

        /// <summary>Đánh tay theo bước chân, chạy thì gập khuỷu hơn.</summary>
        void SwingArms()
        {
            double stridePhase = _running
                ? Clamp((_gait.Feet.Front.Wx - _gait.Feet.Back.Wx) * _face / 4.2, -1.25, 1.25)
                : Sin(_b.WalkCycle) * 0.08;
            double swingGain = _running ? 0.58 + 0.42 * _sprint : 0.75;
            double armSwing = stridePhase * swingGain;
            double elbowBend = _running ? 0.72 + 0.55 * _sprint : 0.42;
            double slipFlare = _reflex.StanceHalfWidth > 1.2 ? (_reflex.StanceHalfWidth - 1.2) * 0.55 : 0;
            SetArm(Side.Front, -armSwing + 0.12 + slipFlare - _sk.RootTargetAngle * 0.25, elbowBend + Max(0, -armSwing) * 0.42, 0.08);
            SetArm(Side.Back, armSwing - 0.10 - slipFlare - _sk.RootTargetAngle * 0.25, elbowBend + Max(0, armSwing) * 0.42, 0.05);
        }

        void SetLeg(Side side, double hip, double knee, double ankle)
        {
            _js.Hip[side].TargetAngle = hip;
            _js.Knee[side].TargetAngle = knee;
            _js.Ankle[side].TargetAngle = ankle;
        }

        void SetArm(Side side, double shoulder, double elbow, double wrist)
        {
            _js.Shoulder[side].TargetAngle = shoulder;
            _js.Elbow[side].TargetAngle = elbow;
            _js.Wrist[side].TargetAngle = wrist;
        }

        /// <summary>Chi đang được điều khiển trực tiếp thì gồng mạnh hơn bình thường.</summary>
        static double BoostOf(LivingBody b, Joint j)
        {
            Limbs limbs = b.Limbs;
            if (!limbs.Active) return 1.0;
            Chain chain = j.Def.Chain;
            bool frontArm = chain == Chain.FrontArm;
            bool arm = frontArm || chain == Chain.BackArm;
            if (arm)
            {
                LimbTrack track = frontArm ? limbs.Arms.Front : limbs.Arms.Back;
                if (track.Active || track.Grip != null)
                    return limbs.Climbing || limbs.Mantle != null || limbs.DynoTimer > 0 || limbs.Hop != null ? 1.95 : 1.55;
                return limbs.DualGuard ? 1.85 : 1.0;
            }
            bool kicking = chain == Chain.FrontLeg && limbs.Legs.Front.Active || chain == Chain.BackLeg && limbs.Legs.Back.Active;
            return kicking ? 1.45 : 1.0;
        }
    }
}
