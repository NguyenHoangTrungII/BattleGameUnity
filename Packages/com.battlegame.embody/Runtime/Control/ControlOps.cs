using System;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Numerics;

namespace Battle.Embody
{
    /// <summary>
    /// Người chơi lái cơ thể: chia hai nút chuột giữa tay thật và phép (theo <see cref="HandArbiter"/>), rồi đổi phím thành ý
    /// định của bốn chi.
    /// </summary>
    sealed class ControlOps
    {
        const int Cyan = 0x9fe8ff, Red = 0xff6b6b;
        readonly EmbodyWorld _w;
        readonly ElementsWorld _e;
        readonly ActorWorld _a;
        readonly BodyWorld _b;
        readonly HandRules _r;

        public ControlOps(EmbodyWorld w)
        {
            _w = w;
            _e = w.Elements;
            _a = w.Actors;
            _b = w.Anatomy;
            _r = w.Def.Hands;
        }

        /// <summary>Nhân vật này đang được người chơi lái bằng cả bốn chi.</summary>
        public bool Drives(Entity e) => _w.Shares.Has(e) && _w.Shares.Get(e).On;

        static HandButton Button(Side hand) => hand == Side.Front ? HandButton.Primary : HandButton.Secondary;
        static string Name(Side hand) => hand == Side.Front ? "TAY TRƯỚC" : "TAY SAU";

        void Note(Entity e, string text, int color)
        {
            ref Body box = ref _a.Bodies.Get(e);
            _w.Host.Note(text, box.Cx, box.Y - 3, color);
        }

        // ---------------------------------------------------------------- mỗi khung, trước khi cơ thể bước
        /// <summary>Đọc ý điều khiển của khung này: đổi thế, lăn chuột, nhả và bấm từng tay.</summary>
        public void Read(Entity e, double dt)
        {
            bool able = _w.Embodied.Has(e) && _w.Embodied.Get(e).Body.Alive && _e.HandPool.Has(e) && _e.Inputs.Has(e);
            if (!_w.Shares.Has(e))
            {
                if (!able) return;
                _w.Shares.Add(e, new HandShare { Radius = _e.Inputs.Get(e).Radius });
            }
            ref HandShare s = ref _w.Shares.Get(e);
            if (s.On && !able) Stop(e, ref s);
            if (!able) return;
            if (!s.On) Start(ref s);

            BodyControls c = _w.Controls.Get(e);
            LivingBody b = _w.Embodied.Get(e).Body;
            ref PlayerInput pointer = ref _e.Inputs.Get(e);
            if (c.AimInside)
            {
                pointer.PointerX = DMath.Floor(c.AimX);
                pointer.PointerY = DMath.Floor(c.AimY);
            }
            if ((c.Pressed & BodyKey.Mode) != 0)
            {
                s.Mode = HandArbiter.Next(s.Mode);
                Note(e, "THẾ: " + ModeName(s.Mode), Cyan);
            }
            if (c.Wheel != 0) Turn(b, ref s, c.Wheel);
            pointer.Radius = s.Radius;

            foreach (Side side in Sides.All)                            // nhả trước, bấm sau: bấm–nhả–bấm trong một khung có cả hai
                if ((c.Released & BodyControls.KeyOf(side)) != 0 || !c.Is(BodyControls.KeyOf(side))) Release(e, ref s, side);
            foreach (Side side in Sides.All)
                if ((c.Pressed & BodyControls.KeyOf(side)) != 0) Press(e, b, ref s, side, c);
            foreach (Side side in Sides.All)
            {
                HandState h = s.Hands[side];
                if (h.Claim.Owner == HandOwner.Kit && !_b.ArmUsable(b, side))    // tay hỏng giữa lúc niệm: phép của tay đó tắt
                {
                    _e.Hands.Release(e, Button(side));
                    h.Claim = new HandClaim(HandOwner.Nobody, HandReason.Arm);
                    Note(e, Name(side) + " HỎNG, PHÉP TẮT", Red);
                }
                if (h.CastLeft > 0) h.CastLeft = DMath.Max(0, h.CastLeft - dt);
                s.Hands[side] = h;
            }
            Pose(e, s);
            foreach (Side side in Sides.All)
            {
                bool free = s.Hands[side].Claim.Owner == HandOwner.Free;
                HandView v = free ? Look(e, b, side, s.Mode, c) : default;
                s.Preview[side] = free ? HandArbiter.Decide(s.Mode, v) : default;
                if (side == Side.Front) s.FrontView = v;
            }
        }

