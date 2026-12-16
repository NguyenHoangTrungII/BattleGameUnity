using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using Battle.State;
using static Battle.Matter.GridSpec;

namespace Battle.Elements
{
    /// <summary>
    /// NƯỚC · Lam. Kéo dòng nước THẬT trên sân để tích THUỶ LƯU (Thuỷ Đao sắc hơn, Nổ Sóng rộng hơn), làm đất khô ngấm thành
    /// bùn khoá bước chân, và giam đối thủ trong Ngục Nước.
    /// </summary>
    public sealed class WaterKit : ElementKit
    {
        static readonly byte[] Sources = { Mat.Water, Mat.Steam, Mat.Mud };
        static readonly StatusDose[] Wet = { new StatusDose(Status.Wet, 3.5) };
        readonly ComponentPool<WaterHand> _pool;
        readonly double _maxHeld, _drawMana, _prisonMana, _jetMana;
        readonly int _burstAt, _prisonAt, _lanceAt;
        readonly GrainEffect _whip, _lance, _burst, _jet;
        readonly EffectBag _splash;

        public WaterKit(ElementsWorld e) : base(e, Element.Water)
        {
            _pool = e.World.Pool<WaterHand>();
            _maxHeld = Def.Number("maxHeld");
            _drawMana = Def.Number("drawManaPerSec");
            _prisonMana = Def.Number("prisonManaPerSec");
            _jetMana = Def.Number("jetManaPerFrame");
            _burstAt = (int)Def.Number("grainsForBurst");
            _prisonAt = (int)Def.Number("grainsForPrison");
            _lanceAt = (int)Def.Number("grainsForLance");
            _whip = Def.Grain("whip");
            _lance = Def.Grain("lance");
            _burst = Def.Grain("burst");
            _jet = Def.Grain("jet");
            _splash = Def.Effect("splash");
        }

        public ref WaterHand Of(Entity p) => ref _pool.Get(p);
        public override void Attach(Entity p) => _pool.Add(p, default);
        public override void Detach(Entity p) => _pool.Remove(p);
        public override void Reset(Entity p) => Of(p) = default;

        public override void WriteState(StateWriter w, Entity p)
        {
            ref WaterHand s = ref Of(p);
            w.I32(E.Refs.Body(s.Prisoner), "prison");
            w.F64(s.Flow, "flow");
        }

        public override void ReadState(StateReader r, Entity p)
        {
            ref WaterHand s = ref Of(p);
            s.Prisoner = E.Refs.Body(r.I32());
            s.Flow = r.F64();
        }

        Cause By(Entity p, bool silent = false) => new Cause(p, Element.Water, MotorOf(p).Face, 0, silent);

        // ---------------------------------------------------------------- bùn
        /// <summary>
        /// Lấy một hạt nước thật để thấm vào đất: hạt đang cầm trước, rồi hạt tự do trong 14 px. Không có nước thì không có bùn.
        /// </summary>
        bool TakeWater(Entity p, double x, double y)
        {
            GrainBuffer g = M.Grains;
            int best = -1;
            double near = 14 * 14;
            for (int k = 0; k < g.Count; k++)
            {
                ref Grain q = ref g.Items[k];
                if (q.Mat != Mat.Water || q.Dead) continue;
                if (q.SteeredBy == p)
                {
                    best = k;
                    break;
                }
                if (!q.SteeredBy.IsNone) continue;
                double dx = q.X - x, dy = q.Y - y, d = dx * dx + dy * dy;
                if (d < near)
                {
                    near = d;
                    best = k;
                }
            }
            if (best < 0) return false;
            g.RemoveAt(best);
            return true;
        }

