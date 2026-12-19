using System.Collections.Generic;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Vật đang nhấc: ghim vào lòng bàn tay, cổ tay xoay nó bằng mô-men có giới hạn, kéo tay ra sau thì tích đà. Ném = xung lực từ đúng
    /// vận tốc vung tay của mấy khung vừa qua, chia cho khối lượng.
    /// </summary>
    sealed class LiftOps
    {
        const int KinFrames = 8;

        readonly BodyWorld _w;
        public LiftOps(BodyWorld w) { _w = w; }

        LivingBody _b;
        IHoldable _o;
        Carry _carry;
        HoldPhys _ph;
        bool _two, _planted;
        Side _side;
        Point _cursor;

        void Begin(LivingBody b, IHoldable o)
        {
            _b = b;
            _o = o;
            _carry = o.Carry;
            _ph = o.Kind.Phys(_w, o);
            _two = _carry.Hands.Front != null && _carry.Hands.Back != null;
            _side = _carry.Hands.Front != null ? Side.Front : Side.Back;
            _planted = b.Balance.StanceLock && b.Ground;
            _cursor = b.Grasp.Cursor;
        }

        double GroundAt(double x) => _w.Host.SurfaceY(x, _b.Y + 8);

        Point MidShoulder()
        {
            Pair<Joint> s = _b.Skeleton.Joints.Shoulder;
            return new Point(0.5 * (s.Front.Wx + s.Back.Wx), 0.5 * (s.Front.Wy + s.Back.Wy));
        }

        Point ShoulderPoint()
        {
            Joint s = _b.Skeleton.Joints.Shoulder[_side];
            return _two ? MidShoulder() : new Point(s.Wx, s.Wy);
        }

        // ------------------------------------------------------------------------------------------------ đích của tay
        /// <summary>Tay đưa vật theo con trỏ; vật gần quá sức thì tay trĩu xuống.</summary>
        public void Aim(LivingBody b, IHoldable o)
        {
            Begin(b, o);
            double hold = _w.Hands.LiftKg(b, _side, _two) * (0.25 + 0.75 * _carry.GripQ);
            double ratio = _ph.MassKg / Max(0.5, hold);
            double sag = ratio > 0.45 ? Clamp((ratio - 0.45) * 4.8, 0, 7.2) : 0;
            Point from = ShoulderPoint();
            double dx = _cursor.X - from.X;
            double dy = _cursor.Y + sag - from.Y;
            double d = Or(Hypot(dx, dy), 1);
            if (_two) AimBoth(from, dx, dx / d, dy / d, d);
            else
            {
                double far = Min(d, _w.Hands.Length(b, _side) - 0.12);
                Hold(_side, from.X + dx / d * far, from.Y + dy / d * far);
            }
        }

        void Hold(Side side, double x, double y)
        {
            LimbTrack arm = _b.Limbs.Arms[side];
            arm.Active = true;
            arm.Target = new Point(x, Min(y, GroundAt(x) - 1.5));
        }

        void AimBoth(Point from, double dx, double ux, double uy, double d)
        {
            double span = Clamp(_o.Kind.HandSpan(_w, _o), 1.3, 3.4);
            double reach = _w.Hands.Length(_b, Side.Front) - 0.5 * span;
            double far = Clamp(d * _o.Kind.Extend, 1.4, Max(1.8, reach));
            double x = from.X + ux * far;
            double y = Min(from.Y + uy * far, GroundAt(x) - 1.8);
            double behind = -(dx * _b.Face);
            if (_planted && behind > 0.35 && _cursor.Y < from.Y + 2.4)
            {
                double raw = Atan2(uy, ux);                             // lấy đà sau vai: trục hai tay vẫn hướng ra trước
                double axis = WrapAngle(raw + WrapAngle(Forward(from.Y) - raw) * Clamp((behind - 0.35) / 1.4, 0, 1));
                ux = Cos(axis);
                uy = Sin(axis);
            }
            Hold(Side.Front, x + ux * span * 0.5, y + uy * span * 0.5);
            Hold(Side.Back, x - ux * span * 0.5, y - uy * span * 0.5);
        }

        /// <summary>Hướng ném ra trước, hơi chếch lên tuỳ con trỏ cao hay thấp so với vai.</summary>
        double Forward(double shoulderY)
        {
            double pitch = Clamp(0.18 + (_cursor.Y - shoulderY) / 8.0 * 0.22, 0.08, 0.42);
            return _b.Face > 0 ? -pitch : WrapAngle(Pi + pitch);
        }

        /// <summary>Khoá thế và kéo tay ra sau: vật vẫn chĩa ra trước, sẵn sàng phóng.</summary>
        double AimWhileWinding(double raw, Point from)
        {
            double behind = -((_cursor.X - from.X) * _b.Face);
            if (!_planted || behind <= 0.25 || _cursor.Y >= from.Y + 2.4) return raw;
            return WrapAngle(raw + WrapAngle(Forward(from.Y) - raw) * Clamp((behind - 0.25) / 1.4, 0, 1));
        }

        // ------------------------------------------------------------------------------------------------ ghim vào tay
        LocalPoint _grip;
        Point _pin;
        double _aim, _inertia, _stiffness, _maxTorque;

        /// <summary>Một khung của vật đang nhấc.</summary>
        public void Step(LivingBody b, IHoldable o, int moveDir, double dt)
        {
            Begin(b, o);
            if (_two) HoldWithBoth();
            else HoldWithOne();
            Placement before = o.Kind.Where(o);
            _carry.PrevWx = before.X;
            _carry.PrevWy = before.Y;
            _carry.PrevAng = before.Ang;
            if (_carry.JustPicked)
            {
                SettleInHand(before.Ang);
                return;
            }
            double torque = Turn(before.Ang, dt);
            o.Kind.Pinned(_w, b, o, _grip, _pin);
            Placement now = o.Kind.Where(o);
            double rate = 1 / Max(dt, 1e-4);
            _carry.Vx = Clamp((now.X - _carry.PrevWx) * rate, -240, 240);
            _carry.Vy = Clamp((now.Y - _carry.PrevWy) * rate, -240, 240);
            _carry.Vang = Clamp(WrapAngle(now.Ang - _carry.PrevAng) * rate, -26, 26);
            o.Kind.SetMotion(o, _carry.Vx, _carry.Vy, _carry.Vang);
            _carry.TwoHandGrace = _two ? 0.14 : Max(0, _carry.TwoHandGrace - dt);
            Point shoulder = ShoulderPoint();
            Remember(shoulder, rate);
            WindUp(shoulder, dt);
            Tire(torque, moveDir, dt);
        }

        void HoldWithBoth()
        {
            Point front = _w.Hands.Palm(_b, Side.Front);
            Point back = _w.Hands.Palm(_b, Side.Back);
            Point mid = MidShoulder();
            double dx = front.X - back.X, dy = front.Y - back.Y;
            double aim = AimWhileWinding(Atan2(_cursor.Y - mid.Y, _cursor.X - mid.X), mid);
            double axis = Hypot(dx, dy) > 0.6 ? Atan2(dy, dx) : aim;
            HandHold f = _carry.Hands.Front, b = _carry.Hands.Back;
            _aim = WrapAngle(axis + WrapAngle(aim - axis) * (_planted ? 0.45 : 0.25) + f.WristOffset);
            _grip = new LocalPoint(0.5 * (f.Lx + b.Lx), 0.5 * (f.Ly + b.Ly));
            _pin = new Point(0.5 * (front.X + back.X), 0.5 * (front.Y + back.Y));
            double support = _w.Skeleton.ArmSupport(_b, Side.Front) + _w.Skeleton.ArmSupport(_b, Side.Back);
            _inertia = Max(0.06, _ph.Inertia * 0.65);
            _stiffness = 540 * Clamp(support * 0.5, 0.35, 1.15);
            _maxTorque = 520 * Clamp(support * 0.5, 0.30, 1.20) * _b.Locomotion.MusclePower;
        }

        void HoldWithOne()
        {
            HandHold hand = _carry.Hands[_side];
            _pin = _w.Hands.Palm(_b, _side);
            _grip = new LocalPoint(hand.Lx, hand.Ly);
            Point shoulder = ShoulderPoint();
            double dx = _cursor.X - _pin.X, dy = _cursor.Y - _pin.Y;
            double raw = Hypot(dx, dy) > 2.2 ? Atan2(dy, dx) : Atan2(_cursor.Y - shoulder.Y, _cursor.X - shoulder.X);
            _aim = WrapAngle(AimWhileWinding(raw, shoulder) + hand.WristOffset);
            double wrist = _b.Skeleton.Joints.Wrist[_side].MotorStrength;
            double support = _w.Skeleton.ArmSupport(_b, _side);
            double arm = Hypot(_ph.ComLx - _grip.Lx, _ph.ComLy - _grip.Ly) / _o.Kind.Dens(_o);
            _inertia = Max(0.06, _ph.Inertia + _ph.MassKg * arm * arm * 0.0045);
            _stiffness = 340 * Clamp(0.35 + 0.65 * wrist, 0.25, 1.05);
            _maxTorque = 290 * Clamp(0.35 + 0.65 * wrist * support, 0.20, 1.15) * _b.Locomotion.MusclePower;
        }

        /// <summary>Khung đầu tiên vừa cầm lên: đặt vào tay, chưa có vận tốc.</summary>
        void SettleInHand(double angle)
        {
            _carry.JustPicked = false;
            _o.Kind.Pin(_o, _grip, _pin, angle);
            Placement now = _o.Kind.Where(_o);
            _carry.PrevWx = now.X;
            _carry.PrevWy = now.Y;
            _carry.PrevAng = now.Ang;
            _carry.Vx = _carry.Vy = _carry.Vang = 0;
            _carry.PrevPinX = _pin.X;
            _carry.PrevPinY = _pin.Y;
            _o.Kind.SetMotion(_o, 0, 0, 0);
        }

        /// <summary>Cổ tay xoay vật về hướng muốn, trọng lượng của vật kéo ngược lại. Trả về mô-men cổ tay đã dùng.</summary>
        double Turn(double angle, double dt)
        {
            double damping = 2.0 * Sqrt(Max(1, _stiffness * _inertia)) * 0.88;
            double torque = Clamp(_stiffness * WrapAngle(_aim - angle) - damping * _carry.Vang, -_maxTorque, _maxTorque);
            double weight = _ph.MassKg * 1.45 * (_o.Kind.Centre(_w, _o).X - _pin.X);
            _carry.Vang = Clamp(_carry.Vang + (torque + weight) / _inertia * dt, -26, 26);
            _o.Kind.Pin(_o, _grip, _pin, WrapAngle(angle + _carry.Vang * dt));
            return torque;
        }

        /// <summary>Ghi lại chuyển động của tay và vật: cú ném lấy mẫu nhanh nhất trong mấy khung gần đây.</summary>
        void Remember(Point shoulder, double rate)
        {
            Carry c = _carry;
            double handVx = c.PrevPinX is double px ? Clamp((_pin.X - px) * rate, -260, 260) : c.Vx;
            double handVy = c.PrevPinY is double py ? Clamp((_pin.Y - py) * rate, -260, 260) : c.Vy;
            double bodyVx = c.PrevShX is double sx ? Clamp((shoulder.X - sx) * rate, -260, 260) : _b.Vx;
            double bodyVy = c.PrevShY is double sy ? Clamp((shoulder.Y - sy) * rate, -260, 260) : _b.Vy;
            c.PrevPinX = _pin.X;
            c.PrevPinY = _pin.Y;
            c.PrevShX = shoulder.X;
            c.PrevShY = shoulder.Y;
            Point centre = _o.Kind.Centre(_w, _o);
            c.Kin.Add(new KinSample
            {
                ComVx = handVx - c.Vang * (centre.Y - _pin.Y),
                ComVy = handVy + c.Vang * (centre.X - _pin.X),
                ArmRelVx = handVx - bodyVx,
                ArmRelVy = handVy - bodyVy,
                Vang = c.Vang,
                GripWx = _pin.X,
                GripWy = _pin.Y,
                ComWx = centre.X,
                ComWy = centre.Y
            });
            if (c.Kin.Count > KinFrames) c.Kin.RemoveAt(0);
        }

        /// <summary>Tay kéo ra sau vai (hoặc giơ cao sau đầu khi đã khoá thế) thì tích đà, giữ được 0,42 giây.</summary>
        void WindUp(Point shoulder, double dt)
        {
            double length = Max(1, _w.Hands.Length(_b, _side));
            double behind = -((_pin.X - shoulder.X) * _b.Face) / length;
            double overhead = Clamp((shoulder.Y - _pin.Y) / length, 0, 1);
            double score = behind + (_planted && behind > 0.04 ? overhead * 0.35 : 0);
            Carry c = _carry;
            if (score > 0.12)
            {
                c.Windup = Clamp(c.Windup + dt * (1.6 + score * 2.4), 0, 1.0);
                if (c.Windup < c.WindupPeak) return;
                c.WindupPeak = c.Windup;
                c.WindupHold = 0.42;
                return;
            }
            c.Windup = Max(0, c.Windup - dt * 1.6);
            if (c.WindupHold > 0) c.WindupHold = Max(0, c.WindupHold - dt);
            else c.WindupPeak = Max(0, c.WindupPeak - dt * 2.4);
        }

        /// <summary>Mang nặng và vung mạnh thì tốn hơi; vung vật nặng khi đứng yên còn làm mình xoay theo.</summary>
        void Tire(double torque, int moveDir, double dt)
        {
            double cap = _w.Hands.LiftKg(_b, _side, _two);
            double carrying = _ph.MassKg > cap * 0.35 ? _ph.MassKg / cap * 3.2 : 0;
            double effort = Abs(_carry.Vang) * _ph.MassKg * 0.05 + carrying;
            if (effort > 0.35) _b.Oxygen = Max(2, _b.Oxygen - effort * dt);
            if (moveDir != 0 || _ph.MassKg <= 2.4 || Abs(torque) <= 55) return;
            _b.Skeleton.RootExtTorque = Clamp(_b.Skeleton.RootExtTorque + _b.Face * torque * 0.025, -140, 140);
        }

        // ------------------------------------------------------------------------------------------------ đập bằng vật đang cầm
        readonly List<LivingBody> _near = new List<LivingBody>();
        readonly List<RigidPiece> _nearPieces = new List<RigidPiece>();

        /// <summary>Vung vật đang cầm trúng người hay mảnh rời khác: nặng và nhanh thì đau.</summary>
        public void Strike(LivingBody b, IHoldable o, double dt)
        {
            if (o.Kind.Swing(_w, b, o, dt)) return;
            Carry c = o.Carry;
            if (c.HitCooldown > 0)
            {
                c.HitCooldown = Max(0, c.HitCooldown - dt);
                return;
            }
            Begin(b, o);
            double speed = Min(Hypot(c.Vx, c.Vy), SpeedCap(_two, b.Locomotion.MusclePower, 0, false) + Hypot(b.Vx, b.Vy));
            if (speed < 28) return;
            Placement at = o.Kind.Where(o);
            _near.Clear();
            _nearPieces.Clear();
            foreach (LivingBody e in _w.Bodies)
                if (e.Alive && e != b && Abs(e.X - at.X) < 12 && Abs(e.Y + 9 - at.Y) < 14) _near.Add(e);
            foreach (RigidPiece r in _w.Pieces)
                if (!r.Dead && r != o && Abs(r.Wx - at.X) < 12 && Abs(r.Wy - at.Y) < 12) _nearPieces.Add(r);
            if (_near.Count == 0 && _nearPieces.Count == 0) return;
            double force = Clamp(speed * Clamp(0.8 + _ph.MassKg * 0.35, 0.9, 6.5) * 1.9, 55, 680);
            double radius = Clamp(_ph.Radius * 0.85, 2.0, 5.2);
            string label = "ĐẬP " + o.Kind.NameOf(_w, o).ToUpperInvariant();
            if (_w.Crushes.Run(_near, _nearPieces, at.X, at.Y, c.Vx, c.Vy, radius, force, label)) c.HitCooldown = 0.2;
        }

        // ------------------------------------------------------------------------------------------------ ném
        /// <summary>Tốc độ lớn nhất của tay khi mang vật nặng chừng này.</summary>
        double SpeedCap(bool two, double strength, double windup, bool planted)
        {
            double armKg = two ? 10.0 : 4.2;
            double boost = 1.0 + Clamp(windup, 0, 1) * 0.28 + (planted ? 0.10 : 0);
            return (two ? 172 : 185) * boost * Sqrt(Max(0.1, strength)) * Sqrt(armKg / (armKg + _ph.MassKg));
        }

        struct Toss
        {
            public double Vx, Vy, Vang, ImpulseX, ImpulseY, Energy, Windup, DirX;
            public bool Active;
        }

        /// <summary>Buông tay cuối cùng khi đang nhấc. Tay gần như đứng yên thì vật chỉ rơi xuống, và trả về false.</summary>
        public bool Throw(LivingBody b, Side side, IHoldable o, bool two)
        {
            Begin(b, o);
            _two = two;
            _side = side;
            Toss t = Compute();
            o.Kind.SetMotion(o, t.Vx, t.Vy, t.Vang);
            _carry.Vx = t.Vx;
            _carry.Vy = t.Vy;
            _carry.Vang = t.Vang;
            if (t.Active) React(t);
            return t.Active;
        }

        Toss Compute()
        {
            KinSample s = FastestSample();
            double speed = Hypot(s.ArmRelVx, s.ArmRelVy);
            if (speed < 15 && Abs(s.Vang) < 2.2)
                return new Toss { Vx = Clamp(s.ComVx, -280, 280), Vy = Clamp(s.ComVy, -260, 240), Vang = Clamp(s.Vang, -22, 22) };
            Point shoulder = ShoulderPoint();
            Point dir = ThrowDirection(s, speed, shoulder);
            double facing = dir.X * _b.Face;
            double windup = Clamp(_carry.WindupPeak, 0, 1);
            double boost = 1.0 + windup * (facing > 0.2 ? 0.48 : 0.20) * (_planted ? 1.15 : 1.0);
            double strength = Strength();
            double load = _ph.MassKg / _w.Hands.LiftKg(_b, _side, _two);
            double heave = Clamp(1.0 + Sqrt(_ph.MassKg) * 0.54, 1.0, 4.6);
            double overload = load <= 1.0 ? 1.0 : Clamp(1.0 / (load * load), 0.12, 1.0);
            double effort = Clamp((speed - 12) * 0.85 + Abs(s.Vang) * 2.8, 0, 155);
            double impulse = effort * strength * Posture(dir.X) * ArmPosition(s, shoulder, facing) * heave * overload * boost;
            double jx = dir.X * impulse;
            double jy = dir.Y * impulse;
            double mass = _ph.MassKg + 0.48;
            double dvx = jx / mass;
            double dvy = jy / mass;
            double twist = (s.GripWx - s.ComWx) * jy - (s.GripWy - s.ComWy) * jx;
            double spin = Clamp(twist * 0.025 * (_two ? 0.65 : 1.15) / Max(0.08, _ph.Inertia), -14, 14);
            double vx = s.ComVx + dvx;
            double vy = s.ComVy + dvy;
            double cap = SpeedCap(_two, strength, windup, _planted);
            double rx = vx - _b.Vx;
            double ry = vy - _b.Vy;
            double relative = Hypot(rx, ry);
            if (relative > cap)
            {
                vx = _b.Vx + rx * cap / relative;
                vy = _b.Vy + ry * cap / relative;
            }
            return new Toss
            {
                Vx = Clamp(vx, -290, 290),
                Vy = Clamp(vy, -265, 240),
                Vang = Clamp(s.Vang * (_two ? 0.72 : 1.0) + spin, -24, 24),
                Active = impulse >= 14,
                ImpulseX = jx,
                ImpulseY = jy,
                Energy = 0.5 * _ph.MassKg * (dvx * dvx + dvy * dvy),
                Windup = windup,
                DirX = dir.X
            };
        }

        /// <summary>Khung tay vung nhanh nhất trong bộ nhớ; chưa kịp có khung nào thì lấy vận tốc hiện tại.</summary>
        KinSample FastestSample()
        {
            double best = -1;
            KinSample found = default;
            foreach (KinSample k in _carry.Kin)
            {
                double speed = Hypot(k.ArmRelVx, k.ArmRelVy);
                if (speed <= best) continue;
                best = speed;
                found = k;
            }
            if (best >= 0) return found;
            Placement at = _o.Kind.Where(_o);
            Point centre = _o.Kind.Centre(_w, _o);
            return new KinSample
            {
                ComVx = _carry.Vx - _carry.Vang * (centre.Y - at.Y),
                ComVy = _carry.Vy + _carry.Vang * (centre.X - at.X),
                Vang = _carry.Vang,
                GripWx = at.X,
                GripWy = at.Y,
                ComWx = centre.X,
                ComWy = centre.Y
            };
        }

        /// <summary>
        /// Hướng vung thật của tay (hoặc tiếp tuyến của vật đang xoay), nắn nhẹ về phía con trỏ nếu đang vung về phía đó.
        /// </summary>
        Point ThrowDirection(in KinSample s, double speed, Point shoulder)
        {
            double x = s.ArmRelVx / speed, y = s.ArmRelVy / speed;
            if (speed < 12)
            {
                int turn = SignOr(s.Vang, 1);
                Point centre = _o.Kind.Centre(_w, _o);
                double tx = -(centre.Y - s.GripWy) * turn;
                double ty = (centre.X - s.GripWx) * turn;
                double length = Or(Hypot(tx, ty), 1);
                x = tx / length;
                y = ty / length;
            }
            double ax = _cursor.X - shoulder.X;
            double ay = _cursor.Y - shoulder.Y;
            double far = Hypot(ax, ay);
            if (far <= 4.2 || x * (ax / far) + y * (ay / far) <= 0.35) return new Point(x, y);
            double bx = x * 0.78 + ax / far * 0.22;
            double by = y * 0.78 + ay / far * 0.22;
            double size = Or(Hypot(bx, by), 1);
            return new Point(bx / size, by / size);
        }

        double Strength()
        {
            double front = _w.Skeleton.ArmSupport(_b, Side.Front);
            double back = _w.Skeleton.ArmSupport(_b, Side.Back);
            double arms = _two ? Clamp(0.76 * (front + back), 0.25, 1.52) : Clamp(_side == Side.Back ? back : front, 0.20, 1.08);
            double vital = _w.Def.Stamina(_b.Oxygen, 0.35) * Clamp(_b.Blood / 100, 0.45, 1.0);
            return _b.Locomotion.MusclePower * arms * vital;
        }

        /// <summary>Tay duỗi xa, ném về phía trước, vật ngang vai trở lên thì ăn lực hơn.</summary>
        double ArmPosition(in KinSample s, Point shoulder, double facing)
        {
            double extend = Clamp(Hypot(s.GripWx - shoulder.X, s.GripWy - shoulder.Y) / Max(1, _w.Hands.Length(_b, _side)), 0.15, 1.0);
            double reach = Lerp(0.72, 1.06, Clamp((extend - 0.22) / 0.65, 0, 1));
            double toward = facing >= 0 ? Lerp(0.94, 1.06, facing) : Lerp(0.92, 0.62, -facing);
            double above = shoulder.Y - s.GripWy;
            return reach * toward * (above >= -1.5 ? 1.0 : Clamp(1.0 + (above + 1.5) * 0.05, 0.80, 1.0));
        }

        /// <summary>Đứng vững, nền bám, khoá thế và xoay mình theo cú ném thì mạnh; nằm hay đang bay thì yếu.</summary>
        double Posture(double dirX)
        {
            Balance bal = _b.Balance;
            if (_b.Down || _b.Posture == Anatomy.Posture.Crawl || _b.Posture == Anatomy.Posture.Immobile) return 0.38;
            if (!_b.Ground) return 0.58;
            double legs = _b.Posture == Anatomy.Posture.Limp || bal.OneLeg ? 0.74 : 1.0;
            double grip = 0.52 + 0.48 * Clamp(Clamp(_b.Locomotion.ActiveMu, 0.06, 1.0) / 0.75, 0.08, 1.0);
            double stable = 0.68 + 0.32 * Clamp(bal.Stability, 0, 1);
            double factor = legs * grip * stable * (_planted ? 1.22 : 1.0);
            double turning = -_b.Face * _b.Skeleton.RootAngVel * dirX;
            return turning > 0.35 ? factor * Clamp(1.0 + turning * 0.042, 1.0, 1.24) : factor;
        }

        /// <summary>Tay vung tiếp theo đà, người dội ngược lại (Newton III), mình đổ theo cú ném.</summary>
        void React(in Toss t)
        {
            LivingBody b = _b;
            _carry.ThrownBy = b;
            _carry.ThrowIgnore = 0.26;
            double rx = t.Vx - b.Vx;
            double ry = t.Vy - b.Vy;
            double size = Or(Hypot(rx, ry), 1);
            foreach (Side side in Sides.All)
            {
                if (!_two && side != _side) continue;
                LimbTrack arm = b.Limbs.Arms[side];
                arm.ThrowFollowTimer = 0.19;
                arm.ThrowFollowDirX = rx / size;
                arm.ThrowFollowDirY = ry / size;
                arm.HitCooldown = Max(arm.HitCooldown, 0.12);
            }
            double anchor = _planted ? 0.55 : 1.0;
            double recoil = (b.Ground ? 1.15 - 0.85 * Clamp(b.Locomotion.ActiveMu, 0.06, 1.0) : 1.0) * anchor;
            b.Vx = Clamp(b.Vx - _ph.MassKg * (t.Vx - b.Vx) / Max(25, b.Locomotion.MassKg) * recoil, -240, 240);
            b.Vy = Clamp(b.Vy - _ph.MassKg * (t.Vy - b.Vy) / Max(25, b.Locomotion.MassKg) * (b.Ground ? 0.12 : 0.85), -220, 185);
            Placement at = _o.Kind.Where(_o);
            PartId arms = _side == Side.Front ? PartId.FrontUpperArm : PartId.BackUpperArm;
            _w.Skeleton.ApplyImpact(b, arms, at.X, at.Y, -t.ImpulseX * 0.24, -t.ImpulseY * 0.24);
            if (b.Ground && t.Windup > 0.22)
                b.Skeleton.RootAngVel = Clamp(b.Skeleton.RootAngVel - b.Face * t.DirX * (0.9 + t.Windup * 1.4), -12, 12);
            b.Oxygen = Max(2, b.Oxygen - Clamp(t.Energy * 0.00045, 0.8, 8.5));
        }
    }
}
