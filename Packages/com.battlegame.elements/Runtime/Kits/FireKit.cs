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
    /// LỬA · Viêm. Không giáp, không tường: càng ép nhiệt (đốt địch, cướp lửa và dung nham, nung đá) càng tích NHIỆT TÍCH, và
    /// Nhiệt Tích làm mọi vụ nổ mạnh lên. Đánh trúng người đang Cháy thì kích nổ dây chuyền.
    /// </summary>
    public sealed class FireKit : ElementKit
    {
        static readonly StatusDose[] Burn2 = { new StatusDose(Status.Burning, 2) }, Burn3 = { new StatusDose(Status.Burning, 3) };
        readonly ComponentPool<FireHand> _pool;
        readonly double _maxHeld, _drawMana, _chargeRate, _focusMana, _meltAt, _meltAfter, _chainDamage, _punch, _punchBurning;
        readonly GrainEffect _flame, _lava;
        readonly EffectBag _punchFire, _chainFire, _igniteFire;

        public FireKit(ElementsWorld e) : base(e, Element.Fire)
        {
            _pool = e.World.Pool<FireHand>();
            _maxHeld = Def.Number("maxHeld");
            _drawMana = Def.Number("drawManaPerSec");
            _chargeRate = Def.Number("chargePerSec");
            _focusMana = Def.Number("focusManaPerSec");
            _meltAt = Def.Number("meltAt");
            _meltAfter = Def.Number("meltAfterSec");
            _chainDamage = Def.Number("chainDamage");
            _punch = Def.Number("punchDamage");
            _punchBurning = Def.Number("punchDamageOnBurning");
            _flame = Def.Grain("flame");
            _lava = Def.Grain("lava");
            _punchFire = Def.Effect("punch");
            _chainFire = Def.Effect("chain");
            _igniteFire = Def.Effect("ignite");
        }

        public ref FireHand Of(Entity p) => ref _pool.Get(p);
        public double MeltAfter => _meltAfter;
        public override void Attach(Entity p) => _pool.Add(p, default);
        public override void Detach(Entity p) => _pool.Remove(p);
        public override void Reset(Entity p) => Of(p) = default;

        public override void WriteState(StateWriter w, Entity p)
        {
            ref FireHand f = ref Of(p);
            w.F64(f.Charge, "charge");
            w.F64(f.Heat, "heat");
            w.F64(f.Overheat, "overheat");
        }

        public override void ReadState(StateReader r, Entity p)
        {
            ref FireHand f = ref Of(p);
            f.Charge = r.F64();
            f.Heat = r.F64();
            f.Overheat = r.F64();
        }

        /// <summary>Cộng Nhiệt Tích (0..1) cho người này nếu đang cầm kit Lửa.</summary>
        public void Stoke(Entity p, double amount)
        {
            if (_pool.Has(p))
            {
                ref FireHand f = ref Of(p);
                f.Overheat = Clamp(f.Overheat + amount, 0, 1);
            }
        }

        Cause By(Entity p, bool silent = false) => new Cause(p, Element.Fire, MotorOf(p).Face, 0, silent);

        // ---------------------------------------------------------------- mỗi khung
        public override void Hold(Entity p, ref Hand h, in Tick tick)
        {
            ref FireHand f = ref Of(p);
            double dt = tick.Dt;
            if (A.Statuses.Get(p).Has(Status.Wet)) f.Overheat = DMath.Max(0, f.Overheat - dt * .5);
            else if (!h.Primary && !h.Secondary && f.Overheat > 0) f.Overheat = DMath.Max(0, f.Overheat - dt * .1);
            if (f.Overheat > .35)
            {
                Body b = BodyOf(p);
                Fx.SparkIn(b.X, b.Y, b.W, b.H, 1, 0xffd27a, -35, .4, f.Overheat * .45);
            }
            if (h.Primary && EnergyOf(p).Mana > 1) Draw(p, ref h, ref f, dt);
            else if (h.Secondary && EnergyOf(p).Mana > 1) Focus(p, ref h, ref f, dt);
        }

        /// <summary>Giữ trái: cướp lửa và dung nham quanh tay, thêm lửa của mình, thành Hoả Xà.</summary>
        void Draw(Entity p, ref Hand h, ref FireHand f, double dt)
        {
            ref Energy en = ref EnergyOf(p);
            en.Mana = DMath.Max(0, en.Mana - _drawMana * dt);
            f.Charge = DMath.Min(1, f.Charge + dt * _chargeRate);
            int held = M.Grains.HeldBy(p), got = 0;
            Disc.Cursor it = new Disc(h.Cx, h.Cy, h.R + 14).Cells();
            while (it.Next())
            {
                int i = it.I;
                if (got >= 8 || held + got >= _maxHeld || G.Dyn[i] != 0) continue;
                byte m = G.Mat[i];
                if (m != Mat.Fire && m != Mat.Lava) continue;
                G.Set(i, 0);
                got++;
                Hands.Grab(p, it.X + .5, it.Y + .5, m, -20, m == Mat.Lava ? _lava : _flame, Element.Fire, 255,
                    life: m == Mat.Fire ? 85 : -1);
            }
            if (got > 0) Stoke(p, got * .025);
            if (held < 45)
                for (int k = 0; k < 3; k++)
                {
                    ref Body b = ref BodyOf(p);
                    Hands.Grab(p, b.X + b.W / 2 + MotorOf(p).Face * 5, b.Y + 7, Mat.Fire, -15, _flame, Element.Fire, 220, life: 50);
                }
            double cx = h.Cx, cy = h.Cy;
            Do.Heat(cx, cy, DMath.Max(6, h.R * .85), 225);
            Do.Place(cx, cy, Mat.Fire, 2, DMath.Max(4, h.R * .5), new LifeRange(30, 55));
            List<Entity> near = Do.Rent();
            Do.TargetsIn(new Disc(cx, cy, h.R * .8), p, false, near);
            foreach (Entity v in near)
            {
                A.Chip(v, 10 * dt, Element.Fire);
                A.Apply(v, Status.Burning, 1.5);
                Stoke(p, dt * .45);
            }
            Do.Return(near);
        }

        /// <summary>Giữ phải: dồn nhiệt vào một điểm; đủ lâu thì đá, đất, sỏi chảy thành dung nham.</summary>
        void Focus(Entity p, ref Hand h, ref FireHand f, double dt)
        {
            ref Energy en = ref EnergyOf(p);
            en.Mana = DMath.Max(0, en.Mana - _focusMana * dt);
            double oh = f.Overheat;
            f.Heat = DMath.Min(1.5, f.Heat + dt * (1 + oh * .45));
            Do.Heat(h.Cx, h.Cy, h.R + 2, 255, stack: true);
            if (f.Heat > _meltAfter * (1 - oh * .3))
            {
                int melted = 0, most = 5 + DMath.Round(oh * 3);
                Disc.Cursor it = new Disc(h.Cx, h.Cy, DMath.Max(4, h.R * .7)).Cells();
                while (it.Next())
                {
                    int i = it.I;
                    if (melted >= most || G.Dyn[i] != 0) continue;
                    byte m = G.Mat[i];
                    if ((m == Mat.Stone || m == Mat.Gravel || m == Mat.Dirt) && G.Heat[i] >= _meltAt - oh * 25
                        && Rnd.Next() < .28 + oh * .18)
                    {
                        G.Set(i, Mat.Lava);
                        G.Heat[i] = 255;
                        melted++;
                    }
                }
                if (melted > 0)
                {
                    Stoke(p, melted * .04);
                    Fx.Shake(2);
                }
            }
            Fx.SparkIn(h.Cx - h.R / 2, h.Cy - h.R / 2, h.R, h.R, 1, 0xffd27a, -40, 1, .75);
        }

        // ---------------------------------------------------------------- bấm / nhả
        /// <summary>Đang cầm Hoả Xà mà bấm phải: cả dải lửa nổ tại chỗ.</summary>
        public override bool SecondaryDown(Entity p, ref Hand h)
        {
            ref FireHand f = ref Of(p);
            if (!h.Primary || f.Charge <= .12) return false;
            double pow = f.Charge + f.Overheat * .35;
            double cx = h.Cx;
            double cy = h.Cy;
            f.Charge = 0;
            GrainBuffer grains = M.Grains;
            for (int n = 0; n < grains.Count; n++)
            {
                ref Grain g = ref grains.Items[n];
                if (g.SteeredBy != p) continue;
                g.SteeredBy = Entity.None;
                g.Owner = p;
                double a = Rnd.Next() * Math.PI * 2;
                double sp = 140 + Rnd.Next() * 140;
                g.Vx = DMath.Cos(a) * sp;
                g.Vy = DMath.Sin(a) * sp - 40;
            }
            Do.Heat(cx, cy, 14 + pow * 8, 240);
            M.Carve(DMath.Round(cx), DMath.Round(cy), 7 + pow * 4, 2.2, .4, 120);
            Do.Place(cx, cy, Mat.Fire, DMath.Round(18 + pow * 24), 8 + pow * 4, new LifeRange(45, 90));
            Do.Hit(cx, cy, 14 + pow * 9, 6 + pow * 10, 230, 150, By(p), statuses: Burn3);
            Do.Flash(cx, cy, Element.Fire);
            if (Do.Landed.Count > 0) Stoke(p, .25);
            Fx.Ring(cx, cy, 18 + pow * 10, 0xffd27a);
            Fx.HitStop(3);
            Fx.Shake(8);
            return true;
        }

        /// <summary>Thả phải: Sóng Nhiệt. Ai đang Cháy thì nổ thêm lần nữa.</summary>
        public override void SecondaryUp(Entity p, ref Hand h, bool live)
        {
            ref FireHand f = ref Of(p);
            if (live && f.Heat > .2)
            {
                double k = Clamp(f.Heat / 1.1, .2, 1.3);
                double oh = f.Overheat;
                double cx = h.Cx;
                double cy = h.Cy;
                List<Entity> burning = Do.Rent();
                Do.TargetsIn(new Disc(cx, cy, h.R + 12), p, true, burning);
                for (int n = burning.Count - 1; n >= 0; n--)
                    if (!(A.Statuses.Get(burning[n])[Status.Burning] > .1)) burning.RemoveAt(n);
                Do.Heat(cx, cy, h.R + 8, 250);
                Do.Place(cx, cy, Mat.Fire, DMath.Round(18 * k), h.R, default);
                Do.Hit(cx, cy, h.R + 10, (4 + k * 10) * (1 + oh * .25), 220, 120, By(p), statuses: Burn3);
                Do.Flash(cx, cy, Element.Fire);
                foreach (Entity v in burning)
                {
                    A.Statuses.Get(v).Remove(Status.Burning);
                    A.Chip(v, _chainDamage + oh * 5, Element.Fire, true);
                    Body b = BodyOf(v);
                    Do.Run(_chainFire, b.Cx, b.Cy, By(p, true));
                    Fx.Ring(b.Cx, b.Cy, 22, 0xffd27a);
                    Stoke(p, .25);
                }
                Fx.Ring(cx, cy, h.R + 12, 0xff7a2f);
                if (k > .8 || burning.Count > 0) Fx.HitStop(2);
                Fx.Shake(6 + (burning.Count > 0 ? 3 : 0));
                Do.Return(burning);
            }
            f.Heat = 0;
        }

        /// <summary>Vẩy thả trái: nén Hoả Xà thành Hoả Cầu.</summary>
        public override void LetGo(Entity p, ref Hand h, in Release g)
        {
            ref FireHand f = ref Of(p);
            int lit = g.Flung[Mat.Fire] + g.Flung[Mat.Lava];
            if (!g.Interrupted && (f.Charge > .14 || lit >= 6))
            {
                double charge = Clamp(f.Charge + lit / 80.0 + f.Overheat * .4, .15, 1.35);
                ref Body b = ref BodyOf(p);
                double dx = g.Speed > 50 ? g.Vx : h.Cx - b.Cx;
                double dy = g.Speed > 50 ? g.Vy : h.Cy - b.Cy;
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                double v = 260 + charge * 125;
                E.Shots.Fire(ShotKind.Fireball, p, h.Cx, h.Cy, dx / d * v, dy / d * v, 2 + DMath.Min(4.4, charge * 3.2), 1.6, charge);
                Fx.Spark(h.Cx, h.Cy, 10, 0xffd27a);
            }
            f.Charge = 0;
        }

        // ---------------------------------------------------------------- F · Shift
        public override void Melee(Entity p, ref Hand h, in MeleeFrame m)
        {
            int face = MotorOf(p).Face;
            List<Entity> foes = Do.Rent();
            Hands.FoesIn(p, m, foes);
            foreach (Entity v in foes)
            {
                bool burning = A.Statuses.Get(v)[Status.Burning] > .1;
                double oh = Of(p).Overheat;
                if (!A.Hit(v, new Blow(burning ? _punchBurning + oh * 5 : _punch, Element.Fire, face * (burning ? 290 : 185),
                    burning ? -135 : -85, burning ? .42 : .28)))
                    continue;
                if (!burning)
                {
                    A.Apply(v, Status.Burning, 2.5);
                    Stoke(p, .15);
                    continue;
                }
                A.Statuses.Get(v).Remove(Status.Burning);
                Stoke(p, .4);
                Body b = BodyOf(v);
                Do.Run(_igniteFire, b.Cx, b.Cy, By(p));
                Fx.Ring(b.Cx, b.Cy, 24, 0xffd27a);
                Fx.HitStop(3);
                Fx.Shake(8);
            }
            Do.Return(foes);
            Do.Run(_punchFire, m.Cx, m.Aim.Py, By(p));
        }

        /// <summary>Phản Lực Lửa: bay theo chuột, để lại vệt lửa.</summary>
        public override void Mobility(Entity p, ref Hand h, in Aim m)
        {
            ref Body b = ref BodyOf(p);
            ref Motor mo = ref MotorOf(p);
            b.Vx = Clamp(m.Ux * 330, -330, 330);
            b.Vy = Clamp(m.Uy * 290 - 80, -310, 180);
            mo.Jumps = Math.Min(mo.Jumps, 1);
            double x = m.Px, y = m.Py + 6;
            Do.Heat(x, y, 12, 220);
            Do.Place(x, y, Mat.Fire, 16, 7, new LifeRange(45, 85));
            Do.Hit(x, y, 18, 5 + Of(p).Overheat * 3, 160, 100, By(p), statuses: Burn2);
            Do.Flash(x, y, Element.Fire);
            Fx.Ring(x, y, 20, 0xff7a2f);
            Fx.Shake(5);
        }

        // ---------------------------------------------------------------- bot
        public override bool BotEager(Entity p, Entity foe) => A.Statuses.Get(foe).Has(Status.Burning);

        public override void BotChoose(Entity p, ref Hand h, ref BotMind a, in BotView c, double roll, in Tick tick)
        {
            if (c.Distance > 125 && h.MobilityCooldown <= 0 && EnergyOf(p).Mana >= 24 && roll < .25)
            {
                Bot.PointAt(p, ref h, c.Ox, c.Oy - 30);
                Hands.Mobility(p);
                a.Wait = .4;
                return;
            }
            h.R = Rnd.Range(10, 14);
            if (roll < .62)
            {
                BotOps.Begin(ref a, BotAct.Serpent);
                a.Sub = 0;
                a.MaxT = .6 + Rnd.Next() * .4;
                h.Mx = c.Px + c.Dir * 28;
                h.My = c.Py - 8;
                Bot.Primary(p, true);
                return;
            }
            double mx = Clamp(c.Ox + (Rnd.Next() - .5) * 18, c.Px - c.Reach + 10, c.Px + c.Reach - 10);
            double my = Math.Min(GH - 16, G.SurfaceBelow(DMath.Round(mx), DMath.Round(c.Oy) - 24) + 2);
            BotOps.Begin(ref a, BotAct.Melt);
            a.MaxT = .75 + Rnd.Next() * .4;
            a.Tx = mx;
            a.Ty = my;
            h.Mx = mx;
            h.My = my;
            Bot.Secondary(p, true);
        }

        public override void BotRun(Entity p, ref Hand h, ref BotMind a, in BotView c, in Tick tick)
        {
            if (a.Act == BotAct.Serpent)
            {
                Bot.MoveTo(ref h, c.Ox + BodyOf(c.Foe).Vx * .16, c.Oy - 6, a.T > a.MaxT - .16 ? 480 : 250, tick.Dt);
                if (Of(p).Charge > .3 && DMath.Hypot(h.Cx - c.Ox, h.Cy - c.Oy) < 18 && Rnd.Next() < .2)
                {
                    Hands.Press(p, HandButton.Secondary);
                    Bot.Stop(p, .38, .65);
                    return;
                }
                if (a.T > a.MaxT || EnergyOf(p).Mana < 10) Bot.Stop(p, .35, .6);
            }
            else if (a.Act == BotAct.Melt)
            {
                Bot.MoveTo(ref h, a.Tx, a.Ty, 220, tick.Dt);
                if (a.T > a.MaxT || EnergyOf(p).Mana < 12) Bot.Stop(p, .4, .7);
            }
        }
    }

    /// <summary>Hoả Cầu: nổ khi chạm đất, địch hoặc nước; hạt nước chạm vào thì bốc hơi.</summary>
    sealed class Fireball : ShotBehaviour
    {
        readonly ElementsWorld _e;
        readonly MatterWorld _m;
        readonly FireKit _kit;
        readonly EffectBag _trail, _impact;

        public Fireball(ElementsWorld e, FireKit kit) : base(ShotKind.Fireball, deflectable: true, ridesWind: true)
        {
            _e = e;
            _m = e.Matter;
            _kit = kit;
            _trail = kit.Def.Effect("ballTrail");
            _impact = kit.Def.Effect("ballImpact");
        }

        public override void Step(ref Shot s, in Tick tick)
        {
            double dt = tick.Dt;
            s.Vy += 70 * dt;
            int n = Math.Max(1, DMath.Ceil(DMath.Max(Math.Abs(s.Vx), Math.Abs(s.Vy)) * dt));
            Effects fx = _e.Actors.Effects;
            for (int k = 0; k < n; k++)
            {
                double nx = s.X + s.Vx * dt / n, ny = s.Y + s.Vy * dt / n;
                if (_e.Shots.Hit(s.Owner, nx, ny, true) != ShotOps.Contact.None)
                {
                    fx.Run(_impact, s.X, s.Y, new Cause(s.Owner, Element.Fire, s.Vx > 0 ? 1 : s.Vx < 0 ? -1 : s.Dir, s.Charge));
                    if (fx.Landed.Count > 0) _kit.Stoke(s.Owner, .22);
                    s.Dead = true;
                    return;
                }
                s.X = nx;
                s.Y = ny;
            }
            if (tick.Frame % 2 == 0) fx.Run(_trail, s.X, s.Y, new Cause(s.Owner, Element.Fire, s.Dir, s.Charge, true));
            _m.Fx.Spark(s.X, s.Y, 1, s.Amplified ? 0xe4fff8 : 0xffd27a, 0, .25, .7);
            s.Life -= dt;
            if (s.Life <= 0 || s.Y > GH + 8 || s.X < 0 || s.X > GW) s.Dead = true;
        }

        public override bool Touch(ref Shot s, ref Grain g)
        {
            if (!(_m.Table.Defs[g.Mat].TouchCool > 0)) return false;
            g.Dead = true;
            int ix = DMath.Floor(g.X);
            int iy = DMath.Floor(g.Y);
            int i = iy * GW + ix;
            CellGrid c = _m.Cells;
            if (ix > 3 && ix < GW - 4 && iy > 0 && iy < GH - 1 && c.Mat[i] == 0 && c.Dyn[i] == 0)
                c.Set(i, Mat.Steam, _m.Random.Range(40, 70));
            return true;
        }
    }
}
