using System.Collections.Generic;
using Battle.Ecs;
using Battle.Model;
using static Battle.Numerics.DMath;

namespace Battle.Weapons
{
    /// <summary>
    /// Vũ khí rời tay: vật rắn có khối lượng và quán tính thật, va chạm bằng xung lực tại từng điểm chạm nên rơi thì lật đúng theo trọng
    /// tâm. Mũi lao nhanh vào chất mềm thì cắm, vào đá thì nảy.
    /// </summary>
    sealed class FlightOps
    {
        const int Spark = 0xffd27a;

        static readonly (double dx, double dy)[] Around = { (1, 0), (-1, 0), (0, 1), (0, -1), (.7071, .7071), (-.7071, .7071),
            (.7071, -.7071), (-.7071, -.7071) };

        struct Hit
        {
            public RimPoint At;
            public double X, Y, Nx, Ny, Depth;
        }

        readonly WeaponWorld _w;
        readonly IWeaponHost _host;
        readonly WeaponRules _r;
        readonly MaterialDef[] _mats;
        readonly List<Hit> _hits = new List<Hit>();

        public FlightOps(WeaponWorld w)
        {
            _w = w;
            _host = w.Host;
            _r = w.Rules;
            _mats = w.Catalog.Model.Materials.Defs;
        }

        // ---------------------------------------------------------------- rời tay
        /// <summary>Buông ra. Ném thì cây lao tự xoay mũi theo hướng bay, rìu và búa tự quay tròn.</summary>
        public void Release(Weapon w, Entity by, bool thrown)
        {
            w.Holder = Entity.None;
            w.State = WeaponState.Free;
            w.RestCount = 0;
            w.Flying = thrown;
            w.Thrower = thrown ? by : Entity.None;
            if (thrown)
            {
                w.ThrowIgnore = _r.ThrowIgnore;
                double speed = Hypot(w.Vx, w.Vy);
                if (w.Plan.Flight.Points && speed > 42)
                {
                    double off = WrapAngle(Atan2(w.Vy, w.Vx) - w.Ang);
                    if (Cos(off) > .25) w.Ang = WrapAngle(w.Ang + off * .45);
                    w.Vang *= .32;
                }
                else if (w.Plan.Flight.Spins && speed > 50 && Abs(w.Vang) < 5.5) w.Vang = SignOr(w.Vx, 1) * Clamp(speed * .082, 6, 14.5);
            }
            w.Prev = w.Pose;
        }

        // ---------------------------------------------------------------- mỗi khung
        public void Step(Weapon w, double dt)
        {
            if (w.State == WeaponState.Lodged)
            {
                if (_host.IsSolid(w.Lodged.X + .5, w.Lodged.Y + .5)) return;
                HoldOps.Unlodge(w);                                     // ô đang giữ nó đã mất
                _host.Note("TUỘT RA", w.X, w.Y - 3, 0xcfd6ea);
                return;
            }
            if (w.State == WeaponState.Rest)
            {
                if ((_w.Frame + w.Id) % 6 != 0 || Supported(w)) return;
                w.State = WeaponState.Free;
                w.RestCount = 0;
            }
            w.ThrowIgnore = Max(0, w.ThrowIgnore - dt);
            WeaponPose before = w.Pose;
            w.Vy = Clamp(w.Vy + _host.Gravity * dt, -300, 300);
            Glide(w, dt);
            w.Centre(out double x, out double y);
            w.Ang = WrapAngle(w.Ang + w.Vang * dt);
            w.MoveCentre(Clamp(x + w.Vx * dt, 1, _host.Width - 1), y + w.Vy * dt);
            if (Hypot(w.Vx, w.Vy) > 30) _w.Strikes.Fly(w, before, dt);
            if (w.Dead) return;
            Collide(w, before);
            Settle(w);
            w.Prev = w.Pose;
        }

        /// <summary>Không khí giữ hướng cho vũ khí vừa ném; rơi thường thì không.</summary>
        void Glide(Weapon w, double dt)
        {
            if (!w.Flying)
            {
                w.Vang *= Max(0, 1 - .1 * dt);
                return;
            }
            FlightDef f = w.Plan.Flight;
            double speed = Hypot(w.Vx, w.Vy);
            if (speed > 25 && !w.Contact && f.Turn != 0)
                w.Vang += Sin(WrapAngle(Atan2(w.Vy, w.Vx) - w.Ang)) * f.Turn * Min(1, speed / 120) * dt * 6;
            w.Vang *= Max(0, 1 - f.Damp * dt);
            w.Vx *= 1 - .02 * dt;
            w.Vy *= 1 - .02 * dt;
        }