        static void Start(ref HandShare s)
        {
            s.On = true;
            s.Hands = default;
            s.HeldCursor = s.LastCursor = null;
        }

        /// <summary>Thôi điều khiển (thân đã chết hoặc vừa bị tháo): nhả mọi nút kit đang giữ, hạ tay xuống.</summary>
        public void Stop(Entity e, ref HandShare s)
        {
            foreach (Side side in Sides.All) Release(e, ref s, side);
            s.On = false;
            s.Hands = default;
            s.Preview = default;
            if (_w.Embodied.Has(e)) _w.Embodied.Get(e).Casting = default;
        }

        public static string ModeName(HandMode m) => m == HandMode.Auto ? "TỰ ĐỘNG" : m == HandMode.Body ? "LUÔN TAY THẬT" : "LUÔN PHÉP";

        /// <summary>Lăn chuột: đang cầm vật thì xoay cổ tay, tay rảnh thì đổi cỡ vùng tay của kit.</summary>
        void Turn(LivingBody b, ref HandShare s, int notches)
        {
            if (!Holds(b, Side.Front) && !Holds(b, Side.Back))
            {
                s.Radius = DMath.Clamp(DMath.Round(s.Radius + notches), _r.MinRadius, _r.MaxRadius);
                return;
            }
            foreach (Side side in Sides.All)
                if (b.Grasp[side]?.Obj?.Carry?.Hands[side] is HandHold h)
                    h.WristOffset = DMath.WrapAngle(h.WristOffset - notches * _r.WristStep);
        }

        static bool Holds(LivingBody b, Side side) => b.Grasp[side]?.Obj != null && b.Grasp[side].Mode != SlotMode.Reach;

        void Press(Entity e, LivingBody b, ref HandShare s, Side side, in BodyControls c)
        {
            Release(e, ref s, side);
            HandClaim claim = HandArbiter.Decide(s.Mode, Look(e, b, side, s.Mode, c));
            s.Hands[side] = new HandState { Claim = claim, CastLeft = claim.Owner == HandOwner.Kit ? _r.CastSeconds : 0 };
            s.Presses++;
            if (claim.Owner == HandOwner.Kit) _e.Hands.Press(e, Button(side));
            else if (claim.Reason == HandReason.Arm) Note(e, Name(side) + " HỎNG, KHÔNG NIỆM ĐƯỢC", Red);
        }

        void Release(Entity e, ref HandShare s, Side side)
        {
            HandState h = s.Hands[side];
            if (h.Claim.Owner == HandOwner.Kit) _e.Hands.Release(e, Button(side));
            h.Claim = default;
            s.Hands[side] = h;
        }

        /// <summary>Tay nào kit đang giữ nút (hoặc vừa bấm một phép một lần) thì giơ về phía vùng tay.</summary>
        void Pose(Entity e, in HandShare s)
        {
            ref Hand hand = ref _e.HandPool.Get(e);
            ref Embodied m = ref _w.Embodied.Get(e);
            foreach (Side side in Sides.All)
            {
                HandState h = s.Hands[side];
                bool casting = h.Claim.Owner == HandOwner.Kit && ((side == Side.Front ? hand.Primary : hand.Secondary) || h.CastLeft > 0);
                m.Casting[side] = casting ? new Point(hand.Cx, hand.Cy) : (Point?)null;
            }
        }

        // ---------------------------------------------------------------- quanh bàn tay có gì
        HandView Look(Entity e, LivingBody b, Side side, HandMode mode, in BodyControls c)
        {
            var v = new HandView { CanAct = _a.Motors.Get(e).Stun <= 0, ArmOk = _b.ArmUsable(b, side), Holding = Holds(b, side) };
            if (mode != HandMode.Auto || v.Holding || !c.AimInside) return v;
            double x = c.AimX, y = c.AimY;
            // cơ thể còn nhận cả vật sát lòng bàn tay; ở đây chỉ tính vật ngay dưới con trỏ, bấm chỗ khác vẫn là phép
            if (_b.NearestObject(b, side, x, y) is Candidate near
                && near.Obj.Kind.Distance(near.Obj, x, y, new Point(near.Wx, near.Wy)) <= _r.ObjectPad)
            {
                v.Object = near;
                return v;
            }
            v.Enemy = EnemyUnder(e, b, side, x, y);
            if (v.Enemy.IsNone) FindGrip(b, side, x, y, c.Is(BodyKey.Down), ref v);
            return v;
        }

