using System;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Dời thân theo vận tốc từng bước nhỏ (dưới một ô) rồi gỡ mọi chỗ lún vào địa hình: tường thì dừng, bậc thấp thì bước lên, trần thì
    /// chặn, nền thì đỡ. Dò bằng đường viền thật của từng đoạn thân.
    /// </summary>
    sealed class CollisionOps
    {
        readonly BodyWorld _w;
        readonly Point[] _hull = new Point[BodyDef.PartCount * 24];
        readonly int[] _from = new int[BodyDef.PartCount + 1];
        /// <summary>Tay đang bám, leo hay cầm vật thì không va vào địa hình: chạm là cố ý.</summary>
        readonly bool[] _free = new bool[BodyDef.PartCount], _touching = new bool[BodyDef.PartCount];
        public CollisionOps(BodyWorld w) { _w = w; }

        LivingBody _b;
        Locomotion _loc;

        bool Solid(double x, double y) => _w.Host.IsSolid(x, y);
        double InX(double x) => Clamp(x, 8, _w.Width - 9);
        double InY(double y) => Clamp(y, 4, _w.Height - 24);

        public void Resolve(LivingBody b, double dt)
        {
            _b = b;
            _loc = b.Locomotion;
            MarkBusyArms();
            int steps = Clamp(Ceil(Max(Abs(b.Vx * dt), Abs(b.Vy * dt)) / 0.80), 1, 8);
            double part = dt / steps;
            for (int k = 0; k < steps; k++)
            {
                MoveAcross(b.Vx * part);
                if (k == steps - 1) SqueezeOut();
                MoveDown(b.Vy * part);
            }
        }

        /// <summary>Đang treo người trên tay: leo, trèo qua mép, phóng hay chuyền.</summary>
        bool Hanging
        {
            get
            {
                Limbs l = _b.Limbs;
                return l.Climbing || l.Mantle != null || l.DynoTimer > 0 || l.Hop != null;
            }
        }

        // ------------------------------------------------------------------------------------------------ đường viền trong thế giới
        void MarkBusyArms()
        {
            Limbs limbs = _b.Limbs;
            bool reaching = _b.Skeleton.ReachBend > 0.3;
            foreach (BodyPart p in _b.Parts.Order)
            {
                int k = p.Idx;
                _free[k] = _touching[k] = false;
                if (!Sides.IsArm(p.Id)) continue;
                Side side = Sides.Of(p.Id).Value;
                LimbTrack arm = limbs.Arms[side];
                _touching[k] = !Sides.IsUpperArm(p.Id) && (reaching || _b.Grasp.Busy[side]);
                _free[k] = _touching[k] || limbs.Active && (Hanging || arm.Grip != null || arm.Reach != null);
            }
        }

        /// <summary>Đặt lại khung xương theo vị trí mới rồi tính lại mọi điểm viền.</summary>
        void Pose()
        {
            SkeletonOps.SolveForward(_b);
            int n = 0;
            foreach (BodyPart p in _b.Parts.Order)
            {
                _from[p.Idx] = n;
                if (p.Id == PartId.Cloak || p.LiveCount == 0) continue;
                GridFrame frame = p.Frame;
                foreach (HullPoint h in p.Hull) _hull[n++] = frame.ToWorld(h.X, h.Y);
            }
            _from[BodyDef.PartCount] = n;
        }

        ReadOnlySpan<Point> HullOf(int part) => new ReadOnlySpan<Point>(_hull, _from[part], _from[part + 1] - _from[part]);

        // ------------------------------------------------------------------------------------------------ ngang
        void MoveAcross(double dx)
        {
            double old = _b.X;
            _b.X = InX(old + dx);
            Pose();
            if (Abs(dx) <= 1e-4) return;
            int dir = Sign(dx);
            if (HitsWall(dx, dir, out Point? step)) StopAt(old);
            else if (step != null) ClimbStep(step.Value, dir, old);
        }

        /// <summary>Hàng thấp nhất của cơ thể, tức gót chân khi đang đứng.</summary>
        double Lowest()
        {
            double y = _b.Y + 16;
            for (int k = 0; k < _from[BodyDef.PartCount]; k++) y = Max(y, _hull[k].Y);
            return y;
        }

        void StopAt(double x)
        {
            _b.X = x;
            _b.Vx = 0;
            _loc.ExpectedVx = 0;                                        // bị tường chặn không phải là bị xô
            Pose();
        }

        /// <summary>Có tường cao chặn không. Chỉ vướng thấp thì trả về điểm vướng cao nhất để bước lên.</summary>
        bool HitsWall(double dx, int dir, out Point? step)
        {
            step = null;
            double lowest = Lowest();
            foreach (BodyPart p in _b.Parts.Order)
            {
                if (_free[p.Idx]) continue;
                foreach (Point at in HullOf(p.Idx))
                {
                    if ((at.X - _b.X) * dir < 0.15) continue;
                    bool end = Solid(at.X, at.Y);
                    bool middle = !end && Abs(dx) > 0.45 && Solid(at.X - dx * 0.5, at.Y);
                    if (!end && !middle) continue;
                    double x = end ? at.X : at.X - dx * 0.5;
                    if (Solid(x, at.Y - 4.2) || at.Y < lowest - 4.4 && !Sides.IsFoot(p.Id)) return true;
                    if (step == null || at.Y < step.Value.Y) step = new Point(x, at.Y);
                }
            }
            return false;
        }

        void ClimbStep(Point at, int dir, double oldX)
        {
            double top = _w.Host.Ground(at.X, at.Y - 7).SurfaceY;
            double before = _w.Host.Ground(at.X - dir * 1.8, at.Y - 7).SurfaceY;
            double rise = before - top, deep = at.Y - top;
            if (rise > 3.8 || deep > 4.5 || !_b.Ground)
            {
                StopAt(oldX);
                return;
            }
            if (deep <= 0.05) return;
            if (rise > 2.3 && Abs(_b.Vx) > 26 && _loc.Footing == Footing.Balanced)    // vấp bậc khi đang chạy
            {
                _b.Skeleton.RootAngVel = Clamp(_b.Skeleton.RootAngVel - _b.Face * Sign(_b.Vx) * 6.5, -14, 14);
                _b.Vx *= 0.45;
            }
            _b.Y = Max(4, _b.Y - Min(deep, 1.6));
            Pose();
        }

        /// <summary>Vẫn còn lún trong tường thì nhích dần ra phía có nhiều điểm bị lún hơn.</summary>
        void SqueezeOut()
        {
            for (int k = 0; k < 4; k++)
            {
                int push = 0;
                foreach (BodyPart p in _b.Parts.Order)
                {
                    if (_free[p.Idx]) continue;
                    foreach (Point at in HullOf(p.Idx))
                        if (Solid(at.X, at.Y) && Solid(at.X, at.Y - 4.2)) push += at.X >= _b.X ? -1 : 1;
                }
                if (push == 0) return;
                int dir = Math.Sign(push);
                _b.X = InX(_b.X + dir * 0.9);
                if (_b.Vx * dir < 0) _b.Vx = 0;
                if (_loc.ExpectedVx * dir < 0) _loc.ExpectedVx = 0;
                Pose();
            }
        }

        // ------------------------------------------------------------------------------------------------ dọc
        void MoveDown(double dy)
        {
            double old = _b.Y;
            _b.Y = InY(old + dy);
            Pose();
            if (dy < -1e-4 && HitsCeiling())
            {
                _b.Y = old;
                if (_b.Vy < 0) _b.Vy = 0;
                Pose();
            }
            Settle(FindFloor(out GroundSample floor, out double gap), gap, floor.Nx, floor.Ny);
        }

        bool HitsCeiling()
        {
            foreach (BodyPart p in _b.Parts.Order)
            {
                if (_free[p.Idx] || Sides.IsFoot(p.Id) || Sides.IsShin(p.Id)) continue;
                foreach (Point at in HullOf(p.Idx))
                    if (at.Y < _b.Y + 8.5 && Solid(at.X, at.Y) && !Solid(at.X, at.Y + 3.0)) return true;
            }
            return false;
        }

        /// <summary>Mặt nền cao hơn hàng này thì là mấu tường, không phải bậc: người đang đứng thẳng không được nhấc lên đó.</summary>
        double HighestStep()
        {
            if (!_w.Def.OnlyLowSteps || _b.Down || _b.Posture != Posture.Stand || Abs(_b.Skeleton.RootAngle) > 0.9 || Hanging) return -1e9;
            return Lowest() - 4.4;
        }

        /// <summary>Điểm lún sâu nhất vào nền (trả về độ sâu) và khe hở nhỏ nhất tới nền.</summary>
        double FindFloor(out GroundSample floor, out double gap)
        {
            double deepest = 0;
            floor = new GroundSample { Ny = -1 };
            gap = 1e9;
            bool lying = _b.Down;
            double highest = HighestStep();
            foreach (BodyPart p in _b.Parts.Order)
            {
                if (_touching[p.Idx] || lying && Sides.IsArm(p.Id)) continue;    // tay quơ của người đang nằm không nhấc người lên
                foreach (Point at in HullOf(p.Idx))
                {
                    if (Solid(at.X, at.Y) && Solid(at.X, at.Y - 4.5)) continue;
                    GroundSample g = _w.Host.Ground(at.X, at.Y - 6);
                    double deep = at.Y - g.SurfaceY;
                    if (deep > 5.0 || g.SurfaceY < highest) continue;
                    bool best = deep > deepest;
                    if (best) deepest = deep;
                    if (-deep < gap)
                    {
                        gap = -deep;
                        best |= deepest <= 0;
                    }
                    if (best) floor = g;
                }
            }
            return deepest;
        }

        /// <summary>Đứng lên nền, bám theo nền khi xuống dốc, hoặc rời đất.</summary>
        void Settle(double deep, double gap, double nx, double ny)
        {
            _loc.GroundNx = nx;
            _loc.GroundNy = ny;
            double into = _b.Vx * nx + _b.Vy * ny;
            if (deep > 0)
            {
                if (!_b.Ground && _b.Vy > 42) Land();
                _b.Y = InY(_b.Y - Min(deep, 5.0));
                if (into < 0) CancelInto(into, nx, ny);
                _b.Ground = true;
                Pose();
            }
            else if (_b.Ground && gap > 0 && gap <= 2.25 && into <= 18 && _loc.Jump == JumpPhase.None && !Hanging)
            {
                _b.Y = InY(_b.Y + Min(gap, 1.35));
                if (into > 0) CancelInto(into, nx, ny);
                _b.Ground = true;
                Pose();
            }
            else _b.Ground = gap <= 0.45 && into <= 4;
        }

        void CancelInto(double into, double nx, double ny)
        {
            _b.Vx -= into * nx;
            _b.Vy -= into * ny;
        }

        /// <summary>Rơi xuống: gối chùng lại, chấn động dội lên theo cân nặng; kịp chống tay thì nhẹ bớt.</summary>
        void Land()
        {
            _loc.CrouchComp = Min(2.8, _loc.CrouchComp + _b.Vy * 0.025);
            double shock = Min(240, _b.Vy * _loc.MassRatio * 1.4);
            _loc.LandingShock = _b.Reflex.FallBreak ? shock - shock * 0.38 : shock;
        }
    }
}
