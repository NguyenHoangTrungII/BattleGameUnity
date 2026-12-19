using System;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Bốn chi theo tay người chơi: mỗi nút chuột là một bàn tay, con trỏ là chỗ tay muốn tới. Tay chạm mặt rắn thì bám; giữ rồi thả là
    /// đòn tụ lực; vẩy mạnh khi đang bám là búng đà; tay rảnh tự với tới chỗ bám kế tiếp.
    /// </summary>
    sealed class LimbOps
    {
        const int Teal = 0x3fd6c3, Violet = 0xc78dff, Gold = 0xffd27a, Green = 0x4fd18b;
        static readonly double[] HopCatch = { -3.2, -2.4, -1.6, -0.8, 0.2 }, FlightCatch = { -2.8, -1.6, -0.4, 0.8 };

        readonly BodyWorld _w;
        public LimbOps(BodyWorld w) { _w = w; }

        LivingBody _b;
        Limbs _limbs;
        StepFacts _facts;
        LimbInput _in;
        double _dt;
        int _face;
        bool _down, _planted;

        void Begin(LivingBody b, double dt, StepFacts facts)
        {
            _b = b;
            _limbs = b.Limbs;
            _facts = facts;
            _in = facts.Ctrl;
            _dt = dt;
            _down = b.Down;
        }

        /// <summary>Đầu khung: đọc nút bấm, chọn đích cho từng chi.</summary>
        public void Prepare(LivingBody b, double dt, StepFacts facts)
        {
            Begin(b, dt, facts);
            if (!_in.Enabled)
            {
                if (_limbs.Active) SwitchOff();
                return;
            }
            _limbs.Active = true;
            CoolDown();
            if (_limbs.Mantle != null) CrossLedge(_limbs.Mantle);
            if (_limbs.Mantle != null) return;
            if (_limbs.Hop != null)
            {
                KeepHopping(_limbs.Hop);
                return;
            }
            TurnToCursor();
            RaiseGuard();
            DriveArm(Side.Front, _in.FrontArm, _in.BackArm);
            DriveArm(Side.Back, _in.BackArm, _in.FrontArm);
            _limbs.Arms.Front.Reach = null;
            _limbs.Arms.Back.Reach = null;
            if (_limbs.DynoTimer > 0 && _limbs.Arms.Front.Grip == null && _limbs.Arms.Back.Grip == null && CatchInFlight()) return;
            if (ClimbOn()) return;
            foreach (Side side in Sides.All) FeelGround(side);
            UpdateClimb();
            DriveLegs();
        }

        void SwitchOff()
        {
            _limbs.Active = false;
            _limbs.DualGuard = false;
            GripOps.ReleaseAll(_limbs);
            foreach (Side side in Sides.All)
            {
                _limbs.Arms[side].Target = null;
                _limbs.Legs[side].Target = null;
            }
        }

        void CoolDown()
        {
            Cool(ref _limbs.ElementCooldown);
            Cool(ref _limbs.SwitchGrace);
            Cool(ref _limbs.DynoCooldown);
            Cool(ref _limbs.MantleCooldown);
            Cool(ref _limbs.HopCooldown);
            if (_limbs.SlowClimbTimer <= 0) return;
            Cool(ref _limbs.SlowClimbTimer);
            if (_limbs.SlowClimbTimer == 0) _limbs.SlowClimbSide = null;
        }

        void Cool(ref double timer)
        {
            if (timer > 0) timer = Max(0, timer - _dt);
        }

        // ------------------------------------------------------------------------------------------------ trèo mép, nhảy tay
        /// <summary>Đang trèo qua mép: hai tay giữ nguyên trên mép cho tới khi người đứng hẳn lên.</summary>
        void CrossLedge(Mantle m)
        {
            m.T += _dt;
            m.PhaseT += _dt;
            _b.Face = m.Dir;
            foreach (Side side in Sides.All)
            {
                LimbTrack arm = _limbs.Arms[side];
                arm.Active = true;
                arm.Holding = arm.WasHolding = side == Side.Front ? _in.FrontArm : _in.BackArm;
            }
            if (m.Phase == MantlePhase.PullUp)
            {
                if (_b.Y > m.LedgeY - 16.4 && m.PhaseT < 0.36) return;
                m.Phase = MantlePhase.PushOver;
                m.PhaseT = 0;
                return;
            }
            double across = (_b.X - m.EdgeX) * m.Dir;
            if (!(across >= 2.4 && _b.Y <= m.LedgeY - 14.8) && m.PhaseT < 0.42 && m.T < 0.72) return;
            _limbs.Mantle = null;
            _limbs.Climbing = false;
            _limbs.MantleCooldown = 0.35;
            _b.Vx *= 0.25;
            _b.Vy = Min(_b.Vy, 12);
        }

        /// <summary>Nhảy tay: tụt một đoạn ngắn, bật lên, rồi chính tay đó chụp chỗ cao hơn.</summary>
        void KeepHopping(HandHop h)
        {
            h.T += _dt;
            h.PhaseT += _dt;
            if (h.WallDir != 0) _b.Face = h.WallDir;
            foreach (Side side in Sides.All)
            {
                LimbTrack arm = _limbs.Arms[side];
                arm.Holding = arm.WasHolding = (side == Side.Front ? _in.FrontArm : _in.BackArm) && _facts.Arm(side) >= 0.18;
            }
            LimbTrack hand = _limbs.Arms[h.Side];
            LimbTrack other = _limbs.Arms[h.Side.Other()];
            other.Active = false;
            other.Reach = null;
            hand.Active = true;
            if (h.Phase == HopPhase.Drop) DropAWhile(h, hand);
            else LeapAndCatch(h, hand);
        }

        void DropAWhile(HandHop h, LimbTrack hand)
        {
            h.MaxDropY = Max(h.MaxDropY, _b.Y);
            hand.DynoLockout = true;
            if (h.Hold != null) ReachFor(hand, h.Hold.Value);
            if (h.PhaseT < 0.115 && _b.Y - h.StartY < 2.8) return;
            h.Phase = HopPhase.Hop;
            h.PhaseT = 0;
            h.Fired = false;
        }

        void LeapAndCatch(HandHop h, LimbTrack hand)
        {
            if (h.PhaseT >= 0.06) hand.DynoLockout = false;
            if (TryMantle(h.WallX, h.WallDir)) return;
            Surface? found = _w.Grips.FirstHold(_b, h.Side, h.WallX, h.WallDir, HopCatch, 6.4);
            if (found != null)
            {
                Surface hold = found.Value;
                h.Hold = hold;
                ReachFor(hand, hold);
                bool high = h.PhaseT >= 0.08 && _b.Y <= h.StartY - 3.0 && hold.Y <= h.OldGripY - 1.5;
                bool apex = h.PhaseT >= 0.12 && _b.Vy >= -24;
                if ((high || apex) && _b.Oxygen > 5)
                {
                    CatchAfterHop(h, hand, hold);
                    return;
                }
            }
            if (h.PhaseT < 0.44 && !(h.PhaseT >= 0.12 && _b.Ground)) return;
            hand.DynoLockout = false;
            _limbs.Hop = null;
        }

        /// <summary>Chụp được rồi: phải đảo chiều chuột mới được nhảy nhịp tiếp theo.</summary>
        void CatchAfterHop(HandHop h, LimbTrack hand, in Surface hold)
        {
            Grip g = GripOps.NewGrip(hold, _in.CursorX, _in.CursorY, _b, !hand.Holding);
            bool wentDown = h.Way == HopWay.Down;
            g.AwaitingUpStroke = wentDown;
            g.AwaitingDownStroke = !wentDown;
            g.UpHopArmed = wentDown;
            _limbs.UpLocked = !wentDown;
            hand.Grip = g;
            hand.Reach = null;
            hand.DynoLockout = false;
            _limbs.Hop = null;
            HangOn(hold);
            _limbs.SlowClimbSide = h.Side;
            _limbs.SlowClimbTimer = 1.6;
            _limbs.SlowWallX = hold.X;
            _limbs.SlowWallDir = _limbs.ClimbWallDir;
            _limbs.SlowGripY = hold.Y;
            Dust(5, hold, Teal);
        }

        // ------------------------------------------------------------------------------------------------ quay mặt, thủ
        /// <summary>Leo thì nhìn vào tường, còn lại nhìn theo con trỏ; kéo tay ra sau lấy đà thì không quay lại.</summary>
        void TurnToCursor()
        {
            Locomotion loc = _b.Locomotion;
            _planted = _facts.Input.Balance.StanceLock && _b.Ground && !_facts.Crawling && !_down;
            double ahead = _in.CursorX - _b.X;
            bool flying = _limbs.DynoTimer > 0;
            if ((_limbs.Climbing || flying) && (_limbs.ClimbWallDir != 0 || _limbs.DynoWallDir != 0) && _limbs.Climb == ClimbSurface.Wall)
                _b.Face = !flying ? _limbs.ClimbWallDir : _limbs.DynoWallDir != 0 ? _limbs.DynoWallDir : _b.Face;
            else if (!_planted && loc.Footing == Footing.Balanced && Abs(ahead) > 2.5
                && !(_facts.Input.Sprint && _facts.Input.MoveDir * ahead < 0))
            {
                bool windUp = (_in.FrontArm || _in.BackArm) && ahead * _b.Face < 0 && Abs(ahead) < 9.0;
                if (!windUp) _b.Face = ahead >= 0 ? 1 : -1;
            }
            _face = _b.Face;
        }

        /// <summary>Giữ cả hai nút với con trỏ sát người: bắt chéo hai tay thủ và gồng.</summary>
        void RaiseGuard()
        {
            bool free = _limbs.Arms.Front.Grip == null && _limbs.Arms.Back.Grip == null && !_limbs.Climbing && !_down
                && _limbs.DynoTimer <= 0;
            _limbs.DualGuard = _in.FrontArm && _in.BackArm && !_in.Grab && free
                && Hypot(_in.CursorX - _b.X, _in.CursorY - (_b.Y + 7.5)) <= 11.5
                && Max(_facts.FrontArm, _facts.BackArm) >= 0.25 && _w.Grips.SurfaceNear(_in.CursorX, _in.CursorY, 2) == null;
            if (_limbs.DualGuard) _facts.Input.Balance.Brace = true;
        }

        // ------------------------------------------------------------------------------------------------ một cánh tay
        Joint _shoulder;
        double _support, _reach;

        void DriveArm(Side side, bool pressed, bool otherPressed)
        {
            LimbTrack arm = _limbs.Arms[side];
            _support = _facts.Arm(side);
            _shoulder = _b.Skeleton.Joints.Shoulder[side];
            _reach = GripOps.ArmLength(_b, side) + 0.9;
            Cool(ref arm.HitCooldown);
            Cool(ref arm.VaultCooldown);
            Cool(ref arm.ReleaseTimer);
            Cool(ref arm.ThrowFollowTimer);
            bool before = arm.WasHolding;
            arm.Holding = arm.WasHolding = pressed && _support >= 0.18;
            if (!arm.Holding || _limbs.DynoTimer <= 0.14) arm.DynoLockout = false;
            if (_support < 0.18 || _shoulder.Health == JointHealth.Severed)
            {
                arm.Active = false;
                arm.Target = null;
                arm.Charge = 0;
                arm.Grip = null;
                arm.Reach = null;
            }
            else if (arm.Holding) HoldArm(arm, !before, otherPressed);
            else if (before) LetArmGo(arm, otherPressed);
            else if (arm.ReleaseTimer > 0)
            {
                arm.Active = true;
                arm.Target = FromShoulder(arm.ReleaseDirX, arm.ReleaseDirY, 6.5);
                if (arm.ReleaseTimer <= _dt * 1.5) arm.Charge = 0;
            }
            else RestArm(arm, otherPressed);
        }

        Point FromShoulder(double dirX, double dirY, double distance) =>
            new Point(_shoulder.Wx + dirX * distance, _shoulder.Wy + dirY * distance);

        /// <summary>Đích trên đường từ vai tới con trỏ, xa bao nhiêu do <paramref name="length"/> tính từ khoảng cách thật.</summary>
        Point TowardCursor(Func<double, double, double> length)
        {
            double dx = _in.CursorX - _shoulder.Wx;
            double dy = _in.CursorY - _shoulder.Wy;
            double d = Or(Hypot(dx, dy), 1);
            return FromShoulder(dx / d, dy / d, length(d, _reach));
        }

        static readonly Func<double, double, double> FullReach = (d, reach) => Min(reach - 0.15, d),
            Hint = (d, reach) => Min(3.3, d * 0.45);

        /// <summary>Nút đang giữ: bám nếu chạm mặt rắn, không thì tay theo con trỏ và tụ lực.</summary>
        void HoldArm(LimbTrack arm, bool justPressed, bool otherPressed)
        {
            arm.Active = true;
            arm.ThrowFollowTimer = 0;
            if (_in.Grab || _limbs.DualGuard || arm.DynoLockout || _support < 0.22 || _b.Oxygen <= 5) arm.Grip = null;
            else if (arm.Grip != null) KeepGrip(arm);
            else SeekGrip(arm, justPressed, otherPressed);

            if (arm.Grip != null)
            {
                arm.Target = new Point(arm.Grip.X, arm.Grip.Y);
                arm.Charge = 0;
                return;
            }
            arm.Target = new Point(_in.CursorX, _in.CursorY);
            double dx = _in.CursorX - _shoulder.Wx;
            bool behind = dx * _face < -0.6 || Hypot(dx, _in.CursorY - _shoulder.Wy) < 2.6;
            arm.Charge = Clamp(arm.Charge + (behind ? 1.55 : otherPressed ? 0.25 : 0.42) * _dt, 0, 1);
            if (arm.Charge > 0.35) _b.Oxygen = Max(4, _b.Oxygen - 2.4 * _dt);
        }

        /// <summary>Đang bám sẵn. Chỗ tay tự bám mà người chơi vừa bấm nút thì từ giờ là của người chơi.</summary>
        void KeepGrip(LimbTrack arm)
        {
            Grip g = arm.Grip;
            if (g.AutoLatched)
            {
                bool otherHand = _limbs.SlowClimbSide != null && _limbs.SlowClimbSide != arm.Side;
                bool sweep = _limbs.SlowClimbTimer > 0 && otherHand && _in.CursorY > g.Y + 0.6;
                TakeOver(g, sweep);
                _limbs.DynoTimer = 0;
                if (otherHand) _limbs.UpLocked = false;
                if (sweep) DropLowerHand(arm, g.Y + 0.3);
            }
            if (!_w.Host.IsSolid(g.Sx, g.Sy) || Stretch(g) > _reach + 3.4) arm.Grip = null;
        }

        void TakeOver(Grip g, bool sweep)
        {
            g.AutoLatched = false;
            g.AutoHoldTimer = 0;
            g.LastCurX = _in.CursorX;
            g.LastCurY = _in.CursorY;
            g.DesBodyX = g.StartBodyX = _b.X;
            g.DesBodyY = g.StartBodyY = _b.Y;
            g.StrokeProg = 0;
            g.HitClamp = false;
            g.PullVx = g.PullVy = g.PeakPullVx = g.PeakPullVy = g.PeakPullTimer = 0;
            g.PulledUpDist = g.UpSweepDist = 0;
            g.UpSweepMode = sweep;
        }

        double Stretch(Grip g) => Hypot(_shoulder.Wx - g.X, _shoulder.Wy - g.Y);

        /// <summary>Tay kia đang bám chỗ thấp hơn thì nhả ra, tay này đã thay.</summary>
        void DropLowerHand(LimbTrack arm, double below)
        {
            LimbTrack other = _limbs.Arms[arm.Side.Other()];
            if (other.Grip != null && other.Grip.Y > below) other.Grip = null;
        }

        // ------------------------------------------------------------------------------------------------ tìm chỗ bám
        /// <summary>
        /// Chưa bám: ưu tiên chỗ tay đang với sẵn, rồi tiếp tay sau một nhịp kéo chậm (tay kia hoặc chính tay đó), cuối cùng là mặt rắn
        /// ngay chỗ con trỏ hoặc đầu tay.
        /// </summary>
        void SeekGrip(LimbTrack arm, bool justPressed, bool otherPressed)
        {
            LimbTrack other = _limbs.Arms[arm.Side.Other()];
            bool slowWall = _limbs.SlowClimbTimer > 0 && _limbs.SlowWallX != null
                && (_limbs.Climbing || _limbs.SwitchGrace > 0 || other.Grip != null);
            bool low = justPressed && slowWall && _in.CursorY > _limbs.SlowGripY + 0.6;
            bool otherHand = low && _limbs.SlowClimbSide != null && _limbs.SlowClimbSide != arm.Side;
            bool sameHand = low && _limbs.SlowClimbSide == arm.Side && !otherPressed;
            if (justPressed && arm.Reach is Surface hold && _w.Host.IsSolid(hold.Sx, hold.Sy))
            {
                Latch(arm, hold);
                if (otherHand)
                {
                    arm.Grip.UpSweepMode = true;
                    DropLowerHand(arm, hold.Y + 0.3);
                }
                Dust(4, hold, Teal);
            }
            else if (otherHand) TakeHigherHold(arm);
            else if (sameHand) TakeSameHold(arm);
            else TouchSurface(arm);
        }

        /// <summary>Tay bám vào chỗ này, thôi tụ lực, thôi bay.</summary>
        void Latch(LimbTrack arm, in Surface hold)
        {
            arm.Grip = GripOps.NewGrip(hold, _in.CursorX, _in.CursorY, _b);
            arm.Reach = null;
            arm.Charge = arm.ReleaseTimer = 0;
            _limbs.DynoTimer = 0;
            _limbs.LastGripNx = hold.Nx;
            _limbs.LastGripNy = hold.Ny;
        }

        void TakeHigherHold(LimbTrack arm)
        {
            Surface? found = _w.Grips.HoldAbove(_b, arm.Side, _limbs.SlowWallX, _limbs.SlowWallDir, _limbs.SlowGripY);
            if (found == null) return;
            Latch(arm, found.Value);
            arm.Grip.UpSweepMode = true;
            _limbs.UpLocked = false;
            DropLowerHand(arm, found.Value.Y + 0.2);
            Dust(4, found.Value, arm.Side == Side.Front ? Teal : Violet);
        }

        void TakeSameHold(LimbTrack arm)
        {
            Surface? found = _w.Grips.SurfaceNear(_limbs.SlowWallX.Value + _limbs.SlowWallDir * 0.4, _limbs.SlowGripY, 2)
                ?? _w.Grips.HoldAbove(_b, arm.Side, _limbs.SlowWallX, _limbs.SlowWallDir, _limbs.SlowGripY + 1.5);
            if (found == null) return;
            Latch(arm, found.Value);
            if (_limbs.UpLocked) arm.Grip.AwaitingDownStroke = true;
            else
            {
                arm.Grip.PulledUpDist = 2.0;
                arm.Grip.UpHopArmed = true;
            }
            DropAutoHand(arm);
        }

        void DropAutoHand(LimbTrack arm)
        {
            LimbTrack other = _limbs.Arms[arm.Side.Other()];
            if (other.Grip != null && other.Grip.AutoLatched) other.Grip = null;
        }

        void TouchSurface(LimbTrack arm)
        {
            if (!(FindSurface(arm) is Surface s)) return;
            bool high = Abs(s.Nx) > 0.30 || s.Ny > 0.25 || s.Y < _b.Y + 15.2;
            bool climbing = _limbs.Climbing;
            bool slam = !climbing && !high && (arm.Speed > 42 || arm.Vy > 34);
            bool prone = _down && s.Ny <= -0.30 && _b.Balance.Rise < 0.74;
            // con trỏ cắm sâu vào nền (hơn 2,5 ô) là chống đẩy người, không phải bám nền
            bool floor = !_down && !slam && s.Ny <= -0.5 && _in.CursorY >= s.Y - 2.0 && (_in.CursorY <= s.Y + 2.5 || climbing)
                && (arm.Vy > 1.5 || _in.CursorY - _shoulder.Wy > 4.0 || climbing);
            bool hold = !_down && (climbing || _limbs.DynoTimer > 0 || floor);
            bool wall = high && Abs(s.Nx) > 0.35;
            if (!prone && !hold && !wall) return;
            Latch(arm, s);
            arm.Grip.ProneGrip = prone;
            DropAutoHand(arm);
            Dust(3, s, s.Mu <= 0.15 ? 0xccf4ff : prone ? Green : Teal);
        }

        Surface? FindSurface(LimbTrack arm)
        {
            Point? tip = _w.Grips.TipOf(_b, ContactKind.Hand, arm.Side);
            if (_down)
            {
                if (arm.Touch is Surface t && _w.Host.IsSolid(t.Sx, t.Sy)) return t;
                if (tip != null && _w.Grips.SurfaceNear(tip.Value.X, tip.Value.Y, 2) is Surface under) return under;
            }
            double dx = _in.CursorX - _shoulder.Wx;
            double dy = _in.CursorY - _shoulder.Wy;
            double d = Or(Hypot(dx, dy), 1);
            double far = Min(d, _reach + 0.5);
            if (d <= _reach + 2.2 && _w.Grips.SurfaceNear(_shoulder.Wx + dx / d * far, _shoulder.Wy + dy / d * far, 2) is Surface s)
                return s;
            return tip != null ? _w.Grips.SurfaceNear(tip.Value.X, tip.Value.Y, 2) : null;
        }

        // ------------------------------------------------------------------------------------------------ nhả nút, tay rảnh
        /// <summary>Vừa nhả nút: đang bám thì buông (vẩy mạnh = búng đà), đang tụ lực thì bung đòn.</summary>
        void LetArmGo(LimbTrack arm, bool otherPressed)
        {
            Grip g = arm.Grip;
            if (g != null && !g.AutoLatched)
            {
                bool flick = _limbs.DynoCooldown <= 0 && !otherPressed && Abs(g.Nx) > 0.35 && g.Mu >= 0.25 && _b.Oxygen > 8
                    && _support >= 0.28
                    && g.PeakPullVy >= 54 && g.PeakPullTimer > 0 && g.StrokeProg >= 0.20;
                if (flick) _w.Grips.QueueLaunch(_b, arm.Side, g, g.PeakPullVy, g.PeakPullVx);
                else
                {
                    _limbs.LastGripNx = g.Nx;
                    _limbs.LastGripNy = g.Ny;
                    arm.Grip = null;
                    _limbs.SwitchGrace = 0.28;
                }
                arm.Charge = 0;
            }
            else if (g == null && arm.Charge >= 0.28 && !_limbs.DualGuard) Snap(arm);
        }

        void Snap(LimbTrack arm)
        {
            double dx = _in.CursorX - _shoulder.Wx;
            double dy = _in.CursorY - _shoulder.Wy;
            double d = Hypot(dx, dy);
            arm.ReleaseDirX = d > 1.5 ? dx / d : _face;
            arm.ReleaseDirY = d > 1.5 ? dy / d : -0.12;
            arm.ReleaseTimer = 0.16;
            arm.Active = true;
            arm.Target = FromShoulder(arm.ReleaseDirX, arm.ReleaseDirY, 6.5);
            Joint elbow = _b.Skeleton.Joints.Elbow[arm.Side];
            _shoulder.AngVel = Clamp(_shoulder.AngVel + (0.9 + arm.Charge * 1.4) * 10, -24, 24);
            elbow.AngVel = Clamp(elbow.AngVel - (0.7 + arm.Charge * 1.2) * 9, -24, 24);
        }

        void RestArm(LimbTrack arm, bool otherPressed)
        {
            if (arm.Grip != null && arm.Grip.AutoLatched)
            {
                HangByItself(arm);
                return;
            }
            LimbTrack other = _limbs.Arms[arm.Side.Other()];
            bool front = arm.Side == Side.Front;
            bool otherBusy = other.Grip != null || otherPressed;
            bool loose = !_limbs.DualGuard;
            bool standing = loose && !_limbs.Climbing && _limbs.DynoTimer <= 0;
            arm.Active = false;
            arm.Grip = null;
            arm.Charge = Max(0, arm.Charge - 3.5 * _dt);
            if (_down && _in.HoverAim && loose && front != otherBusy)
            {
                arm.Target = TowardCursor(FullReach);                   // đang nằm: tay rảnh với theo con trỏ để chạm đất
                arm.Active = true;
            }
            else if (arm.ThrowFollowTimer > 0 && standing)
            {
                arm.Target = FromShoulder(arm.ThrowFollowDirX, arm.ThrowFollowDirY, _reach - 0.12);
                arm.Active = true;
            }
            else if (front && !otherPressed && standing && _in.HoverAim) arm.Target = TowardCursor(_planted ? FullReach : Hint);
            else arm.Target = null;
        }

        /// <summary>Chỗ tay tự bám giữ được một lúc, chờ người chơi bấm nút.</summary>
        void HangByItself(LimbTrack arm)
        {
            Grip g = arm.Grip;
            arm.Active = true;
            g.AutoHoldTimer -= _dt;
            g.LastCurX = _in.CursorX;
            g.LastCurY = _in.CursorY;
            bool lost = !_w.Host.IsSolid(g.Sx, g.Sy) || Stretch(g) > _reach + 3.6;
            if (_in.Stomp || lost || g.AutoHoldTimer <= 0 || _b.Oxygen <= 5) arm.Grip = null;
            else arm.Target = new Point(g.X, g.Y);
        }

        // ------------------------------------------------------------------------------------------------ leo tiếp
        static void ReachFor(LimbTrack arm, in Surface hold)
        {
            arm.Reach = hold;
            arm.Target = new Point(hold.X, hold.Y);
        }

        void HangOn(in Surface hold)
        {
            _limbs.Climbing = true;
            _limbs.ClimbWallX = hold.X;
            _limbs.ClimbWallDir = hold.Nx < 0 ? 1 : -1;
        }

        void LatchByItself(LimbTrack arm, in Surface hold)
        {
            arm.Grip = GripOps.NewGrip(hold, _in.CursorX, _in.CursorY, _b, true);
            arm.Reach = null;
        }

        /// <summary>Gần đỉnh tường, còn ít nhất một tay khoẻ: trèo qua mép.</summary>
        bool TryMantle(double? wallX, int dir)
        {
            if (_limbs.MantleCooldown > 0 || Max(_facts.FrontArm, _facts.BackArm) < 0.25) return false;
            return StartMantle(wallX, dir);
        }

        bool StartMantle(double? wallX, int dir)
        {
            Ledge? ledge = _w.Grips.LedgeAbove(_b, wallX, dir);
            if (ledge == null) return false;
            _w.Grips.StartMantle(_b, ledge.Value);
            return true;
        }

        /// <summary>Đang bay sau cú búng: một tay với cao, tới đỉnh cung thì tự chụp. True = đã trèo qua mép.</summary>
        bool CatchInFlight()
        {
            _limbs.DynoTimer = Max(0, _limbs.DynoTimer - _dt);
            int dir = _limbs.DynoWallDir != 0 ? _limbs.DynoWallDir : _face;
            if (TryMantle(_limbs.DynoWallX, dir)) return true;
            Side side = _limbs.DynoCatchSide;
            if (_facts.Arm(side) < 0.22) side = side.Other();
            if (_facts.Arm(side) < 0.22 || !(_w.Grips.FirstHold(_b, side, _limbs.DynoWallX, dir, FlightCatch, 6.2) is Surface hold))
                return false;
            LimbTrack arm = _limbs.Arms[side];
            ReachFor(arm, hold);
            arm.Active = true;
            if (_b.Vy < -26 || _limbs.DynoTimer > 0.36 || _b.Oxygen <= 5) return false;
            LatchByItself(arm, hold);
            _limbs.DynoTimer = 0;
            HangOn(hold);
            Dust(4, hold, Gold);
            return false;
        }

        /// <summary>
        /// Một tay đang kéo: tay rảnh với tới chỗ kế tiếp, kéo hết sải thì tự bám; kéo thật nhanh thì búng đà; tới đỉnh thì trèo mép.
        /// True = đã trèo qua mép.
        /// </summary>
        bool ClimbOn()
        {
            if (_in.Grab || _b.Oxygen <= 6 || _limbs.DynoTimer > 0 || _limbs.Mantle != null) return false;
            Grip front = _limbs.Arms.Front.Grip;
            Grip back = _limbs.Arms.Back.Grip;
            bool f = front != null && !front.AutoLatched;
            bool b = back != null && !back.AutoLatched;
            bool wall = _limbs.Climb == ClimbSurface.Wall;
            bool rising = wall && _limbs.MantleCooldown <= 0 && _limbs.ClimbIntentY < -0.10;
            if (f && b) return rising && StartMantle(_limbs.ClimbWallX ?? front.X, _limbs.ClimbWallDir != 0 ? _limbs.ClimbWallDir : _face);
            if (f == b) return false;

            Side pull = f ? Side.Front : Side.Back, free = pull.Other();
            Grip g = f ? front : back;
            if (g.ProneGrip) return false;
            double done = g.StrokeProg = StrokeDone(g, pull, wall);
            double speed = Max(g.PullVy, g.PeakPullVy);
            if (rising && (done >= 0.22 || g.PullVy > 10 || g.UpSweepMode) && StartMantle(_limbs.ClimbWallX ?? g.X, WallDirOf(g)))
                return true;
            bool flick = wall && _limbs.DynoCooldown <= 0 && Abs(g.Nx) > 0.35 && g.Mu >= 0.25 && _facts.Arm(pull) >= 0.28 && done >= 0.52
                && speed >= 62;
            if (flick) _w.Grips.QueueLaunch(_b, pull, g, speed, g.PeakPullVx);
            else if (done >= 0.18) ReachNext(_limbs.Arms[free], g, done);
            return false;
        }

        int WallDirOf(Grip g) => _limbs.ClimbWallDir != 0 ? _limbs.ClimbWallDir : g.Nx < 0 ? 1 : -1;

        /// <summary>Đã kéo được bao nhiêu phần của một sải tay.</summary>
        double StrokeDone(Grip g, Side side, bool wall)
        {
            Joint shoulder = _b.Skeleton.Joints.Shoulder[side];
            double done = g.HitClamp ? 0.92 : 0;
            if (wall)
            {
                int dirY = _limbs.ClimbIntentY > 0.25 ? 1 : -1;
                return Max(done,
                    Max(Clamp(((shoulder.Wy - g.Y) * dirY + 0.5) / 3.4, 0, 1), Clamp((_b.Y - g.StartBodyY) * dirY / 3.4, 0, 1)));
            }
            int dirX = Abs(_limbs.ClimbIntentX) > 0.15 ? Sign(_limbs.ClimbIntentX) : _b.Face;
            return Max(done, Max(Clamp(((shoulder.Wx - g.X) * dirX + 0.4) / 3.2, 0, 1), Clamp((_b.X - g.StartBodyX) * dirX / 3.2, 0, 1)));
        }

        void ReachNext(LimbTrack arm, Grip pulling, double done)
        {
            if (arm.Grip != null || arm.Holding || _facts.Arm(arm.Side) < 0.22) return;
            if (!(_w.Grips.NextHold(_b, arm.Side, pulling) is Surface next)) return;
            ReachFor(arm, next);
            arm.Active = true;
            Point? tip = _w.Grips.TipOf(_b, ContactKind.Hand, arm.Side);
            if (done < 0.70 || tip == null || Hypot(tip.Value.X - next.X, tip.Value.Y - next.Y) > 3.5) return;
            LatchByItself(arm, next);
            Dust(4, next, arm.Side == Side.Front ? Teal : Violet);
        }

        /// <summary>Đang nằm mà đầu tay vừa chạm mặt rắn: nhớ lại, bấm nút là bám ngay.</summary>
        void FeelGround(Side side)
        {
            LimbTrack arm = _limbs.Arms[side];
            arm.Touch = null;
            if (!_down || arm.Grip != null || _facts.Arm(side) < 0.20) return;
            if (!(_w.Grips.TipOf(_b, ContactKind.Hand, side) is Point tip)) return;
            Surface? s = _w.Grips.SurfaceNear(tip.X, tip.Y, 2);
            if (s != null && Hypot(s.Value.X - tip.X, s.Value.Y - tip.Y) <= 2.3) arm.Touch = s;
        }

        /// <summary>Từ các chỗ đang bám suy ra: đang leo tường, đu trần, bò sàn, hay chỉ chống tay lúc nằm.</summary>
        void UpdateClimb()
        {
            Grip front = _limbs.Arms.Front.Grip;
            Grip back = _limbs.Arms.Back.Grip;
            int n = (front != null ? 1 : 0) + (back != null ? 1 : 0);
            _limbs.ProneGripping = _down && n > 0 && (front == null || front.ProneGrip) && (back == null || back.ProneGrip);
            if (!_limbs.ProneGripping && n > 0) FollowGrips(front, back, n);
            else if (!_limbs.ProneGripping && _limbs.DynoTimer <= 0 && _limbs.SwitchGrace > 0 && _limbs.Climbing)
            {
                if (!_b.Ground || _limbs.Climb != ClimbSurface.Floor) return;
                _limbs.Climbing = false;
                _limbs.SwitchGrace = 0;
            }
            else _limbs.Climbing = _limbs.ClimbSlipping = false;
        }

        void FollowGrips(Grip front, Grip back, int n)
        {
            _limbs.Climbing = true;
            _limbs.SwitchGrace = 0.28;
            double nx = ((front?.Nx ?? 0) + (back?.Nx ?? 0)) / n;
            double ny = ((front?.Ny ?? 0) + (back?.Ny ?? 0)) / n;
            bool wall = Abs(nx) > 0.35;
            _limbs.Climb = wall ? ClimbSurface.Wall : ny > 0.35 ? ClimbSurface.Ceiling : ClimbSurface.Floor;
            _limbs.ClimbWallDir = !wall ? 0 : nx < 0 ? 1 : -1;
            _limbs.ClimbWallX = wall ? ((front?.X ?? 0) + (back?.X ?? 0)) / n : (double?)null;
            if (wall) _b.Face = _limbs.ClimbWallDir;
            double moved = Hypot(_b.X - _limbs.LastClimbX, _b.Y - _limbs.LastClimbY);
            if (moved > 0.04) _limbs.ClimbLegPhase += moved * 0.85;
            _limbs.LastClimbX = _b.X;
            _limbs.LastClimbY = _b.Y;
        }

        // ------------------------------------------------------------------------------------------------ chân
        /// <summary>Đá (Q chân sau, E chân trước), hoặc tự đặt một bàn chân theo con trỏ (Z, C). Chân kia phải đứng vững.</summary>
        void DriveLegs()
        {
            foreach (Side side in Sides.All)
            {
                LimbTrack leg = _limbs.Legs[side];
                Cool(ref leg.HitCooldown);
                Cool(ref leg.KickTimer);
                leg.Target = null;
                leg.Active = false;
            }
            Balance bal = _b.Balance;
            if (_limbs.Climbing || _limbs.DynoTimer > 0)
            {
                if (bal.OneLeg) _w.Balance.StandOnOneLeg(_b, false, bal.StandSide ?? Side.Front);
                return;
            }
            if (_in.FrontKick != _in.BackKick) Kick(_in.FrontKick ? Side.Front : Side.Back);
            Side? moving = MovingLeg();
            if (moving != null && !_facts.Crawling) MoveLeg(moving.Value);
            else if (bal.OneLeg) _w.Balance.StandOnOneLeg(_b, false, bal.StandSide ?? Side.Front);
        }

        void Kick(Side side)
        {
            LimbTrack leg = _limbs.Legs[side];
            if (_facts.Leg(side) < 0.20 || _b.Ground && _facts.Leg(side.Other()) < 0.25 || leg.KickTimer > 0) return;
            leg.KickTimer = 0.26;
            _b.Oxygen = Max(4, _b.Oxygen - 3.0);
            Joint hip = _b.Skeleton.Joints.Hip[side];
            Joint knee = _b.Skeleton.Joints.Knee[side];
            hip.AngVel = Clamp(hip.AngVel + 12, -24, 24);
            knee.AngVel = Clamp(knee.AngVel + 10, -24, 24);
        }

        Side? MovingLeg()
        {
            if (_limbs.Legs.Front.KickTimer > 0) return Side.Front;
            if (_limbs.Legs.Back.KickTimer > 0) return Side.Back;
            if (_in.FrontFootAim && _facts.FrontLeg >= 0.20 && (!_b.Ground || _facts.BackLeg >= 0.28)) return Side.Front;
            return _in.BackFootAim && _facts.BackLeg >= 0.20 && (!_b.Ground || _facts.FrontLeg >= 0.28) ? Side.Back : (Side?)null;
        }

        void MoveLeg(Side side)
        {
            LimbTrack leg = _limbs.Legs[side];
            Joint hip = _b.Skeleton.Joints.Hip[side];
            Balance bal = _b.Balance;
            leg.Active = true;
            if (_b.Ground && (!bal.OneLeg || bal.StandSide != side.Other())) _w.Balance.StandOnOneLeg(_b, true, side.Other());
            if (leg.KickTimer > 0)
            {
                double dx = _in.CursorX - hip.Wx;
                double dy = _in.CursorY - hip.Wy;
                double d = Or(Hypot(dx, dy), 1);
                double far = Clamp(d, 3.8, 6.4);
                double extend = leg.KickTimer > 0.20 ? 0.55 : 1.0;
                leg.Target = new Point(hip.Wx + dx / d * far * extend, hip.Wy + dy / d * far * extend);
            }
            else leg.Target = _in.Stomp ? new Point(hip.Wx + _face * 1.4, hip.Wy + 6.4) : new Point(_in.CursorX, _in.CursorY);
        }

        // ------------------------------------------------------------------------------------------------ cuối khung: đòn
        /// <summary>Sau khi tay chân đã tới nơi: đo vận tốc thật của đầu chi, chi vung đủ nhanh là một đòn.</summary>
        public void Finish(LivingBody b, double dt, StepFacts facts)
        {
            Begin(b, dt, facts);
            if (!_in.Enabled || !_limbs.Active) return;
            foreach (Side side in Sides.All)
            {
                TrackTip(_limbs.Arms[side], ContactKind.Hand);
                TrackTip(_limbs.Legs[side], ContactKind.Foot);
            }
            if (_limbs.Mantle != null || _limbs.Hop != null) return;
            StrikeWith(_limbs.Arms.Front, ContactKind.Hand);
            StrikeWith(_limbs.Arms.Back, ContactKind.Hand);
            StrikeWith(_limbs.Legs.Front, ContactKind.Foot);
            StrikeWith(_limbs.Legs.Back, ContactKind.Foot);
            CastFromPalm();
        }

        void TrackTip(LimbTrack limb, ContactKind kind)
        {
            if (!(_w.Grips.TipOf(_b, kind, limb.Side) is Point tip))
            {
                limb.Speed = limb.Vx = limb.Vy = 0;
                return;
            }
            if (limb.PrevWx == 0 && limb.PrevWy == 0)
            {
                limb.PrevWx = tip.X;
                limb.PrevWy = tip.Y;
            }
            double step = Max(_dt, 1e-3);
            limb.Vx = Lerp(limb.Vx, (tip.X - limb.PrevWx) / step, 0.55);
            limb.Vy = Lerp(limb.Vy, (tip.Y - limb.PrevWy) / step, 0.55);
            limb.Speed = Hypot(limb.Vx, limb.Vy);
            limb.PrevWx = limb.Wx = tip.X;
            limb.PrevWy = limb.Wy = tip.Y;
        }

        /// <summary>
        /// Lực của một đòn = tốc độ đầu chi × khối lượng chi × sức cơ, đòn tụ lực nhân thêm. False = chi này chưa thành đòn.
        /// </summary>
        public bool StrikeForce(LivingBody b, LimbTrack limb, ContactKind kind, out double force, out bool charged)
        {
            bool hand = kind == ContactKind.Hand;
            charged = hand && limb.ReleaseTimer > 0 && limb.Charge >= 0.25;
            force = 0;
            if (!charged && limb.Speed < (!hand && limb.KickTimer > 0 ? 24 : 42)) return false;
            double speed = Max(limb.Speed, charged ? 65 + limb.Charge * 85 : 0);
            double gain = charged ? 1.35 + limb.Charge * 1.15 : 1.0;
            force = Clamp(speed * _w.Grips.StrikeMass(b, kind, limb.Side) * b.Locomotion.MusclePower * gain * (hand ? 2.35 : 2.85), 45,
                580);
            return true;
        }

        void StrikeWith(LimbTrack limb, ContactKind kind)
        {
            bool hand = kind == ContactKind.Hand;
            if (!limb.Active || limb.HitCooldown > 0 || limb.Grip != null || limb.Reach != null || hand && _b.Grasp.Busy[limb.Side]) return;
            if (!StrikeForce(_b, limb, kind, out double force, out bool charged)) return;
            string label = !hand ? (limb.Side == Side.Front ? "CÚ ĐÁ CHÂN TRƯỚC" : "CÚ ĐÁ CHÂN SAU")
                : charged ? "ĐÒN TỤ LỰC TAY" : limb.Side == Side.Front ? "ĐẤM TAY TRƯỚC" : "ĐẤM TAY SAU";
            double vx = limb.Vx * 1.2 + _b.Face * 35;
            double vy = limb.Vy * 1.1 - 12;
            if (_w.Crushes.Run(_w.Others(_b), _w.Pieces, limb.Wx, limb.Wy, vx, vy, hand ? 2.9 : 3.4, force, label))
            {
                limb.HitCooldown = 0.16;
                _limbs.LastStrikeForce = force;
                _limbs.StrikeCount++;
                Recoil(_b, limb, kind, Sign(Or(limb.Vx, _b.Face)), force);
            }
            else if (hand) PushOff(limb);
        }

        /// <summary>Phản lực của đòn dội ngược lên tay chân và người đánh.</summary>
        public void Recoil(LivingBody b, LimbTrack limb, ContactKind kind, int dir, double force)
        {
            PartId part = kind == ContactKind.Hand ? limb.Side.Hand() : limb.Side.Foot();
            _w.Skeleton.ApplyImpact(b, part, limb.Wx, limb.Wy, -limb.Vx * 2.2, -limb.Vy * 2.2);
            b.Vx -= dir * Clamp(force * 0.032, 3, 18) / Max(0.5, b.Locomotion.MassRatio);
        }

        /// <summary>Đập tay vào tường hay đất: người bật ngược lại.</summary>
        void PushOff(LimbTrack limb)
        {
            if (limb.VaultCooldown > 0 || !limb.Holding || limb.Speed <= 26 || !_w.Host.IsSolid(limb.Wx, limb.Wy)) return;
            if (_limbs.Climbing || _limbs.ProneGripping || _b.Down || _limbs.DynoTimer > 0) return;
            double power = _b.Locomotion.MusclePower;
            double mass = Max(0.5, _b.Locomotion.MassRatio);
            _b.Vx = Clamp(_b.Vx + Clamp(-limb.Vx * 0.62 * power, -88, 88) / mass, -180, 180);
            _b.Vy = Clamp(_b.Vy + Clamp(-limb.Vy * 0.72 * power - 28, -125, 20) / mass, -165, 160);
            limb.VaultCooldown = 0.26;
            IBodyHost host = _w.Host;
            for (int k = 0; k < 5; k++)
                host.Spark(limb.Wx, limb.Wy, limb.Vx * 0.3 + (host.FxRandom() - 0.5) * 35, -18 - host.FxRandom() * 20, 0.24, Teal);
        }

        /// <summary>Chập mạnh hai lòng bàn tay (hoặc bật niệm bằng tay): tung phép từ chính bàn tay đang nhanh hơn.</summary>
        void CastFromPalm()
        {
            LimbTrack front = _limbs.Arms.Front;
            LimbTrack back = _limbs.Arms.Back;
            bool clap = front.Holding && back.Holding && !_limbs.DualGuard && !_limbs.Climbing && _limbs.DynoTimer <= 0
                && (front.Speed > 72 || back.Speed > 72);
            if (!_in.ElementCast && !clap || _limbs.ElementCooldown > 0) return;
            LimbTrack arm = front.Speed >= back.Speed ? front : back;
            double dx = _in.CursorX - arm.Wx;
            double dy = _in.CursorY - arm.Wy;
            double d = Or(Hypot(dx, dy), 1);
            double x = dx / d;
            double y = dy / d;
            if (arm.Speed > 28)
            {
                x = arm.Vx / arm.Speed * 0.55 + x * 0.45;
                y = arm.Vy / arm.Speed * 0.55 + y * 0.45;
            }
            double length = Or(Hypot(x, y), 1);
            x /= length;
            y /= length;
            double power = Clamp(0.85 + arm.Charge * 0.8 + arm.Speed * 0.008, 0.85, 2.2);
            _w.Host.Cast(_b, new PalmCast { X = arm.Wx, Y = arm.Wy, DirX = x, DirY = y, Power = power });
            _limbs.ElementCooldown = 0.36;
            _b.Oxygen = Max(4, _b.Oxygen - 5.5);
            _w.Skeleton.ApplyImpact(_b, arm.Side.Hand(), arm.Wx, arm.Wy, -x * 140, -y * 140);
        }

        /// <summary>Bụi toé ra từ chỗ bám.</summary>
        void Dust(int count, in Surface s, int color)
        {
            IBodyHost host = _w.Host;
            for (int k = 0; k < count; k++)
                host.Spark(s.X, s.Y, s.Nx * 14 + (host.FxRandom() - 0.5) * 15, s.Ny * 14 - 9, 0.23, color);
        }
    }
}
