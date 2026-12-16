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
    /// MỘC · Diệp. Trái: bấm vào đất/bùn cho dây leo mọc lên (giữ trên dây có sẵn để Hoá Gỗ). Phải: điều khiển các cụm dây trong tầm;
    /// trong vòng thì dây uốn theo chuột, ra ngoài vòng thì lấy đà và phóng. F: trói vật dây đang chạm, hoặc thả ra. Nhiều dây
    /// hợp sức nhấc được vật nặng, hoặc kéo căng hai đầu để bẻ gãy đôi. Cơ chế dây nằm ở <see cref="VineOps"/>.
    /// </summary>
    public sealed class WoodKit : ElementKit
    {
        static readonly byte[] Anchors = { Mat.Dirt, Mat.Mud, Mat.Vine, Mat.Wood }, Soil = { Mat.Mud, Mat.Dirt };
        readonly ComponentPool<WoodHand> _pool;
        public readonly VineOps Vines;
        readonly double _podMana, _yank, _thorns, _thornsOnSoil;

        public WoodKit(ElementsWorld e) : base(e, Element.Wood)
        {
            _pool = e.World.Pool<WoodHand>();
            Vines = new VineOps(e, Def.Reach);
            _podMana = Def.Number("podMana");
            _yank = Def.Number("yankDamage");
            _thorns = Def.Number("thornsDamage");
            _thornsOnSoil = Def.Number("thornsDamageOnSoil");
        }

        public ref WoodHand Of(Entity p) => ref _pool.Get(p);
        public override void Attach(Entity p) => _pool.Add(p, WoodHand.New());

        public override void Detach(Entity p)
        {
            Reset(p);
            _pool.Remove(p);
        }

        public override void Reset(Entity p)
        {
            foreach (Strand s in Of(p).Strands) Vines.Unbind(Entity.None, s, true);
            Of(p) = WoodHand.New();
        }

        public override void ChunkGone(Entity chunk) => Vines.ChunkGone(chunk);

        // ---------------------------------------------------------------- nút bấm
        public override void PrimaryDown(Entity p, ref Hand h)
        {
            bool grown = Vines.Sprout(p, ref h);
            Of(p).Sprouted = grown;
        }

        /// <summary>Chọn các cụm chạm vùng tay; bấm vào khoảng không thì chọn tất cả trong tầm.</summary>
        public override bool SecondaryDown(Entity p, ref Hand h)
        {
            ref WoodHand w = ref Of(p);
            w.RawCount = 0;
            w.PushRaw(h.Mx, h.My, FrameNow);
            if (w.Strands.Count == 0)
            {
                w.Scope = w.LastScope = VineScope.None;
                return false;
            }
            List<VineCluster> picked = Vines.ClustersUnderHand(p, h, h.Mx, h.My);
            var chosen = new HashSet<Strand>();
            w.Scope = w.LastScope = picked.Count == 0 ? VineScope.All : picked.Count == 1 ? VineScope.Single : VineScope.Group;
            foreach (VineCluster c in picked)
            {
                foreach (Strand s in c.Strands) chosen.Add(s);
                Fx.Ring((c.MinX + c.MaxX) / 2, c.MinY, 10, 0xb5f5c0);
            }
            if (picked.Count == 0)
                foreach (Strand s in w.Strands)
                    if (Vines.InReach(p, s)) chosen.Add(s);
            foreach (Strand s in w.Strands)
            {
                s.Controlled = chosen.Contains(s);
                if (!s.Controlled) continue;
                if (s.IsBound)
                {
                    s.Mode = VineMode.Bound;
                    s.Settled = false;
                }
                else if (s.Mode != VineMode.Launch)
                {
                    s.Mode = VineMode.Follow;
                    s.Settled = false;
                    s.Windup = 0;
                }
            }
            return false;
        }

        public override void SecondaryUp(Entity p, ref Hand h, bool live)
        {
            ref WoodHand w = ref Of(p);
            w.Scope = VineScope.None;
            if (w.Strands.Count == 0) return;
            ref Body b = ref BodyOf(p);
            bool outside = DMath.Hypot(h.Mx - b.Cx, h.My - b.Cy) > Def.Reach;
            Vines.RawFlick(p, h, out double vx, out double vy);
            double speed = DMath.Hypot(vx, vy);
            foreach (Strand s in w.Strands)
            {
                bool was = s.Controlled;
                s.Controlled = false;
                if (s.IsBound || !was || s.Mode != VineMode.Follow) continue;
                if (live && Vines.InReach(p, s, 4) && (outside || speed >= 115 || s.Windup >= .45))
                    Vines.Launch(p, ref h, s, vx, vy, outside);
                else
                {
                    s.Mode = VineMode.Idle;
                    s.Windup = 0;
                    s.Settled = false;
                }
            }
        }

        public override void Hold(Entity p, ref Hand h, in Tick tick)
        {
            ref WoodHand w = ref Of(p);
            w.PushRaw(h.Mx, h.My, tick.Frame);
            if (w.Grappling)
            {
                w.GrappleT -= tick.Dt;
                if (w.GrappleT <= 0) w.Grappling = false;
            }
            Vines.Step(p, ref h, tick.Dt);
            if (h.Primary && !w.Sprouted && EnergyOf(p).Mana > .3) Vines.Lignify(p, ref h);
        }

        /// <summary>Vẩy nhanh thả trái (không phải cú bấm mọc dây): ném 1–3 hạt mầm.</summary>
        public override void LetGo(Entity p, ref Hand h, in Release g)
        {
            ref WoodHand w = ref Of(p);
            bool sprouted = w.Sprouted;
            w.Sprouted = false;
            if (g.Interrupted)
            {
                w.Scope = w.LastScope = VineScope.None;
                Vines.UnbindAll(p, h, w.Strands, true);
                foreach (Strand s in w.Strands)
                {
                    s.Controlled = false;
                    if (s.Mode == VineMode.Follow || s.Mode == VineMode.Launch)
                    {
                        s.Mode = VineMode.Retract;
                        s.Windup = 0;
                    }
                }
                return;
            }
            ref Energy en = ref EnergyOf(p);
            if (sprouted || g.Speed <= 130 || en.Mana < _podMana) return;
            en.Mana -= _podMana;
            int pods = g.Speed > 300 ? 3 : g.Speed > 200 ? 2 : 1;
            double sp = Clamp(g.Speed * 1.15, 220, 380);
            double dir = DMath.Atan2(g.Vy, g.Vx);
            for (int k = 0; k < pods; k++)
            {
                double ang = dir + (k - (pods - 1) / 2.0) * .12;
                E.Shots.Fire(ShotKind.SeedPod, p, h.Cx, h.Cy, DMath.Cos(ang) * sp, DMath.Sin(ang) * sp - 20, 2.5, 1.5);
            }
            Fx.Spark(h.Cx, h.Cy, 6, 0xb5f5c0);
        }

        // ---------------------------------------------------------------- F
        List<VineOps.Touch> Touching(Entity p, List<Strand> list)
        {
            var all = new List<VineOps.Touch>();
            foreach (Strand s in list)
                foreach (VineContact c in s.Contacts.Count > 0 ? s.Contacts : Vines.Contacts(p, s))
                {
                    if (s.Bonds.Exists(b => Vines.KeyOf(b).Equals(c.Key))) continue;
                    all.Add(new VineOps.Touch { Strand = s, Contact = c });
                }
            return all;
        }

        /// <summary>Trói vật đang chạm; không chạm gì mới thì thả vật đang trói. True = cú bấm F đã dùng vào việc này.</summary>
        bool BindOrRelease(Entity p, ref Hand h, List<Strand> list)
        {
            List<VineOps.Touch> touch = Touching(p, list);
            if (touch.Count > 0 && Vines.Bind(p, touch)) return true;
            List<Strand> bound = list.FindAll(s => s.IsBound);
            if (bound.Count == 0) return false;
            Vines.UnbindAll(p, h, bound, false);
            return true;
        }

        bool UseVines(Entity p, ref Hand h)
        {
            ref WoodHand w = ref Of(p);
            if (w.Strands.Count == 0) return false;
            if (h.Secondary)                                            // đang giữ phải: chỉ các dây đang điều khiển
            {
                List<Strand> mine = w.Strands.FindAll(s => s.Controlled && Vines.InReach(p, s, 4));
                if (mine.Count > 0)
                {
                    List<VineOps.Touch> touch = Touching(p, mine);
                    if (touch.Count > 0) Vines.Bind(p, touch);
                    else
                    {
                        List<Strand> bound = mine.FindAll(s => s.IsBound);
                        if (bound.Count > 0) Vines.UnbindAll(p, h, bound, false);
                    }
                    return true;
                }
            }
            List<Strand> flying = w.Strands.FindAll(s => !s.IsBound && s.Mode == VineMode.Launch && Vines.InReach(p, s, 4));
            if (flying.Count > 0)
            {
                List<VineOps.Touch> touch = Touching(p, flying);
                if (touch.Count > 0 && Vines.Bind(p, touch)) return true;
            }
            List<VineCluster> under = Vines.ClustersUnderHand(p, h, h.Mx, h.My);
            if (under.Count > 0)
            {
                var list = new List<Strand>();
                foreach (VineCluster c in under) list.AddRange(c.Strands);
                return BindOrRelease(p, ref h, list);
            }
            return w.LastScope == VineScope.All && BindOrRelease(p, ref h, w.Strands.FindAll(s => Vines.InReach(p, s, 4)));
        }

        public override void Melee(Entity p, ref Hand h, in MeleeFrame m)
        {
            if (UseVines(p, ref h)) return;
            var held = new HashSet<Entity>();
            foreach (Strand s in Of(p).Strands)
                foreach (VineBond b in s.Bonds)
                    if (b.Kind == HoldKind.Fighter) held.Add(b.Target);
            List<Entity> list = Do.Rent();
            for (int n = 0; n < A.Characters.Count; n++)
            {
                Entity f = A.Characters[n];
                if (!A.IsEnemy(p, f) || held.Contains(f)) continue;
                ref Body b = ref BodyOf(f);
                if (DMath.Hypot(b.Cx - m.Aim.Px, b.Cy - m.Aim.Py) <= Def.Reach + 24
                    && (A.Statuses.Get(f)[Status.Entangled] > .05 || Vines.VineAround(f) >= 2))
                    list.Add(f);
            }
            if (list.Count > 0)                                         // siết và giật rễ mọi địch đang bị dây quấn
            {
                foreach (Entity v in list)
                {
                    double cx = BodyOf(v).Cx, cy = BodyOf(v).Cy;
                    if (!A.Hit(v, new Blow(_yank, Element.Wood, DMath.Sign(m.Aim.Px - cx) * 95, 185, .42))) continue;
                    A.Statuses.Get(v).Remove(Status.Entangled);
                    Disc.Cursor it = new Disc(cx, cy, 10).Cells();
                    while (it.Next())
                        if (G.Mat[it.I] == Mat.Vine && Rnd.Next() < .35) G.Set(it.I, 0);
                    Fx.Ring(cx, cy, 22, 0x47b863);
                    Fx.Spark(cx, cy, 12, 0xb5f5c0);
                    Fx.HitStop(3);
                    Fx.Shake(7);
                }
                Do.Return(list);
                return;
            }
            ref Body me = ref BodyOf(p);
            byte feet = G.At(DMath.Floor(m.Aim.Px), Math.Min(GH - 1, DMath.Floor(me.Y + me.H)));
            bool soil = feet == Mat.Dirt || feet == Mat.Mud || MotorOf(p).OnVine;
            int face = MotorOf(p).Face;
            Hands.FoesIn(p, m, list);
            foreach (Entity v in list)
                if (A.Hit(v, new Blow(soil ? _thornsOnSoil : _thorns, Element.Wood, face * (soil ? 250 : 185), -95, .32)))
                    A.Apply(v, Status.Entangled, soil ? 1.5 : .9);
            Do.Return(list);
            Vines.Wrap(m.Cx, me.Y + me.H, 8);
        }

        /// <summary>Đu dây leo: có đất, dây hay gỗ dưới con trỏ thì kéo vọt tới đó.</summary>
        public override void Mobility(Entity p, ref Hand h, in Aim m)
        {
            bool anchored = false;
            Disc.Cursor it = new Disc(h.Cx, h.Cy, h.R + 8).Cells();
            while (it.Next())
                if (Array.IndexOf(Anchors, G.Mat[it.I]) >= 0)
                {
                    anchored = true;
                    break;
                }
            ref Body b = ref BodyOf(p);
            if (!anchored)
            {
                b.Vx = Clamp(m.Ux * 185, -185, 185);
                b.Vy = -195;
                Fx.Ring(m.Px, m.Py + 4, 14, 0x47b863);
                return;
            }
            ref Motor mo = ref MotorOf(p);
            b.Vx = Clamp(m.Ux * 340, -340, 340);
            b.Vy = Clamp(m.Uy * 310 - 75, -320, 190);
            mo.Jumps = Math.Min(mo.Jumps, 1);
            ref WoodHand w = ref Of(p);
            w.Grappling = true;
            w.GrappleX = h.Cx;
            w.GrappleY = h.Cy;
            w.GrappleT = .22;
            Vines.Wrap(h.Cx, h.Cy, 8);
            Fx.Ring(h.Cx, h.Cy, 14, 0x47b863);
            Fx.Spark(m.Px, m.Py, 8, 0xb5f5c0);
        }

        // ---------------------------------------------------------------- bot
        bool Snared(Entity f, double over) => A.Statuses.Get(f)[Status.Entangled] > over || Vines.VineAround(f) >= 2;
        public override bool BotEager(Entity p, Entity foe) => Snared(foe, 0);

        public override bool BotReact(Entity p, ref Hand h, ref BotMind a, in BotView c, in Tick tick)
        {
            if (!Snared(c.Foe, .1) || h.MeleeCooldown > 0 || c.Distance > c.Reach + 16 || Of(p).Strands.Exists(s => s.IsBound))
                return false;
            Bot.PointAt(p, ref h, c.Ox, c.Oy);
            Hands.Melee(p);
            a.Wait = .32;
            return true;
        }

        public override void BotChoose(Entity p, ref Hand h, ref BotMind a, in BotView c, double roll, in Tick tick)
        {
            List<Strand> strands = Of(p).Strands;
            if (strands.Exists(s => s.IsBound && Vines.InReach(p, s)))
            {
                BotOps.Begin(ref a, BotAct.SwingBound);
                a.MaxT = .45;
                Bot.PointAt(p, ref h, c.Px, c.Py - 55);
                Bot.Secondary(p, true);
                return;
            }
            if (c.Distance > 135 && h.MobilityCooldown <= 0 && EnergyOf(p).Mana >= 22 && roll < .18
                && Bot.FindMaterial(p, Anchors, c.Reach - 10, out int ax, out int ay))
            {
                Bot.PointAt(p, ref h, ax, ay - 12);
                Hands.Mobility(p);
                a.Wait = .35;
                return;
            }
            if (roll < .72 && strands.Exists(s => Vines.InReach(p, s)))
            {
                h.R = 12;
                if (c.Distance > c.Reach - 16)
                {
                    BotOps.Begin(ref a, BotAct.Launch);
                    a.Sub = 0;
                    a.MaxT = .38;
                    h.Mx = c.Px - c.Dir * 32;
                    h.My = c.Py - 45;
                }
                else
                {
                    BotOps.Begin(ref a, BotAct.Follow);
                    a.MaxT = .55 + Rnd.Next() * .3;
                    h.Mx = c.Ox - c.Dir * 16;
                    h.My = c.Oy - 45;
                }
                Hands.Aim(p, true);
                Bot.Secondary(p, true);
                return;
            }
            int sx = DMath.Round(Clamp(c.Px + c.Dir * DMath.Min(58, c.Distance * .55), 14, GW - 15));
            int sy = G.SurfaceBelow(sx, DMath.Round(c.Py) - 24);
            byte top = G.At(sx, sy);
            if (top == Mat.Dirt || top == Mat.Mud || Bot.FindMaterial(p, Soil, c.Reach - 10, out sx, out sy))
            {
                h.R = Rnd.Range(10, 14);
                Bot.PointAt(p, ref h, sx, sy);
                Hands.Press(p, HandButton.Primary);
                Hands.Release(p, HandButton.Primary);
                a.Wait = .22;
            }
            else
            {
                h.R = 11;
                BotOps.Begin(ref a, BotAct.Seed);
                h.Mx = c.Px + c.Dir * 16;
                h.My = c.Py - 8;
                Bot.Primary(p, true);
            }
        }

        public override void BotRun(Entity p, ref Hand h, ref BotMind a, in BotView c, in Tick tick)
        {
            double dt = tick.Dt, mana = EnergyOf(p).Mana;
            if (a.Act == BotAct.SwingBound)
            {
                Bot.MoveTo(ref h, c.Px - c.Dir * 45, c.Py - 55, 380, dt);
                if (a.T > a.MaxT || mana < 12)
                {
                    if (h.MeleeCooldown <= 0) Hands.Melee(p);
                    Bot.Stop(p, .35, .6);
                }
            }
            else if (a.Act == BotAct.Follow)
            {
                Bot.MoveTo(ref h, c.Ox + DMath.Sin(a.T * 10) * 10, c.Oy - 4 + DMath.Cos(a.T * 8) * 8, 290, dt);
                List<Strand> strands = Of(p).Strands;
                if (strands.Exists(s => s.Controlled && s.Contacts.Count > 0 && s.Contacts[0].Kind != HoldKind.Terrain)
                    && h.MeleeCooldown <= 0 && Rnd.Next() < .35)
                {
                    Hands.Melee(p);
                    if (Of(p).Strands.Exists(s => s.IsBound))
                    {
                        BotOps.Begin(ref a, BotAct.SwingBound);
                        a.MaxT = .42;
                        return;
                    }
                }
                if (A.Statuses.Get(c.Foe)[Status.Entangled] > .1 && h.MeleeCooldown <= 0 && a.T > .18)
                {
                    Bot.Secondary(p, false);
                    Bot.PointAt(p, ref h, c.Ox, c.Oy);
                    Hands.Melee(p);
                    Bot.Stop(p, .35, .6);
                    return;
                }
                if (a.T > a.MaxT || EnergyOf(p).Mana < 10) Bot.Stop(p, .28, .5);
            }
            else if (a.Act == BotAct.Launch)
            {
                if (a.Sub == 0)
                {
                    Bot.MoveTo(ref h, c.Px - c.Dir * 38, c.Py - 28, 320, dt);
                    if (a.T > .16)
                    {
                        a.Sub = 1;
                        a.T = 0;
                    }
                }
                else
                {
                    Bot.MoveTo(ref h, c.Ox, c.Oy - 6, 700, dt);
                    if (a.T > .16)
                    {
                        Bot.Secondary(p, false);
                        Bot.Stop(p, .4, .65);
                    }
                }
            }
            else if (a.Act == BotAct.Seed)
            {
                Bot.MoveTo(ref h, c.Ox + BodyOf(c.Foe).Vx * .16, c.Oy + 4, 520, dt);
                if (a.T > .16) Bot.Stop(p, .32, .58);
            }
        }

        // ---------------------------------------------------------------- bản chụp
        static void Write(StateWriter w, string n, List<int> a)
        {
            w.I32(a.Count, n + "#");
            foreach (int c in a) w.I32(c, n);
        }

        static void Read(StateReader r, List<int> a)
        {
            a.Clear();
            int n = r.I32();
            for (int k = 0; k < n; k++) a.Add(r.I32());
        }

        static void Write(StateWriter w, string n, TargetKey k)
        {
            w.U8(k.Type, n);
            if (k.Type > 0) w.I32(k.A, n + ".a");
            if (k.Type >= 3) w.I32(k.B, n + ".b");
            if (k.Type == 4) w.I32(k.C, n + ".c");
        }

        static TargetKey ReadKey(StateReader r)
        {
            byte t = r.U8();
            int a = t > 0 ? r.I32() : 0;
            int b = t >= 3 ? r.I32() : 0;
            int c = t == 4 ? r.I32() : 0;
            return TargetKey.Raw(t, a, b, c);
        }

        static void Write(StateWriter w, TerrainBody t)
        {
            w.Bool(t != null, "info");
            if (t == null) return;
            w.U8(t.Mat, "m");
            Write(w, "key", t.Key);
            w.F64(t.ExactMass, "exact");
            w.F64(t.TotalMass, "total");
            w.Bool(t.Immovable, "immovable");
            w.F64(t.Cx, "cx");
            w.F64(t.Cy, "cy");
            w.I32(t.X0, "x0");
            w.I32(t.X1, "x1");
            w.I32(t.Y0, "y0");
            w.I32(t.Y1, "y1");
            w.I32(t.Cells.Length, "cells#");
            foreach (int c in t.Cells) w.I32(c, "cell");
        }

        static TerrainBody ReadBody(StateReader r)
        {
            if (!r.Bool()) return null;
            var t = new TerrainBody
            {
                Mat = r.U8(),
                Key = ReadKey(r),
                ExactMass = r.F64(),
                TotalMass = r.F64(),
                Immovable = r.Bool(),
                Cx = r.F64(),
                Cy = r.F64(),
                X0 = r.I32(),
                X1 = r.I32(),
                Y0 = r.I32(),
                Y1 = r.I32(),
                Cells = new int[r.I32()]
            };
            for (int k = 0; k < t.Cells.Length; k++) t.Cells[k] = r.I32();
            return t;
        }

        public override void WriteState(StateWriter w, Entity p)
        {
            ref WoodHand h = ref Of(p);
            w.Bool(h.Sprouted, "sprouted");
            w.Bool(h.Grappling, "grapple");
            if (h.Grappling)
            {
                w.F64(h.GrappleX, "grapple.x");
                w.F64(h.GrappleY, "grapple.y");
                w.F64(h.GrappleT, "grapple.t");
            }
            w.U8((int)h.Scope, "scope");
            w.U8((int)h.LastScope, "lastScope");
            w.I32(h.NextCluster, "nextCluster");
            w.I32(h.RawCount, "raw#");
            for (int k = 0; k < h.RawCount; k++)
            {
                w.F64(h.Raw[k].X, "raw.x");
                w.F64(h.Raw[k].Y, "raw.y");
                w.I32(h.Raw[k].Frame, "raw.f");
            }
            w.I32(h.Strands.Count, "strands#");
            for (int n = 0; n < h.Strands.Count; n++)
            {
                Strand s = h.Strands[n];
                w.Enter("strand" + n);
                w.I32(s.Cluster, "cluster");
                w.Bool(s.Single, "single");
                w.I32(s.Area, "area");
                w.Bool(s.Fertile, "fertile");
                w.I32(s.SoilX, "soilX");
                w.I32(s.SoilY, "soilY");
                w.F64(s.BaseX, "baseX");
                w.F64(s.BaseY, "baseY");
                w.F64(s.Width, "width");
                w.F64(s.RestLen, "restLen");
                w.F64(s.MaxArcLen, "maxArc");
                w.F64(s.MaxLaunchLen, "maxLaunch");
                w.F64(s.CurLen, "curLen");
                w.I32(s.Pts.Length, "pts#");
                for (int k = 0; k < s.Pts.Length; k++)
                {
                    w.F64(s.Pts[k].X, "pt" + k + ".x");
                    w.F64(s.Pts[k].Y, "pt" + k + ".y");
                    w.F64(s.Pts[k].Vx, "pt" + k + ".vx");
                    w.F64(s.Pts[k].Vy, "pt" + k + ".vy");
                }
                Write(w, "cells", s.Cells);
                Write(w, "pathCells", s.Path);
                Write(w, "endCells", s.End);
                w.U8((int)s.Mode, "mode");
                w.Bool(s.Settled, "settled");
                w.Bool(s.Controlled, "controlled");
                w.F64(s.LaunchVx, "launchVx");
                w.F64(s.LaunchVy, "launchVy");
                w.F64(s.LaunchGoalLen, "launchGoal");
                w.F64(s.LaunchT, "launchT");
                w.F64(s.HoldPeakT, "holdPeak");
                w.F64(s.Windup, "windup");
                w.I32(s.HitCooldowns.Count, "hitCd#");
                for (int q = 0; q < A.Characters.Count; q++)
                    foreach ((Entity who, double left) in s.HitCooldowns)
                        if (who == A.Characters[q])
                        {
                            w.I32(E.Refs.Body(who), "hitCd");
                            w.F64(left, "hitCd.t");
                        }
                w.F64(s.Heat, "heat");
                w.Bool(s.Blocked, "blocked");
                if (s.Blocked)
                {
                    w.I32(s.BlockedX, "blocked.x");
                    w.I32(s.BlockedY, "blocked.y");
                    w.I32(s.BlockedChunk, "blocked.chunk");
                }
                w.I32(s.Contacts.Count, "contacts#");
                for (int k = 0; k < s.Contacts.Count; k++)
                {
                    VineContact c = s.Contacts[k];
                    w.Enter("contact" + k);
                    w.U8((int)c.Kind, "kind");
                    w.I32(c.Kind == HoldKind.Fighter ? E.Refs.Body(c.Target) : c.Kind == HoldKind.Chunk ? c.Key.A : c.Mat, "ref");
                    w.F64(c.X, "x");
                    w.F64(c.Y, "y");
                    Write(w, "key", c.Key);
                    if (c.Kind == HoldKind.Terrain) Write(w, c.Body);
                    w.Leave();
                }
                w.I32(s.Bonds.Count, "bounds#");
                for (int k = 0; k < s.Bonds.Count; k++)
                {
                    VineBond b = s.Bonds[k];
                    w.Enter("bound" + k);
                    w.U8((int)b.Kind, "kind");
                    w.I32(b.Kind == HoldKind.Fighter ? E.Refs.Body(b.Target) : b.Kind == HoldKind.Chunk ? E.Refs.Chunk(b.Target) : b.Mat,
                        "ref");
                    w.F64(b.Mass, "mass");
                    w.F64(b.Capacity, "cap");
                    w.Bool(b.CanControl, "ctrl");
                    w.F64(b.Snap, "snap");
                    if (b.Kind == HoldKind.Terrain)
                    {
                        w.I32(b.AnchorX, "ax");
                        w.I32(b.AnchorY, "ay");
                        Write(w, "key", b.BodyKey);
                        w.F64(b.TotalMass, "total");
                        w.F64(b.ExactMass, "exact");
                        w.Bool(b.Immovable, "immovable");
                        w.I32(b.X0, "x0");
                        w.I32(b.X1, "x1");
                        w.I32(b.Y0, "y0");
                        w.I32(b.Y1, "y1");
                    }
                    else
                    {
                        w.F64(b.HoldX, "holdX");
                        w.F64(b.HoldY, "holdY");
                        w.F64(b.LocalX, "localX");
                        w.F64(b.LocalY, "localY");
                    }
                    w.Leave();
                }
                w.F64(s.BoundMass, "boundMass");
                w.F64(s.BoundCapacity, "boundCap");
                w.Bool(s.BoundCanControl, "boundCtrl");
                w.Leave();
            }
        }

        public override void ReadState(StateReader r, Entity p)
        {
            ref WoodHand h = ref Of(p);
            h = WoodHand.New();
            h.Sprouted = r.Bool();
            h.Grappling = r.Bool();
            if (h.Grappling)
            {
                h.GrappleX = r.F64();
                h.GrappleY = r.F64();
                h.GrappleT = r.F64();
            }
            h.Scope = (VineScope)r.U8();
            h.LastScope = (VineScope)r.U8();
            h.NextCluster = r.I32();
            h.RawCount = r.I32();
            for (int k = 0; k < h.RawCount; k++) h.Raw[k] = new TrailPoint { X = r.F64(), Y = r.F64(), Frame = r.I32() };
            int strands = r.I32();
            for (int n = 0; n < strands; n++)
            {
                var s = new Strand
                {
                    Cluster = r.I32(),
                    Single = r.Bool(),
                    Area = r.I32(),
                    Fertile = r.Bool(),
                    SoilX = r.I32(),
                    SoilY = r.I32(),
                    BaseX = r.F64(),
                    BaseY = r.F64(),
                    Width = r.F64(),
                    RestLen = r.F64(),
                    MaxArcLen = r.F64(),
                    MaxLaunchLen = r.F64(),
                    CurLen = r.F64()
                };
                int points = r.I32();
                if (points != s.Pts.Length) throw new InvalidOperationException("Dây leo trong bản chụp có số đốt lạ: " + points);
                for (int k = 0; k < points; k++) s.Pts[k] = new VinePoint { X = r.F64(), Y = r.F64(), Vx = r.F64(), Vy = r.F64() };
                Read(r, s.Cells);
                Read(r, s.Path);
                Read(r, s.End);
                s.Mode = (VineMode)r.U8();
                s.Settled = r.Bool();
                s.Controlled = r.Bool();
                s.LaunchVx = r.F64();
                s.LaunchVy = r.F64();
                s.LaunchGoalLen = r.F64();
                s.LaunchT = r.F64();
                s.HoldPeakT = r.F64();
                s.Windup = r.F64();
                int hits = r.I32();
                for (int k = 0; k < hits; k++)
                {
                    Entity who = E.Refs.Body(r.I32());
                    s.SetHit(who, r.F64());
                }
                s.Heat = r.F64();
                s.Blocked = r.Bool();
                if (s.Blocked)
                {
                    s.BlockedX = r.I32();
                    s.BlockedY = r.I32();
                    s.BlockedChunk = r.I32();
                }
                int contacts = r.I32();
                for (int k = 0; k < contacts; k++)
                {
                    var c = new VineContact { Kind = (HoldKind)r.U8() };
                    int q = r.I32();
                    if (c.Kind == HoldKind.Fighter) c.Target = E.Refs.Body(q);
                    else if (c.Kind == HoldKind.Chunk) c.Target = E.Refs.Chunk(q);
                    else c.Mat = (byte)q;
                    c.X = r.F64();
                    c.Y = r.F64();
                    c.Key = ReadKey(r);
                    if (c.Kind == HoldKind.Terrain) c.Body = ReadBody(r);
                    s.Contacts.Add(c);
                }
                int bonds = r.I32();
                for (int k = 0; k < bonds; k++)
                {
                    var b = new VineBond { Kind = (HoldKind)r.U8() };
                    int q = r.I32();
                    if (b.Kind == HoldKind.Fighter) b.Target = E.Refs.Body(q);
                    else if (b.Kind == HoldKind.Chunk)
                    {
                        b.Target = E.Refs.Chunk(q);
                        b.ChunkId = q;
                    }
                    else b.Mat = (byte)q;
                    b.Mass = r.F64();
                    b.Capacity = r.F64();
                    b.CanControl = r.Bool();
                    b.Snap = r.F64();
                    if (b.Kind == HoldKind.Terrain)
                    {
                        b.AnchorX = r.I32();
                        b.AnchorY = r.I32();
                        b.BodyKey = ReadKey(r);
                        b.TotalMass = r.F64();
                        b.ExactMass = r.F64();
                        b.Immovable = r.Bool();
                        b.X0 = r.I32();
                        b.X1 = r.I32();
                        b.Y0 = r.I32();
                        b.Y1 = r.I32();
                    }
                    else
                    {
                        b.HoldX = r.F64();
                        b.HoldY = r.F64();
                        b.LocalX = r.F64();
                        b.LocalY = r.F64();
                    }
                    s.Bonds.Add(b);
                }
                s.BoundMass = r.F64();
                s.BoundCapacity = r.F64();
                s.BoundCanControl = r.Bool();
                h.Strands.Add(s);
            }
        }
    }

    /// <summary>Hạt Mầm: chạm đất/bùn/dây thì nảy một bụi dây leo, chạm địch thì quấn lấy chân.</summary>
    sealed class SeedPod : ShotBehaviour
    {
        readonly ElementsWorld _e;
        readonly MatterWorld _m;
        readonly VineOps _vines;
        readonly double _damage;

        public SeedPod(ElementsWorld e, WoodKit kit) : base(ShotKind.SeedPod, deflectable: true, ridesWind: true)
        {
            _e = e;
            _m = e.Matter;
            _vines = kit.Vines;
            _damage = kit.Def.Number("podDamage");
        }

        public override void Step(ref Shot s, in Tick tick)
        {
            double dt = tick.Dt;
            s.Vy += 260 * dt;
            int n = Math.Max(1, DMath.Ceil(DMath.Max(Math.Abs(s.Vx), Math.Abs(s.Vy)) * dt));
            ActorWorld a = _e.Actors;
            for (int k = 0; k < n; k++)
            {
                double nx = s.X + s.Vx * dt / n, ny = s.Y + s.Vy * dt / n;
                ShotOps.Contact hit = _e.Shots.Hit(s.Owner, nx, ny, false);
                if (hit == ShotOps.Contact.Fighter)
                {
                    for (int q = 0; q < a.Characters.Count; q++)
                    {
                        Entity f = a.Characters[q];
                        if (!a.IsEnemy(s.Owner, f) || !ShotOps.Near(a.Bodies.Get(f), nx, ny)) continue;
                        if (a.Hit(f, new Blow(_damage, Element.Wood, (s.Vx < 0 ? -1 : 1) * 95, -55, .22)))
                            a.Apply(f, Status.Entangled, 1.6);
                        Body b = a.Bodies.Get(f);
                        _vines.Wrap(b.X + b.W / 2, b.Y + b.H, 14);
                        break;
                    }
                    _m.Fx.Ring(s.X, s.Y, 14, 0x47b863);
                    s.Dead = true;
                    return;
                }
                if (hit == ShotOps.Contact.Solid)
                {
                    if (_vines.Wrap(s.X, s.Y, 18) > 0)
                    {
                        _m.Fx.Ring(s.X, s.Y, 16, 0x47b863);
                        _m.Fx.Spark(s.X, s.Y, 8, 0xb5f5c0, -25);
                    }
                    else _m.Fx.Spark(s.X, s.Y, 6, 0x9e8468, -18);
                    s.Dead = true;
                    return;
                }
                s.X = nx;
                s.Y = ny;
            }
            _m.Fx.Spark(s.X, s.Y, 1, s.Amplified ? 0xe4fff8 : 0x7ae891, 0, .2, .35);
            s.Life -= dt;
            if (s.Life <= 0 || s.Y > GH + 8 || s.X < 0 || s.X > GW) s.Dead = true;
        }
    }
}
