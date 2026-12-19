using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Một vật nắm được ngay lúc này, và chỗ nắm trên nó.</summary>
    public struct Candidate
    {
        public IHoldable Obj;
        /// <summary>Chỗ nắm trong toạ độ của vật và trong thế giới.</summary>
        public double Lx, Ly, Wx, Wy;
    }

    /// <summary>Cầm thử vật này bằng ngần ấy tay thì được tới đâu.</summary>
    struct Judgement
    {
        public bool Ok;
        public HoldMode Mode;
        public double MassKg, HoldKg, GripQ;
    }

    /// <summary>Bàn tay làm được gì: ở đâu, còn dùng được không, với tới đâu, nhấc nổi bao nhiêu, vật nào gần nhất.</summary>
    sealed class HandOps
    {
        readonly BodyWorld _w;
        public HandOps(BodyWorld w) { _w = w; }

        /// <summary>Giữa lòng bàn tay, đúng theo điểm ảnh bàn tay đang vẽ. Mất bàn tay thì là đầu cẳng tay.</summary>
        public Point Palm(LivingBody b, Side side)
        {
            BodyPart hand = b.Parts.Hand[side];
            BodyPart fore = b.Parts.Forearm[side];
            if (hand.LiveCount > 0) return hand.ToWorld(hand.PivX + 0.15 * hand.Dens, hand.PivY + 0.55 * hand.Dens);
            if (fore.LiveCount > 0) return fore.ToWorld(fore.PivX, fore.PivY + 2.2 * fore.Dens);
            Joint shoulder = b.Skeleton.Joints.Shoulder[side];
            return new Point(shoulder.Wx, shoulder.Wy);
        }

        /// <summary>Vai chưa đứt, cổ tay chưa liệt, bàn tay còn mô, cả cánh tay còn đỡ được ít nhất 20 %.</summary>
        public bool Usable(LivingBody b, Side side)
        {
            JointSet js = b.Skeleton.Joints;
            if (js.Shoulder[side].Health == JointHealth.Severed || js.Wrist[side].Health >= JointHealth.Limp) return false;
            return b.Parts.Hand[side].LiveCount > 0 && _w.Skeleton.ArmSupport(b, side) >= 0.2;
        }

        /// <summary>Từ vai tới cổ tay dài bao nhiêu; cụt khuỷu thì chỉ còn cánh tay trên.</summary>
        public double Length(LivingBody b, Side side)
        {
            Joint elbow = b.Skeleton.Joints.Elbow[side];
            return b.Skeleton.Joints.Shoulder[side].Len + (elbow.Health != JointHealth.Severed ? elbow.Len : 0);
        }

        /// <summary>Điểm này có với tới không. Đứng thì được khuỵu thấp thêm 7 ô và nghiêng người thêm 3 ô.</summary>
        public bool CanReach(LivingBody b, Side side, double x, double y, double pad = 0)
        {
            Joint shoulder = b.Skeleton.Joints.Shoulder[side];
            double reach = Length(b, side) + 0.9;
            double dx = Abs(x - shoulder.Wx);
            double dy = y - shoulder.Wy;
            bool standing = b.Ground && !b.Down;
            double bend = standing ? 7.2 : 1.0;
            double lean = standing ? 3.0 : 0.4;
            return dx <= reach + lean + 2.5 + pad && Hypot(Max(0, dx - lean), Max(0, dy - bend)) <= reach + 1.2 + pad;
        }

        // ------------------------------------------------------------------------------------------------ sức
        /// <summary>Nhấc nổi bao nhiêu kg lúc này: theo cơ, vết thương ở tay, hơi thở và máu.</summary>
        public double LiftKg(LivingBody b, Side side, bool twoHands)
        {
            GraspRules rules = _w.Def.Grasp;
            double vital = _w.Def.Stamina(b.Oxygen, 0.35) * Clamp(b.Blood / 100, 0.45, 1.0);
            double power = b.Locomotion.MusclePower;
            double front = _w.Skeleton.ArmSupport(b, Side.Front);
            double back = _w.Skeleton.ArmSupport(b, Side.Back);
            if (twoHands) return Max(4, rules.TwoHandKg * power * (0.58 * (front + back)) * vital);
            return Max(2, rules.OneHandKg * power * (side == Side.Back ? back : front) * vital);
        }

        /// <summary>Lực kéo lớn nhất: có cả chân và trọng lượng người góp vào nên hơn sức nhấc.</summary>
        public double PullForce(double liftKg, double gripQ) => liftKg * BodyWorld.Gravity * _w.Def.Grasp.PullScale * (0.3 + 0.7 * gripQ);

        /// <summary>Vật này vào tay thì nhấc lên được hay chỉ kéo lê. Nóng quá hoặc trơn quá thì không nắm được.</summary>
        public Judgement Judge(LivingBody b, IHoldable o, Side side, bool twoHands, double lx, double ly)
        {
            if (!o.Kind.Alive(o)) return default;
            double mass = o.Kind.Phys(_w, o).MassKg;
            if (!(o.Kind.GripAt(_w, o, lx, ly) is double grip) || grip <= 0.02) return new Judgement { MassKg = mass };
            double hold = LiftKg(b, side, twoHands) * (0.25 + 0.75 * grip);
            HoldMode mode = o.Kind.CanLift && mass <= hold ? HoldMode.Lift : HoldMode.Drag;
            return new Judgement { Ok = true, Mode = mode, MassKg = mass, HoldKg = hold, GripQ = grip };
        }

        // ------------------------------------------------------------------------------------------------ tìm vật
        /// <summary>Vật rời gần (x, y) hoặc gần lòng bàn tay nhất mà tay này với tới và chưa ai khác cầm.</summary>
        public Candidate? Nearest(LivingBody b, Side side, double x, double y, bool allowBodies)
        {
            Point palm = Palm(b, side);
            Candidate? best = null;
            double lowest = 1e9;
            foreach (HoldKind kind in _w.Holdables)
            {
                if (kind.NeedsGrabKey && !allowBodies) continue;
                for (int k = 0; k < kind.Count(_w); k++)
                {
                    IHoldable o = kind.At(_w, k);
                    if (ReferenceEquals(o, b) || !kind.Alive(o) || o.Carry?.Holder != null && o.Carry.Holder != b) continue;
                    LocalPoint? found = kind.FindGrip(o, x, y, kind.GripRadius) ?? kind.FindGrip(o, palm.X, palm.Y, kind.GripRadius * 0.8);
                    if (!(found is LocalPoint grip)) continue;
                    Point at = kind.ToWorld(o, grip.Lx, grip.Ly);
                    double score = Hypot(at.X - x, at.Y - y) + kind.Priority * 1.2;
                    if (score >= lowest || !CanReach(b, side, at.X, at.Y)) continue;
                    lowest = score;
                    best = new Candidate { Obj = o, Lx = grip.Lx, Ly = grip.Ly, Wx = at.X, Wy = at.Y };
                }
            }
            return best;
        }

        /// <summary>
        /// Ô địa hình gần (x, y) nhất mà tay chạm tới và bốc hay cạy được. Chạm phải đá liền khối, nước hay lửa thì thôi.
        /// </summary>
        public bool FindGround(LivingBody b, Side side, double x, double y, out Point at, out byte mat)
        {
            at = default;
            mat = 0;
            for (int r = 0; r <= 2; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Abs(dx) != r && Abs(dy) != r) continue;
                        at = new Point(Floor(x) + dx + 0.5, Floor(y) + dy + 0.5);
                        CellSample cell = _w.Host.Cell(at.X, at.Y);
                        mat = cell.Mat;
                        GroundDef def = _w.Def.Ground[mat];
                        if (mat == Battle.Model.Mat.Empty || def.Gas || !cell.Solid && !def.Liquid || !CanReach(b, side, at.X, at.Y))
                            continue;
                        return CanTake(b, side, def);
                    }
            return false;
        }

        bool CanTake(LivingBody b, Side side, GroundDef def)
        {
            if (def.Hot || def.Liquid || def.Take == TakeWay.None) return false;
            return def.Take == TakeWay.Scoop || LiftKg(b, side, false) >= def.PryKg;
        }
    }
}