        void Soak(Entity p, double cx, double cy, double r, int most)
        {
            int soaked = 0;
            Disc.Cursor it = new Disc(cx, cy, r).Cells();
            while (it.Next())
            {
                int i = it.I;
                if (soaked >= most || G.Mat[i] != Mat.Dirt || G.Dyn[i] != 0) continue;
                byte up = G.Mat[i - GW];
                if (up != Mat.Empty && up != Mat.Water && up != Mat.Mud) continue;
                if (Rnd.Next() >= .55) continue;
                if (!TakeWater(p, it.X, it.Y)) return;
                G.Set(i, Mat.Mud);
                soaked++;
            }
        }

        // ---------------------------------------------------------------- mỗi khung
        public override void Hold(Entity p, ref Hand h, in Tick tick)
        {
            ref WaterHand s = ref Of(p);
            double dt = tick.Dt;
            if (!h.Primary && s.Flow > 0) s.Flow = DMath.Max(0, s.Flow - dt * .12);
            if (!s.Prisoner.IsNone) Imprison(p, ref h, ref s, tick);
            if (h.Primary && EnergyOf(p).Mana > 1) Draw(p, ref h, ref s, tick);
            else if (h.Secondary && s.Prisoner.IsNone && EnergyOf(p).Mana >= .35) Jet(p, ref h, tick);
        }

        void Imprison(Entity p, ref Hand h, ref WaterHand s, in Tick tick)
        {
            Entity t = s.Prisoner;
            ref Energy en = ref EnergyOf(p);
            if (!h.Secondary || !A.IsAlive(t) || en.Mana < 1
                || DMath.Hypot(BodyOf(t).X - BodyOf(p).X, BodyOf(t).Y - BodyOf(p).Y) > Def.Reach + 35)
            {
                s.Prisoner = Entity.None;
                return;
            }
            en.Mana -= _prisonMana * tick.Dt;
            A.Apply(t, Status.Submerged, .16);
            ref Body b = ref BodyOf(t);
            b.Vx *= .82;
            b.Vy *= .82;
            if (tick.Frame % 4 == 0) Do.Cool(b.Cx, b.Cy, 12, 50);
        }

        /// <summary>Giữ trái: hút nước, hơi và nước trong bùn thành Roi Nước; thiếu thì lấy từ bình.</summary>
        void Draw(Entity p, ref Hand h, ref WaterHand s, in Tick tick)
        {
            ref Energy en = ref EnergyOf(p);
            en.Mana = DMath.Max(0, en.Mana - _drawMana * tick.Dt);
            int held = M.Grains.HeldBy(p), got = 0;
            if (held < _maxHeld)
            {
                Disc.Cursor it = new Disc(h.Cx, h.Cy, h.R + 18).Cells();
                while (it.Next())
                {
                    int i = it.I;
                    if (got >= 12 || held + got >= _maxHeld || G.Dyn[i] != 0 || G.Pocc[i] != 0) continue;
                    byte m = G.Mat[i];
                    if (m == Mat.Water || m == Mat.Steam)
                    {
                        int heat = G.Heat[i];
                        G.Set(i, 0);
                        got++;
                        Hands.Grab(p, it.X + .5, it.Y + .5, Mat.Water, -25, _whip, Element.Water, heat);
                    }
                    else if (m == Mat.Mud)
                    {
                        G.Set(i, Mat.Dirt);
                        got++;
                        Hands.Grab(p, it.X + .5, it.Y + .5, Mat.Water, -25, _whip, Element.Water);
                    }
                }
                if (got < 4 && held < 85 && en.Reserve >= 2.5)
                {
                    en.Reserve -= 2.5;
                    ref Body b = ref BodyOf(p);
                    for (int k = 0; k < 3; k++)
                        Hands.Grab(p, b.X + b.W / 2 + MotorOf(p).Face * 5, b.Y + 7, Mat.Water, -20, _whip, Element.Water, 0, 3.5);
                }
            }
            if (got > 0) s.Flow = DMath.Min(1, s.Flow + got * .018);
            if (tick.Frame % 3 == 0 && held > 6)
            {
                Do.Cool(h.Cx, h.Cy, h.R * .75, 95);
                if (got == 0 && held >= 18) Soak(p, h.Cx, h.Cy + 4, DMath.Max(6, h.R * .7), 3);
            }
        }