        bool Supported(Weapon w)
        {
            Placed at = w.At(w.Pose);
            foreach (RimPoint p in w.Rim)
            {
                at.Of(p.Lx, p.Ly, out double x, out double y);
                if (_host.IsSolid(x, y + 1.1)) return true;
            }
            return false;
        }

        /// <summary>
        /// Trọng tâm và góc gần như không đổi suốt một phần tư giây trong khi vẫn chạm đất thì nằm yên hẳn; rung tại chỗ không tính.
        /// </summary>
        void Settle(Weapon w)
        {
            w.SinceContact = w.Contact ? 0 : w.SinceContact + 1;
            w.Centre(out double x, out double y);
            if (w.SinceContact <= 3 && w.RestAt is WeaponPose at && Hypot(x - at.X, y - at.Y) < .25 && Abs(WrapAngle(w.Ang - at.Ang)) < .05)
                w.RestCount++;
            else
            {
                w.RestAt = new WeaponPose { X = x, Y = y, Ang = w.Ang };
                w.RestCount = 0;
            }
            if (w.RestCount < _r.RestFrames || w.State == WeaponState.Lodged) return;
            w.State = WeaponState.Rest;
            w.Vx = w.Vy = w.Vang = 0;
            w.RestCount = 0;
            w.RestAt = null;
            w.Flying = false;
        }

        // ---------------------------------------------------------------- va chạm địa hình
        void Collide(Weapon w, in WeaponPose before)
        {
            FindHits(w);
            w.Contact = _hits.Count > 0;
            if (!w.Contact || Stick(w, before)) return;
            w.Flying = false;                                           // chạm đất hay tường là hết đường bay của cú ném
            Measure();
            double push = 0, px = 0, py = 0, impact = 0;
            int n = System.Math.Min(_hits.Count, 4);
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < n; k++)
                {
                    Hit h = _hits[k];
                    double struck = Bounce(w, h, pass == 0);
                    if (pass != 0) continue;
                    impact = Max(impact, struck);
                    if (h.Depth <= push) continue;
                    push = h.Depth;
                    px = h.Nx;
                    py = h.Ny;
                }
            w.Vang = Clamp(w.Vang, -30, 30);
            if (push > 0)
            {
                w.Centre(out double x, out double y);
                w.MoveCentre(x + px * Min(push, 2) * .85, y + py * Min(push, 2) * .85);
            }
            BackOutIfBuried(w, before);
            if (impact > 60) Chip(w, impact);
            if (Hypot(w.Vx, w.Vy) >= 16) return;
            w.Vang *= .8;                                               // nằm trên đất: ma sát dập rung lắc
            w.Vx *= .85;
        }

        void FindHits(Weapon w)
        {
            _hits.Clear();
            Placed at = w.At(w.Pose);
            foreach (RimPoint p in w.Rim)
            {
                at.Of(p.Lx, p.Ly, out double x, out double y);
                if (_host.IsSolid(x, y)) _hits.Add(new Hit { At = p, X = x, Y = y });
            }
        }

        /// <summary>Mũi lao dọc thân, hay móc bổ mạnh, vào chất mềm thì cắm lại. Rơi thường phải nhanh hơn mới cắm.</summary>
        bool Stick(Weapon w, in WeaponPose before)
        {
            double ux = Cos(w.Ang);
            double uy = Sin(w.Ang);
            double k = w.Flying ? 1 : 1.3;
            w.Centre(out double cx, out double cy);
            foreach (Hit h in _hits)
            {
                bool tip = h.At.Role == Role.Tip;
                if (!tip && h.At.Role != Role.Hook || w.Mat[h.At.Cell] == 0) continue;
                double vx = w.Vx - w.Vang * (h.Y - cy);
                double vy = w.Vy + w.Vang * (h.X - cx);
                double along = vx * ux + vy * uy, speed = Hypot(vx, vy);
                bool hard = tip ? along > _r.LodgeTipSpeed * k && along > .6 * speed : w.Flying && speed > _r.LodgeHookSpeed;
                if (!hard) continue;
                byte mat = _host.MatAt(h.X, h.Y);
                if (!_w.Holds.Pierces(mat, _mats[w.Mat[h.At.Cell]])) continue;
                w.PutAt(before);                                        // lùi về khung trước rồi ấn mũi vào, để thân không lún vào tường
                _w.Holds.Lodge(w, h.X, h.Y, mat, !tip, speed, false);
                return true;
            }
            return false;
        }

