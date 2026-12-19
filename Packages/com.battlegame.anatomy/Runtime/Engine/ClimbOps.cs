using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Lực của bàn tay đang bám địa hình: kéo chuột xuống thì người lên, vẩy mạnh thì bật đi, trèo qua mép, bò sàn. Mặt trơn thì tay tuột.
    /// </summary>
    sealed class ClimbOps
    {
        const int Teal = 0x3fd6c3;

        readonly BodyWorld _w;
        public ClimbOps(BodyWorld w) { _w = w; }

        LivingBody _b;
        Limbs _limbs;
        StepFacts _facts;
        double _dt, _mass, _power, _curX, _curY;
        int _hands;
        // gộp từ các tay đang bám
        double _sumX, _sumY, _sumMu, _sumSupport;
        int _count;

        /// <summary>Một khung: tay kéo người đi bao nhiêu lực, hoặc bật người đi với vận tốc nào.</summary>
        public ClimbForce Pull(LivingBody b, double dt, StepFacts facts)
        {
            _b = b;
            _limbs = b.Limbs;
            _facts = facts;
            _dt = dt;
            _mass = facts.MassRatio;
            _power = b.Locomotion.MusclePower;
            _curX = facts.Input.Limbs.CursorX;
            _curY = facts.Input.Limbs.CursorY;
            if (_limbs.Launch is Launch go)
            {
                _limbs.Launch = null;
                return new ClimbForce { HandFn = go.HandFn, Jumped = true, JumpVx = go.Vx, JumpVy = go.Vy };
            }
            if (_limbs.Mantle != null) return CrossLedge(_limbs.Mantle);
            if (_limbs.Hop != null) return HopUp(_limbs.Hop);

            Grip front = _limbs.Arms.Front.Grip;
            Grip back = _limbs.Arms.Back.Grip;
            _hands = (front != null ? 1 : 0) + (back != null ? 1 : 0);
            _sumX = _sumY = _sumMu = _sumSupport = 0;
            _count = 0;
            if (_limbs.ProneGripping && !_limbs.Climbing && _hands > 0) return Crawl();
            if (facts.WantJump && (_hands > 0 || _limbs.SwitchGrace > 0)) return KickOff(front, back);
            if (_hands > 0) return Climb(front, back);
            return _limbs.DynoTimer > 0 ? default : BraceLegs();
        }

        static ClimbForce Force(double fx, double fy, double handFn) => new ClimbForce { Fx = fx, Fy = fy, HandFn = handFn };

        void Spend(double oxygen) => _b.Oxygen = Max(4, _b.Oxygen - oxygen);

        // ------------------------------------------------------------------------------------------------ trèo mép, nhảy tay, bật tường
        ClimbForce CrossLedge(Mantle m)
        {
            double arm = Clamp(0.65 + 0.45 * Max(_facts.FrontArm, _facts.BackArm) * _power, 0.55, 1.55);
            bool pulling = m.Phase == MantlePhase.PullUp;
            double x = pulling ? m.EdgeX - m.Dir * 2.8 : m.StandX;
            double y = pulling ? m.LedgeY - 17.2 : m.StandY;
            double kp = 260 * arm;
            double kd = 24 * Sqrt(Max(0.5, _mass));
            double max = 760 * arm;
            double fx = Clamp(_mass * (kp * (x - _b.X) - kd * _b.Vx), -max, max);
            double fy = Clamp(-_mass * BodyWorld.Gravity + _mass * (kp * (y - _b.Y) - kd * _b.Vy), -max * 1.35, max);
            Spend(3.6 * _mass * _dt);
            return Force(fx, fy, Hypot(fx, fy));
        }

        /// <summary>Tụt xuống thật theo trọng lực, rồi đạp tường bật lên một lần.</summary>
        ClimbForce HopUp(HandHop h)
        {
            double x = h.WallX - (h.WallDir != 0 ? h.WallDir : _b.Face) * 2.8;
            if (h.Phase == HopPhase.Drop) return Force(Clamp(_mass * (75 * (x - _b.X) - 12 * _b.Vx), -180, 180), 0, 0);
            if (h.Fired) return Force(Clamp(_mass * (90 * (x - _b.X) - 14 * _b.Vx), -200, 200), 0, 0);
            h.Fired = true;
            double up = Clamp(90 * Sqrt(_power / Max(0.50, _mass)) * Clamp(h.Mu / 0.80, 0.50, 1.0), 66, 120);
            Spend(Clamp(2.8 * _mass, 1.8, 5.5));
            IBodyHost host = _w.Host;
            for (int k = 0; k < 5; k++)
                host.Spark(h.WallX, _b.Y + 13, h.WallNx * (14 + host.FxRandom() * 18), 10 + host.FxRandom() * 20, 0.26, Teal);
            return new ClimbForce { HandFn = Clamp(165 * _mass, 95, 290), Jumped = true, JumpVy = -up };
        }

        /// <summary>Nhảy trong lúc leo: bật khỏi tường theo hướng ngược với tường.</summary>
        ClimbForce KickOff(Grip front, Grip back)
        {
            double nx = _limbs.LastGripNx;
            double ny = _limbs.LastGripNy;
            double strength = Sqrt(_power / Max(0.5, _mass));
            if (_hands > 0)
            {
                nx = ((front?.Nx ?? 0) + (back?.Nx ?? 0)) / _hands;
                ny = ((front?.Ny ?? 0) + (back?.Ny ?? 0)) / _hands;
            }
            GripOps.ReleaseAll(_limbs);
            double vx = Clamp(nx * 68 + _facts.MoveDir * 44, -135, 135) * strength;
            double vy = (ny > 0.35 ? 20 : -118) * strength;
            return new ClimbForce { HandFn = 95, Jumped = true, JumpVx = vx, JumpVy = vy };
        }

        /// <summary>Đang đổi tay: chân tì vào tường giữ người lại một thoáng.</summary>
        ClimbForce BraceLegs()
        {
            _limbs.ClimbSlipping = false;
            double weight = _mass * BodyWorld.Gravity;
            return Force(-_b.Vx * _mass * 4.0, -_mass * BodyWorld.Gravity * 0.72 - _b.Vy * _mass * 5.2, weight * 0.4);
        }

        // ------------------------------------------------------------------------------------------------ bò khi đang nằm
        /// <summary>Nằm mà tay bám nền: kéo chuột ra sau thì người trườn tới. Nền trơn thì chỉ tay trượt, người ở lại.</summary>
        ClimbForce Crawl()
        {
            if (_b.Locomotion.Footing == Footing.Getup)
            {
                foreach (Side side in Sides.All)
                    if (_limbs.Arms[side].Grip is Grip g) Anchor(g);
                return Force(0, 0, 45 * _hands);
            }
            bool slipping = false;
            foreach (Side side in Sides.All)
                if (_limbs.Arms[side].Grip != null) slipping |= CrawlWith(_limbs.Arms[side]);
            if (_count == 0) return default;
            double mu = _sumMu / _count;
            double hold = Clamp(0.28 + 0.72 * Clamp(mu / 0.65, 0.08, 1.0), 0.22, 1.0);
            double strength = Clamp((0.60 + 0.45 * (_sumSupport / _count)) * _power * (_count >= 2 ? 1.25 : 1.0), 0.45, 1.65);
            double max = 520 * strength * hold;
            double drag = 18 * Sqrt(Max(0.5, _mass)) * _b.Vx;
            double fx = Clamp(_mass * (215 * strength * hold * (_sumX / _count - _b.X) - drag), -max, max);
            _limbs.ClimbSlipping = slipping;
            if (Abs(fx) > 15) Spend(1.6 * _mass * _dt);
            return Force(fx, 0, Abs(fx) * 0.75 + 25);
        }

        void Anchor(Grip g)
        {
            g.LastCurX = _curX;
            g.LastCurY = _curY;
            g.DesBodyX = _b.X;
            g.DesBodyY = _b.Y;
        }

        bool CrawlWith(LimbTrack arm)
        {
            Grip g = arm.Grip;
            double dx = Clamp(_curX - g.LastCurX, -4.5, 4.5);
            g.LastCurX = _curX;
            g.LastCurY = _curY;
            if (g.AutoLatched) return false;
            bool slipping = g.Mu < 0.28 && Abs(dx) > 0.04;
            if (slipping && !SlideAlong(arm, g, Sign(dx) * (0.30 - g.Mu) * 32 * _dt * (_mass / Max(0.55, _power)))) return true;
            g.DesBodyX -= dx * 1.18;
            if (_facts.MoveDir != 0) g.DesBodyX += _facts.MoveDir * 22 * _dt;
            double shoulder = _b.Skeleton.Joints.Shoulder[arm.Side].Wx - _b.X;
            double reach = g.DesBodyX + shoulder - g.X;
            if (Abs(reach) > 5.4) reach = Sign(reach) * 5.4;
            g.DesBodyX = g.X + reach - shoulder;
            Locomotion loc = _b.Locomotion;
            if (Abs(dx) > 0.12 && _b.Face * loc.FallDir < 0) loc.FallDir = _b.Face;    // nằm ngửa mà trườn tới thì lật sấp
            Count(g, _facts.Arm(arm.Side));
            return slipping;
        }

        /// <summary>Tay trượt ngang trên nền trơn. False = hết chỗ bám.</summary>
        bool SlideAlong(LimbTrack arm, Grip g, double dx)
        {
            g.X += dx;
            g.SlipAccum += Abs(dx);
            _limbs.ClimbSlipAccum += Abs(dx);
            if (_w.Grips.SurfaceNear(g.X, g.Y, 2) is Surface s)
            {
                MoveGrip(g, s);
                g.Y = s.Y;
                return true;
            }
            if (_w.Host.IsSolid(Floor(g.X), Floor(g.Y + 1))) return true;
            arm.Grip = null;
            return false;
        }

        static void MoveGrip(Grip g, in Surface s)
        {
            g.Sx = s.Sx;
            g.Sy = s.Sy;
            g.X = s.X;
            g.Mu = s.Mu;
        }

        void Count(Grip g, double support)
        {
            _sumX += g.DesBodyX;
            _sumY += g.DesBodyY;
            _sumMu += g.Mu;
            _sumSupport += support;
            _count++;
        }

        // ------------------------------------------------------------------------------------------------ leo
        ClimbForce Climb(Grip front, Grip back)
        {
            bool led = front != null && !front.AutoLatched || back != null && !back.AutoLatched;
            bool slipping = false;
            foreach (Side side in Sides.All)
            {
                LimbTrack arm = _limbs.Arms[side];
                Grip g = side == Side.Front ? front : back;
                if (g == null) continue;
                if (g.Mu < 0.34 && Abs(g.Ny) < 0.75)
                {
                    slipping = true;
                    if (!SlideDown(arm, g)) continue;
                }
                if (g.AutoLatched)
                {
                    g.LastCurX = _curX;
                    g.LastCurY = _curY;
                    if (led)
                    {
                        g.DesBodyX = _b.X;
                        g.DesBodyY = _b.Y;
                        continue;                                       // tay kia đang dẫn, tay này chỉ giữ
                    }
                }
                else if (!Stroke(arm, g)) return default;               // vừa chuyển sang nhảy tay
                KeepInReach(arm, g);
                Count(g, _facts.Arm(side));
            }
            return _count > 0 ? Haul(slipping) : default;
        }

        /// <summary>Mặt trơn: tay tuột dần xuống, nặng thì tuột nhanh. False = hết chỗ bám.</summary>
        bool SlideDown(LimbTrack arm, Grip g)
        {
            double dy = (0.36 - g.Mu) * 48.0 * (_mass / Max(0.55, _power * (_hands > 1 ? 1.35 : 1.0))) * _dt;
            g.Y += dy;
            g.DesBodyY += dy;
            g.SlipAccum += dy;
            _limbs.ClimbSlipAccum += dy;
            if (_w.Grips.SurfaceNear(g.X, g.Y, 2) is Surface s)
            {
                MoveGrip(g, s);
                return true;
            }
            if (_w.Host.IsSolid(Floor(g.X - g.Nx), Floor(g.Y))) return true;
            arm.Grip = null;
            return false;
        }

        /// <summary>Con trỏ vừa đi (dx, dy): người đi ngược lại. False = đã chuyển sang nhảy tay, thôi tính tiếp.</summary>
        bool Stroke(LimbTrack arm, Grip g)
        {
            double dx = Clamp(_curX - g.LastCurX, -4.5, 4.5);
            double dy = Clamp(_curY - g.LastCurY, -4.5, 4.5);
            g.LastCurX = _curX;
            g.LastCurY = _curY;
            TrackSpeed(g, dx / Max(_dt, 1e-3), dy / Max(_dt, 1e-3));
            bool wall = Abs(g.Nx) > 0.35 && _limbs.Climb == ClimbSurface.Wall;
            bool alone = !_limbs.Arms[arm.Side.Other()].Holding;
            int pitch = _facts.Input.Balance.Pitch;
            bool canHop = alone && _limbs.HopCooldown <= 0 && g.Mu >= 0.22 && pitch >= 0;
            if (Abs(dx) > 0.03) _limbs.ClimbIntentX = Lerp(_limbs.ClimbIntentX, -Sign(dx), 0.35);
            if (wall && g.UpSweepMode) SweepUp(arm, g, dy);
            else if (wall && g.AwaitingDownStroke)
            {
                if (!WaitForDownStroke(arm, g, dy, canHop)) return false;
            }
            else if (wall && g.AwaitingUpStroke) WaitForUpStroke(g, dy);
            else if (wall && dy < -0.03 && canHop && g.UpHopArmed && !_limbs.UpLocked)
            {
                g.UpSweepDist -= dy;
                RiseIntent(0.30);
                if (g.UpSweepDist >= 1.8)
                {
                    g.UpHopArmed = false;
                    g.UpSweepDist = 0;
                    _w.Grips.StartHop(_b, arm.Side, g.X, WallDirOf(g), g.Nx, g.Mu, HopWay.Up);
                    return false;
                }
            }
            else PullPlain(arm, g, dy, wall);

            g.DesBodyX -= dx * (_limbs.Climb == ClimbSurface.Floor ? 1.05 : 0.78);
            if (_facts.MoveDir != 0) g.DesBodyX += _facts.MoveDir * 28 * _dt;
            if (pitch < 0) g.DesBodyY += 32 * _dt;
            return true;
        }

        int WallDirOf(Grip g) => _limbs.ClimbWallDir != 0 ? _limbs.ClimbWallDir : g.Nx < 0 ? 1 : -1;

        void RiseIntent(double rate) => _limbs.ClimbIntentY = Lerp(_limbs.ClimbIntentY, -1, rate);

        /// <summary>Nhớ tốc độ kéo lớn nhất trong 0,14 giây gần nhất: vẩy rồi thả mới thành búng đà.</summary>
        void TrackSpeed(Grip g, double vx, double vy)
        {
            g.PullVx = Lerp(g.PullVx, vx, 0.48);
            g.PullVy = Lerp(g.PullVy, vy, 0.48);
            if (g.PullVy > g.PeakPullVy)
            {
                g.PeakPullVy = g.PullVy;
                g.PeakPullVx = g.PullVx;
                g.PeakPullTimer = 0.14;
            }
            else if (g.PeakPullTimer > 0) g.PeakPullTimer -= _dt;
            else
            {
                g.PeakPullVy = Max(0, g.PullVy);
                g.PeakPullVx = g.PullVx;
            }
        }

        void RememberSlowPull(LimbTrack arm, Grip g)
        {
            _limbs.SlowClimbSide = arm.Side;
            _limbs.SlowClimbTimer = 1.6;
            _limbs.SlowWallX = g.X;
            _limbs.SlowWallDir = WallDirOf(g);
            _limbs.SlowGripY = g.Y;
        }

        /// <summary>Tay kia tiếp từ dưới lên: đẩy chuột lên người vẫn lên, không bị tụt.</summary>
        void SweepUp(LimbTrack arm, Grip g, double dy)
        {
            if (Abs(dy) > 0.02)
            {
                g.DesBodyY -= Abs(dy) * 1.08;
                RiseIntent(0.45);
                RememberSlowPull(arm, g);
            }
            if (dy > 0.02)
            {
                g.PulledUpDist += dy;
                if (g.PulledUpDist >= 1.4)
                {
                    g.UpHopArmed = true;
                    _limbs.UpLocked = false;
                }
            }
            if (_curY > g.Y - 0.8 && !(g.HitClamp && g.ClampUp)) return;
            g.UpSweepMode = false;                                      // con trỏ đã qua chỗ bám, hoặc vai đã lên hết tầm: xong nhịp
            g.UpHopArmed = false;
            g.AwaitingDownStroke = true;
            g.DownStrokeDist = 0;
            g.DownHopArmed = g.HitClamp || g.StrokeProg >= 0.65;
            _limbs.UpLocked = true;
        }

        /// <summary>Vừa lên một nhịp: chờ người chơi kéo xuống mới lên tiếp. False = đã nhảy tay.</summary>
        bool WaitForDownStroke(LimbTrack arm, Grip g, double dy, bool canHop)
        {
            if (dy < -0.02) g.DownStrokeDist = Max(0, g.DownStrokeDist + dy * 0.5);
            if (dy <= 0.02) return true;
            g.DownStrokeDist += dy;
            if (g.DownStrokeDist < 0.8) return true;
            g.AwaitingDownStroke = false;
            _limbs.UpLocked = false;
            if (g.DownHopArmed && canHop)
            {
                g.DownHopArmed = false;
                _w.Grips.StartHop(_b, arm.Side, g.X, WallDirOf(g), g.Nx, g.Mu, HopWay.Down);
                return false;
            }
            g.DesBodyY -= g.DownStrokeDist * 1.08;
            g.PulledUpDist += g.DownStrokeDist;
            g.UpSweepDist = 0;
            if (g.PulledUpDist >= 1.4) g.UpHopArmed = true;
            RiseIntent(0.40);
            return true;
        }

        void WaitForUpStroke(Grip g, double dy)
        {
            if (dy > 0.02) g.UpStrokeClearDist = Max(0, g.UpStrokeClearDist - dy * 0.5);
            if (dy >= -0.02) return;
            g.UpStrokeClearDist -= dy;
            if (g.UpStrokeClearDist < 0.8) return;
            g.AwaitingUpStroke = false;
            g.UpSweepDist = g.UpStrokeClearDist;
            g.UpStrokeClearDist = 0;
        }

        void PullPlain(LimbTrack arm, Grip g, double dy, bool wall)
        {
            if (Abs(dy) > 0.03) _limbs.ClimbIntentY = Lerp(_limbs.ClimbIntentY, -Sign(dy), 0.35);
            if (wall && dy > 0.02)
            {
                g.PulledUpDist += dy;
                g.UpSweepDist = Max(0, g.UpSweepDist - dy * 0.5);
                if (g.PulledUpDist >= 1.4)
                {
                    g.UpHopArmed = true;
                    _limbs.UpLocked = false;
                }
                if (g.PullVy < 54) RememberSlowPull(arm, g);
            }
            g.DesBodyY -= dy * (_limbs.Climb == ClimbSurface.Wall ? 1.08 : 0.80);
        }

        /// <summary>
        /// Vai không được xa tay hơn một sải. Quá tầm thì trước hết đu người sát vào tường, còn thiếu nữa mới phải mất độ cao.
        /// </summary>
        void KeepInReach(LimbTrack arm, Grip g)
        {
            const double Max = 4.65, WallGap = 1.65;
            JointDef shoulder = _b.Skeleton.Joints.Shoulder[arm.Side].Def;
            double offX = shoulder.AnchorX * _b.Face;
            double offY = BodyDef.RootRestY + shoulder.AnchorY;
            double x = g.DesBodyX + offX - g.X;
            double y = g.DesBodyY + offY - g.Y;
            double d = Hypot(x, y);
            bool wall = Abs(g.Nx) > 0.35;
            if (d > Max && wall && Abs(y) < Max)
            {
                double side = Sqrt(Max * Max - y * y);
                if (x * g.Nx > side) x = g.Nx * (side > WallGap ? side : WallGap);
                d = Hypot(x, y);
            }
            g.HitClamp = d > Max + 1e-6;
            g.ClampUp = g.HitClamp && y < 0;
            if (g.HitClamp)
            {
                x = x / d * Max;
                y = y / d * Max;
            }
            if (wall && x * g.Nx < WallGap) x = g.Nx * WallGap;
            g.DesBodyX = g.X + x - offX;
            g.DesBodyY = g.Y + y - offY;
        }

        /// <summary>Lực kéo người về chỗ mong muốn. Bám sàn thì sàn đỡ người, tay không phải gánh trọng lượng.</summary>
        ClimbForce Haul(bool slipping)
        {
            bool two = _limbs.Arms.Front.Grip != null && _limbs.Arms.Back.Grip != null;
            double strength = Clamp((0.55 + 0.45 * (_sumSupport / _count)) * _power * (two ? 1.25 : 1.0), 0.45, 1.55);
            double hold = Clamp(0.42 + 0.58 * Clamp(_sumMu / _count / 0.55, 0.12, 1.0), 0.35, 1.0);
            double kp = 220 * strength * hold;
            double kd = 24 * Sqrt(Max(0.5, _mass));
            double max = 680 * strength * hold;
            double fx = Clamp(_mass * (kp * (_sumX / _count - _b.X) - kd * _b.Vx), -max, max);
            double carry = _limbs.Climb == ClimbSurface.Floor ? 0 : -_mass * BodyWorld.Gravity * hold;
            double pull = Clamp(_mass * (kp * (_sumY / _count - _b.Y) - kd * _b.Vy), -max, max);
            double fy = Clamp(carry + pull, -max * 1.35, max);
            _limbs.ClimbSlipping = slipping;
            Spend((two ? 1.4 : 3.0) * (0.65 + 0.35 * _mass) * (slipping ? 1.5 : 1.0) * _dt);
            return Force(fx, fy, Hypot(fx, fy));
        }
    }
}
