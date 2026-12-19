using System.Collections.Generic;
using Battle.Ecs;
using Battle.Model;
using static Battle.Numerics.DMath;

namespace Battle.Weapons
{
    /// <summary>
    /// Đòn của vũ khí, cầm tay hay đang bay: đâm dọc mũi, chém ngang lưỡi, hoặc nện. Mạnh tới đâu là do tốc độ mũi, khối lượng, độ sắc,
    /// sức cơ và cú vung có "ra dáng" không. Hai vũ khí quét qua nhau thì đỡ nhau.
    /// </summary>
    sealed class StrikeOps
    {
        const int Steel = 0xfff1b0;
        readonly WeaponWorld _w;
        readonly IWeaponHost _host;
        readonly MaterialDef[] _mats;
        readonly List<WeaponTarget> _targets = new List<WeaponTarget>();

        public StrikeOps(WeaponWorld w)
        {
            _w = w;
            _host = w.Host;
            _mats = w.Catalog.Model.Materials.Defs;
        }

        public MaterialDef MatOf(Weapon w, in StrikePoint p)
        {
            int i = w.CellAt(p.Lx, p.Ly);
            return _mats[i >= 0 && w.Mat[i] != 0 ? w.Mat[i] : w.MainMat];
        }

        /// <summary>Khối lượng có ích của cú đánh: vũ khí cộng phần cánh tay góp vào.</summary>
        public double Heft(Weapon w, in Wielder by, double speed, bool flying) => Clamp((.95 + w.MassKg * .6) * Or(by.Muscle, 1)
            * (by.TwoHands ? 1.32 : 1) * (flying ? Clamp(1 + speed / 240, 1, 1.65) : 1), .8, 5.2);

        // ---------------------------------------------------------------- trên tay
        /// <summary>Một khung cầm trên tay, sau khi vũ khí đã ở chỗ mới và đã biết vận tốc.</summary>
        public void Hold(Weapon w, in Wielder by, double dt)
        {
            w.TickCools(dt);
            Follow(w, dt);
            bool steady = w.Lodged == null && w.HeldFrame == _w.Frame - 1;    // khung trước cũng cầm: mới có đường quét
            WeaponPose before = w.Prev;
            w.Prev = w.Pose;
            w.HeldFrame = _w.Frame;
            if (steady) Run(w, before, dt, by, w.Holder, false);
        }

        /// <summary>Cú vung đi được bao xa trong chốc lát vừa rồi: quét một góc rộng hay đâm một quãng dài thì ra dáng.</summary>
        static void Follow(Weapon w, double dt)
        {
            double keep = Exp(-dt / .14);
            w.SwingArc = w.SwingArc * keep + w.Vang * dt;
            w.ThrustAcc = w.ThrustAcc * keep + (w.Vx * Cos(w.Ang) + w.Vy * Sin(w.Ang)) * dt;
            w.Coherence = Clamp(.22 + .78 * Max(Abs(w.SwingArc) / .55, Abs(w.ThrustAcc) / 4.8), .22, 1);
        }

        /// <summary>Đang bay, vừa đi từ tư thế <paramref name="before"/> tới chỗ hiện tại.</summary>
        public void Fly(Weapon w, in WeaponPose before, double dt) => Run(w, before, dt, new Wielder { Muscle = 1 }, w.Thrower, true);

        // ---------------------------------------------------------------- một đòn
        struct Contact
        {
            public StrikePoint At;
            public WeaponTarget Target;
            /// <summary>Chạm ở phần nào của quãng đường, chỗ chạm, và quãng đường của điểm đánh.</summary>
            public double T, X, Y, Ax, Ay, Bx, By;
        }

