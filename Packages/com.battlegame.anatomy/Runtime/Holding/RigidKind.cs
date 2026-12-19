using System;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Mảnh rời bằng vi điểm ảnh: chi đứt, xác, mảnh vỡ. Nặng bao nhiêu là cộng từ từng ô còn lại.</summary>
    sealed class RigidKind : HoldKind
    {
        /// <summary>Số khung dùng lại khối lượng đã tính: ướt thêm hay cháy dở thì nửa giây sau mới thấy nặng nhẹ khác đi.</summary>
        const int KeepFrames = 30;

        public static readonly RigidKind Instance = new RigidKind();
        RigidKind() { }

        public override int Priority => 1;
        public override double SlideFriction => 0.8;
        public override int Count(BodyWorld w) => w.Pieces.Count;
        public override IHoldable At(BodyWorld w, int index) => w.Pieces[index];
        public override int IndexOf(BodyWorld w, IHoldable o) => w.Pieces.FindAll(x => !x.Dead).IndexOf((RigidPiece)o);
        public override double Dens(IHoldable o) => ((RigidPiece)o).Dens;
        public override bool Alive(IHoldable o) => !((RigidPiece)o).Dead && ((RigidPiece)o).LiveCount >= 2;

        public override HoldPhys Phys(BodyWorld w, IHoldable o)
        {
            var r = (RigidPiece)o;
            RigidPhys known = r.Phys;
            if (known != null && known.Live == r.LiveCount && w.WorldFrame - known.Frame < KeepFrames) return known.Value;
            r.Phys = new RigidPhys { Live = r.LiveCount, Frame = w.WorldFrame, Value = Weigh(w, r) };
            return r.Phys.Value;
        }

        static HoldPhys Weigh(BodyWorld w, RigidPiece r)
        {
            TissueDef[] tissues = w.Def.Tissues;
            double sum = 0, sx = 0, sy = 0;
            int live = 0;
            int minX = int.MaxValue;
            int maxX = int.MinValue;
            int minY = int.MaxValue;
            int maxY = int.MinValue;
            for (int y = 0, i = 0; y < r.H; y++)
                for (int x = 0; x < r.W; x++, i++)
                {
                    byte lv = r.Layer[i];
                    if (lv == 0) continue;
                    double weight = tissues[lv].Weight + w.Tissue.WaterWeight(lv, r.Wet[i]);
                    sum += weight;
                    sx += x * weight;
                    sy += y * weight;
                    live++;
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            double comX = sum > 0 ? sx / sum : r.PivX;
            double comY = sum > 0 ? sy / sum : r.PivY;
            double inertia = 0;
            for (int y = 0, i = 0; y < r.H; y++)
                for (int x = 0; x < r.W; x++, i++)
                    if (r.Layer[i] != 0) inertia += tissues[r.Layer[i]].Weight * ((x - comX) * (x - comX) + (y - comY) * (y - comY));
            double d = r.Dens, d2 = d * d, d4 = d2 * d2;
            return new HoldPhys
            {
                MassKg = Max(0.1, sum / d2),
                Inertia = Clamp(inertia / d4 * 0.014, 0.06, 3.2),
                ComLx = comX,
                ComLy = comY,
                Span = live > 0 ? Clamp((maxX - minX) / d * 0.65, 1.4, 3.4) : 1.8,
                Radius = live > 0 ? Clamp(Hypot(maxX - minX, maxY - minY) / (d * 2), 1.2, 9.0) : 2.2
            };
        }

        public override Placement Where(IHoldable o)
        {
            var r = (RigidPiece)o;
            return new Placement { X = r.Wx, Y = r.Wy, Ang = r.Ang, Vx = r.Vx, Vy = r.Vy, Vang = r.Vang };
        }

        public override Point ToWorld(IHoldable o, double lx, double ly) => ((RigidPiece)o).ToWorld(lx, ly);

        public override void Pin(IHoldable o, LocalPoint grip, Point at, double angle)
        {
            var r = (RigidPiece)o;
            r.Ang = WrapAngle(angle);
            double ux = (grip.Lx - r.PivX) / r.Dens;
            double uy = (grip.Ly - r.PivY) / r.Dens;
            double cs = Cos(r.Ang);
            double sn = Sin(r.Ang);
            r.Wx = at.X - (ux * cs - uy * sn);
            r.Wy = at.Y - (ux * sn + uy * cs);
        }

        public override LocalPoint? FindGrip(IHoldable o, double x, double y, double radius)
            => ((RigidPiece)o).LiveCount >= 4 ? NearestCell((RigidPiece)o, x, y, radius) : null;

        static LocalPoint? NearestCell(RigidPiece r, double wx, double wy, double radius)
        {
            if (r.Dead || r.LiveCount < 2) return null;
            LocalPoint at = r.ToLocal(wx, wy);
            double reach = radius * r.Dens, nearest = reach * reach;
            int x0 = Math.Max(0, Floor(at.Lx - reach));
            int x1 = Math.Min(r.W - 1, Ceil(at.Lx + reach));
            int y0 = Math.Max(0, Floor(at.Ly - reach));
            int y1 = Math.Min(r.H - 1, Ceil(at.Ly + reach));
            LocalPoint? best = null;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    double d2 = (x - at.Lx) * (x - at.Lx) + (y - at.Ly) * (y - at.Ly);
                    if (r.Layer[y * r.W + x] == 0 || d2 >= nearest) continue;
                    nearest = d2;
                    best = new LocalPoint(x, y);
                }
            return best;
        }

        /// <summary>Da, vải bám chắc; não, mỡ thì trơn. Ướt thì trơn thêm.</summary>
        public override double? GripAt(BodyWorld w, IHoldable o, double lx, double ly)
        {
            var r = (RigidPiece)o;
            int i = Clamp(Round(ly), 0, r.H - 1) * r.W + Clamp(Round(lx), 0, r.W - 1);
            if (r.Heat[i] > w.Def.Grasp.HotHeat) return null;
            return w.Def.Tissues[r.Layer[i]].Grip * (1 - 0.35 * Clamp((double)r.Wet[i] / 255, 0, 1));
        }

        public override void SetMotion(IHoldable o, double vx, double vy, double vang)
        {
            var r = (RigidPiece)o;
            r.Vx = vx;
            r.Vy = vy;
            r.Vang = vang;
        }

        public override void MoveTo(IHoldable o, double x, double y)
        {
            ((RigidPiece)o).Wx = x;
            ((RigidPiece)o).Wy = y;
        }

        public override double Bottom(BodyWorld w, IHoldable o)
        {
            var r = (RigidPiece)o;
            if (r.Rim.Count == 0) return Phys(w, o).Radius;
            double cs = Cos(r.Ang), sn = Sin(r.Ang), low = -1e9;
            foreach (HullPoint p in r.Rim) low = Max(low, (p.X * sn + p.Y * cs) / r.Dens);
            return low;
        }

        public override double HalfWidth(IHoldable o) => ((RigidPiece)o).W * 0.5;

        /// <summary>Tay thứ hai nắm lệch về phía bên mình so với trọng tâm.</summary>
        public override LocalPoint? SecondGrip(BodyWorld w, IHoldable o, Side side)
        {
            var r = (RigidPiece)o;
            HoldPhys ph = Phys(w, o);
            double off = (side == Side.Front ? 1 : -1) * Max(1.0, ph.Span * 0.45) * r.Dens;
            int x = Clamp(Round(ph.ComLx + off), 0, r.W - 1);
            int y = Clamp(Round(ph.ComLy), 0, r.H - 1);
            if (r.Layer[y * r.W + x] != 0) return new LocalPoint(x, y);
            Point at = r.ToWorld(x, y);
            return NearestCell(r, at.X, at.Y, 8.0) ?? new LocalPoint(r.PivX, r.PivY);
        }

        public override string NameOf(BodyWorld w, IHoldable o) => "Mảnh thân";
    }
}
