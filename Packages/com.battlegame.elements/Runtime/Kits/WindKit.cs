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
    /// GIÓ · Phong. Không tạo vật chất: mượn chính đòn địch. Phản khối đá và Hoả Cầu với tốc độ +30 %, mỗi lần phản thì hồi mana
    /// và làm mới Khinh Công; Lốc Xoáy cướp mọi thứ trên sân rồi bắn ngược ra.
    /// </summary>
    public sealed class WindKit : ElementKit
    {
        readonly ComponentPool<WindHand> _pool;
        readonly double _paintMana, _vortexMana, _bladeMana, _counterMana, _counterBoost, _palm;
        readonly EffectBag _palmGust, _dashGust;

        public WindKit(ElementsWorld e) : base(e, Element.Wind)
        {
            _pool = e.World.Pool<WindHand>();
            _paintMana = Def.Number("paintManaPerSec");
            _vortexMana = Def.Number("vortexManaPerSec");
            _bladeMana = Def.Number("bladeMana");
            _counterMana = Def.Number("counterManaGain");
            _counterBoost = Def.Number("counterSpeedBoost");
            _palm = Def.Number("palmDamage");
            _palmGust = Def.Effect("palm");
            _dashGust = Def.Effect("dash");
        }

        public ref WindHand Of(Entity p) => ref _pool.Get(p);
        public override void Attach(Entity p) => _pool.Add(p, default);
        public override void Detach(Entity p) => _pool.Remove(p);
        public override void Reset(Entity p) => Of(p) = default;

        public override void WriteState(StateWriter w, Entity p)
        {
            ref WindHand s = ref Of(p);
            w.F64(s.Vortex, "vortex");
            w.I32(s.Caught, "vortexCaught");
            w.F64(s.CounterFlash, "counterFlash");
        }

        public override void ReadState(StateReader r, Entity p)
        {
            ref WindHand s = ref Of(p);
            s.Vortex = r.F64();
            s.Caught = r.I32();
            s.CounterFlash = r.F64();
        }

        Cause By(Entity p, bool silent = false) => new Cause(p, Element.Wind, MotorOf(p).Face, 0, silent);

        /// <summary>Thưởng khi phản được đòn của người khác.</summary>
        void Reward(Entity p, ref Hand h, double x, double y)
        {
            ref Energy en = ref EnergyOf(p);
            en.Mana = DMath.Min(en.MaxMana, en.Mana + _counterMana);
            h.MobilityCooldown = 0;
            Of(p).CounterFlash = .65;
            Fx.Ring(x, y, 24, 0xe4fff8);
            Fx.Spark(x, y, 12, 0xe4fff8);
        }

        // ---------------------------------------------------------------- mỗi khung
        public override void Hold(Entity p, ref Hand h, in Tick tick)
        {
            ref WindHand s = ref Of(p);
            if (s.CounterFlash > 0) s.CounterFlash = DMath.Max(0, s.CounterFlash - tick.Dt);
            if (h.Primary && EnergyOf(p).Mana > .5) Paint(p, ref h, tick);
            else if (h.Secondary && EnergyOf(p).Mana > .5) Vortex(p, ref h, ref s, tick.Dt);
        }

        /// <summary>Giữ trái: vẽ luồng gió theo đường tay quẹt; khối và đạn trong luồng bị bẻ lái, quẹt nhanh thì cướp luôn.</summary>
        void Paint(Entity p, ref Hand h, in Tick tick)
        {
            double dt = tick.Dt;
            ref Energy en = ref EnergyOf(p);
            en.Mana = DMath.Max(0, en.Mana - _paintMana * dt);
            Hands.Flick(h, out double fx, out double fy);
            double sp = DMath.Hypot(fx, fy), vx, vy;
            if (sp > 24)
            {
                double g = Clamp(sp * 1.6, 260, 580);
                vx = fx / sp * g;
                vy = fy / sp * g;
            }
            else
            {
                Aim m = Hands.AimFrom(p, h);
                vx = m.Ux * 400;
                vy = m.Uy * 400;
            }
            double r = h.R + 8;
            int steps = Math.Max(1, Math.Min(8, DMath.Ceil(DMath.Hypot(h.Cx - h.Px, h.Cy - h.Py) / 5)));
            for (int s = 0; s <= steps; s++)
            {
                double sx = DMath.Lerp(h.Px, h.Cx, (double)s / steps);
                double sy = DMath.Lerp(h.Py, h.Cy, (double)s / steps);
                for (int gy = Math.Max(0, DMath.Floor((sy - r) / FS)); gy <= Math.Min(FH - 1, DMath.Floor((sy + r) / FS)); gy++)
                    for (int gx = Math.Max(1, DMath.Floor((sx - r) / FS)); gx <= Math.Min(FW - 2, DMath.Floor((sx + r) / FS)); gx++)
                    {
                        int px = gx * FS + 2, py = gy * FS + 2;
                        double dx = px - sx, dy = py - sy;
                        if (dx * dx + dy * dy <= r * r) M.Force.Write(px, py, vx, vy);
                    }
            }
            ComponentPool<Chunk> chunks = M.Chunks.Pool;
            for (int n = 0; n < chunks.Count; n++)
            {
                ref Chunk c = ref chunks.Get(chunks[n]);
                if (c.Dead || !c.HeldBy.IsNone) continue;
                double cx = c.Cx, cy = c.Cy;
                if (DMath.Hypot(cx - h.Cx, cy - h.Cy) >= r + 12) continue;
                bool foreign = c.Owner != p;
                c.Vx += (vx * .82 - c.Vx) * DMath.Min(1, dt * 11);
                c.Vy += (vy * .82 - c.Vy) * DMath.Min(1, dt * 11);
                if (sp > 120)
                {
                    c.Owner = p;
                    c.Hit.Clear();
                    if (foreign) Reward(p, ref h, cx, cy);
                }
            }
            for (int n = 0; n < E.ShotPool.Count; n++)
            {
                ref Shot q = ref E.ShotPool.Get(E.ShotPool[n]);
                if (!E.Shots.Stealable(q, p, h.Cx, h.Cy, r + 10)) continue;
                q.Vx += vx * dt * 16;
                q.Vy += vy * dt * 16;
                if (!(sp > 140)) continue;
                q.Owner = p;
                q.Dir = q.Vx > 0 ? 1 : q.Vx < 0 ? -1 : MotorOf(p).Face;
                q.Amplified = true;
                if (q.Charge >= 0) q.Charge = DMath.Min(1.4, q.Charge + .2);
                Reward(p, ref h, q.X, q.Y);
            }
            if (tick.Frame % 2 == 0)
            {
                double v = DMath.Or(DMath.Hypot(vx, vy), 1);
                Fx.Streak(h.Cx, h.Cy, h.Cx + vx / v * 18, h.Cy + vy / v * 18, .18, r * .55);
            }
        }

        /// <summary>Giữ phải: Lốc Xoáy hút người, khối và hạt xoay quanh tay.</summary>
        void Vortex(Entity p, ref Hand h, ref WindHand s, double dt)
        {
            ref Energy en = ref EnergyOf(p);
            en.Mana = DMath.Max(0, en.Mana - _vortexMana * dt);
            s.Vortex = DMath.Min(1.6, s.Vortex + dt);
            double r = h.R + 22;
            int caught = 0;
            Do.Force(h.Cx, h.Cy, r, 440, 0, Effects.Flow.Inward);
            ComponentPool<Chunk> chunks = M.Chunks.Pool;
            for (int n = 0; n < chunks.Count; n++)
            {
                ref Chunk c = ref chunks.Get(chunks[n]);
                if (c.Dead || !c.HeldBy.IsNone) continue;
                double dx = h.Cx - c.Cx;
                double dy = h.Cy - c.Cy;
                double d = DMath.Hypot(dx, dy);
                if (d >= r + 18 || d <= 1) continue;
                double pull = 360 * dt / (1 + c.Live / 45.0);
                c.Vx += dx / d * pull - dy / d * pull * .45;
                c.Vy += dy / d * pull + dx / d * pull * .45 - M.Rules.Gravity * dt * .7;
                caught += 12;
            }
            GrainBuffer grains = M.Grains;
            for (int n = 0; n < grains.Count; n++)
            {
                ref Grain g = ref grains.Items[n];
                if (!g.SteeredBy.IsNone) continue;
                double dx = h.Cx - g.X;
                double dy = h.Cy - g.Y;
                double d = DMath.Hypot(dx, dy);
                if (!(d < r + 14 && d > 1)) continue;
                g.Vx += (dx / d * 500 - dy / d * 260) * dt;
                g.Vy += (dy / d * 500 + dx / d * 260) * dt;
                caught++;
            }
            s.Caught = Math.Max(s.Caught, caught);
            Fx.SparkIn(h.Cx - r / 2, h.Cy - r / 2, r, r, 1, 0xe4fff8, 0, .5, .75);
        }

        // ---------------------------------------------------------------- thả nút
        /// <summary>Thả phải: Nổ Áp Lực, bắn mọi thứ cướp được ra ngoài.</summary>
        public override void SecondaryUp(Entity p, ref Hand h, bool live)
        {
            ref WindHand s = ref Of(p);
            if (live && s.Vortex > .15)
            {
                double r = h.R + 22;
                double loot = DMath.Min(5, s.Caught * .12);
                double hx = h.Cx;
                double hy = h.Cy;
                Do.Force(hx, hy, r, 560, 110, Effects.Flow.Outward);
                Do.Hit(hx, hy, h.R + 18, 6 + s.Vortex * 4 + loot, 340, 185, By(p), .4);
                ComponentPool<Chunk> chunks = M.Chunks.Pool;
                for (int n = 0; n < chunks.Count; n++)
                {
                    ref Chunk c = ref chunks.Get(chunks[n]);
                    if (c.Dead || !c.HeldBy.IsNone) continue;
                    double cx = c.Cx;
                    double cy = c.Cy;
                    double d = DMath.Or(DMath.Hypot(cx - hx, cy - hy), 1);
                    if (d >= r + 16) continue;
                    c.Owner = p;
                    c.Vx = (cx - hx) / d * 380;
                    c.Vy = (cy - hy) / d * 380 - 95;
                    c.Hit.Clear();
                    c.Crush.Clear();
                }
                GrainBuffer grains = M.Grains;
                for (int n = 0; n < grains.Count; n++)
                {
                    ref Grain g = ref grains.Items[n];
                    if (!g.SteeredBy.IsNone) continue;
                    double d = DMath.Hypot(g.X - hx, g.Y - hy);
                    if (!(d < r + 12)) continue;
                    d = DMath.Or(d, 1);
                    g.Owner = p;
                    g.Vx = (g.X - hx) / d * 350;
                    g.Vy = (g.Y - hy) / d * 350 - 60;
                }
                Fx.Ring(hx, hy, r, 0xe4fff8);
                Fx.HitStop(2);
                Fx.Shake(7);
                Fx.Spark(hx, hy, 16, 0xe4fff8);
            }
            s.Vortex = 0;
            s.Caught = 0;
        }

        /// <summary>Vẩy nhanh thả trái: Phong Nhận.</summary>
        public override void LetGo(Entity p, ref Hand h, in Release g)
        {
            if (g.Interrupted || g.Speed <= 135 || EnergyOf(p).Mana < _bladeMana) return;
            EnergyOf(p).Mana -= _bladeMana;
            double power = Clamp((g.Speed - 120) / 280, .2, 1);
            double v = 360 + power * 90;
            E.Shots.Fire(ShotKind.WindBlade, p, h.Cx, h.Cy, g.Vx / g.Speed * v, g.Vy / g.Speed * v, 6 + power * 4, .48 + power * .18, -1,
                power);
            Fx.Spark(h.Cx, h.Cy, 6, 0xe4fff8, 0, .5);
        }

        // ---------------------------------------------------------------- F · Shift
        /// <summary>Chưởng Phong: hất ngược khối, đạn, hạt trước mặt và đánh địch.</summary>
        public override void Melee(Entity p, ref Hand h, in MeleeFrame f)
        {
            Aim m = f.Aim;
            double x = m.Px + m.Ux * 16, y = m.Py + m.Uy * 16;
            bool countered = false;
            Do.Run(_palmGust, x, y, By(p));
            ComponentPool<Chunk> chunks = M.Chunks.Pool;
            for (int n = 0; n < chunks.Count; n++)
            {
                ref Chunk c = ref chunks.Get(chunks[n]);
                if (c.Dead || !c.HeldBy.IsNone) continue;
                double cx = c.Cx, cy = c.Cy;
                if (!(DMath.Hypot(cx - x, cy - y) < 34)) continue;
                double v = DMath.Min(480, DMath.Max(380, DMath.Hypot(c.Vx, c.Vy) * _counterBoost));
                c.Owner = p;
                c.Vx = m.Ux * v;
                c.Vy = m.Uy * v - 70;
                c.Hit.Clear();
                c.Crush.Clear();
                countered = true;
                Reward(p, ref h, cx, cy);
                Fx.HitStop(3);
            }
            for (int n = 0; n < E.ShotPool.Count; n++)
            {
                ref Shot s = ref E.ShotPool.Get(E.ShotPool[n]);
                if (!E.Shots.Stealable(s, p, x, y, 32)) continue;
                double v = DMath.Min(500, DMath.Max(380, DMath.Hypot(s.Vx, s.Vy) * _counterBoost));
                s.Owner = p;
                s.Vx = m.Ux * v;
                s.Vy = m.Uy * v - 30;
                s.Dir = s.Vx > 0 ? 1 : s.Vx < 0 ? -1 : MotorOf(p).Face;
                s.Amplified = true;
                if (s.Charge >= 0) s.Charge = DMath.Min(1.4, s.Charge + .25);
                countered = true;
                Reward(p, ref h, s.X, s.Y);
                Fx.HitStop(3);
            }
            GrainBuffer grains = M.Grains;
            for (int n = 0; n < grains.Count; n++)
            {
                ref Grain g = ref grains.Items[n];
                if (g.SteeredBy.IsNone && DMath.Hypot(g.X - x, g.Y - y) < 30)
                {
                    g.Owner = p;
                    g.Vx = m.Ux * 360 + (Rnd.Next() - .5) * 60;
                    g.Vy = m.Uy * 360 - 40;
                }
            }
            List<Entity> near = Do.Rent();
            Do.TargetsIn(new Disc(x, y, 24), p, true, near);
            foreach (Entity v in near)
                if (A.Hit(v, new Blow(_palm, Element.Wind, m.Ux * 320, DMath.Min(-90, m.Uy * 240 - 80), .38))) Fx.HitStop(2);
            Do.Return(near);
            Fx.Ring(x, y, countered ? 32 : 26, countered ? 0xffffff : 0x8fe3d0);
            Fx.Streak(m.Px, m.Py, m.Px + m.Ux * 30, m.Py + m.Uy * 30);
        }

        /// <summary>Khinh Công: lướt rất nhanh, có lại đủ hai nhịp nhảy.</summary>
        public override void Mobility(Entity p, ref Hand h, in Aim m)
        {
            ref Body b = ref BodyOf(p);
            b.Vx = Clamp(m.Ux * 360, -360, 360);
            b.Vy = Clamp(m.Uy * 310 - 65, -320, 200);
            MotorOf(p).Jumps = 0;
            Do.Run(_dashGust, m.Px, m.Py, By(p, true));
            Fx.Streak(m.Px, m.Py, m.Px - m.Ux * 26, m.Py - m.Uy * 26, .22);
            Fx.Ring(m.Px, m.Py, 20, 0x8fe3d0);
        }

        // ---------------------------------------------------------------- bot
        public override bool BotReact(Entity p, ref Hand h, ref BotMind a, in BotView c, in Tick tick)
        {
            if (!c.Threat.Any || EnergyOf(p).Mana < 8) return false;
            if (c.Threat.Distance < 34 && h.MeleeCooldown <= 0)
            {
                Bot.PointAt(p, ref h, c.Ox, c.Oy);
                Hands.Melee(p);
                a.Wait = .25;
                return true;
            }
            if (!(c.Threat.Distance < c.Reach - 8)) return false;
            BotOps.Begin(ref a, BotAct.Reflect);
            a.Tx = c.Threat.X;
            a.Ty = c.Threat.Y;
            h.Mx = c.Threat.X;
            h.My = c.Threat.Y;
            Bot.Primary(p, true);
            return true;
        }

        public override void BotChoose(Entity p, ref Hand h, ref BotMind a, in BotView c, double roll, in Tick tick)
        {
            if (h.MobilityCooldown <= 0 && EnergyOf(p).Mana >= 18 && roll < .22)
            {
                Bot.PointAt(p, ref h, c.Px + (c.Distance > 100 ? c.Dir : -c.Dir) * 85, c.Py - 55);
                Hands.Mobility(p);
                a.Wait = .35;
                return;
            }
            if (roll < .62)
            {
                h.R = 12;
                BotOps.Begin(ref a, BotAct.Blade);
                h.Mx = c.Px + c.Dir * 18;
                h.My = c.Py - 10 + (Rnd.Next() - .5) * 16;
                Bot.Primary(p, true);
                return;
            }
            h.R = Rnd.Range(11, 15);
            BotOps.Begin(ref a, BotAct.Vortex);
            a.MaxT = .7 + Rnd.Next() * .4;
            h.Mx = Clamp(c.Ox, c.Px - c.Reach + 12, c.Px + c.Reach - 12);
            h.My = Clamp(c.Oy, c.Py - c.Reach + 12, c.Py + c.Reach - 12);
            Bot.Secondary(p, true);
        }

        public override void BotRun(Entity p, ref Hand h, ref BotMind a, in BotView c, in Tick tick)
        {
            if (a.Act == BotAct.Reflect)
            {
                Bot.MoveTo(ref h, c.Ox, c.Oy - 10, 520, tick.Dt);
                if (a.T > .18) Bot.Stop(p, .2, .4);
            }
            else if (a.Act == BotAct.Blade)
            {
                Bot.MoveTo(ref h, c.Ox + BodyOf(c.Foe).Vx * .14, c.Oy - 4, 520, tick.Dt);
                if (a.T > .17) Bot.Stop(p, .28, .55);
            }
            else if (a.Act == BotAct.Vortex)
            {
                Bot.MoveTo(ref h, c.Ox, c.Oy - 4, 240, tick.Dt);
                if (a.T > a.MaxT || EnergyOf(p).Mana < 10) Bot.Stop(p, .4, .7);
            }
        }
    }

    /// <summary>Phong Nhận: lưỡi gió xuyên người (mỗi người một lần), chém đứt dây leo, để lại luồng gió sau lưng.</summary>
    sealed class WindBlade : ShotBehaviour
    {
        readonly ElementsWorld _e;
        readonly MatterWorld _m;

        public WindBlade(ElementsWorld e) : base(ShotKind.WindBlade, deflectable: false, ridesWind: false)
        {
            _e = e;
            _m = e.Matter;
        }

        public override void Step(ref Shot s, in Tick tick)
        {
            double dt = tick.Dt;
            s.Life -= dt;
            int n = Math.Max(1, DMath.Ceil(DMath.Hypot(s.Vx, s.Vy) * dt * .5));
            CellGrid g = _m.Cells;
            ActorWorld a = _e.Actors;
            for (int k = 0; k < n && s.Life > 0; k++)
            {
                s.X += s.Vx * dt / n;
                s.Y += s.Vy * dt / n;
                int ix = DMath.Floor(s.X), iy = DMath.Floor(s.Y);
                if (ix < 4 || ix >= GW - 4 || iy < 1 || iy >= GH - 1)
                {
                    s.Life = 0;
                    break;
                }
                bool sliced = false;
                for (int y = iy - 2; y <= iy + 2; y++) for (int x = ix - 2; x <= ix + 2; x++)
                        if (x >= 4 && x < GW - 4 && y >= 1 && y < GH - 1 && g.Mat[y * GW + x] == Mat.Vine)
                        {
                            g.Set(y * GW + x, 0);
                            sliced = true;
                        }
                if (sliced) _m.Fx.Spark(s.X, s.Y, 4, 0x7ae891, -20);
                byte kind = _m.Table.Kind[g.Mat[iy * GW + ix]];
                if (kind == 1 || kind == 2)
                {
                    _m.Fx.Spark(s.X, s.Y, 8, 0xe4fff8);
                    s.Life = 0;
                    break;
                }
                _m.Force.Write(s.X, s.Y, s.Vx * 1.15, s.Vy * 1.15 - 40);
                for (int q = 0; q < a.Characters.Count; q++)
                {
                    Entity f = a.Characters[q];
                    if (!a.IsEnemy(s.Owner, f) || s.Hit.Contains(f) || Effects.Distance(a.Bodies.Get(f), s.X, s.Y) > s.R) continue;
                    s.Hit.Add(f);
                    if (a.Hit(f, new Blow(5 + s.Power * 5, Element.Wind, s.Vx * .65, DMath.Min(-75, s.Vy * .5 - 50), .3))) _m.Fx.HitStop(2);
                    _m.Fx.Spark(s.X, s.Y, 10, 0xe4fff8);
                }
            }
            _m.Fx.Spark(s.X, s.Y, 1, 0xe4fff8, 0, .3, .65);
            if (s.Life <= 0) s.Dead = true;
        }
    }
}