        /// <summary>Tay trống giữ phải: Vòi Nước.</summary>
        void Jet(Entity p, ref Hand h, in Tick tick)
        {
            ref Energy en = ref EnergyOf(p);
            en.Mana -= _jetMana;
            ref Body b = ref BodyOf(p);
            double px = b.X + b.W / 2;
            double py = b.Y + 7;
            double dx = h.Cx - px;
            double dy = h.Cy - py;
            double d = DMath.Or(DMath.Hypot(dx, dy), 1);
            for (int k = 0; k < 6; k++)
            {
                if (en.Reserve >= .25) en.Reserve -= .25;
                double spread = (Rnd.Next() - .5) * .14;
                double sp = 310 + Rnd.Next() * 65;
                double cs = DMath.Cos(spread);
                double sn = DMath.Sin(spread);
                M.Spawn(px + dx / d * 6, py + dy / d * 6, Mat.Water, (dx / d * cs - dy / d * sn) * sp, (dx / d * sn + dy / d * cs) * sp, p,
                    false, _jet, Element.Water);
            }
            if (tick.Frame % 4 == 0) Soak(p, h.Cx, h.Cy + 3, 8, 2);
        }

        // ---------------------------------------------------------------- bấm / nhả
        /// <summary>Đang cầm roi: trỏ trúng địch thì giam lại, không thì phóng cả dải thành Thuỷ Đao.</summary>
        public override bool SecondaryDown(Entity p, ref Hand h)
        {
            if (!h.Primary) return false;
            int held = M.Grains.HeldBy(p, Mat.Water);
            if (held < _lanceAt) return false;
            ref WaterHand s = ref Of(p);
            for (int n = 0; held >= _prisonAt && n < A.Characters.Count; n++)
            {
                Entity t = A.Characters[n];
                if (!A.IsEnemy(p, t) || !(Effects.Distance(BodyOf(t), h.Cx, h.Cy) < 16)) continue;
                s.Prisoner = t;
                h.Secondary = true;
                Fx.Ring(BodyOf(t).Cx, BodyOf(t).Cy, 18, 0x3f9bff);
                return true;
            }
            Aim m = Hands.AimFrom(p, h);
            double flow = s.Flow;
            int depth = 3 + DMath.Round(flow * 3);
            GrainBuffer grains = M.Grains;
            for (int n = 0; n < grains.Count; n++)
            {
                ref Grain g = ref grains.Items[n];
                if (g.SteeredBy != p) continue;
                g.SteeredBy = Entity.None;
                g.Owner = p;
                g.Lance = depth;
                double spread = (Rnd.Next() - .5) * .08;
                double sp = 390 + flow * 55 + Rnd.Next() * 70;
                double cs = DMath.Cos(spread);
                double sn = DMath.Sin(spread);
                g.Vx = (m.Ux * cs - m.Uy * sn) * sp;
                g.Vy = (m.Ux * sn + m.Uy * cs) * sp;
                g.Effect = _lance;
                g.Element = Element.Water;
            }
            s.Flow = DMath.Max(0, flow - .35);
            Fx.Shake(6);
            Fx.HitStop(2);
            Fx.Ring(h.Cx, h.Cy, 18 + flow * 8, 0xa9d6ff);
            Fx.Spark(h.Cx, h.Cy, 12, 0xa9d6ff);
            return true;
        }

        public override void SecondaryUp(Entity p, ref Hand h, bool live)
        {
            ref WaterHand s = ref Of(p);
            if (s.Prisoner.IsNone) return;
            s.Prisoner = Entity.None;
            if (!h.Primary) Hands.LetGo(p, false);
        }

        // ---------------------------------------------------------------- hạt quay quanh người bị giam
        Entity Captive(Entity p)
        {
            Entity t = Of(p).Prisoner;
            return A.IsAlive(t) ? t : Entity.None;
        }

