using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Vật quá nặng để nhấc: vật vẫn nằm trong thế giới, tay kéo nó bằng lực có giới hạn, ma sát với nền cản lại, và phản lực kéo ngược
    /// chính người đang kéo. Nặng quá thì vật đứng yên còn người bị kéo về phía nó.
    /// </summary>
    sealed class DragOps
    {
        readonly BodyWorld _w;
        public DragOps(BodyWorld w) { _w = w; }

        public void Step(LivingBody b, IHoldable o, double dt)
        {
            Carry carry = o.Carry;
            bool front = carry.Hands.Front != null;
            bool two = front && carry.Hands.Back != null;
            if (!front && carry.Hands.Back == null) return;
            HoldPhys ph = o.Kind.Phys(_w, o);
            double cap = _w.Hands.LiftKg(b, front ? Side.Front : Side.Back, two);
            double max = _w.Hands.PullForce(cap, carry.GripQ);
            double hoist = cap * BodyWorld.Gravity * (0.25 + 0.75 * carry.GripQ);
            double stretch = Stretch(b, o, two ? 2 : 1, out double ex, out double ey);
            if (Slips(b, o, stretch, dt)) return;
            Placement at = o.Kind.Where(o);
            double spring = max / 3.0;
            double damping = 2.0 * Sqrt(spring * Max(0.5, ph.MassKg)) * 0.9;
            double fx = spring * ex - damping * at.Vx;
            double fy = spring * ey - damping * at.Vy;
            double size = Hypot(fx, fy);
            if (size > max)
            {
                fx *= max / size;
                fy *= max / size;
            }
            if (fy < -hoist) fy = -hoist;
            if (o is LivingBody foe) Pull(foe, fx / ph.MassKg * dt, fy, ph.MassKg, dt);
            else Slide(o, at, ph, fx, fy, dt);

            double mass = Max(25, b.Locomotion.MassKg);
            b.Vx = Clamp(b.Vx - Clamp(fx / mass * dt, -4, 4), -200, 200);
            if (!b.Ground) b.Vy = Clamp(b.Vy - Clamp(fy / mass * dt, -4, 4), -200, 200);
            b.Oxygen = Max(2, b.Oxygen - Hypot(fx, fy) / Max(1, max) * 2.6 * dt);
            Placement now = o.Kind.Where(o);
            carry.Vx = now.Vx;
            carry.Vy = now.Vy;
        }

        /// <summary>Vật ở quá xa tầm tay quá lâu: tuột tay.</summary>
        bool Slips(LivingBody b, IHoldable o, double stretch, double dt)
        {
            o.Carry.StretchT = stretch > _w.Def.Grasp.SlipStretch ? o.Carry.StretchT + dt : 0;
            if (!(o.Carry.StretchT > 0.15)) return false;
            _w.Grasp.ReleaseObject(b, o, false);
            return true;
        }

        /// <summary>Vật kẹt cứng một chỗ, không kéo theo được: người đi ra quá xa thì tuột tay. True = đã tuột.</summary>
        public bool SlipOff(LivingBody b, IHoldable o, double dt) => Slips(b, o, Stretch(b, o, 1, out _, out _), dt);

        /// <summary>Chỗ nắm còn cách chỗ tay muốn bao xa (trung bình các tay), và tay nào bị kéo quá tầm nhất là bao nhiêu.</summary>
        double Stretch(LivingBody b, IHoldable o, int hands, out double ex, out double ey)
        {
            double worst = -1e9;
            ex = ey = 0;
            foreach (Side side in Sides.All)
            {
                HandHold hand = o.Carry.Hands[side];
                if (hand == null) continue;
                Point at = o.Kind.ToWorld(o, hand.Lx, hand.Ly);
                Joint shoulder = b.Skeleton.Joints.Shoulder[side];
                double reach = _w.Hands.Length(b, side) + 0.6;
                double dx = b.Grasp.Cursor.X - shoulder.Wx;
                double dy = b.Grasp.Cursor.Y - shoulder.Wy;
                double d = Hypot(dx, dy);
                if (d > reach)
                {
                    dx *= reach / d;
                    dy *= reach / d;
                }
                ex += shoulder.Wx + dx - at.X;
                ey += shoulder.Wy + dy - at.Y;
                worst = Max(worst, Hypot(at.X - shoulder.Wx, at.Y - shoulder.Wy) - (reach + b.Skeleton.ReachBend));
            }
            ex /= hands;
            ey /= hands;
            return worst;
        }

        /// <summary>Đối thủ tự cưỡng lại bằng đôi chân của họ, ở đây chỉ cộng thêm lực kéo.</summary>
        static void Pull(LivingBody foe, double dvx, double fy, double mass, double dt)
        {
            foe.Vx = Clamp(foe.Vx + dvx, -180, 180);
            if (!foe.Ground || fy < 0) foe.Vy = Clamp(foe.Vy + fy / mass * dt, -180, 180);
        }

        void Slide(IHoldable o, in Placement at, in HoldPhys ph, double fx, double fy, double dt)
        {
            IBodyHost host = _w.Host;
            double bottom = o.Kind.Bottom(_w, o);
            double floor = host.SurfaceY(at.X, at.Y - 2);
            double mu = FrictionAt(at.X, floor - 0.2) * o.Kind.SlideFriction;
            double vx = at.Vx;
            double vy = at.Vy;
            double press = ph.MassKg * BodyWorld.Gravity + fy;          // kéo lên thì nhẹ bớt ở nền
            if (at.Y + bottom >= floor - 0.35 && press > 0)
            {
                vy = 0;
                vx = Rub(vx, fx, mu, press, ph.MassKg, dt);
            }
            else
            {
                vx += fx / ph.MassKg * dt;
                vy += (BodyWorld.Gravity + fy / ph.MassKg) * dt;
            }
            double x = at.X + vx * dt, y = at.Y + vy * dt;
            if (host.IsSolid(x + SignOr(vx, 1) * Max(0.6, o.Kind.HalfWidth(o)), y - 0.5))
            {
                x = at.X;
                vx = 0;
            }
            floor = host.SurfaceY(x, y - 2);
            if (y + bottom > floor)
            {
                y = floor - bottom;
                vy = Min(vy, 0);
            }
            o.Kind.MoveTo(o, Clamp(x, 6, _w.Width - 6), Clamp(y, 4, _w.Height - 4));
            o.Kind.SetMotion(o, vx, vy, at.Vang * 0.85);
        }

        /// <summary>Ma sát nghỉ giữ vật đứng yên cho tới khi kéo đủ mạnh; trượt rồi thì ma sát không bao giờ đẩy vật lùi.</summary>
        static double Rub(double vx, double fx, double mu, double press, double mass, double dt)
        {
            bool moving = Abs(vx) >= 0.6;
            if (!moving && Abs(fx) <= mu * press) return 0;
            int dir = moving ? Sign(vx) : Sign(fx);
            double next = vx + (fx - dir * mu * 0.85 * press) / mass * dt;
            return moving && Sign(next) != dir ? 0 : next;
        }

        double FrictionAt(double x, double y)
        {
            CellSample cell = _w.Host.Cell(x, y + 0.6);
            return cell.Solid ? cell.Mu : _w.Host.Ground(x, y).Mu;
        }

        /// <summary>Buông đối thủ đang túm giữa lúc vung tay: quăng họ đi, mạnh tới đâu do sức tay và họ nặng bao nhiêu.</summary>
        public void Fling(LivingBody b, Side side, LivingBody foe)
        {
            LimbTrack arm = b.Limbs.Arms[side];
            double speed = Hypot(arm.Vx, arm.Vy);
            if (!foe.Alive || speed < 20) return;
            double pull = _w.Hands.LiftKg(b, side, false) * BodyWorld.Gravity * _w.Def.Grasp.PullScale;
            double mass = foe.Locomotion.MassKg;
            double dv = Min(speed * 1.2 * mass * 0.08, pull * 0.14) / mass;
            double vx = arm.Vx / speed * dv * 1.6;
            double vy = arm.Vy / speed * dv - 8;
            _w.Locomotion.Push(foe, vx, vy, -foe.Face * SignOr(vx, 1) * Clamp(dv * 0.12, 0, 7.5));
        }
    }
}
