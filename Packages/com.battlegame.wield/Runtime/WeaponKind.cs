using Battle.Anatomy;
using Battle.Ecs;
using Battle.Modules;
using Battle.Numerics;
using Battle.Weapons;

namespace Battle.Wield
{
    /// <summary>Một vũ khí dưới mắt bàn tay.</summary>
    sealed class HeldWeapon : IHoldable
    {
        public readonly Weapon Weapon;

        public HeldWeapon(Weapon w, HoldKind kind)
        {
            Weapon = w;
            Kind = kind;
        }

        public HoldKind Kind { get; }
        public Carry Carry { get; set; }
        public LivingBody HeldBy { get; set; }
    }

    /// <summary>
    /// Cách bàn tay cầm vũ khí: chạm bất kỳ đâu trên nó thì tay khép vào CHUÔI, tay kia nắm chỗ thứ hai nếu có; vung thì lưỡi đánh, nhả thì
    /// ném theo kiểu bay riêng; đang cắm trong tường thì phải giật ra.
    /// </summary>
    sealed class WeaponKind : HoldKind
    {
        const int GripRoles = 1 << (int)Role.Handle | 1 << (int)Role.Shaft;
        readonly WieldWorld _w;
        public WeaponKind(WieldWorld w) { _w = w; }

        static Weapon Of(IHoldable o) => ((HeldWeapon)o).Weapon;
        static LocalPoint Local(CellPoint p) => new LocalPoint(p.Lx, p.Ly);

        public override int Priority => 0;
        public override int Code => 4;
        public override double SlideFriction => .6;
        public override double GripRadius => 5.4;
        public override double Extend => .62;
        public override int Count(BodyWorld w) => _w.Weapons.All.Count;
        public override IHoldable At(BodyWorld w, int index) => _w.Of(_w.Weapons.All[index]);
        public override int IndexOf(BodyWorld w, IHoldable o) => _w.Weapons.All.IndexOf(Of(o));
        public override bool Alive(IHoldable o) => !Of(o).Dead && Of(o).Live >= 2;

        public override HoldPhys Phys(BodyWorld w, IHoldable o)
        {
            Weapon k = Of(o);
            return new HoldPhys
            {
                MassKg = k.MassKg,
                Inertia = DMath.Clamp(k.Inertia * .012, .05, 1.4),
                ComLx = k.Com.Lx,
                ComLy = k.Com.Ly,
                Span = 1.3,
                Radius = DMath.Clamp(k.Radius, 1.5, 9)
            };
        }

        public override Placement Where(IHoldable o)
        {
            Weapon k = Of(o);
            return new Placement { X = k.X, Y = k.Y, Ang = k.Ang, Vx = k.Vx, Vy = k.Vy, Vang = k.Vang };
        }

        public override Point ToWorld(IHoldable o, double lx, double ly)
        {
            Of(o).ToWorld(lx, ly, out double x, out double y);
            return new Point(x, y);
        }

        public override void Pin(IHoldable o, LocalPoint grip, Point at, double angle) => Of(o).Pin(grip.Lx, grip.Ly, at.X, at.Y, angle);

        public override void SetMotion(IHoldable o, double vx, double vy, double vang)
        {
            Weapon k = Of(o);
            k.Vx = vx;
            k.Vy = vy;
            k.Vang = vang;
        }

        public override void MoveTo(IHoldable o, double x, double y)
        {
            Of(o).X = x;
            Of(o).Y = y;
        }

        public override double Dens(IHoldable o) => Of(o).Dens;
        public override double Bottom(BodyWorld w, IHoldable o) => Of(o).Radius * .6;
        public override double HalfWidth(IHoldable o) => Of(o).W * .5;
        public override string NameOf(BodyWorld w, IHoldable o) => Of(o).Name;

        // ---------------------------------------------------------------- nắm vào đâu
        public override double Distance(IHoldable o, double x, double y, Point grip) => WeaponWorld.Distance(Of(o), x, y);

        public override LocalPoint? FindGrip(IHoldable o, double x, double y, double radius)
        {
            Weapon k = Of(o);
            if (WeaponWorld.Distance(k, x, y) > radius) return null;
            CellPoint at = k.ToLocal(x, y);
            if (k.Plan.GripAnywhere && WeaponWorld.Nearest(k, at, GripRoles) is CellPoint shaft
                && DMath.Hypot(shaft.Lx - at.Lx, shaft.Ly - at.Ly) / k.Dens < 1.2)
                return Local(shaft);
            return FrontGrip(k);
        }

        static bool Holds(Weapon k, CellPoint p) => k.Mat[DMath.Floor(p.Ly) * k.W + DMath.Floor(p.Lx)] != 0;

        static LocalPoint? FrontGrip(Weapon k)
        {
            if (Holds(k, k.Front)) return Local(k.Front);
            return (WeaponWorld.Nearest(k, k.Front, GripRoles) ?? WeaponWorld.Nearest(k, k.Front, 0)) is CellPoint p
                ? Local(p)
                : (LocalPoint?)null;
        }