        public override bool HoldsGrain(Entity p, in Grain g) => g.Mat == Mat.Water && !Captive(p).IsNone;
        public override bool KeepGrainOnLetGo(Entity p, in Grain g) => g.Mat == Mat.Water && !Of(p).Prisoner.IsNone;

        public override bool GrainTarget(Entity p, in Grain g, int frame, out double x, out double y)
        {
            x = y = 0;
            Entity t = Captive(p);
            if (t.IsNone || g.Mat != Mat.Water) return false;
            double ang = g.Angle + frame * .28;
            double r = 8 + DMath.Sin(frame * .2 + g.Angle) * 3;
            ref Body b = ref BodyOf(t);
            x = b.Cx + DMath.Cos(ang) * r;
            y = b.Cy + DMath.Sin(ang) * (r * 1.15);
            return true;
        }

        // ---------------------------------------------------------------- F · Shift
        public override void Melee(Entity p, ref Hand h, in MeleeFrame m)
        {
            ref WaterHand s = ref Of(p);
            if (M.Grains.HeldBy(p, Mat.Water) >= _burstAt)              // Nổ Sóng tại con trỏ
            {
                s.Prisoner = Entity.None;
                double flow = s.Flow, cx = h.Cx, cy = h.Cy;
                int r = DMath.Round(22 + flow * 10);
                GrainBuffer grains = M.Grains;
                for (int n = 0; n < grains.Count; n++)
                {
                    ref Grain g = ref grains.Items[n];
                    if (g.SteeredBy != p) continue;
                    g.SteeredBy = Entity.None;
                    g.Owner = p;
                    double a = Rnd.Next() * Math.PI * 2;
                    double sp = 180 + flow * 60 + Rnd.Next() * 140;
                    g.Vx = DMath.Cos(a) * sp;
                    g.Vy = DMath.Sin(a) * sp - 45;
                    g.Effect = _burst;
                    g.Element = Element.Water;
                }
                Do.Cool(cx, cy, r, 190);
                Do.Hit(cx, cy, r, 7 + flow * 3, 240 + flow * 55, 145, By(p), statuses: Wet);
                Soak(p, cx, cy + 8, r * .6, 8);
                s.Flow = DMath.Max(0, flow - .5);
                Fx.Ring(cx, cy, r + 2, 0x3f9bff);
                Fx.Shake(6);
                return;
            }
            List<Entity> foes = Do.Rent();
            Hands.FoesIn(p, m, foes);
            int face = MotorOf(p).Face;
            foreach (Entity v in foes)
                if (A.Hit(v, new Blow(7, Element.Water, face * 210, -100, .3))) A.Apply(v, Status.Wet, 3);
            Do.Return(foes);
            Do.Run(_splash, m.Cx, m.Aim.Py, By(p));
        }

        /// <summary>Lướt Sóng: để lại vệt nước thật, ai bị lướt qua thì ướt và chậm.</summary>
        public override void Mobility(Entity p, ref Hand h, in Aim m)
        {
            ref Body b = ref BodyOf(p);
            ref Motor mo = ref MotorOf(p);
            b.Vx = Clamp(m.Ux * 315, -315, 315);
            b.Vy = Clamp(m.Uy * 265 - 70, -295, 180);
            mo.Jumps = Math.Min(mo.Jumps, 1);
            for (int k = 0; k < 22; k++)
                M.Spawn(m.Px - m.Ux * 4, m.Py + 4, Mat.Water, -m.Ux * (90 + Rnd.Next() * 110) + (Rnd.Next() - .5) * 60,
                    -m.Uy * 80 + Rnd.Next() * 40, p, false, null, Element.Water);
            List<Entity> near = Do.Rent();
            Do.TargetsIn(new Disc(m.Px, m.Py, 22), p, false, near);
            foreach (Entity v in near)
            {
                A.Apply(v, Status.Wet, 3);
                A.Apply(v, Status.Slowed, 1.2);
            }
            Do.Return(near);
            Fx.Ring(m.Px, m.Py + 5, 18, 0x3f9bff);
        }