        void Run(Weapon w, in WeaponPose before, double dt, in Wielder by, Entity owner, bool flying)
        {
            Placed from = w.At(before), to = w.At(w.Pose);
            from.Of(w.Tip.Lx, w.Tip.Ly, out double px, out double py);
            to.Of(w.Tip.Lx, w.Tip.Ly, out double cx, out double cy);
            if (Hypot(cx - px, cy - py) < .22 && !flying) return;
            double vx = (cx - px) / dt;
            double vy = (cy - py) / dt;
            double ux = Cos(w.Ang);
            double uy = Sin(w.Ang);
            double along = vx * ux + vy * uy;
            double across = Abs(vx * -uy + vy * ux);
            double speed = Hypot(vx, vy);
            if (speed < 20) return;
            double heft = Heft(w, by, speed, flying);
            double form = flying ? 1 : w.Coherence;
            _w.Stats.Strikes++;
            if (!flying) Clash(w, from, to, dt, heft);
            if (!FirstTouch(w, from, to, owner, out Contact c)) return;
            bool stab = c.At.Tip && (flying ? along > .72 * across && along > 22 && w.Sharp >= .55 : along > 1.15 * across && along > 24);
            bool slash = !stab && (across > 20 || flying && speed > 38) && w.Sharp >= .45
                && (_w.Catalog.Roles[(int)c.At.Role].Cuts || c.At.Tip);
            HitKind kind = stab ? HitKind.Pierce : slash ? HitKind.Cut : HitKind.Blunt;
            double force = stab ? Clamp(2.1 * heft * along * form * w.Sharp * 3.4, 45, 680)
                : slash ? Clamp(1.8 * heft * (across + .45 * Abs(along)) * form * w.Sharp * 3.1, 40, 640)
                : Clamp(2.2 * heft * speed * form * 3.0, 45, 720);
            var hit = new WeaponHit
            {
                Kind = kind,
                Weapon = w,
                Target = c.Target.Who,
                By = owner,
                X = c.X,
                Y = c.Y,
                X0 = c.Ax,
                Y0 = c.Ay,
                X1 = c.Bx,
                Y1 = c.By,
                Vx = vx,
                Vy = vy,
                Force = force,
                Damage = Clamp(force / (stab ? 26 : slash ? 28 : 32), 2, 26),
                Stun = Clamp(.12 + force / 1600, .12, .5),
                Flying = flying
            };
            if (stab)                                                   // đâm: từ chỗ chạm đi tiếp 4,5 ô theo hướng mũi
            {
                double size = Or(Hypot(vx, vy), 1);
                double dx = flying ? vx / size : ux;
                double dy = flying ? vy / size : uy;
                hit.X0 = c.X - dx * 1.2;
                hit.Y0 = c.Y - dy * 1.2;
                hit.X1 = c.X + dx * 4.5;
                hit.Y1 = c.Y + dy * 4.5;
            }
            HitAnswer answer = _host.Deliver(hit);
            if (!answer.Hit) return;                                    // lọt giữa các chi: khung sau thử tiếp, không phải chờ
            w.Cool(Weapon.CoolKind.Body, kind == HitKind.Blunt ? .18 : _w.Rules.HitCooldown, c.Target.Who);
            _w.Stats.Hits++;
            double hard = Or(answer.Hard, WearOps.Soft);
            _w.Wear.Wear(w, c.X, c.Y, force, hard);
            if (!w.Dead) _w.Wear.Fracture(w, c.X, c.Y, (stab ? .15 : 1) * force, hard);
            if (flying) Rebound(w, kind);
        }

        /// <summary>Ném trúng: đầu nặng nảy ngược lại, lưỡi thì mất đà.</summary>
        static void Rebound(Weapon w, HitKind kind)
        {
            if (kind == HitKind.Blunt)
            {
                w.Vx *= -.28;
                w.Vy = -Abs(w.Vy) * .25 - 14;
            }
            else
            {
                w.Vx *= .42;
                w.Vy *= .42;
            }
            w.Vang *= .5;
        }

        /// <summary>Trong khung này, điểm đánh nào chạm hộp thân của ai trước nhất.</summary>
        bool FirstTouch(Weapon w, in Placed from, in Placed to, Entity owner, out Contact best)
        {
            best = default;
            bool any = false;
            _targets.Clear();
            _host.Targets(owner, _targets);
            foreach (StrikePoint p in w.StrikePoints)
            {
                from.Of(p.Lx, p.Ly, out double ax, out double ay);
                to.Of(p.Lx, p.Ly, out double bx, out double by);
                double dx = bx - ax, dy = by - ay;
                foreach (WeaponTarget e in _targets)
                {
                    if (w.Cooling(Weapon.CoolKind.Body, e.Who)) continue;
                    if (!(Enter(ax, ay, dx, dy, e) is double t) || any && !(t < best.T)) continue;
                    any = true;
                    best = new Contact { At = p, Target = e, T = t, X = ax + dx * t, Y = ay + dy * t, Ax = ax, Ay = ay, Bx = bx, By = by };
                }
            }
            return any;
        }

        /// <summary>Đoạn thẳng đi vào hộp thân (nới thêm 0,6 ô) ở phần nào của quãng đường; null = không chạm.</summary>
        static double? Enter(double x, double y, double dx, double dy, in WeaponTarget e)
        {
            const double Pad = .6;
            double t0 = 0, t1 = 1;
            return Slab(x, dx, e.X - Pad, e.X + e.W + Pad, ref t0, ref t1) && Slab(y, dy, e.Y - Pad, e.Y + e.H + Pad, ref t0, ref t1)
                ? t0
                : (double?)null;
        }

