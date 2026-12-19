using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Hai bàn tay cầm nắm. Bấm nút thì tay với tới vật (người cúi xuống nếu vật ở thấp), chạm rồi tay mới khép; đủ sức thì nhấc, không
    /// thì kéo lê; nhả nút là ném theo đúng đà tay.
    /// </summary>
    sealed class GraspOps
    {
        readonly BodyWorld _w;
        public GraspOps(BodyWorld w) { _w = w; }

        static bool Holding(HandSlot s) => s != null && s.Mode != SlotMode.Reach;

        internal static Carry CarryOf(IHoldable o)
        {
            if (o.Carry != null) return o.Carry;
            Placement at = o.Kind.Where(o);
            return o.Carry = new Carry { PrevWx = at.X, PrevWy = at.Y, PrevAng = at.Ang };
        }

        // ------------------------------------------------------------------------------------------------ nút bấm
        /// <summary>
        /// Phím nắm: chộp vật gần nhất, kể cả đối thủ và đất đá dưới tay. Nút chuột: nắm vật rời dưới con trỏ. Tay nào bận cầm thì nút của
        /// tay đó không còn là đấm hay leo nữa.
        /// </summary>
        public void ReadButtons(LivingBody b, double dt, StepFacts facts)
        {
            Grasp g = b.Grasp;
            LimbInput input = facts.Ctrl;
            g.Cursor = new Point(input.CursorX, input.CursorY);
            if (input.Lock && !g.PrevLock) ToggleLock(g);
            g.PrevLock = input.Lock;
            if (input.Grab && !g.PrevGrab) PressGrab(b, input);
            else if (!input.Grab && g.PrevGrab)
                foreach (Side side in Sides.All)
                    if (g[side] != null && g[side].Via == GrabVia.Grab && !g[side].Locked) Release(b, side, true);
            g.PrevGrab = input.Grab;
            foreach (Side side in Sides.All) PressButton(b, side, side == Side.Front ? input.FrontArm : input.BackArm, input.Grab);

            foreach (Side side in Sides.All)
            {
                if (g[side] == null) continue;
                LimbTrack arm = b.Limbs.Arms[side];
                arm.Charge = arm.ReleaseTimer = 0;
                arm.WasHolding = false;
                if (side == Side.Front) facts.Ctrl.FrontArm = false;
                else facts.Ctrl.BackArm = false;
            }
        }

        void PressGrab(LivingBody b, in LimbInput input)
        {
            Grasp g = b.Grasp;
            Side side = input.BackArm && !input.FrontArm ? Side.Back : Side.Front;
            if (g[side] != null && !g[side].Locked && g[side.Other()] == null) side = side.Other();
            if (g[side] == null) Seek(b, side, GrabVia.Grab);
            else if (g[side].Locked) Release(b, side, true);
        }

        void PressButton(LivingBody b, Side side, bool down, bool grabbing)
        {
            Grasp g = b.Grasp;
            bool before = g.PrevButton[side];
            g.PrevButton[side] = down;
            HandSlot slot = g[side];
            if (down && !before)
            {
                if (slot != null && slot.Locked) Release(b, side, true);
                else if (slot == null && !grabbing) Seek(b, side, GrabVia.Button);
            }
            else if (!down && before && slot != null && slot.Via == GrabVia.Button && !slot.Locked) Release(b, side, true);
        }

        /// <summary>Khoá tay: nhả nút mà vẫn giữ vật.</summary>
        static void ToggleLock(Grasp g)
        {
            if (!Holding(g.Hands.Front) && !Holding(g.Hands.Back)) return;
            bool locking = !(g.Hands.Front != null && g.Hands.Front.Locked || g.Hands.Back != null && g.Hands.Back.Locked);
            foreach (Side side in Sides.All)
                if (Holding(g[side])) g[side].Locked = locking;
        }

        // ------------------------------------------------------------------------------------------------ với tới
        void Seek(LivingBody b, Side side, GrabVia via)
        {
            Grasp g = b.Grasp;
            double x = g.Cursor.X, y = g.Cursor.Y;
            if (!_w.Hands.Usable(b, side)) return;
            HandSlot other = g[side.Other()];
            if (Holding(other) && JoinGrip(b, side, other, x, y) is LocalPoint join)
            {
                Reach(b, side, new HandSlot { Via = via, Obj = other.Obj, Lx = join.Lx, Ly = join.Ly });
                return;
            }
            bool key = via == GrabVia.Grab;
            if (_w.Hands.Nearest(b, side, x, y, key) is Candidate c)
                Reach(b, side, new HandSlot { Via = via, Obj = c.Obj, Lx = c.Lx, Ly = c.Ly });
            else if (key && _w.Hands.FindGround(b, side, x, y, out Point at, out byte mat))
                Reach(b, side, new HandSlot { Via = via, Tx = at.X, Ty = at.Y, Mat = mat });
        }

        /// <summary>Tay thứ hai nắm thêm vào vật tay kia đang cầm.</summary>
        LocalPoint? JoinGrip(LivingBody b, Side side, HandSlot other, double x, double y)
        {
            IHoldable o = other.Obj;
            Point palm = _w.Hands.Palm(b, side);
            LocalPoint? near = o.Kind.FindGrip(o, x, y, 5.5) ?? o.Kind.FindGrip(o, palm.X, palm.Y, 4.5);
            return near != null && o.Kind.Alive(o) ? o.Kind.SecondGrip(_w, o, side) ?? near : null;
        }

        static void Reach(LivingBody b, Side side, HandSlot slot)
        {
            b.Grasp.Hands[side] = slot;
            LimbTrack arm = b.Limbs.Arms[side];
            arm.Grip = null;
            arm.Reach = null;
            arm.Charge = arm.ReleaseTimer = 0;
            arm.WasHolding = false;
        }

        static Point TargetOf(HandSlot s) => s.Obj == null ? new Point(s.Tx, s.Ty) : s.Obj.Kind.ToWorld(s.Obj, s.Lx, s.Ly);

        // ------------------------------------------------------------------------------------------------ trước khi tính tư thế
        /// <summary>Đặt đích cho tay đang với hay đang cầm, trước khi khung xương giải tư thế.</summary>
        public void AimHands(LivingBody b, double dt, StepFacts facts)
        {
            Grasp g = b.Grasp;
            foreach (Side side in Sides.All)
            {
                HandSlot s = g[side];
                if (s == null) b.Limbs.Arms[side].ReachDown = null;
                else if (!_w.Hands.Usable(b, side) || s.Obj != null && !s.Obj.Kind.Alive(s.Obj))
                {
                    Release(b, side, false);
                    if (g.Hands.Front == null && g.Hands.Back == null) b.Limbs.Arms.Front.ReachDown = b.Limbs.Arms.Back.ReachDown = null;
                }
            }
            g.Busy = new Pair<bool>(g.Hands.Front != null, g.Hands.Back != null);
            if (!g.Busy.Front && !g.Busy.Back) return;
            b.Limbs.Active = true;
            b.Limbs.DualGuard = false;
            LeaveFloor(b);
            FaceWork(b, facts);
            IHoldable lifted = null;
            foreach (Side side in Sides.All)
                if (g[side] != null) AimHand(b, side, g[side], ref lifted);
        }

        void AimHand(LivingBody b, Side side, HandSlot s, ref IHoldable lifted)
        {
            LimbTrack arm = b.Limbs.Arms[side];
            if (s.Mode == SlotMode.Reach)
            {
                arm.Active = true;
                arm.Target = arm.ReachDown = TargetOf(s);
                return;
            }
            arm.ReachDown = null;
            if (s.Mode == SlotMode.Lift && !s.Obj.Kind.Stuck(s.Obj))
            {
                if (lifted != s.Obj) _w.Lift.Aim(b, s.Obj);
                lifted = s.Obj;
                return;
            }
            HandHold hand = s.Obj.Carry.Hands[side];                    // kéo lê: tay ở nguyên chỗ nắm trên vật, người cúi theo nếu cần
            if (hand == null) return;
            arm.Active = true;
            arm.Target = arm.ReachDown = s.Obj.Kind.ToWorld(s.Obj, hand.Lx, hand.Ly);
        }

        /// <summary>Quay mặt về phía đang làm, trừ khi đang đi hoặc đang khoá thế.</summary>
        void FaceWork(LivingBody b, StepFacts facts)
        {
            if (facts.Input.Balance.StanceLock && b.Ground) return;
            double focus = b.Grasp.Cursor.X;
            HandSlot front = b.Grasp.Hands.Front;
            HandSlot back = b.Grasp.Hands.Back;
            if (front != null && front.Mode == SlotMode.Reach) focus = TargetOf(front).X;
            else if (back != null && back.Mode == SlotMode.Reach) focus = TargetOf(back).X;
            if (facts.Input.MoveDir != 0 && Abs(focus - b.X) < 9.0) b.Face = facts.Input.MoveDir > 0 ? 1 : -1;
            else if (Abs(focus - b.X) >= 6.5) b.Face = focus >= b.X ? 1 : -1;
        }

        /// <summary>Đang cầm vật thì tay không bám địa hình nữa, và thôi bò sàn.</summary>
        static void LeaveFloor(LivingBody b)
        {
            Grasp g = b.Grasp;
            Limbs limbs = b.Limbs;
            bool any = g.Hands.Front != null || g.Hands.Back != null;
            foreach (Side side in Sides.All)
            {
                Grip grip = limbs.Arms[side].Grip;
                if (grip != null && (g[side] != null || any && (grip.Ny <= -0.35 || grip.ProneGrip))) limbs.Arms[side].Grip = null;
            }
            if (limbs.Climb != ClimbSurface.Floor || limbs.Arms.Front.Grip != null || limbs.Arms.Back.Grip != null) return;
            limbs.Climbing = limbs.ProneGripping = false;
            limbs.SwitchGrace = 0;
        }

        // ------------------------------------------------------------------------------------------------ sau khi tay đã tới nơi
        /// <summary>Tay chạm vật thì khép lại; vật đang cầm đi theo tay; sức nặng của nó dồn lên người.</summary>
        public void Carry(LivingBody b, double dt, StepFacts facts)
        {
            foreach (Side side in Sides.All)
                if (b.Grasp[side]?.Mode == SlotMode.Reach) TryClose(b, side, b.Grasp[side], dt);
            double kg = 0, sumX = 0, sumY = 0;
            Pair<double> drag = default;
            IHoldable done = null;
            foreach (Side side in Sides.All)
            {
                HandSlot s = b.Grasp[side];
                if (!Holding(s) || s.Obj == done) continue;
                done = s.Obj;
                if (s.Obj.Kind.Stuck(s.Obj))
                {
                    s.Obj.Kind.Tug(_w, b, s.Obj, facts.Input.MoveDir, dt);
                    continue;
                }
                if (!StillLifting(b, s.Obj))
                {
                    if (b.Grasp[side] != null) _w.Drag.Step(b, s.Obj, dt);
                    continue;
                }
                _w.Lift.Step(b, s.Obj, facts.Input.MoveDir, dt);
                HoldPhys ph = s.Obj.Kind.Phys(_w, s.Obj);
                Point centre = s.Obj.Kind.Centre(_w, s.Obj);
                kg += ph.MassKg;
                sumX += centre.X * ph.MassKg;
                sumY += centre.Y * ph.MassKg;
                Pair<HandHold> hands = s.Obj.Carry.Hands;
                double share = hands.Front != null && hands.Back != null ? 0.5 : 1;
                foreach (Side hand in Sides.All)
                    if (hands[hand] != null) drag[hand] += (ph.Inertia * 0.45 + ph.MassKg * 0.03) * share;
                _w.Lift.Strike(b, s.Obj, dt);
            }
            if (kg > 0) Load(b, kg, sumX / kg, sumY / kg, drag, dt);
            else Load(b, 0, b.Grasp.LoadX, b.Grasp.LoadY, drag, dt);
        }

        void TryClose(LivingBody b, Side side, HandSlot s, double dt)
        {
            s.T += dt;
            HandSlot other = b.Grasp[side.Other()];
            if (s.Obj != null && !s.Joined && Holding(other) && other.Obj == s.Obj)
            {
                if (s.Obj.Carry.Hands[side.Other()] != null && s.Obj.Kind.SecondGrip(_w, s.Obj, side) is LocalPoint beside)
                {
                    s.Lx = beside.Lx;
                    s.Ly = beside.Ly;
                }
                s.Joined = true;
            }
            Point target = TargetOf(s), palm = _w.Hands.Palm(b, side);
            if (Hypot(palm.X - target.X, palm.Y - target.Y) <= _w.Def.Grasp.AttachDistance)
            {
                b.Grasp.Hands[side] = null;
                IHoldable o = s.Obj ?? _w.Loose.Scoop(b, side, s);
                if (o == null) return;
                if (s.Obj == null) s.Lx = s.Ly = 0;
                Attach(b, side, o, s.Lx, s.Ly, s.Via);
            }
            else if (s.T > _w.Def.Grasp.ReachSeconds || s.Obj != null && !s.Obj.Kind.Alive(s.Obj))
            {
                b.Grasp.Hands[side] = null;
                b.Limbs.Arms[side].ReachDown = null;
            }
        }

        void Attach(LivingBody b, Side side, IHoldable o, double lx, double ly, GrabVia via)
        {
            Grasp g = b.Grasp;
            Carry carry = CarryOf(o);
            if (carry.Holder != null && carry.Holder != b) return;
            bool wasFree = carry.Holder == null;
            HoldMode before = carry.Mode;
            carry.Holder = o.HeldBy = b;
            carry.Hands[side] = new HandHold { Lx = lx, Ly = ly };
            o.Kind.HandOn(b, o, side);
            Judgement j = _w.Hands.Judge(b, o, side, carry.Hands.Front != null && carry.Hands.Back != null, lx, ly);
            if (!j.Ok)
            {
                carry.Hands[side] = null;
                o.Kind.HandOff(b, o, side);
                if (carry.Hands[side.Other()] == null) Free(o);
                return;
            }
            carry.Mode = j.Mode;
            carry.GripQ = j.GripQ;
            SlotMode mode = SlotOf(j.Mode);
            g.Hands[side] = new HandSlot { Mode = mode, Via = via, Obj = o, Lx = lx, Ly = ly };
            HandSlot other = g[side.Other()];
            if (Holding(other) && other.Obj == o) other.Mode = mode;
            if (wasFree || j.Mode == HoldMode.Lift && before != HoldMode.Lift) StartFresh(carry, j.Mode == HoldMode.Lift);
            if (wasFree) o.Kind.PickedUp(b, o);
            b.Limbs.Arms[side].Grip = null;
            b.Limbs.Arms[side].Reach = null;
            LeaveFloor(b);
        }

        static SlotMode SlotOf(HoldMode mode) => mode == HoldMode.Lift ? SlotMode.Lift : SlotMode.Drag;

        static void StartFresh(Carry c, bool lifted)
        {
            c.JustPicked = lifted;
            ForgetMotion(c);
            c.ThrownBy = null;
            c.ThrowIgnore = c.TwoHandGrace = c.StretchT = 0;
        }

        static void ForgetMotion(Carry c)
        {
            c.Kin.Clear();
            c.PrevPinX = c.PrevPinY = c.PrevShX = c.PrevShY = null;
            c.Windup = c.WindupPeak = c.WindupHold = 0;
        }

        static void Free(IHoldable o)
        {
            o.HeldBy = null;
            o.Carry.Holder = null;
            o.Carry.Mode = HoldMode.None;
        }

        /// <summary>Xét lại sức mỗi khung: mệt hay bị thương thì vật đang nhấc tuột xuống thành kéo lê. False = không còn nhấc.</summary>
        bool StillLifting(LivingBody b, IHoldable o)
        {
            Carry carry = o.Carry;
            if (carry.Mode != HoldMode.Lift) return false;
            HandHold front = carry.Hands.Front;
            HandHold hand = front ?? carry.Hands.Back;
            Judgement j = _w.Hands.Judge(b, o, front != null ? Side.Front : Side.Back, front != null && carry.Hands.Back != null, hand.Lx,
                hand.Ly);
            if (!j.Ok)
            {
                ReleaseObject(b, o, false);
                return false;
            }
            if (j.Mode == HoldMode.Lift || j.MassKg <= j.HoldKg * 1.12) return true;
            carry.Mode = j.Mode;
            foreach (Side side in Sides.All)
                if (b.Grasp[side]?.Obj == o) b.Grasp[side].Mode = SlotOf(j.Mode);
            return false;
        }

        // ------------------------------------------------------------------------------------------------ buông
        /// <summary>Buông tay này. Buông nốt tay cuối thì vật rơi, hoặc bay theo đà nếu <paramref name="throwIt"/>.</summary>
        public void Release(LivingBody b, Side side, bool throwIt)
        {
            HandSlot s = b.Grasp[side];
            if (s == null) return;
            b.Grasp.Hands[side] = null;
            if (!Holding(s)) return;
            IHoldable o = s.Obj;
            Carry carry = CarryOf(o);
            bool two = carry.Hands.Front != null && carry.Hands.Back != null;
            carry.Hands[side] = null;
            o.Kind.HandOff(b, o, side);
            if (two) KeepWithOne(b, side.Other(), o);
            else LetFly(b, side, o, throwIt);
        }

        /// <summary>Còn một tay: xét lại sức, nặng quá thì tụt xuống thành kéo lê.</summary>
        void KeepWithOne(LivingBody b, Side side, IHoldable o)
        {
            Carry carry = o.Carry;
            carry.TwoHandGrace = 0.14;
            HandHold hand = carry.Hands[side];
            Judgement j = _w.Hands.Judge(b, o, side, false, hand.Lx, hand.Ly);
            carry.Mode = j.Ok ? j.Mode : HoldMode.Drag;
            if (b.Grasp[side] != null) b.Grasp[side].Mode = SlotOf(carry.Mode);
        }

        void LetFly(LivingBody b, Side side, IHoldable o, bool throwIt)
        {
            Carry carry = o.Carry;
            HoldMode mode = carry.Mode;
            bool thrown = false;
            Free(o);
            if (o is LivingBody foe)
            {
                if (throwIt) _w.Drag.Fling(b, side, foe);
            }
            else if (mode == HoldMode.Lift && !o.Kind.Stuck(o))
            {
                if (throwIt) thrown = _w.Lift.Throw(b, side, o, carry.TwoHandGrace > 0);
                else o.Kind.SetMotion(o, b.Vx * 0.4, b.Vy * 0.4, 0);
            }
            o.Kind.Released(b, o, thrown);
            ForgetMotion(carry);
        }

        public void ReleaseObject(LivingBody b, IHoldable o, bool throwIt)
        {
            foreach (Side side in Sides.All)
                if (b.Grasp[side]?.Obj == o) Release(b, side, throwIt);
        }

        /// <summary>Không còn ai lái tay (hết chế độ điều khiển, bot): buông hết.</summary>
        public void LetGo(LivingBody b, double dt)
        {
            if (b.Grasp.Hands.Front == null && b.Grasp.Hands.Back == null) return;
            foreach (Side side in Sides.All) Release(b, side, false);
            Load(b, 0, b.Grasp.LoadX, b.Grasp.LoadY, default, dt);
        }

        /// <summary>Sức nặng đang nhấc dồn dần lên người (khoảng 0,2 giây) và làm nặng các khớp tay.</summary>
        static void Load(LivingBody b, double kg, double x, double y, Pair<double> drag, double dt)
        {
            Grasp g = b.Grasp;
            g.LoadKg += Clamp(kg - g.LoadKg, -dt * 90, dt * 60);
            g.LoadX = x;
            g.LoadY = y;
            if (g.LoadKg <= 0.05) g.LoadKg = g.LoadX = g.LoadY = 0;
            foreach (Side side in Sides.All)
            {
                Burden(b.Skeleton.Joints.Wrist[side], drag[side]);
                Burden(b.Skeleton.Joints.Elbow[side], drag[side] * 0.8);
                Burden(b.Skeleton.Joints.Shoulder[side], drag[side] * 0.6);
            }
        }

        static void Burden(Joint j, double inertia)
        {
            if (Abs(inertia - j.CarryInertia) < 1e-6) return;
            j.Inertia = Max(j.Def.BaseInertia * 0.2, j.Inertia - j.CarryInertia + inertia);
            j.CarryInertia = inertia;
        }
    }
}