        /// <summary>Đối thủ dưới con trỏ, và chỗ gần vai nhất của người đó nằm trong tầm với của tay.</summary>
        Entity EnemyUnder(Entity e, LivingBody b, Side side, double x, double y)
        {
            Joint shoulder = b.Skeleton.Joints.Shoulder[side];
            double pad = _r.EnemyPad;
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity foe = _a.Characters[n];
                if (!_a.IsEnemy(e, foe)) continue;
                ref Body o = ref _a.Bodies.Get(foe);
                if (x < o.X - pad || x > o.X + o.W + pad || y < o.Y - pad || y > o.Y + o.H + pad) continue;
                if (_b.CanReach(b, side, DMath.Clamp(shoulder.Wx, o.X, o.X + o.W), DMath.Clamp(shoulder.Wy, o.Y, o.Y + o.H), _r.ReachPad))
                    return foe;
            }
            return Entity.None;
        }

        static bool Hanging(Limbs l) => l.Climbing || l.DynoTimer > 0 || l.Mantle != null || l.SwitchGrace > 0 || l.SlowClimbTimer > 0
            || l.Arms.Front.Grip != null || l.Arms.Front.Reach != null || l.Arms.Back.Grip != null || l.Arms.Back.Reach != null;

        /// <summary>
        /// Tay với tới một mặt rắn để BÁM không. Đang nằm: mọi chỗ quanh người (bám nền để bò, chống tay đứng dậy). Đang leo: mọi chỗ trong
        /// tầm tay (tiếp tay). Còn lại con trỏ phải ở ngay một mặt rắn: bay thì mặt nào cũng chụp, đứng thì chỉ tường, trần và gờ cao
        /// hơn gối; nền sát chân chỉ tính khi giữ S để bò. Bấm sâu vào trong khối đá vẫn là phép.
        /// </summary>
        void FindGrip(LivingBody b, Side side, double x, double y, bool crouch, ref HandView v)
        {
            Joint shoulder = b.Skeleton.Joints.Shoulder[side];
            Joint elbow = b.Skeleton.Joints.Elbow[side];
            double reach = shoulder.Len + (elbow.Health != JointHealth.Severed ? elbow.Len : 2.35) + 0.9;
            double d = DMath.Hypot(x - shoulder.Wx, y - shoulder.Wy);
            v.GripAt = new Point(x, y);
            if (b.Down)
            {
                if (d <= reach + _r.DownRange) v.Grip = HandReason.Crawl;
                return;
            }
            if (Hanging(b.Limbs))
            {
                if (d <= reach + _r.ClimbRange) v.Grip = HandReason.Climb;
                return;
            }
            if (!(_b.SurfaceNear(x, y) is Surface s) || !_b.CanReach(b, side, s.X, s.Y, _r.GripPad)) return;
            v.GripAt = new Point(s.X, s.Y);
            bool high = s.Y < b.Y + _r.LedgeY;
            if (!b.Ground || high && (Math.Abs(s.Nx) > 0.35 || s.Ny > 0.25 || s.Ny < -0.5)) v.Grip = HandReason.Climb;
            else if (_r.CrouchCrawl && crouch) v.Grip = HandReason.Crawl;
        }

