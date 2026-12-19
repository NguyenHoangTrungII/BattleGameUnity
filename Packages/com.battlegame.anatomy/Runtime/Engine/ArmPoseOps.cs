using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Tư thế hai tay khi người chơi tự lái tay: theo con trỏ, theo chỗ đang bám, thủ chéo, hay bám mép.</summary>
    sealed class ArmPoseOps
    {
        readonly BodyWorld _w;
        public ArmPoseOps(BodyWorld w) { _w = w; }

        int _face;
        JointSet _js;
        Limbs _limbs;
        LivingBody _b;
        Skeleton _sk;

        public void Apply(LivingBody b)
        {
            _b = b;
            _sk = _b.Skeleton;
            _js = _sk.Joints;
            _face = _b.Face;
            _limbs = _b.Limbs;
            if (_limbs.Mantle != null)
            {
                HoldLedge();
                return;
            }
            if (_limbs.DualGuard && !_limbs.Climbing && _limbs.DynoTimer <= 0 && _limbs.Hop == null)
            {
                Guard();
                return;
            }
            bool stanceOn = _b.Balance.StanceLock && _b.Ground && !_limbs.Climbing && _limbs.DynoTimer <= 0 && _limbs.Hop == null;
            foreach (Side sd in Sides.All)
            {
                LimbTrack arm = _limbs.Arms[sd];
                Joint shoulder = _js.Shoulder[sd];
                Joint elbow = _js.Elbow[sd];
                Joint wrist = _js.Wrist[sd];
                if (shoulder.Health == JointHealth.Severed) continue;
                Point? goal = arm.Grip != null ? new Point(arm.Grip.X, arm.Grip.Y)
                    : arm.Reach != null ? new Point(arm.Reach.Value.X, arm.Reach.Value.Y)
                    : arm.Target;
                if (goal != null)
                {
                    double tx = (goal.Value.X - shoulder.Wx) * _face;
                    double ty = goal.Value.Y - shoulder.Wy;
                    Bend bend = SkeletonOps.SolveTwoBones(shoulder.Len, elbow.Len, tx, ty, 1);
                    shoulder.TargetAngle = ChooseShoulderAngle(bend.A1 - _sk.RootTargetAngle, shoulder.Angle, shoulder.MinAngle,
                        shoulder.MaxAngle);
                    elbow.TargetAngle = Clamp(bend.A2, elbow.MinAngle, elbow.MaxAngle);
                    bool cocked = arm.Grip == null && arm.Reach == null && tx < -0.5 && ty < 1.0;
                    wrist.TargetAngle = arm.Grip != null || arm.Reach != null
                        ? Clamp(-(bend.A1 + bend.A2) * 0.25, wrist.MinAngle, wrist.MaxAngle)
                        : Clamp(cocked ? -0.45 : arm.Charge > 0.2 ? -0.25 : 0.12, wrist.MinAngle, wrist.MaxAngle);
                    _sk.HandGoal[sd] = new Point(goal.Value.X, goal.Value.Y);
                }
                else if (_limbs.Climbing || _limbs.DynoTimer > 0 || _limbs.Hop != null)
                {
                    shoulder.TargetAngle = (sd == Side.Front ? 1.65 : 1.30) - _sk.RootTargetAngle;
                    elbow.TargetAngle = 0.55;
                    wrist.TargetAngle = -0.15;
                }
                else if (stanceOn)
                {
                    Side other = sd.Other();
                    LimbTrack otherArm = _limbs.Arms[other];
                    Joint otherShoulder = _js.Shoulder[other];
                    Point? otherGoal = otherArm.Target ?? null;
                    double behind = otherGoal != null ? (otherGoal.Value.X - otherShoulder.Wx) * _face : 0;
                    if (otherGoal != null && behind < -0.6)
                    {
                        shoulder.TargetAngle = Clamp(1.48 - _sk.RootTargetAngle, shoulder.MinAngle, shoulder.MaxAngle);
                        elbow.TargetAngle = 0.22;
                        wrist.TargetAngle = -0.08;
                    }
                    else if (otherGoal != null && behind > 1.2)
                    {
                        shoulder.TargetAngle = Clamp(-0.55 - _sk.RootTargetAngle * 0.5, shoulder.MinAngle, shoulder.MaxAngle);
                        elbow.TargetAngle = 1.15;
                        wrist.TargetAngle = 0.10;
                    }
                    else
                    {
                        shoulder.TargetAngle = Clamp((sd == Side.Front ? 0.65 : 0.35) - _sk.RootTargetAngle * 0.4, shoulder.MinAngle,
                            shoulder.MaxAngle);
                        elbow.TargetAngle = 1.18;
                        wrist.TargetAngle = 0.12;
                    }
                }
                else
                {
                    shoulder.TargetAngle = (sd == Side.Front ? 0.52 : -0.25) - _sk.RootTargetAngle * 0.35;
                    elbow.TargetAngle = sd == Side.Front ? 1.25 : 1.05;
                    wrist.TargetAngle = 0.12;
                }
            }
        }

        /// <summary>Chọn góc vai gần góc hiện tại nhất, để tay vòng qua đầu mượt mà không bị lật ngược.</summary>
        double ChooseShoulderAngle(double raw, double curAng, double lo, double hi)
        {
            double bestA = Clamp(raw, lo, hi), bestCost = 1e9;
            for (int k = -1; k <= 1; k++)
            {
                double cand = raw + k * Pi * 2;
                double cl = Clamp(cand, lo, hi);
                double cost = Abs(cand - cl) * 6.0 + Abs(cl - curAng);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestA = cl;
                }
            }
            return bestA;
        }

        /// <summary>Trèo mép: cả hai tay ấn lên mép.</summary>
        void HoldLedge()
        {
            Mantle m = _limbs.Mantle;
            foreach (Side sd in Sides.All)
            {
                Joint shoulder = _js.Shoulder[sd];
                Joint elbow = _js.Elbow[sd];
                Joint wrist = _js.Wrist[sd];
                if (shoulder.Health == JointHealth.Severed) continue;
                double hx = m.HandX + (sd == Side.Front ? m.Dir * 0.5 : -m.Dir * 0.35);
                double hy = m.HandY;
                Bend bend = SkeletonOps.SolveTwoBones(shoulder.Len, elbow.Len, (hx - shoulder.Wx) * _face, hy - shoulder.Wy, 1);
                shoulder.TargetAngle = Clamp(bend.A1 - _sk.RootTargetAngle, shoulder.MinAngle, shoulder.MaxAngle);
                elbow.TargetAngle = Clamp(bend.A2, elbow.MinAngle, elbow.MaxAngle);
                wrist.TargetAngle = Clamp(-(bend.A1 + bend.A2) * 0.30, wrist.MinAngle, wrist.MaxAngle);
                _sk.HandGoal[sd] = new Point(hx, hy);
            }
        }

        /// <summary>Thủ chéo hai tay trước ngực, cao thấp theo con trỏ.</summary>
        void Guard()
        {
            Point cur = (_limbs.Arms.Front.Target ?? _limbs.Arms.Back.Target) ?? new Point(_b.X + _face * 6, _b.Y + 6);
            double dy = Clamp(cur.Y - (_b.Y + 6.5), -3.5, 3.5);
            foreach (Side sd in Sides.All)
            {
                Joint shoulder = _js.Shoulder[sd];
                Joint elbow = _js.Elbow[sd];
                Joint wrist = _js.Wrist[sd];
                if (shoulder.Health == JointHealth.Severed) continue;
                double guardX = _b.X + _face * (sd == Side.Front ? 3.2 : 2.3);
                double guardY = _b.Y + 5.8 + dy * 0.45 + (sd == Side.Front ? -0.4 : 0.5);
                Bend bend = SkeletonOps.SolveTwoBones(shoulder.Len, elbow.Len, (guardX - shoulder.Wx) * _face, guardY - shoulder.Wy, 1);
                shoulder.TargetAngle = Clamp(bend.A1 - _sk.RootTargetAngle, shoulder.MinAngle, shoulder.MaxAngle);
                elbow.TargetAngle = Clamp(Max(bend.A2, 0.95), elbow.MinAngle, elbow.MaxAngle);
                wrist.TargetAngle = 0.22;
                _sk.HandGoal[sd] = new Point(guardX, guardY);
            }
        }
    }
}
