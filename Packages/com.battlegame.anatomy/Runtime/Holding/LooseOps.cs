using System;
using System.Collections.Generic;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Vật đã rời tay: nắm đất đá bay rồi vỡ, mảnh thân bị ném trúng người khác. Bốc và trả vật chất về thế giới cũng ở đây.
    /// </summary>
    sealed class LooseOps
    {
        /// <summary>Một ô đá nặng bao nhiêu kg.</summary>
        const double CellKg = 3.5 * 0.25;

        readonly BodyWorld _w;
        readonly bool[] _scoop;
        readonly bool[][] _only;
        readonly List<LivingBody> _targets = new List<LivingBody>();
        readonly List<RigidPiece> _self = new List<RigidPiece> { null };
        static readonly LivingBody[] Nobody = { };
        static readonly RigidPiece[] NoPiece = { };

        public LooseOps(BodyWorld w)
        {
            _w = w;
            GroundDef[] ground = w.Def.Ground;
            _scoop = Array.ConvertAll(ground, g => g.Take == TakeWay.Scoop);
            _only = new bool[ground.Length][];
            for (int m = 0; m < ground.Length; m++)
            {
                _only[m] = new bool[ground.Length];
                _only[m][m] = true;
            }
        }

        // ------------------------------------------------------------------------------------------------ bốc
        /// <summary>Bàn tay đã chạm đất: bốc một nắm, hoặc cạy một cục nếu đất nén chặt. null = không còn gì ở đó.</summary>
        public Clump Scoop(LivingBody b, Side side, HandSlot s)
        {
            GroundDef def = _w.Def.Ground[s.Mat];
            bool pry = def.Take == TakeWay.Pry;
            double hold = _w.Hands.LiftKg(b, side, false) * (0.25 + 0.75 * def.Grip);
            int cells = Math.Max(1, Math.Min(pry ? 3 : _w.Def.Grasp.ScoopOne, Floor(hold / Max(0.05, def.Weight * CellKg))));
            if (!_w.Host.Take(s.Tx, s.Ty, cells, pry ? _only[s.Mat] : _scoop, out TakenMatter got)) return null;
            var c = new Clump
            {
                Mat = got.Mat,
                Cells = got.Cells,
                MassKg = got.Cells * (_w.Def.Ground[got.Mat].Weight * CellKg),
                Wx = got.X,
                Wy = got.Y,
                Radius = Clamp(0.45 + Sqrt(got.Cells) * 0.42, 0.6, 2.2),
                Color = got.Color
            };
            if (_w.Clumps.Count >= _w.Def.Grasp.MaxClumps) Burst(_w.Clumps[0]);
            _w.Clumps.Add(c);
            return c;
        }

        /// <summary>Nắm vỡ ra: mỗi ô đã bốc thành một hạt bay trở về thế giới.</summary>
        public void Burst(Clump c)
        {
            if (c.Dead) return;
            c.Dead = true;
            IBodyHost host = _w.Host;
            for (int k = 0; k < c.Cells; k++)
            {
                double a = host.Random(), b = host.Random();
                host.GiveBack(c.Mat, c.Wx + (a - 0.5) * c.Radius * 1.6, c.Wy - 0.4 - b * c.Radius, c.Vx * 0.35 + (a - 0.5) * 26,
                    Min(0, c.Vy * 0.15) - 6 - b * 18);
            }
        }

        // ------------------------------------------------------------------------------------------------ mỗi khung
        public void Step(double dt)
        {
            foreach (HoldKind kind in _w.Holdables)
                for (int k = 0; k < kind.Count(_w) && kind.CanLift; k++) DropIfAbandoned(kind.At(_w, k));
            for (int k = 0; k < _w.Pieces.Count; k++) HitWith(_w.Pieces[k], dt);    // đập trúng người có thể sinh thêm mảnh
            foreach (Clump c in _w.Clumps)
                if (!c.Dead && c.HeldBy == null) Fly(c, dt);
            _w.Clumps.RemoveAll(c => c.Dead);
        }

        /// <summary>Người đang cầm đã chết hoặc đã rời trận: vật rơi ra.</summary>
        void DropIfAbandoned(IHoldable o)
        {
            LivingBody holder = o.HeldBy;
            if (holder == null || Held(holder, o) && _w.Bodies.Contains(holder)) return;
            _w.Grasp.ReleaseObject(holder, o, false);
            o.HeldBy = null;
            if (o.Carry == null) return;
            o.Carry.Holder = null;
            o.Carry.Mode = HoldMode.None;
            o.Carry.Hands = default;
        }

        static bool Held(LivingBody b, IHoldable o)
        {
            foreach (Side side in Sides.All)
                if (b.Alive && b.Grasp[side]?.Obj == o && b.Grasp[side].Mode != SlotMode.Reach) return true;
            return false;
        }

        /// <summary>Mảnh vừa bị ném, còn bay nhanh: trúng ai thì đập người đó, chính nó cũng vỡ bớt và nảy lại.</summary>
        void HitWith(RigidPiece r, double dt)
        {
            Carry carry = r.Carry;
            if (r.Dead || r.LiveCount < 4 || carry == null || carry.Holder != null) return;
            if (carry.ThrowIgnore > 0) carry.ThrowIgnore = Max(0, carry.ThrowIgnore - dt);
            if (carry.ThrownBy == null) return;
            double speed = Hypot(r.Vx, r.Vy);
            if (speed < 26)
            {
                carry.ThrownBy = null;
                return;
            }
            LivingBody thrower = carry.ThrowIgnore > 0 ? carry.ThrownBy : null;
            _targets.Clear();
            foreach (LivingBody e in _w.Bodies)
                if (e.Alive && e != thrower && Abs(e.X - r.Wx) < 10 && Abs(e.Y + 9 - r.Wy) < 12) _targets.Add(e);
            if (_targets.Count == 0) return;
            HoldPhys ph = r.Kind.Phys(_w, r);
            double force = Clamp(speed * Clamp(0.85 + ph.MassKg * 0.45, 0.9, 5.5) * 2.1, 55, 640);
            double radius = Clamp(ph.Radius * 0.9, 2.4, 4.8);
            if (!_w.Crushes.Run(_targets, NoPiece, r.Wx, r.Wy, r.Vx, r.Vy, radius, force, "VẬT THỂ NÉM")) return;
            _self[0] = r;
            _w.Crushes.Run(Nobody, _self, r.Wx, r.Wy, -r.Vx * 0.4, -r.Vy * 0.4, 2.2, force * 0.45, "VỠ VA ĐẬP");
            r.Vx *= -0.22;
            r.Vy = -Abs(r.Vy) * 0.2 - 12;
            carry.ThrownBy = null;
        }

        void Fly(Clump c, double dt)
        {
            Carry carry = c.Carry;
            if (carry != null && carry.ThrowIgnore > 0) carry.ThrowIgnore = Max(0, carry.ThrowIgnore - dt);
            c.Vy = Min(c.Vy + BodyWorld.Gravity * dt, 240);
            double x = c.Wx + c.Vx * dt, y = c.Wy + c.Vy * dt;
            if (x < 5 || x > _w.Width - 5 || y > _w.Height - 2)
            {
                c.Dead = true;
                return;
            }
            if (HitSomeone(c, carry, x, y))
            {
                c.Wx = x;
                c.Wy = y;
                Burst(c);
            }
            else if (_w.Host.IsSolid(x, y + c.Radius * 0.6) || _w.Host.IsSolid(x, y)) Burst(c);
            else
            {
                c.Wx = x;
                c.Wy = y;
                c.Ang += c.Vang * dt;
            }
        }

        bool HitSomeone(Clump c, Carry carry, double x, double y)
        {
            double speed = Hypot(c.Vx, c.Vy);
            if (speed <= 30) return false;
            LivingBody thrower = carry != null && carry.ThrowIgnore > 0 ? carry.ThrownBy : null;
            _targets.Clear();
            foreach (LivingBody e in _w.Bodies)
                if (e.Alive && e != thrower && Abs(e.X - x) < 6 && y > e.Y - 1 && y < e.Y + 19) _targets.Add(e);
            if (_targets.Count == 0) return false;
            double force = Clamp(speed * c.MassKg * 1.4, 30, 260);
            string label = c.Kind.NameOf(_w, c).ToUpperInvariant();
            return _w.Crushes.Run(_targets, NoPiece, x, y, c.Vx, c.Vy, c.Radius + 0.6, force, label);
        }
    }
}