        // ---------------------------------------------------------------- ý định cho cơ thể
        public BodyInput InputOf(Entity e, LivingBody b, in MoveIntent intent, bool canAct)
        {
            BodyControls c = _w.Controls.Get(e);
            ref HandShare s = ref _w.Shares.Get(e);
            bool down = b.Down;
            bool shaky = b.Locomotion.Footing == Footing.Stumble || down;
            bool up = intent.Jump || intent.Up;
            bool low = c.Is(BodyKey.Down);
            int dir = canAct ? (intent.Right ? 1 : 0) - (intent.Left ? 1 : 0) : 0;
            bool crouch = canAct && !down && low;
            Point cursor = Cursor(b, ref s, c);
            return new BodyInput
            {
                MoveDir = dir,
                Jump = canAct && !down && up && !shaky,
                Sprint = canAct && c.Sprint && dir != 0 && !shaky && !crouch,
                Assist = shaky ? .62 : .88,
                RiseAlone = !_w.JsParity,
                Balance = new BalanceInput
                {
                    LeanX = shaky ? Lean(b, dir) : 0,
                    Pitch = low ? -1 : 0,
                    Brace = low && dir == 0,
                    StanceLock = crouch,
                    StepTrigger = canAct && up && shaky && !down,
                    Manual = true,
                    RiseHold = down && canAct && !low && (_r.AutoGetup || up),
                    StayLow = down && low,
                    RollDir = down && (!up || _w.JsParity) ? dir : 0    // đang giữ W để đứng dậy thì A/D không lăn đi nữa
                },
                Limbs = new LimbInput
                {
                    Enabled = true,
                    CursorX = cursor.X,
                    CursorY = cursor.Y,
                    HoverAim = _r.HoverAim && c.AimInside,
                    FrontArm = s.Hands.Front.Claim.Owner == HandOwner.Body && c.Is(BodyKey.FrontHand),
                    BackArm = s.Hands.Back.Claim.Owner == HandOwner.Body && c.Is(BodyKey.BackHand),
                    FrontKick = canAct && c.Is(BodyKey.FrontKick),
                    BackKick = canAct && c.Is(BodyKey.BackKick),
                    FrontFootAim = c.Is(BodyKey.FrontFoot),
                    BackFootAim = c.Is(BodyKey.BackFoot),
                    Stomp = canAct && low,
                    Grab = c.Is(BodyKey.Grab),
                    Lock = c.Is(BodyKey.Lock)
                }
            };
        }

        /// <summary>
        /// Loạng choạng thì A/D là nghiêng người ngược phía đang đổ để gượng lại. Bản JS nghiêng theo phím dù đã hết đổ, nên ai cứ
        /// giữ phím đi tới thì đứng lảo đảo tại chỗ mãi.
        /// </summary>
        int Lean(LivingBody b, int dir)
        {
            if (_w.JsParity) return dir;
            double off = b.Locomotion.ComErr;
            double shoved = b.Vx - b.Locomotion.ExpectedVx;
            double fall = Math.Abs(off) > .8 ? off : Math.Abs(shoved) > 12 ? shoved : 0;
            return dir * fall < 0 ? dir : 0;
        }

        /// <summary>
        /// Khi một tay đang BÁM, cơ thể coi mỗi lần rê chuột là một nhịp kéo người. Con trỏ ở gần thì leo, bò bình thường; con
        /// trỏ ra xa (đang ngắm phép) hay đang giữ nút phép thì cơ thể thấy con trỏ đứng yên ở chỗ cuối. Quay lại gần thì lấy chỗ
        /// đó làm gốc mới, tay không bị giật.
        /// </summary>
        Point Cursor(LivingBody b, ref HandShare s, in BodyControls c)
        {
            var real = new Point(c.AimInside ? c.AimX : b.X + b.Face * 9, c.AimInside ? c.AimY : b.Y + 7);
            LimbTrack front = b.Limbs.Arms.Front;
            LimbTrack back = b.Limbs.Arms.Back;
            if (front.Grip != null || back.Grip != null)
            {
                bool casting = s.Hands.Front.Claim.Owner == HandOwner.Kit && c.Is(BodyKey.FrontHand)
                    || s.Hands.Back.Claim.Owner == HandOwner.Kit && c.Is(BodyKey.BackHand);
                if (casting || (front.Grip == null || Beyond(b, Side.Front, real)) && (back.Grip == null || Beyond(b, Side.Back, real)))
                {
                    s.HeldCursor = s.LastCursor = s.HeldCursor ?? s.LastCursor ?? real;
                    return s.HeldCursor.Value;
                }
            }
            if (s.HeldCursor != null)
            {
                Rebase(front.Grip, real);
                Rebase(back.Grip, real);
            }
            s.HeldCursor = null;
            s.LastCursor = real;
            return real;
        }

        static void Rebase(Grip g, Point at)
        {
            if (g == null) return;
            g.LastCurX = at.X;
            g.LastCurY = at.Y;
        }

        bool Beyond(LivingBody b, Side side, Point at)
        {
            Joint shoulder = b.Skeleton.Joints.Shoulder[side];
            return DMath.Hypot(at.X - shoulder.Wx, at.Y - shoulder.Wy) > _b.ArmLength(b, side) + 0.9 + _r.ClimbRange;
        }
    }
}