        // ---------------------------------------------------------------- bot
        public override void BotChoose(Entity p, ref Hand h, ref BotMind a, in BotView c, double roll, in Tick tick)
        {
            if (c.Distance < 34 && h.MobilityCooldown <= 0 && EnergyOf(p).Mana >= 16 && roll < .25)
            {
                Bot.PointAt(p, ref h, c.Px - c.Dir * 80, c.Py - 50);
                Hands.Mobility(p);
                a.Wait = .35;
                return;
            }
            if (roll < .62)
            {
                h.R = Rnd.Range(11, 15);
                bool found = Bot.FindMaterial(p, Sources, c.Reach - 8, out int sx, out int sy);
                BotOps.Begin(ref a, BotAct.Whip);
                a.Sub = 0;
                a.MaxT = .75 + Rnd.Next() * .45;
                a.Tx = found ? sx : c.Px + c.Dir * 24;
                a.Ty = found ? sy : c.Py;
                h.Mx = a.Tx;
                h.My = a.Ty;
                Bot.Primary(p, true);
            }
            else
            {
                h.R = 11;
                BotOps.Begin(ref a, BotAct.Jet);
                a.MaxT = .55 + Rnd.Next() * .35;
                h.Mx = c.Ox;
                h.My = c.Oy + 4;
                Bot.Secondary(p, true);
            }
        }

        public override void BotRun(Entity p, ref Hand h, ref BotMind a, in BotView c, in Tick tick)
        {
            double foeVx = BodyOf(c.Foe).Vx;
            if (a.Act == BotAct.Whip)
            {
                int held = M.Grains.HeldBy(p, Mat.Water);
                if (a.T < .32 && held < 28) Bot.MoveTo(ref h, a.Tx, a.Ty, 300, tick.Dt);
                else Bot.MoveTo(ref h, c.Ox + DMath.Sin(a.T * 8) * 14, c.Oy - 2 + DMath.Cos(a.T * 6) * 8, 320, tick.Dt);
                if (held >= 26 && DMath.Hypot(h.Cx - c.Ox, h.Cy - c.Oy) < 18 && EnergyOf(p).Mana >= 28 && Rnd.Next() < .25)
                {
                    Hands.Press(p, HandButton.Secondary);
                    if (!Of(p).Prisoner.IsNone)
                    {
                        BotOps.Begin(ref a, BotAct.Prison);
                        a.MaxT = .95 + Rnd.Next() * .4;
                        return;
                    }
                }
                if (a.T > a.MaxT || EnergyOf(p).Mana < 8)
                {
                    if (held >= 14)
                    {
                        Bot.PointAt(p, ref h, c.Ox + foeVx * .14, c.Oy - 4);
                        if (DMath.Hypot(h.Cx - c.Ox, h.Cy - c.Oy) < 26 && h.MeleeCooldown <= 0 && Rnd.Next() < .45) Hands.Melee(p);
                        else Hands.Press(p, HandButton.Secondary);
                    }
                    Bot.Stop(p, .32, .58);
                }
            }
            else if (a.Act == BotAct.Prison)
            {
                Bot.MoveTo(ref h, c.Ox, c.Oy, 260, tick.Dt);
                if (Of(p).Prisoner.IsNone || a.T > a.MaxT || EnergyOf(p).Mana < 10) Bot.Stop(p, .45, .75);
            }
            else if (a.Act == BotAct.Jet)
            {
                Bot.MoveTo(ref h, c.Ox + foeVx * .12, c.Oy + 2, 280, tick.Dt);
                if (a.T > a.MaxT || EnergyOf(p).Mana < 8) Bot.Stop(p, .3, .55);
            }
        }
    }
}