        public override LocalPoint? SecondGrip(BodyWorld w, IHoldable o, Side side)
        {
            Weapon k = Of(o);
            if (side == Side.Front || !(k.Back is CellPoint back)) return FrontGrip(k);
            if (Holds(k, back)) return Local(back);
            return WeaponWorld.Nearest(k, back, GripRoles) is CellPoint p ? Local(p) : (LocalPoint?)null;
        }

        /// <summary>Chuôi gỗ bám tay, chuôi sắt trơn hơn.</summary>
        public override double? GripAt(BodyWorld w, IHoldable o, double lx, double ly)
        {
            Weapon k = Of(o);
            int i = DMath.Clamp(DMath.Floor(ly), 0, k.H - 1) * k.W + DMath.Clamp(DMath.Floor(lx), 0, k.W - 1);
            return k.Mat[i] == 0 ? .6 : _w.Weapons.Catalog.Materials[k.Mat[i]].Grip;
        }

        public override double HandSpan(BodyWorld w, IHoldable o)
        {
            Pair<HandHold> h = o.Carry.Hands;
            return DMath.Hypot(h.Front.Lx - h.Back.Lx, h.Front.Ly - h.Back.Ly) / Of(o).Dens;
        }

        // ---------------------------------------------------------------- cầm, vung, buông
        static Wielder Grip(LivingBody b, IHoldable o) => new Wielder
        {
            Muscle = b.Locomotion.MusclePower,
            TwoHands = o.Carry.Hands.Front != null && o.Carry.Hands.Back != null
        };

        public override void HandOn(LivingBody b, IHoldable o, Side side) => _w.Weapons.Touch(Of(o), _w.Bodies.OwnerOf(b), b.Face);

        public override void HandOff(LivingBody b, IHoldable o, Side side)
        {
            if (o.Carry.Hands.Front == null && o.Carry.Hands.Back == null) Of(o).Holder = Entity.None;
        }

        public override void PickedUp(LivingBody b, IHoldable o) => _w.Weapons.Take(Of(o));

        public override void Released(LivingBody b, IHoldable o, bool thrown)
        {
            Entity by = _w.Bodies.OwnerOf(b);
            _w.Weapons.Release(Of(o), by, thrown);
            if (!_w.JsParity) Of(o).Thrower = by;    // buông tay thôi thì nó cũng không rơi trúng chính mình (bản JS: có)
        }

        public override void Pinned(BodyWorld w, LivingBody b, IHoldable o, LocalPoint grip, Point at)
        {
            Weapon k = Of(o);
            int flip = b.Face < 0 ? -1 : 1;
            if (k.Flip != flip)                                         // quay mặt: lật vũ khí quanh hàng chuôi
            {
                k.Flip = flip;
                k.Pin(grip.Lx, grip.Ly, at.X, at.Y, k.Ang);
                _w.Weapons.Restart(k);
            }
            _w.Weapons.HeldPin(k, Grip(b, o), Engine.TickSeconds);
        }

        public override bool Swing(BodyWorld w, LivingBody b, IHoldable o, double dt)
        {
            _w.Weapons.HeldStep(Of(o), Grip(b, o), dt);
            return true;
        }

        // ---------------------------------------------------------------- rút ra khỏi tường
        public override bool Stuck(IHoldable o) => Of(o).Lodged != null;

        /// <summary>
        /// Mỗi tay kéo về phía con trỏ bằng sức có giới hạn; đứng trên đất mà bước lùi thì cả thân góp sức. Đi ra quá tầm tay thì
        /// tuột (bản JS cứ giữ mãi, dù người đã cách vũ khí cả chục ô).
        /// </summary>
        public override void Tug(BodyWorld w, LivingBody b, IHoldable o, int moveDir, double dt)
        {
            if (!_w.JsParity && w.SlipOff(b, o, dt)) return;
            Weapon k = Of(o);
            double muscle = b.Locomotion.MusclePower, fx = 0, fy = 0;
            foreach (Side side in Sides.All)
            {
                HandHold h = o.Carry.Hands[side];
                if (h == null) continue;
                k.ToWorld(h.Lx, h.Ly, out double x, out double y);
                double most = 165 * muscle * w.ArmSupport(b, side);
                double dx = (b.Grasp.Cursor.X - x) * 42;
                double dy = (b.Grasp.Cursor.Y - y) * 42;
                double size = DMath.Or(DMath.Hypot(dx, dy), 1);
                if (size > most)
                {
                    dx *= most / size;
                    dy *= most / size;
                }
                fx += dx;
                fy += dy;
            }
            if (b.Ground && moveDir != 0) fx += moveDir * 110 * muscle;
            _w.Weapons.Pull(k, fx, fy, dt);
        }
    }
}