        static bool Slab(double p, double d, double lo, double hi, ref double t0, ref double t1)
        {
            if (Abs(d) < 1e-9) return !(p < lo) && !(p > hi);
            double a = (lo - p) / d, b = (hi - p) / d;
            if (a > b) (a, b) = (b, a);
            t0 = Max(t0, a);
            t1 = Min(t1, b);
            return !(t0 > t1);
        }

        // ---------------------------------------------------------------- đỡ đòn
        /// <summary>Điểm đánh quét ngang thân một vũ khí khác: cả hai cùng mòn, toé lửa; vũ khí rời thì bị gạt văng.</summary>
        void Clash(Weapon w, in Placed from, in Placed to, double dt, double heft)
        {
            for (int n = 0; n < _w.All.Count; n++)
            {
                Weapon o = _w.All[n];
                if (o == w || o.Dead || o.Live < 2 || !o.Holder.IsNone && o.Holder == w.Holder
                    || w.Cooling(Weapon.CoolKind.Weapon, weapon: o.Id))
                    continue;
                w.Centre(out double wx, out double wy);
                o.Centre(out double ox, out double oy);
                if (Hypot(wx - ox, wy - oy) > w.Radius + o.Radius + 3) continue;
                if (!Cross(w, from, to, o, out StrikePoint p, out double x, out double y)) continue;
                from.Of(p.Lx, p.Ly, out double ax, out double ay);
                to.Of(p.Lx, p.Ly, out double bx, out double by);
                double relative = Hypot((bx - ax) / dt - o.Vx, (by - ay) / dt - o.Vy);
                if (relative < 30) continue;
                double force = Clamp(relative * heft * 1.6, 40, 520);
                CellPoint at = o.ToLocal(x, y);
                int cell = o.CellAt(at.Lx, at.Ly);
                MaterialDef theirs = _mats[cell >= 0 && o.Mat[cell] != 0 ? o.Mat[cell] : o.MainMat];
                MaterialDef mine = MatOf(w, p);
                _w.Wear.Wear(w, x, y, force, theirs.Hard);
                _w.Wear.Wear(o, x, y, force, mine.Hard);
                if (mine.Hard >= 3 && theirs.Hard >= 3)
                    for (int k = 0; k < 6; k++)
                        _host.Spark(x, y, (_host.FxRandom() - .5) * 90, -30 - _host.FxRandom() * 40, .3, Steel);
                if (o.Holder.IsNone) KnockAside(o, bx - ax, by - ay, force);
                w.Cool(Weapon.CoolKind.Weapon, .2, weapon: o.Id);
                o.Cool(Weapon.CoolKind.Weapon, .2, weapon: w.Id);
                _w.Stats.Clashes++;
                _host.Note("KENG!", x, y - 3, Steel);
            }
        }

        void KnockAside(Weapon o, double dx, double dy, double force)
        {
            double size = Or(Hypot(dx, dy), 1);
            double push = force / Max(.3, o.MassKg) / 14;
            o.Vx += dx / size * push;
            o.Vy += dy / size * push - 10;
            o.Vang += (_host.Random() - .5) * 10;
            o.State = WeaponState.Free;
            o.RestCount = 0;
            if (o.Lodged != null) HoldOps.Unlodge(o, o.Vx, o.Vy);
        }

        /// <summary>Đường quét của điểm đánh nào cắt thân vũ khí kia (từ chỗ cầm sau tới mũi) sớm nhất.</summary>
        static bool Cross(Weapon w, in Placed from, in Placed to, Weapon o, out StrikePoint at, out double x, out double y)
        {
            Placed body = o.At(o.Pose);
            body.Of(o.Back?.Lx ?? Max(0, o.Plan.Front.Lx - 4), o.Plan.Front.Ly, out double cx, out double cy);
            body.Of(o.Tip.Lx, o.Tip.Ly, out double dx, out double dy);
            at = default;
            x = y = 0;
            double first = 2;
            foreach (StrikePoint p in w.StrikePoints)
            {
                from.Of(p.Lx, p.Ly, out double ax, out double ay);
                to.Of(p.Lx, p.Ly, out double bx, out double by);
                double rx = bx - ax;
                double ry = by - ay;
                double sx = dx - cx;
                double sy = dy - cy;
                double den = rx * sy - ry * sx;
                if (Abs(den) < 1e-9) continue;
                double t = ((cx - ax) * sy - (cy - ay) * sx) / den;
                double u = ((cx - ax) * ry - (cy - ay) * rx) / den;
                if (!(t >= 0 && t <= 1 && u >= 0 && u <= 1) || !(t < first)) continue;
                first = t;
                at = p;
                x = ax + rx * t;
                y = ay + ry * t;
            }
            return first < 2;
        }
    }
}
