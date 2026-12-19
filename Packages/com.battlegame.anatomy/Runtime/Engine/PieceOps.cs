using System;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Chi đứt và xác: rơi, nảy, đổ nghiêng rồi nằm yên. Vẫn chảy máu, cháy và khô đi như khi còn trên người.</summary>
    sealed class PieceOps
    {
        const double Fall = 240, MaxFall = 175, Margin = 5;
        /// <summary>Nhiều hơn chừng này thì bỏ mảnh cũ nhất mà không ai cầm.</summary>
        const int Most = 64;
        readonly BodyWorld _w;
        public PieceOps(BodyWorld w) { _w = w; }

        public void Step(double dt)
        {
            int count = _w.Pieces.Count;                                // mảnh vừa vỡ ra trong khung này thì khung sau mới bước
            for (int k = 0; k < count; k++)
            {
                RigidPiece r = _w.Pieces[k];
                if (r.Dead) continue;
                if (r.HeldBy == null) Drop(r, dt, k);                   // đang bị cầm hay kéo lê thì bàn tay lo chỗ đứng của nó
                if (_w.Biology.StepCells(r, null, dt, r.Vx)) _w.Connectivity.SolvePiece(r);
            }
            _w.Pieces.RemoveAll(r => r.Dead);
            for (int extra = _w.Pieces.Count - Most, k = 0; extra > 0 && k < _w.Pieces.Count;)
            {
                if (_w.Pieces[k].HeldBy != null)
                {
                    k++;
                    continue;
                }
                _w.Pieces.RemoveAt(k);
                extra--;
            }
        }

        void Drop(RigidPiece r, double dt, int k)
        {
            IBodyHost host = _w.Host;
            r.Vy = Min(r.Vy + Fall * dt, MaxFall);
            double step = r.Vx * dt;
            if (step != 0 && host.IsSolid(r.Wx + step + Sign(step) * 1.5, r.Wy - 1)) r.Vx *= -.38;    // đụng tường
            else r.Wx += step;
            r.Wy += r.Vy * dt;
            r.Ang += r.Vang * dt;
            double cs = Cos(r.Ang);
            double sn = Sin(r.Ang);
            double minX = 1e9;
            double maxX = -1e9;
            double minY = 1e9;
            double maxY = -1e9;
            double low = 0;
            foreach (HullPoint p in r.Rim)
            {
                double x = (p.X * cs - p.Y * sn) / r.Dens;
                double y = (p.X * sn + p.Y * cs) / r.Dens;
                minX = Min(minX, x);
                maxX = Max(maxX, x);
                minY = Min(minY, y);
                if (y <= maxY) continue;
                maxY = y;
                low = x;
            }
            if (r.Rim.Count == 0) minX = maxX = minY = maxY = 0;
            if (r.Wx + minX < Margin || r.Wx + maxX > _w.Width - Margin)
            {
                r.Wx = r.Wx + minX < Margin ? Margin - minX : _w.Width - Margin - maxX;
                r.Vx *= -.38;
            }
            int floor = Floor(r.Wy + maxY);
            bool Rests(int y) => host.IsSolid(r.Wx + low, y) || host.IsSolid(r.Wx, y);
            if (!Rests(floor)) return;
            for (int up = 0; up < 3 && Rests(floor - 1); up++) floor--;
            r.Wy = floor - maxY;
            Settle(r, dt, low, Max(.5, maxX - minX), Max(.5, maxY - minY), k);
        }

        /// <summary>Chạm đất: nảy nếu rơi nhanh, không thì nằm dần. Vật cao mà dựng đứng thì đổ, không đứng như tượng.</summary>
        static void Settle(RigidPiece r, double dt, double low, double width, double height, int k)
        {
            double torque = -low * .55;
            bool upright = height > width * 1.15;
            if (Math.Abs(r.Vy) > 20)
            {
                r.Vy *= -.20;
                r.Vx *= .72;
                r.Vang = r.Vang * .65 + torque + (upright ? Sign(Or(Or(r.Vang, r.Vx), 1)) * 1.8 : 0);
                return;
            }
            r.Vy = 0;
            r.Vx *= .80;
            if (upright) r.Vang = Clamp(r.Vang + Sign(Or(Or(Or(-low, r.Vang), r.Vx), k % 2 == 1 ? 1 : -1)) * 16.0 * dt, -6.5, 6.5);
            else if (Math.Abs(low) > .75 && Math.Abs(r.Vang) < 4) r.Vang += Sign(Or(torque, 1)) * 12 * dt;
            else r.Vang *= .68;
        }
    }
}
