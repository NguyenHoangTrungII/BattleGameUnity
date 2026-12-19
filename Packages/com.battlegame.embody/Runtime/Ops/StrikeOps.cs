using System;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Matter;
using Battle.Numerics;

namespace Battle.Embody
{
    /// <summary>
    /// Tay chân và đồ ném của cơ thể trúng võ sĩ. Module Anatomy chỉ biết những cơ thể khác và đã tự gây vết thương trên chúng; ở
    /// đây lo phần của game: máu, cú hất, choáng, và đánh được cả võ sĩ không có thân giải phẫu lẫn boss.
    /// </summary>
    sealed class StrikeOps : IBodyExtension
    {
        const int Gold = 0xffd27a;
        readonly EmbodyWorld _w;
        readonly ActorWorld _a;
        readonly EmbodyDef _d;

        public StrikeOps(EmbodyWorld w)
        {
            _w = w;
            _a = w.Actors;
            _d = w.Def;
        }

        static bool Touches(double x, double y, double r, in Body b) => x + r > b.X && x - r < b.X + b.W && y + r > b.Y
            && y - r < b.Y + b.H;

        /// <summary>Tay nào kit đang dùng để niệm thì giơ về phía vùng tay của kit, thôi đấm và thôi bám.</summary>
        public void Aim(LivingBody b, in BodyInput input, double dt)
        {
            Entity e = _w.OwnerOf(b);
            if (e.IsNone || !b.Limbs.Active) return;
            Pair<Point?> casting = _w.Embodied.Get(e).Casting;
            foreach (Side side in Sides.All)
            {
                if (!(casting[side] is Point to) || b.Grasp[side] != null || !_w.Anatomy.ArmUsable(b, side)) continue;
                Joint shoulder = b.Skeleton.Joints.Shoulder[side];
                LimbTrack arm = b.Limbs.Arms[side];
                double dx = to.X - shoulder.Wx;
                double dy = to.Y - shoulder.Wy;
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                double r = DMath.Min(_w.Anatomy.ArmLength(b, side) + .75, d);
                arm.Target = new Point(shoulder.Wx + dx / d * r, shoulder.Wy + dy / d * r);
                arm.Grip = null;
                arm.Reach = null;
                arm.Charge = 0;
            }
        }

        public void Struck(LivingBody b, in BodyInput input, double dt)
        {
            if (!b.Limbs.Active || !input.Limbs.Enabled) return;
            Entity me = _w.OwnerOf(b);
            if (me.IsNone) return;
            ref Embodied m = ref _w.Embodied.Get(me);
            foreach (Side side in Sides.All)
            {
                m.HandWait[side] = DMath.Max(0, m.HandWait[side] - dt);
                m.FootWait[side] = DMath.Max(0, m.FootWait[side] - dt);
            }
            if (b.Limbs.Mantle != null || b.Limbs.Hop != null || !_a.Bout.Fighting) return;
            foreach (Side side in Sides.All) Strike(me, b, b.Limbs.Arms[side], ContactKind.Hand, ref m.HandWait);
            foreach (Side side in Sides.All) Strike(me, b, b.Limbs.Legs[side], ContactKind.Foot, ref m.FootWait);
        }

        void Strike(Entity me, LivingBody b, LimbTrack limb, ContactKind kind, ref Pair<double> wait)
        {
            bool hand = kind == ContactKind.Hand;
            if (!limb.Active || limb.Grip != null || limb.Reach != null || wait[limb.Side] > 0 || hand && b.Grasp.Busy[limb.Side]) return;
            if (!_w.Anatomy.StrikeForce(b, limb, kind, out double force, out bool charged)) return;
            double radius = hand ? _d.HandRadius : _d.FootRadius;
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity foe = _a.Characters[n];
                if (!_a.IsEnemy(me, foe) || !Touches(limb.Wx, limb.Wy, radius, _a.Bodies.Get(foe))) continue;
                int dir = DMath.SignOr(limb.Vx, b.Face);
                wait[limb.Side] = _d.LimbCooldown;
                if (!_w.Land(foe, _d.LimbBlow.BlowOf(force, dir, hand ? 1 : _d.KickFactor))) return;
                limb.HitCooldown = DMath.Max(limb.HitCooldown, .16);
                b.Limbs.StrikeCount++;
                b.Limbs.LastStrikeForce = force;
                _w.Host.Note(charged ? "ĐÒN TỤ LỰC" : Name(hand, limb.Side), limb.Wx, limb.Wy - 2, Gold);
                _w.Host.HitSparks(limb.Wx, limb.Wy, dir);
                _w.Anatomy.Recoil(b, limb, kind, dir, force);
                _a.Fx.HitStop(2);
                return;                                                 // mỗi lần vung một chi chỉ trúng một người
            }
        }

        static string Name(bool hand, Side side) =>
            hand ? side == Side.Front ? "ĐẤM TAY TRƯỚC" : "ĐẤM TAY SAU" : side == Side.Front ? "ĐÁ CHÂN TRƯỚC" : "ĐÁ CHÂN SAU";

        /// <summary>Nắm đất đá đang bay trúng ai thì vỡ ra ở đó.</summary>
        public void ThrownHits()
        {
            if (!_a.Bout.Fighting) return;
            foreach (Clump c in _w.Anatomy.Clumps)
            {
                if (c.Dead || c.HeldBy != null || c.Carry?.ThrownBy == null) continue;
                Entity by = _w.OwnerOf(c.Carry.ThrownBy);
                double speed = DMath.Hypot(c.Vx, c.Vy);
                if (by.IsNone || speed < _d.ThrownMinSpeed) continue;
                for (int n = 0; n < _a.Characters.Count; n++)
                {
                    Entity foe = _a.Characters[n];
                    if (!_a.IsEnemy(by, foe) || !Touches(c.Wx, c.Wy, c.Radius + .6, _a.Bodies.Get(foe))) continue;
                    double force = DMath.Clamp(speed * c.MassKg * _d.ThrownImpact, _d.ThrownForce[0], _d.ThrownForce[1]);
                    _w.Land(foe, _d.ThrownBlow.BlowOf(force, DMath.Sign(c.Vx)));
                    _w.Host.Note("NÉM TRÚNG", c.Wx, c.Wy - 2, Gold);
                    _w.Anatomy.Burst(c);
                    break;
                }
            }
        }
    }
}
