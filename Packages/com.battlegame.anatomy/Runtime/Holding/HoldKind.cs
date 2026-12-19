using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Vật đang ở đâu, nghiêng bao nhiêu, bay thế nào.</summary>
    public struct Placement { public double X, Y, Ang, Vx, Vy, Vang; }

    /// <summary>
    /// Một loại vật cầm được: tìm chỗ nắm, nặng bao nhiêu, đặt vào tay ra sao. Thêm loại vật mới (vũ khí, thùng…) = thêm một lớp con rồi
    /// cho vào <see cref="BodyWorld.Holdables"/>; phần nắm, nhấc, kéo lê và ném dùng chung.
    /// </summary>
    public abstract class HoldKind
    {
        /// <summary>Hai vật gần tay như nhau thì loại có số nhỏ được chọn trước.</summary>
        public abstract int Priority { get; }
        /// <summary>Số hiệu của loại này trong bản chụp, không loại nào trùng loại nào.</summary>
        public virtual int Code => Priority;
        /// <summary>Chỉ nắm được bằng phím nắm, để bấm đấm không thành túm.</summary>
        public virtual bool NeedsGrabKey => false;
        public virtual bool CanLift => true;
        public virtual double SlideFriction => 0.7;
        /// <summary>Con trỏ cách vật tối đa chừng này ô thì bấm vẫn nắm trúng.</summary>
        public virtual double GripRadius => 4.2;
        /// <summary>Cầm hai tay thì đưa vật ra bao nhiêu phần quãng đường từ vai tới con trỏ.</summary>
        public virtual double Extend => 0.72;

        public abstract int Count(BodyWorld w);
        public abstract IHoldable At(BodyWorld w, int index);
        /// <summary>Số thứ tự để ghi vào bản chụp: khi nạp lại, <see cref="At"/> với số này phải ra đúng vật đó.</summary>
        public abstract int IndexOf(BodyWorld w, IHoldable o);
        public abstract bool Alive(IHoldable o);
        public abstract HoldPhys Phys(BodyWorld w, IHoldable o);
        public abstract Placement Where(IHoldable o);
        public abstract Point ToWorld(IHoldable o, double lx, double ly);
        /// <summary>Đặt vật sao cho điểm <paramref name="grip"/> của nó nằm đúng ở <paramref name="at"/>, nghiêng một góc.</summary>
        public abstract void Pin(IHoldable o, LocalPoint grip, Point at, double angle);
        /// <summary>Chỗ nắm được gần (x, y) nhất trong bán kính này.</summary>
        public abstract LocalPoint? FindGrip(IHoldable o, double x, double y, double radius);
        /// <summary>Lòng bàn tay bám chỗ đó chắc tới đâu, 0..1. null = quá nóng.</summary>
        public abstract double? GripAt(BodyWorld w, IHoldable o, double lx, double ly);
        public abstract void SetMotion(IHoldable o, double vx, double vy, double vang);
        public abstract void MoveTo(IHoldable o, double x, double y);
        /// <summary>Đáy của vật thấp hơn điểm đặt bao nhiêu, và nửa bề ngang.</summary>
        public abstract double Bottom(BodyWorld w, IHoldable o);
        public abstract double HalfWidth(IHoldable o);
        /// <summary>Tay thứ hai nắm vào đâu khi tay kia đã cầm. null = ngay chỗ đang chạm.</summary>
        public virtual LocalPoint? SecondGrip(BodyWorld w, IHoldable o, Side side) => null;
        /// <summary>Một ô thế giới bằng bao nhiêu đơn vị trong toạ độ riêng của vật.</summary>
        public virtual double Dens(IHoldable o) => 1;
        /// <summary>Hai bàn tay cách nhau bao nhiêu khi cùng cầm.</summary>
        public virtual double HandSpan(BodyWorld w, IHoldable o) => Phys(w, o).Span;
        /// <summary>Con trỏ cách vật bao xa. Vật dài thì nên tính tới phần gần nhất của nó chứ không phải tới chỗ nắm.</summary>
        public virtual double Distance(IHoldable o, double x, double y, Point grip) => Hypot(grip.X - x, grip.Y - y);
        public abstract string NameOf(BodyWorld w, IHoldable o);

        // ---- những lúc module của vật cần biết; mặc định không làm gì
        /// <summary>Vật đang kẹt cứng trong thế giới (cắm vào tường): tay ở nguyên chỗ nắm và giật nó ra bằng <see cref="Tug"/>.</summary>
        public virtual bool Stuck(IHoldable o) => false;
        public virtual void Tug(BodyWorld w, LivingBody b, IHoldable o, int moveDir, double dt) { }
        /// <summary>Một bàn tay vừa đặt lên vật · vừa rời ra.</summary>
        public virtual void HandOn(LivingBody b, IHoldable o, Side side) { }
        public virtual void HandOff(LivingBody b, IHoldable o, Side side) { }
        /// <summary>Vật chưa ai cầm vừa được cầm lên · không còn tay nào giữ nữa (thrown = ném hẳn, không phải đánh rơi).</summary>
        public virtual void PickedUp(LivingBody b, IHoldable o) { }
        public virtual void Released(LivingBody b, IHoldable o, bool thrown) { }
        /// <summary>Vật vừa theo tay sang chỗ mới, điểm <paramref name="grip"/> nằm ở <paramref name="at"/>.</summary>
        public virtual void Pinned(BodyWorld w, LivingBody b, IHoldable o, LocalPoint grip, Point at) { }
        /// <summary>Tự lo việc đánh trúng người khi đang cầm. False = đập như mọi vật khác.</summary>
        public virtual bool Swing(BodyWorld w, LivingBody b, IHoldable o, double dt) => false;

        public Point Centre(BodyWorld w, IHoldable o)
        {
            HoldPhys ph = Phys(w, o);
            return ToWorld(o, ph.ComLx, ph.ComLy);
        }
    }

    /// <summary>Đối thủ bị túm. Không bao giờ nhấc được người, chỉ kéo bằng sức có giới hạn.</summary>
    sealed class BodyKind : HoldKind
    {
        public static readonly BodyKind Instance = new BodyKind();
        BodyKind() { }

        public override int Priority => 3;
        public override bool NeedsGrabKey => true;
        public override bool CanLift => false;

        public override int Count(BodyWorld w) => w.Bodies.Count;
        public override IHoldable At(BodyWorld w, int index) => w.Bodies[index];
        public override int IndexOf(BodyWorld w, IHoldable o) => w.Bodies.IndexOf((LivingBody)o);
        public override bool Alive(IHoldable o) => ((LivingBody)o).Alive;

        public override HoldPhys Phys(BodyWorld w, IHoldable o)
            => new HoldPhys { MassKg = ((LivingBody)o).Locomotion.MassKg, Inertia = 3, ComLy = 9, Span = 2.4, Radius = 6 };

        public override Placement Where(IHoldable o)
        {
            var b = (LivingBody)o;
            return new Placement { X = b.X, Y = b.Y, Vx = b.Vx, Vy = b.Vy };
        }

        public override Point ToWorld(IHoldable o, double lx, double ly) => new Point(((LivingBody)o).X + lx, ((LivingBody)o).Y + ly);
        public override void Pin(IHoldable o, LocalPoint grip, Point at, double angle) { }

        public override LocalPoint? FindGrip(IHoldable o, double x, double y, double radius)
        {
            var b = (LivingBody)o;
            LocalPoint? best = null;
            double nearest = radius + 1.2;
            foreach (BodyPart p in b.Parts.Order)
            {
                double d = Hypot(p.Wx - x, p.Wy - y);
                if (p.LiveCount == 0 || d >= nearest) continue;
                nearest = d;
                best = new LocalPoint(p.Wx - b.X, p.Wy - b.Y);
            }
            return best;
        }

        public override double? GripAt(BodyWorld w, IHoldable o, double lx, double ly) => 0.7;

        public override void SetMotion(IHoldable o, double vx, double vy, double vang)
        {
            ((LivingBody)o).Vx = vx;
            ((LivingBody)o).Vy = vy;
        }

        public override void MoveTo(IHoldable o, double x, double y) { }
        public override double Bottom(BodyWorld w, IHoldable o) => LivingBody.StandHeight;
        public override double HalfWidth(IHoldable o) => LivingBody.StandWidth / 2;
        public override string NameOf(BodyWorld w, IHoldable o) => "Đối thủ";
    }

    /// <summary>Nắm đất, sỏi, bùn đã bốc khỏi địa hình.</summary>
    sealed class ClumpKind : HoldKind
    {
        public static readonly ClumpKind Instance = new ClumpKind();
        ClumpKind() { }

        public override int Priority => 0;
        public override int Count(BodyWorld w) => w.Clumps.Count;
        public override IHoldable At(BodyWorld w, int index) => w.Clumps[index];
        public override int IndexOf(BodyWorld w, IHoldable o) => w.Clumps.FindAll(x => !x.Dead).IndexOf((Clump)o);
        public override bool Alive(IHoldable o) => !((Clump)o).Dead;

        public override HoldPhys Phys(BodyWorld w, IHoldable o)
        {
            var c = (Clump)o;
            return new HoldPhys
            {
                MassKg = c.MassKg,
                Inertia = Clamp(c.MassKg * c.Radius * c.Radius * 0.02, 0.02, 1.0),
                Span = 1.4,
                Radius = c.Radius
            };
        }

        public override Placement Where(IHoldable o)
        {
            var c = (Clump)o;
            return new Placement { X = c.Wx, Y = c.Wy, Ang = c.Ang, Vx = c.Vx, Vy = c.Vy, Vang = c.Vang };
        }

        public override Point ToWorld(IHoldable o, double lx, double ly) => new Point(((Clump)o).Wx + lx, ((Clump)o).Wy + ly);

        public override void Pin(IHoldable o, LocalPoint grip, Point at, double angle)
        {
            var c = (Clump)o;
            c.Ang = WrapAngle(angle);
            c.Wx = at.X - grip.Lx;
            c.Wy = at.Y - grip.Ly;
        }

        public override LocalPoint? FindGrip(IHoldable o, double x, double y, double radius)
        {
            var c = (Clump)o;
            return Hypot(x - c.Wx, y - c.Wy) <= c.Radius + radius ? new LocalPoint(0, 0) : (LocalPoint?)null;
        }

        public override double? GripAt(BodyWorld w, IHoldable o, double lx, double ly) => Max(0.3, w.Def.Ground[((Clump)o).Mat].ClumpGrip);

        public override void SetMotion(IHoldable o, double vx, double vy, double vang)
        {
            var c = (Clump)o;
            c.Vx = vx;
            c.Vy = vy;
            c.Vang = vang;
        }

        public override void MoveTo(IHoldable o, double x, double y)
        {
            ((Clump)o).Wx = x;
            ((Clump)o).Wy = y;
        }

        public override double Bottom(BodyWorld w, IHoldable o) => ((Clump)o).Radius;
        public override double HalfWidth(IHoldable o) => ((Clump)o).Radius * 0.8;
        public override string NameOf(BodyWorld w, IHoldable o) => "Nắm " + w.Def.Ground[((Clump)o).Mat].ClumpName.ToLowerInvariant();
    }
}
