using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Elements
{
    /// <summary>
    /// Điều khiển bàn tay: ngắm, bấm, nhả, buông, đánh gần, lướt. Dùng chung cho người chơi và bot, không biết tới hệ nào.
    /// </summary>
    public sealed class HandOps
    {
        readonly ElementsWorld _e;
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly int[] _flung;

        internal HandOps(ElementsWorld e)
        {
            _e = e;
            _a = e.Actors;
            _m = e.Matter;
            _flung = new int[_m.Table.Count];
        }

        // ---------------------------------------------------------------- ngắm
        /// <summary>Đưa tay tới con trỏ, giới hạn trong tầm với. snap = nhảy tới, không để lại vết.</summary>
        public void Aim(Entity p, bool snap = false)
        {
            ref Hand h = ref _e.HandPool.Get(p);
            if (_e.Inputs.Has(p))
            {
                ref PlayerInput i = ref _e.Inputs.Get(p);
                h.Mx = i.PointerX;
                h.My = i.PointerY;
                h.R = i.Radius;
            }
            if (!snap)
            {
                h.Px = h.Cx;
                h.Py = h.Cy;
            }
            ElementKit kit = _e.KitOf(p);
            double reach = kit != null ? kit.Def.Reach : 125;
            ref Body b = ref _a.Bodies.Get(p);
            double px = b.Cx;
            double py = b.Cy;
            double dx = h.Mx - px;
            double dy = h.My - py;
            double d = DMath.Hypot(dx, dy);
            if (d > reach)
            {
                h.Cx = px + dx / d * reach;
                h.Cy = py + dy / d * reach;
            }
            else
            {
                h.Cx = h.Mx;
                h.Cy = h.My;
            }
            h.Cx = DMath.Clamp(h.Cx, 5, GW - 6);
            h.Cy = DMath.Clamp(h.Cy, 4, GH - 6);
            if (!snap)
            {
                h.PushTrail(h.Cx, h.Cy, _e.Clock.Frame);
                h.PushRibbon(h.Cx, h.Cy);
            }
            if ((h.Primary || h.Secondary) && Math.Abs(h.Cx - px) > 3) _a.Motors.Get(p).Face = h.Cx >= px ? 1 : -1;
        }

        /// <summary>Tay vừa di nhanh cỡ nào trong vài khung qua (px/s) — cú vẩy ném đồ.</summary>
        public void Flick(in Hand h, out double vx, out double vy)
        {
            vx = vy = 0;
            if (h.TrailCount < 2) return;
            ref TrailPoint a = ref h.Trail[0], b = ref h.Trail[h.TrailCount - 1];
            double dt = DMath.Max(Engine.TickSeconds, (b.Frame - a.Frame) * Engine.TickSeconds);
            vx = DMath.Clamp((b.X - a.X) / dt, -520, 520);
            vy = DMath.Clamp((b.Y - a.Y) / dt, -520, 520);
        }

        public Aim AimFrom(Entity p, in Hand h)
        {
            ref Body b = ref _a.Bodies.Get(p);
            var m = new Aim { Px = b.Cx, Py = b.Cy };
            m.Dx = h.Cx - m.Px;
            m.Dy = h.Cy - m.Py;
            m.D = DMath.Hypot(m.Dx, m.Dy);
            if (m.D == 0) m.D = 1;
            m.Ux = m.Dx / m.D;
            m.Uy = m.Dy / m.D;
            return m;
        }

        // ---------------------------------------------------------------- nút
        public void Press(Entity p, HandButton button)
        {
            ElementKit kit = _e.HandPool.Has(p) ? _e.KitOf(p) : null;
            if (kit == null || !_a.IsAlive(p) || !_a.Bout.Fighting || _a.Motors.Get(p).Stun > 0) return;
            ref Hand h = ref _e.HandPool.Get(p);
            Aim(p, true);
            _e.Stats.Count(kit.Element, button == HandButton.Primary ? KitStats.Control.Primary : KitStats.Control.Secondary);
            if (button == HandButton.Primary)
            {
                h.Primary = true;
                h.StartRibbon(h.Cx, h.Cy);
                kit.PrimaryDown(p, ref h);
            }
            else if (!kit.SecondaryDown(p, ref h)) h.Secondary = true;
        }

        public void Release(Entity p, HandButton button)
        {
            if (!_e.HandPool.Has(p)) return;
            ref Hand h = ref _e.HandPool.Get(p);
            if (button == HandButton.Primary && h.Primary)
            {
                h.Primary = false;
                LetGo(p, false);
            }
            if (button == HandButton.Secondary && h.Secondary)
            {
                h.Secondary = false;
                _e.KitOf(p)?.SecondaryUp(p, ref h, _a.IsAlive(p) && _a.Bout.Fighting);
            }
        }

        public void Melee(Entity p)
        {
            ElementKit kit = _e.KitOf(p);
            ref Hand h = ref _e.HandPool.Get(p);
            if (kit == null || h.MeleeCooldown > 0 || _a.Motors.Get(p).Stun > 0) return;
            h.MeleeCooldown = .3;
            _e.Stats.Count(kit.Element, KitStats.Control.Melee);
            ref Body b = ref _a.Bodies.Get(p);
            ref Motor mo = ref _a.Motors.Get(p);
            var m = new MeleeFrame { Aim = AimFrom(p, h) };
            if (Math.Abs(m.Aim.Dx) > 2) mo.Face = m.Aim.Dx >= 0 ? 1 : -1;
            m.X0 = mo.Face > 0 ? b.X + b.W : b.X - 18;
            m.X1 = m.X0 + 18;
            m.Y0 = b.Y + 1;
            m.Y1 = b.Y + b.H;
            Punch(p, m.Cx, m.Aim.Py, mo.Face, _e.Model.ElementOf(kit.Element).Glow);
            kit.Melee(p, ref h, m);
        }

        public void Mobility(Entity p)
        {
            ElementKit kit = _e.KitOf(p);
            ref Hand h = ref _e.HandPool.Get(p);
            if (kit == null || h.MobilityCooldown > 0 || _a.Motors.Get(p).Stun > 0 || _a.Energies.Get(p).Mana < kit.Def.MobilityCost)
                return;
            _a.Energies.Get(p).Mana -= kit.Def.MobilityCost;
            h.MobilityCooldown = kit.Def.MobilityCooldown;
            _e.Stats.Count(kit.Element, KitStats.Control.Mobility);
            kit.Mobility(p, ref h, AimFrom(p, h));
        }

        internal void Punch(Entity p, double x, double y, int dir, int rgb)
        {
            _e.World.Events<PunchFx>().Emit(new PunchFx { X = x, Y = y, Dir = dir, Rgb = rgb });
            if (!_e.Punches.Has(p)) _e.Punches.Add(p, default);
            _e.Punches.Get(p) = new RecentPunch { X = x, Y = y, Left = .14 };
        }

        /// <summary>Địch nằm trong hộp đánh gần.</summary>
        public void FoesIn(Entity p, in MeleeFrame m, List<Entity> into)
        {
            into.Clear();
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity f = _a.Characters[n];
                if (!_a.IsEnemy(p, f)) continue;
                ref Body b = ref _a.Bodies.Get(f);
                if (b.X < m.X1 && b.X + b.W > m.X0 && b.Y < m.Y1 && b.Y + b.H > m.Y0) into.Add(f);
            }
        }

        // ---------------------------------------------------------------- buông tay
        /// <summary>
        /// Buông: khối đang cầm bị ném theo cú vẩy (hoặc rơi nếu bị đánh bật), hạt đang cầm bay theo vẩy hoặc về phía con trỏ,
        /// rồi kit làm phần kết riêng (Hoả Cầu, Phong Nhận…).
        /// </summary>
        public void LetGo(Entity p, bool interrupted)
        {
            if (!_e.HandPool.Has(p)) return;
            ref Hand h = ref _e.HandPool.Get(p);
            ElementKit kit = _e.KitOf(p);
            SimRandom rnd = _m.Random;
            var g = new Release { ThrowMul = kit != null ? kit.Def.ThrowMul : 1.25, Interrupted = interrupted, Flung = _flung };
            Flick(h, out g.Vx, out g.Vy);
            g.Speed = DMath.Hypot(g.Vx, g.Vy);
            if (!h.Chunk.IsNone && !(kit != null && kit.KeepChunkOnLetGo(p, ref h, g))) _e.Grip.LetGo(p, ref h, g);
            Array.Clear(_flung, 0, _flung.Length);
            ref Body b = ref _a.Bodies.Get(p);
            double px = b.Cx, py = b.Cy;
            GrainBuffer grains = _m.Grains;
            for (int n = 0; n < grains.Count; n++)
            {
                ref Grain q = ref grains.Items[n];
                if (q.SteeredBy != p) continue;
                if (!interrupted && kit != null && kit.KeepGrainOnLetGo(p, q)) continue;
                q.SteeredBy = Entity.None;
                _flung[q.Mat]++;
                if (interrupted) continue;
                q.Owner = p;
                double dx = g.Speed > 55 ? g.Vx : (h.Cx - px) * 4;
                double dy = g.Speed > 55 ? g.Vy : (h.Cy - py) * 4;
                q.Vx = DMath.Clamp(q.Vx * .35 + dx * g.ThrowMul * (.75 + rnd.Next() * .4), -430, 430);
                q.Vy = DMath.Clamp(q.Vy * .35 + dy * g.ThrowMul * (.75 + rnd.Next() * .4) - 25, -370, 370);
            }
            kit?.LetGo(p, ref h, g);
            if (!interrupted) return;
            h.Primary = false;
            h.Secondary = false;
            kit?.Reset(p);
            if (_e.Minds.Has(p))
            {
                ref BotMind mind = ref _e.Minds.Get(p);
                mind.Act = BotAct.Idle;
                mind.Wait = .25 + rnd.Next() * .25;
            }
        }

        // ---------------------------------------------------------------- hạt trong tay
        /// <summary>Rút một hạt vật chất thật vào tay. Trả về chỉ số hạt, −1 nếu kho hạt đầy.</summary>
        public int Grab(Entity p, double x, double y, byte mat, double vy, GrainEffect effect, Element element, int heat = 0,
            double spread = 4, int life = -1)
        {
            int k = _m.Spawn(x, y, mat, 0, vy, p, false, effect, element, heat);
            if (k < 0) return -1;
            SimRandom rnd = _m.Random;
            ref Grain g = ref _m.Grains[k];
            g.SteeredBy = p;
            g.Angle = rnd.Next() * Math.PI * 2;
            g.Segment = rnd.Next();
            g.Radius = 2 + rnd.Next() * spread;
            g.SteerLife = life;
            return k;
        }

        internal bool SteerTarget(ref Grain g, out double x, out double y)
        {
            x = y = 0;
            Entity p = g.SteeredBy;
            ElementKit kit = _e.HandPool.Has(p) ? _e.KitOf(p) : null;
            if (kit == null || !_a.IsAlive(p)) return false;
            ref Hand h = ref _e.HandPool.Get(p);
            if (!h.Primary && !kit.HoldsGrain(p, g)) return false;
            if (kit.GrainTarget(p, g, _e.Clock.Frame, out x, out y)) return true;
            double qx = h.Cx, qy = h.Cy;
            if (h.RibbonCount > 0)
            {
                ref TrailPoint q = ref h.Ribbon[Math.Min(h.RibbonCount - 1, DMath.Floor(g.Segment * h.RibbonCount))];
                qx = q.X;
                qy = q.Y;
            }
            double ang = g.Angle + _e.Clock.Frame * .24;
            double r = g.Radius * (1 - g.Segment * .45);
            x = qx + DMath.Cos(ang) * r;
            y = qy + DMath.Sin(ang) * r;
            return true;
        }

        /// <summary>Dải hạt đang cầm đi xuyên qua ô: nước dập lửa và tôi dung nham; lửa nung những gì nó chạm.</summary>
        internal void SteerThrough(in Grain g, int j, byte mat)
        {
            CellGrid c = _m.Cells;
            if (g.Mat == Mat.Water)
            {
                if (mat == Mat.Fire) c.Set(j, Mat.Steam, _m.Random.Range(45, 80));
                else if (mat == Mat.Lava)
                {
                    c.Set(j, Mat.Stone);
                    c.Heat[j] = 240;
                }
            }
            else if ((g.Mat == Mat.Fire || g.Mat == Mat.Lava) && mat != 0 && mat != Mat.Bed && c.Dyn[j] == 0)
                c.SetHeat(j, Math.Min(255, c.Heat[j] + 45));
        }
    }

    /// <summary>Vệt nắm đấm trước mặt (chỉ để vẽ).</summary>
    public struct PunchFx
    {
        public double X, Y;
        public int Dir, Rgb;
    }
}
