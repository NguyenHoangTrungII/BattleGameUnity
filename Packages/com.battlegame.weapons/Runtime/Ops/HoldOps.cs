using System.Collections.Generic;
using Battle.Model;
using static Battle.Numerics.DMath;

namespace Battle.Weapons
{
    /// <summary>Ai đang cầm và cầm thế nào: sức cơ, một hay hai tay.</summary>
    public struct Wielder
    {
        /// <summary>Sức cơ so với người chuẩn.</summary>
        public double Muscle;
        public bool TwoHands;
    }

    /// <summary>
    /// Vũ khí trên tay chạm địa hình: mũi đâm vào chất mềm thì cắm lại, lưỡi bổ mạnh thì chặt được ô mềm hơn, gặp đá thì mòn và toé lửa;
    /// rồi bị chặn lại, không bao giờ xuyên qua tường.
    /// </summary>
    sealed class HoldOps
    {
        const int Spark = 0xffd27a, Teal = 0x9ff0e4;
        static readonly (int dx, int dy)[] Nine = { (0, 0), (0, -1), (-1, 0), (1, 0), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1) };

        readonly WeaponWorld _w;
        readonly IWeaponHost _host;
        readonly MaterialDef[] _mats;

        public HoldOps(WeaponWorld w)
        {
            _w = w;
            _host = w.Host;
            _mats = w.Catalog.Model.Materials.Defs;
        }

        struct Contact
        {
            public StrikePoint At;
            /// <summary>Chỗ chạm ô rắn, và chỗ điểm đánh đứng khung trước.</summary>
            public double X, Y, FromX, FromY, Vx, Vy, Speed;
        }

        /// <summary>Gọi sau khi tay đã đặt vũ khí vào chỗ mới, trước khi ai nhìn thấy nó.</summary>
        public void Pin(Weapon w, in Wielder by, double dt)
        {
            if (w.Lodged != null) return;
            WeaponPose now = w.Pose, before = w.Prev;
            if (!w.Cooling(Weapon.CoolKind.Terrain) && Touch(w, before, now, dt, out Contact hit) && hit.Speed > 22) Impact(w, hit, by);
            if (w.Lodged == null) Deflect(w, before, now);
        }

        /// <summary>Điểm đánh nào lao vào ô rắn nhanh nhất trong khung này. Đã nằm trong tường từ trước thì không tính.</summary>
        bool Touch(Weapon w, in WeaponPose before, in WeaponPose now, double dt, out Contact hit)
        {
            hit = default;
            bool any = false;
            Placed from = w.At(before), to = w.At(now);
            foreach (StrikePoint p in w.StrikePoints)
            {
                from.Of(p.Lx, p.Ly, out double ax, out double ay);
                to.Of(p.Lx, p.Ly, out double bx, out double by);
                if (_host.IsSolid(ax, ay) || !FirstSolid(ax, ay, bx, by, out double x, out double y)) continue;
                double vx = (bx - ax) / dt;
                double vy = (by - ay) / dt;
                double speed = Hypot(vx, vy);
                if (any && !(speed > hit.Speed)) continue;
                any = true;
                hit = new Contact { At = p, X = x, Y = y, FromX = ax, FromY = ay, Vx = vx, Vy = vy, Speed = speed };
            }
            return any;
        }

        /// <summary>Ô rắn đầu tiên trên đường từ a tới b, dò từng nửa ô.</summary>
        bool FirstSolid(double ax, double ay, double bx, double by, out double x, out double y)
        {
            int n = System.Math.Max(1, Ceil(Hypot(bx - ax, by - ay) * 2));
            for (int k = 1; k <= n; k++)
            {
                double t = (double)k / n;
                x = ax + (bx - ax) * t;
                y = ay + (by - ay) * t;
                if (_host.IsSolid(x, y)) return true;
            }
            x = y = 0;
            return false;
        }

        /// <summary>Mũi này cắm được vào chất đó không: chất phải mềm, và mũi cứng hơn hẳn.</summary>
        public bool Pierces(byte terrain, MaterialDef tip)
        {
            MaterialDef t = _mats[terrain];
            return (t.Kind == MaterialKind.Solid || t.Kind == MaterialKind.Powder) && t.Hard <= _w.Rules.LodgeMaxHard
                && tip.Hard >= t.Hard * _w.Rules.LodgeRatio;
        }

