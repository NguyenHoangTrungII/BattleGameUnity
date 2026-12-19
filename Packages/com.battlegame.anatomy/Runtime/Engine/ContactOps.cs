using System.Collections.Generic;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Cơ thể đang chạm đất ở đâu: hai bàn chân, hai bàn tay, thân. Dò đúng theo hình vi điểm ảnh còn lại, từng điểm một dọc gan bàn chân,
    /// nên đứng ở mép vực thì chỉ phần gan bàn chân còn đất bên dưới mới đỡ được người.
    /// </summary>
    sealed class ContactOps
    {
        readonly BodyWorld _w;
        public ContactOps(BodyWorld w) { _w = w; }

        /// <summary>Số chỗ đang chạm đất, và trong đó mấy bàn chân.</summary>
        public int Touching { get; private set; }
        public int FeetDown { get; private set; }

        LivingBody _b;
        StepFacts _facts;
        double _min, _max, _sumY;
        // đầu chi đang xét: chỗ thấp nhất, và với bàn chân thì cả dải gan bàn chân
        Point _tip;
        double _soleMin, _soleMax;
        readonly List<double> _sole = new List<double>();

        /// <summary>Dò lại mọi chỗ chạm. <paramref name="stepping"/>: đang đi, nên chân nhấc lên thì không tính.</summary>
        public void Find(LivingBody b, StepFacts facts, bool stepping)
        {
            _b = b;
            _facts = facts;
            Touching = FeetDown = 0;
            _min = double.PositiveInfinity;
            _max = double.NegativeInfinity;
            _sumY = 0;
            Locomotion loc = b.Locomotion;
            foreach (Contact c in loc.Contacts)
            {
                c.Fn = c.Ft = c.Fx = c.Fy = c.Weight = 0;
                c.Slipping = c.Grounded = false;
                if (!CanBear(c, out double weight) || !FindTip(c)) continue;
                double lift = stepping && c.Kind == ContactKind.Foot ? loc.Gait.Feet[c.Side.Value].LiftH : 0;
                Touch(c, weight, lift);
            }
            if (Touching > 0)
            {
                loc.SupportMin = _min;
                loc.SupportMax = _max;
                loc.SupportY = _sumY / Touching;
                return;
            }
            loc.SupportMin = loc.SupportMax = b.X;
            loc.SupportY = facts.Ground.SurfaceY;
            if (b.Ground && !facts.Crawling && (loc.Footing == Footing.Balanced || loc.Footing == Footing.Stumble)) RestOnLegs();
        }

        /// <summary>Chi này lúc này có được dùng để đỡ người không, và gánh bao nhiêu phần.</summary>
        bool CanBear(Contact c, out double weight)
        {
            Footing footing = _b.Locomotion.Footing;
            if (c.Kind == ContactKind.Foot)
            {
                Reflex reflex = _b.Reflex;
                double strength = _facts.Leg(c.Side.Value);
                bool lifted = _b.Balance.OneLeg && _b.Balance.LiftSide == c.Side;
                weight = strength * (reflex.AntalgicSide == c.Side ? 1 - 0.58 * reflex.AntalgicBias : 1.0);
                return !_facts.Crawling && !lifted && strength > 0.15;
            }
            if (c.Kind == ContactKind.Hand)
            {
                double strength = _facts.Arm(c.Side.Value);
                weight = strength * (footing == Footing.Getup ? 1.15 : footing == Footing.Fallen ? 0.55 : 1.0);
                return (_facts.Crawling || footing == Footing.Fallen || footing == Footing.Getup) && strength > 0.15;
            }
            weight = footing == Footing.Fallen ? 1.0 : _facts.Crawling ? 0.25 : 0.45;
            return footing == Footing.Fallen || _facts.Crawling || footing == Footing.Getup && _facts.ArmSum < 0.2;
        }

        // ------------------------------------------------------------------------------------------------ đầu chi
        /// <summary>Bàn chân, bàn tay còn thì dùng; cụt thì dùng đầu mẩu còn lại.</summary>
        bool FindTip(Contact c)
        {
            _sole.Clear();
            PartSet p = _b.Parts;
            if (c.Kind == ContactKind.Body) return Lowest(p.Torso);
            Side side = c.Side.Value;
            JointSet js = _b.Skeleton.Joints;
            if (c.Kind == ContactKind.Foot)
            {
                if (js.Ankle[side].Health != JointHealth.Severed && p.Foot[side].LiveCount > 0) return FindSole(p.Foot[side]);
                return js.Knee[side].Health != JointHealth.Severed && FindSole(p.Shin[side]);
            }
            if (js.Wrist[side].Health != JointHealth.Severed && p.Hand[side].LiveCount > 0) return Lowest(p.Hand[side]);
            return js.Elbow[side].Health != JointHealth.Severed && Lowest(p.Forearm[side]);
        }

        bool Lowest(BodyPart p)
        {
            if (p.LiveCount == 0 || p.Hull.Count == 0) return false;
            GridFrame frame = p.Frame;
            for (int k = 0; k < p.Hull.Count; k++)
            {
                Point at = frame.ToWorld(p.Hull[k].X, p.Hull[k].Y);
                if (k == 0 || at.Y > _tip.Y) _tip = at;
            }
            return true;
        }

        /// <summary>Gan bàn chân chạm đất cả dải từ gót tới mũi: lấy giữa dải, không phải một điểm thấp nhất.</summary>
        bool FindSole(BodyPart p)
        {
            if (!Lowest(p)) return false;
            GridFrame frame = p.Frame;
            double low = _tip.Y, sum = 0;
            _soleMin = _soleMax = _tip.X;
            foreach (HullPoint h in p.Hull)
            {
                Point at = frame.ToWorld(h.X, h.Y);
                if (at.Y < low - 0.75) continue;
                _soleMin = Min(_soleMin, at.X);
                _soleMax = Max(_soleMax, at.X);
                sum += at.X;
                _sole.Add(at.X);
            }
            _tip.X = sum / _sole.Count;
            return true;
        }

        // ------------------------------------------------------------------------------------------------ mặt đất dưới đầu chi
        void Touch(Contact c, double weight, double lift)
        {
            c.Wx = _tip.X;
            c.Wy = _tip.Y;
            GroundSample g = _w.Host.Ground(c.Wx, c.Wy - 6);
            double gap = g.SurfaceY - c.Wy;
            double tolerance = Tolerance(c.Kind);
            double min = 0;
            double max = 0;
            bool foot = c.Kind == ContactKind.Foot, partial = false;
            if (foot && _sole.Count > 1) partial = !SoleOnGround(c, tolerance, ref g, ref gap, out min, out max);
            c.Nx = g.Nx;
            c.Ny = g.Ny;
            c.Tx = -g.Ny;
            c.Ty = g.Nx;
            c.Mu = g.Mu;
            c.Sink = g.Sink;
            if (gap < -5.0 || gap > tolerance || foot && lift >= 0.80 && gap > 0.35) return;

            c.Grounded = true;
            c.Wy = g.SurfaceY;
            c.Weight = weight;
            if (partial) Support(min - 0.25, max + 0.25);
            else if (foot)
            {
                double half = _b.Skeleton.Joints.Ankle[c.Side.Value].Health == JointHealth.Severed ? 0.45 : 0.65;
                Support(Min(_soleMin - 0.25, c.Wx - half), Max(_soleMax + 0.25, c.Wx + half));
            }
            else Support(c.Wx - (c.Kind == ContactKind.Hand ? 1.10 : 1.80), c.Wx + (c.Kind == ContactKind.Hand ? 1.10 : 1.80));
            _sumY += g.SurfaceY;
            Touching++;
            if (foot) FeetDown++;
        }

        double Tolerance(ContactKind kind)
        {
            if (kind == ContactKind.Body) return _b.Ground ? 2.4 : 0.45;
            return !_b.Ground ? 0.35 : _b.Down ? 1.85 : 1.55;
        }

        void Support(double min, double max)
        {
            _min = Min(_min, min);
            _max = Max(_max, max);
        }

        /// <summary>Từng điểm của gan bàn chân có đất bên dưới không. True = cả gan bàn chân nằm trên đất.</summary>
        bool SoleOnGround(Contact c, double tolerance, ref GroundSample ground, ref double gap, out double min, out double max)
        {
            min = double.PositiveInfinity;
            max = double.NegativeInfinity;
            double sum = 0, nearest = 0, centre = _tip.X, y = c.Wy;
            int n = 0;
            foreach (double x in _sole)
            {
                GroundSample g = _w.Host.Ground(x, y - 6);
                double here = g.SurfaceY - y;
                if (here < -5.0 || here > tolerance) continue;
                min = Min(min, x);
                max = Max(max, x);
                sum += x;
                if (n++ > 0 && Abs(x - centre) >= Abs(nearest - centre)) continue;
                ground = g;
                nearest = x;
                gap = here;
            }
            if (n == 0)
            {
                gap = 1e9;
                return true;
            }
            c.Wx = sum / n;
            return n == _sole.Count;
        }

        /// <summary>Đứng được mà không bàn chân nào chạm: người đang tựa trên gối hay cẳng chân. Chỗ tựa là chỗ chạm thật đó.</summary>
        void RestOnLegs()
        {
            foreach (BodyPart p in _b.Parts.Order)
            {
                if (p.Id == PartId.Cloak || p.LiveCount == 0 || Sides.IsArm(p.Id)) continue;
                GridFrame frame = p.Frame;
                foreach (HullPoint h in p.Hull)
                {
                    Point at = frame.ToWorld(h.X, h.Y);
                    if (at.Y < _b.Y + 10) continue;
                    double gap = _w.Host.Ground(at.X, at.Y - 6).SurfaceY - at.Y;
                    if (gap >= -1.0 && gap <= 0.9) Support(at.X, at.X);
                }
            }
            if (_min > _max) return;
            _b.Locomotion.SupportMin = _min - 0.25;
            _b.Locomotion.SupportMax = _max + 0.25;
        }
    }
}