        /// <summary>Mỗi điểm chạm: mặt đất quay về hướng nào, lún sâu bao nhiêu; sâu nhất xếp trước.</summary>
        void Measure()
        {
            for (int k = 0; k < _hits.Count; k++)
            {
                Hit h = _hits[k];
                double nx = 0, ny = 0;
                foreach ((double dx, double dy) d in Around)
                {
                    if (_host.IsSolid(h.X + d.dx, h.Y + d.dy)) continue;
                    nx += d.dx;
                    ny += d.dy;
                }
                double size = Hypot(nx, ny);
                h.Nx = size > 1e-6 ? nx / size : 0;
                h.Ny = size > 1e-6 ? ny / size : -1;
                while (h.Depth < 3 && _host.IsSolid(h.X + h.Nx * h.Depth, h.Y + h.Ny * h.Depth)) h.Depth += .125;
                int at = k;
                for (; at > 0 && _hits[at - 1].Depth < h.Depth; at--) _hits[at] = _hits[at - 1];
                _hits[at] = h;
            }
        }

        /// <summary>Xung lực tại một điểm chạm: đàn hồi theo pháp tuyến, ma sát theo tiếp tuyến. Trả về tốc độ lao vào.</summary>
        double Bounce(Weapon w, in Hit h, bool first)
        {
            w.Centre(out double cx, out double cy);
            double rx = h.X - cx;
            double ry = h.Y - cy;
            double m = w.MassKg;
            double inertia = w.Inertia;
            double vx = w.Vx - w.Vang * ry, vy = w.Vy + w.Vang * rx;
            double vn = vx * h.Nx + vy * h.Ny;
            if (!(vn < 0)) return 0;
            double e = first && vn < -20 ? _r.Bounce : 0;               // chạm chậm thì không nảy, nhờ vậy hết rung
            double rn = rx * h.Ny - ry * h.Nx;
            double j = -(1 + e) * vn / (1 / m + rn * rn / inertia);
            w.Vx += j * h.Nx / m;
            w.Vy += j * h.Ny / m;
            w.Vang += rn * j / inertia;
            vx = w.Vx - w.Vang * ry;
            vy = w.Vy + w.Vang * rx;
            double tx = -h.Ny;
            double ty = h.Nx;
            double vt = vx * tx + vy * ty;
            double rt = rx * ty - ry * tx;
            double jt = Clamp(-vt / (1 / m + rt * rt / inertia), -_r.Friction * j, _r.Friction * j);
            w.Vx += jt * tx / m;
            w.Vy += jt * ty / m;
            w.Vang += rt * jt / inertia;
            return -vn;
        }

        /// <summary>Đẩy ra rồi mà vẫn lún sâu (va quá mạnh, kẹt góc): lùi hẳn về chỗ khung trước.</summary>
        void BackOutIfBuried(Weapon w, in WeaponPose before)
        {
            int deep = 0;
            Placed at = w.At(w.Pose);
            foreach (RimPoint p in w.Rim)
            {
                at.Of(p.Lx, p.Ly, out double x, out double y);
                if (_host.IsSolid(x, y) && _host.IsSolid(x, y - 1.5)) deep++;
            }
            if (deep <= 2) return;
            w.PutAt(before);
            w.Vx *= -.2;
            w.Vy = Min(0, -Abs(w.Vy) * .2);
            w.Vang *= -.3;
        }

        /// <summary>Rơi mạnh xuống đá: mòn lưỡi, toé lửa.</summary>
        void Chip(Weapon w, double impact)
        {
            Hit h = _hits[0];
            MaterialDef ground = _mats[_host.MatAt(h.X, h.Y)];
            _w.Wear.Wear(w, h.X, h.Y, Clamp(impact * w.MassKg * 2.2, 20, 300), ground.Hard);
            if (ground.Hard < 3 || w.Mat[h.At.Cell] == 0 || _mats[w.Mat[h.At.Cell]].Hard < 3) return;
            for (int k = 0; k < 3; k++) _host.Spark(h.X, h.Y, (_host.FxRandom() - .5) * 50, -12 - _host.FxRandom() * 20, .2, Spark);
        }
    }
}