        void Impact(Weapon w, in Contact c, in Wielder by)
        {
            byte mat = _host.MatAt(c.X, c.Y);
            MaterialDef ground = _mats[mat];
            MaterialDef tip = _w.Strikes.MatOf(w, c.At);
            double ux = Cos(w.Ang), uy = Sin(w.Ang);
            double along = c.Vx * ux + c.Vy * uy;
            double across = Abs(c.Vx * -uy + c.Vy * ux);
            double momentum = _w.Strikes.Heft(w, by, c.Speed, false) * c.Speed * w.Coherence;
            w.Cool(Weapon.CoolKind.Terrain, .12);
            bool stab = c.At.Tip && c.At.Role == Role.Tip && along > 1.1 * across && along > 36;
            bool bite = c.At.Hook && c.Speed > 48;
            if ((stab || bite) && Pierces(mat, tip))
            {
                Lodge(w, c.X, c.Y, mat, c.At.Hook, c.Speed, true);
                return;
            }
            if (momentum > _w.Rules.CutMomentum && _w.Catalog.Roles[(int)c.At.Role].Strikes) Chop(c, tip, momentum);
            _w.Wear.Wear(w, c.X, c.Y, Clamp(momentum * 1.1, 25, 360), ground.Hard);
            if (ground.Hard >= 3 && tip.Hard >= 3)
                for (int k = 0; k < 4; k++)
                    _host.Spark(c.X, c.Y, -c.Vx * .2 + (_host.FxRandom() - .5) * 45, -16 - _host.FxRandom() * 22, .24, Spark);
            _w.Wear.Fracture(w, c.X, c.Y, Clamp(momentum * 1.1, 25, 520) * (across / Max(1, c.Speed)), ground.Hard);
        }

        /// <summary>
        /// Chặt: 1 tới 3 ô mềm hơn hẳn phần chạm bị tách khỏi lưới, văng ngược về phía vũ khí bổ tới. Đá nền thì không gì phá được.
        /// </summary>
        void Chop(in Contact c, MaterialDef tip, double momentum)
        {
            MaterialDef ground = _mats[_host.MatAt(c.X, c.Y)];
            if (!Harvestable(ground) || ground.Hard >= tip.Hard * .8) return;
            int most = Clamp(Floor(momentum / 140), 1, 3);
            int cut = 0;
            int cx = Floor(c.X);
            int cy = Floor(c.Y);
            foreach ((int dx, int dy) d in Nine)
            {
                if (cut >= most) break;
                MaterialDef m = _mats[_host.MatAt(cx + d.dx, cy + d.dy)];
                if (m.Kind != MaterialKind.Solid || m.Hard >= tip.Hard * .8 || !_host.Take(cx + d.dx, cy + d.dy, out byte taken)) continue;
                double vx = -c.Vx * .12 + (_host.Random() - .5) * 30;
                _host.Emit(c.FromX, c.FromY, taken, vx, -20 - _host.Random() * 25);
                cut++;
            }
            if (cut == 0) return;
            _w.Stats.TerrainCut += cut;
            _host.Wake(c.X, c.Y);
        }

        static bool Harvestable(MaterialDef m) => m.Kind != MaterialKind.Empty && m.Kind != MaterialKind.Bedrock;

        // ---------------------------------------------------------------- bị chặn
        bool Blocked(Weapon w, in WeaponPose p)
        {
            Placed at = w.At(p);
            foreach (RimPoint r in w.Rim)
            {
                at.Of(r.Lx, r.Ly, out double x, out double y);
                if (_host.IsSolid(x, y)) return true;
            }
            return false;
        }

        /// <summary>Lùi về tư thế xa nhất giữa khung trước và khung này mà chưa lún vào tường.</summary>
        void Deflect(Weapon w, in WeaponPose before, in WeaponPose now)
        {
            if (!Blocked(w, now) || Blocked(w, before)) return;         // kẹt sẵn (vừa nhặt sát tường): để tay tự gỡ
            double lo = 0, hi = 1;
            for (int k = 0; k < 5; k++)
            {
                double mid = (lo + hi) / 2;
                if (Blocked(w, Between(before, now, mid))) hi = mid;
                else lo = mid;
            }
            w.PutAt(Between(before, now, lo));
        }

        static WeaponPose Between(in WeaponPose a, in WeaponPose b, double t) => new WeaponPose
        {
            X = a.X + (b.X - a.X) * t,
            Y = a.Y + (b.Y - a.Y) * t,
            Ang = a.Ang + WrapAngle(b.Ang - a.Ang) * t,
            Flip = b.Flip
        };

        // ---------------------------------------------------------------- cắm
        public void Lodge(Weapon w, double x, double y, byte mat, bool hook, double speed, bool held)
        {
            double depth = Clamp(speed * .03, 1.2, 3.2);
            if (!held)
            {
                w.X += Cos(w.Ang) * depth * .5;
                w.Y += Sin(w.Ang) * depth * .5;
            }
            MaterialDef m = _mats[mat];
            w.Lodged = new Lodging { X = Floor(x), Y = Floor(y), Mat = mat, Depth = depth, Resist = 40 + depth * 30 * m.Hard, Hook = hook };
            w.State = WeaponState.Lodged;
            w.Vx = w.Vy = w.Vang = 0;
            _w.Stats.Lodges++;
            _host.Note("CẮM PHẬP " + w.Name.ToUpperInvariant() + " VÀO " + m.Name.ToUpperInvariant() + "!", x, y - 3, Teal);
        }

        public static void Unlodge(Weapon w, double vx = 0, double vy = 0)
        {
            w.Lodged = null;
            w.State = WeaponState.Free;
            w.Vx = vx;
            w.Vy = vy;
            w.RestCount = 0;
        }
    }
}
