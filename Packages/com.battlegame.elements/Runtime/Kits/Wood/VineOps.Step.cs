using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Elements
{
    public sealed partial class VineOps
    {
        /// <summary>Phép đo con trỏ chung cho mọi dây trong một khung.</summary>
        struct Pointer
        {
            public double Dx, Dy, Dist, Vx, Vy, Speed, OutSpeed;
            public bool Outside;
        }

        Pointer Measure(Entity p, in Hand h)
        {
            ref Body b = ref A.Bodies.Get(p);
            var m = new Pointer { Dx = h.Mx - b.Cx, Dy = h.My - b.Cy };
            m.Dist = DMath.Hypot(m.Dx, m.Dy);
            m.Outside = m.Dist > _reach;
            RawFlick(p, h, out m.Vx, out m.Vy);
            m.Speed = DMath.Hypot(m.Vx, m.Vy);
            m.OutSpeed = m.Dist > 1 ? (m.Vx * m.Dx + m.Vy * m.Dy) / m.Dist : 0;
            return m;
        }

        /// <summary>Một khung của mọi dây: kiểm đứt → xoá pixel cũ → chuyển động → vẽ lại → cảm biến chạm.</summary>
        public void Step(Entity p, ref Hand h, double dt)
        {
            List<Strand> strands = StrandsOf(p);
            if (strands.Count == 0) return;
            Pointer m = Measure(p, h);
            foreach (Strand s in strands)
                for (int k = s.HitCooldowns.Count - 1; k >= 0; k--)
                {
                    (Entity who, double left) = s.HitCooldowns[k];
                    if (left <= dt) s.HitCooldowns.RemoveAt(k); else s.HitCooldowns[k] = (who, left - dt);
                }
            Sever(p, strands);
            List<Strand> active = Prepare(p, ref h, strands);
            if (active.Count == 0) return;

            double followX = 0, boundX = 0;
            int follow = 0, bound = 0;
            TargetKey first = default;
            bool manyTargets = false;                                   // các dây cùng được lái thì toả ra quanh con trỏ
            foreach (Strand s in active)
            {
                if (s.Mode == VineMode.Follow && s.Controlled)
                {
                    followX += s.BaseX;
                    follow++;
                }
                if (s.IsBound && s.Controlled && InReach(p, s, 4))
                {
                    TargetKey k = KeyOf(s.Bonds[0]);
                    if (bound == 0) first = k;
                    else if (!k.Equals(first)) manyTargets = true;
                    boundX += s.BaseX;
                    bound++;
                }
            }
            if (follow > 0) followX /= follow;
            if (bound > 0) boundX /= bound;
            _led.Clear();
            foreach (Strand s in active)
            {
                if (s.IsBound)
                {
                    if (s.Contacts.Count > 0) s.Contacts.Clear();
                    Hold(p, ref h, s, dt, m.Outside, manyTargets && s.Controlled ? Clamp((s.BaseX - boundX) * .45, -26, 26) : 0);
                    continue;
                }
                switch (s.Mode)
                {
                    case VineMode.Grow: Grow(s, dt); break;
                    case VineMode.Follow: Follow(p, ref h, s, dt, m, follow > 1 ? Clamp((s.BaseX - followX) * .35, -18, 18) : 0); break;
                    case VineMode.Launch: Fly(p, s, dt); break;
                    case VineMode.Retract: Retract(s, dt); break;
                    case VineMode.Idle: Rest(s, dt); break;
                }
            }
            foreach (Strand s in active)
            {
                Paint(s);
                s.Contacts = s.Controlled && InReach(p, s, 4)
                    && (h.Secondary || s.Mode == VineMode.Follow || s.Mode == VineMode.Launch || s.IsBound)
                    ? Contacts(p, s)
                    : new List<VineContact>();
            }
        }

        // ================================================================ trước khi chuyển động
        /// <summary>Dây bị chém ngang: phần đứt tan đi, mối trói mất ngay, gốc còn lại co về.</summary>
        void Sever(Entity p, List<Strand> strands)
        {
            var cuts = new List<(Strand s, Cut cut)>();
            foreach (Strand s in strands)
            {
                if (!(s.IsBound || (s.Mode != VineMode.Grow && s.CurLen >= 10))) continue;
                Cut c = Audit(s);
                if (c.Severed) cuts.Add((s, c));
            }
            foreach ((Strand s, Cut c) in cuts)
            {
                foreach (int i in s.Cells)
                    if (G.Mat[i] == Mat.Vine && (c.Stamp == 0 || M.Marks.Mark[i] != c.Stamp))
                    {
                        G.Set(i, 0);
                        Fx.Spark(i % GW + .5, i / GW + .5, 1, 0x7ae891, -18, 1, .25);
                    }
                Fx.Spark(c.FarX, c.FarY, 9, 0xb5f5c0, -28);
                Fx.Ring(c.FarX, c.FarY, 12, 0x7ae891);
                Unbind(p, s, true, severed: true);
                if (c.RootLost || c.Far < 3)
                {
                    Erase(s, out _, out _, out _);
                    strands.Remove(s);
                    continue;
                }
                s.CurLen = Clamp(c.Far, 4, s.RestLen);
                s.Mode = VineMode.Idle;
                s.Controlled = false;
                s.Settled = false;
                VinePoint[] q = s.Pts;
                int n = q.Length - 1;
                q[n].X = c.FarX;
                q[n].Y = c.FarY;
                for (int k = 1; k < n; k++)
                {
                    double f = (double)k / n;
                    q[k].X = Lerp(s.BaseX, c.FarX, f);
                    q[k].Y = Lerp(s.BaseY, c.FarY, f);
                }
            }
        }

        /// <summary>Bỏ dây mất gốc hoặc đã cháy/hoá gỗ, cập nhật quyền điều khiển, xoá tạm pixel của các dây sắp chuyển động.</summary>
        List<Strand> Prepare(Entity p, ref Hand h, List<Strand> strands)
        {
            var active = new List<Strand>();
            double mana = A.Energies.Get(p).Mana;
            for (int n = strands.Count - 1; n >= 0; n--)
            {
                Strand s = strands[n];
                if (!IsSoil(G.At(s.SoilX, s.SoilY)))
                {
                    Unbind(p, s, true, severed: true);
                    Erase(s, out _, out _, out _);
                    strands.RemoveAt(n);
                    continue;
                }
                bool near = InReach(p, s, 4);
                if (s.Controlled && !near)
                {
                    s.Controlled = false;
                    if (s.Mode == VineMode.Follow)
                    {
                        s.Mode = VineMode.Idle;
                        s.Windup = 0;
                        s.Settled = false;
                    }
                }
                if (!s.IsBound && h.Secondary && s.Controlled && near && mana > .2
                    && (s.Mode == VineMode.Idle || s.Mode == VineMode.Retract || (s.Mode == VineMode.Grow && s.CurLen >= s.RestLen * .55)))
                {
                    s.Mode = VineMode.Follow;
                    s.Settled = false;
                }
                if (!s.IsBound && s.Mode == VineMode.Idle && s.Settled)    // dây đứng yên: chỉ trông xem nó còn sống không
                {
                    int vine = 0, wood = 0, fire = 0;
                    foreach (int i in s.Cells)
                    {
                        byte q = G.Mat[i];
                        if (q == Mat.Vine) vine++;
                        else if (q == Mat.Wood) wood++;
                        else if (q == Mat.Fire) fire++;
                    }
                    if (wood >= DMath.Max(4, s.Cells.Count * .3) || fire >= DMath.Max(4, s.Cells.Count * .25) || vine == 0)
                        strands.RemoveAt(n);
                    continue;
                }
                Erase(s, out int burned, out int lignified, out int hottest);
                if (hottest > 0) s.Heat = Math.Max(0, hottest - 2);
                if (lignified >= DMath.Max(4, s.Area * .25) || burned >= 6)
                {
                    Unbind(p, s, true, severed: true);
                    strands.RemoveAt(n);
                    continue;
                }
                active.Add(s);
            }
            return active;
        }

        // ================================================================ từng kiểu chuyển động
        static void Ease(ref double v, double to, double k) => v += (to - v) * DMath.Min(1, k);

        static void Grow(Strand s, double dt)
        {
            s.CurLen = DMath.Min(s.RestLen, s.CurLen + 150 * dt);
            ref VinePoint tip = ref s.Tip;
            Ease(ref tip.X, s.BaseX, dt * 20);
            Ease(ref tip.Y, s.BaseY - s.CurLen, dt * 20);
            int n = s.Pts.Length - 1;
            for (int k = 1; k < n; k++)
            {
                double f = (double)k / n;
                s.Pts[k].X = Lerp(s.BaseX, tip.X, f);
                s.Pts[k].Y = Lerp(s.BaseY, tip.Y, f);
            }
            SolveChain(s, tip.X, tip.Y);
            if (s.CurLen >= s.RestLen - .4)
            {
                s.CurLen = s.RestLen;
                s.Mode = VineMode.Idle;
            }
        }

        static void Retract(Strand s, double dt)
        {
            s.CurLen = DMath.Max(s.RestLen, s.CurLen - 210 * dt);
            double gx = s.BaseX, gy = s.BaseY - s.CurLen;
            ref VinePoint tip = ref s.Tip;
            Ease(ref tip.X, gx, dt * 10);
            Ease(ref tip.Y, gy, dt * 10);
            SolveChain(s, tip.X, tip.Y);
            if (s.CurLen <= s.RestLen + .5 && DMath.Hypot(tip.X - gx, tip.Y - gy) < 3)
            {
                s.CurLen = s.RestLen;
                s.Mode = VineMode.Idle;
            }
        }

        static void Rest(Strand s, double dt)
        {
            if (s.CurLen > s.RestLen + 1) s.CurLen = DMath.Max(s.RestLen, s.CurLen - 120 * dt);
            else if (s.CurLen < s.RestLen - 1) s.CurLen = DMath.Min(s.RestLen, s.CurLen + 90 * dt);
            ref VinePoint tip = ref s.Tip;
            double gx = s.BaseX + Clamp((tip.X - s.BaseX) * .88, -s.RestLen * .55, s.RestLen * .55);
            double off = gx - s.BaseX;
            double gy = s.BaseY - Math.Sqrt(DMath.Max(16, s.CurLen * s.CurLen - off * off));
            double moved = DMath.Hypot(gx - tip.X, gy - tip.Y);
            Ease(ref tip.X, gx, dt * 8);
            Ease(ref tip.Y, gy, dt * 8);
            tip.Vx *= .7;
            tip.Vy *= .7;
            SolveChain(s, tip.X, tip.Y);
            if (moved < .45 && Math.Abs(s.CurLen - s.RestLen) < .6) s.Settled = true;
        }

        /// <summary>Uốn theo con trỏ; con trỏ ra ngoài tầm thì lấy đà, vung đủ mạnh thì phóng.</summary>
        void Follow(Entity p, ref Hand h, Strand s, double dt, in Pointer m, double spread)
        {
            ref Energy en = ref A.Energies.Get(p);
            if (!h.Secondary || !s.Controlled || !InReach(p, s, 4) || en.Mana < .2)
            {
                s.Mode = VineMode.Idle;
                s.Controlled = false;
                return;
            }
            en.Mana = DMath.Max(0, en.Mana - 4.5 * dt);
            ref VinePoint tip = ref s.Tip;
            int n = s.Pts.Length - 1;
            if (!m.Outside)
            {
                double gx = Clamp(h.Mx + spread, 6, GW - 7);
                double gy = Clamp(h.My, 4, GH - 14);
                double want = Clamp(DMath.Hypot(gx - s.BaseX, gy - s.BaseY), DMath.Min(s.RestLen, 10), s.MaxArcLen);
                Ease(ref s.CurLen, want, dt * 15);
                Ease(ref tip.Vx, (gx - tip.X) * 22, dt * 16);
                Ease(ref tip.Vy, (gy - tip.Y) * 22, dt * 16);
                tip.X += tip.Vx * dt;
                tip.Y += tip.Vy * dt;
                for (int k = 1; k < n; k++)
                {
                    double f = (double)k / n;
                    Ease(ref s.Pts[k].X, Lerp(s.BaseX, tip.X, f), dt * 11);
                    Ease(ref s.Pts[k].Y, Lerp(s.BaseY, tip.Y, f) - DMath.Sin(f * Math.PI) * 5, dt * 11);
                }
                SolveChain(s, tip.X, tip.Y);
                s.Windup = m.Speed > 90 ? Clamp(s.Windup + dt * 2.4, 0, 1) : DMath.Max(0, s.Windup - dt * 1.1);
                Lash(p, s, false);
                return;
            }
            if (m.OutSpeed > 175 && (s.Windup > .12 || m.Speed > 220))
            {
                Launch(p, ref h, s, m.Vx, m.Vy, true);
                return;
            }
            s.Windup = Clamp(s.Windup + dt * 1.85, 0, 1);
            double recoil = 6 * s.Windup;
            double ox = Clamp(h.Cx - m.Dx / m.Dist * recoil + spread, 6, GW - 7);
            double oy = Clamp(h.Cy - m.Dy / m.Dist * recoil, 4, GH - 14);
            Ease(ref s.CurLen, Clamp(DMath.Hypot(ox - s.BaseX, oy - s.BaseY), DMath.Min(s.RestLen, 12), s.MaxArcLen), dt * 14);
            Ease(ref tip.X, ox, dt * 16);
            Ease(ref tip.Y, oy, dt * 16);
            SolveChain(s, tip.X, tip.Y);
            Fx.Spark(tip.X, tip.Y, 1, 0xb5f5c0, -15, .3, .35);
            Lash(p, s, false);
        }

        /// <summary>Phóng ngọn dây theo đà: hướng tới con trỏ, pha một phần hướng vẩy.</summary>
        public void Launch(Entity p, ref Hand h, Strand s, double vx, double vy, bool outside)
        {
            ref VinePoint tip = ref s.Tip;
            double speed = DMath.Hypot(vx, vy);
            double dx = h.Mx - tip.X;
            double dy = h.My - tip.Y;
            double d = DMath.Or(DMath.Hypot(dx, dy), 1);
            double ux, uy;
            if (outside)
            {
                double fx = speed > 40 ? vx / speed : dx / d;
                double fy = speed > 40 ? vy / speed : dy / d;
                double blend = fx * (dx / d) + fy * (dy / d) > .2 ? .28 : 0;
                double rx = dx / d * (1 - blend) + fx * blend;
                double ry = dy / d * (1 - blend) + fy * blend;
                double r = DMath.Or(DMath.Hypot(rx, ry), 1);
                ux = rx / r;
                uy = ry / r;
            }
            else
            {
                ux = speed > 10 ? vx / speed : dx / d;
                uy = speed > 10 ? vy / speed : dy / d;
            }
            double power = Clamp(DMath.Max(DMath.Max(s.Windup, speed / 320), outside ? .65 : .4), .4, 1.35);
            double v = 400 + power * 230;
            double inertia = 46 + power * 105;
            double goal = outside
                ? DMath.Max(DMath.Max(s.RestLen + 55, DMath.Hypot(h.Mx - s.BaseX, h.My - s.BaseY) + 22), s.CurLen + inertia)
                : s.CurLen + inertia;
            s.LaunchGoalLen = Clamp(goal, s.RestLen + 40, s.MaxLaunchLen);
            s.LaunchVx = ux * v;
            s.LaunchVy = uy * v;
            s.Mode = VineMode.Launch;
            s.LaunchT = 0;
            s.HoldPeakT = 0;
            s.Windup = 0;
            s.Settled = false;
            ref Energy en = ref A.Energies.Get(p);
            if (en.Mana >= 3) en.Mana -= 3;
            Fx.Streak(tip.X, tip.Y, tip.X + ux * 24, tip.Y + uy * 24);
            Fx.Spark(tip.X, tip.Y, 8, 0xb5f5c0);
        }

        void Fly(Entity p, Strand s, double dt)
        {
            s.LaunchT += dt;
            if (s.HoldPeakT > 0)
            {
                s.HoldPeakT -= dt;
                Lash(p, s, true);
                if (s.HoldPeakT <= 0)
                {
                    s.Mode = VineMode.Retract;
                    s.Controlled = false;
                }
                return;
            }
            s.LaunchVy += 95 * dt;
            s.LaunchVx *= .975;
            s.LaunchVy *= .975;
            ref VinePoint tip = ref s.Tip;
            double nx = Clamp(tip.X + s.LaunchVx * dt, 5, GW - 6);
            double ny = Clamp(tip.Y + s.LaunchVy * dt, 3, GH - 14);
            bool wall = T.Blocks[G.At(DMath.Round(nx), DMath.Round(ny))];
            if (!wall)
            {
                tip.X = nx;
                tip.Y = ny;
            }
            double far = DMath.Hypot(tip.X - s.BaseX, tip.Y - s.BaseY);
            s.CurLen = DMath.Min(s.LaunchGoalLen, DMath.Max(s.CurLen, far + 2));
            SolveChain(s, tip.X, tip.Y);
            bool hit = Lash(p, s, true);
            if (hit || wall || far >= s.LaunchGoalLen - 2 || DMath.Hypot(s.LaunchVx, s.LaunchVy) < 70 || s.LaunchT > .42)
            {
                s.LaunchVx = 0;
                s.LaunchVy = 0;
                s.HoldPeakT = hit ? .2 : .14;
            }
        }

        // ================================================================ dây đang trói
        /// <summary>Vật đã có dây dẫn đầu tính lực trong khung này (nhiều dây cùng bám một vật thì chỉ tính một lần).</summary>
        readonly HashSet<TargetKey> _led = new HashSet<TargetKey>();
        VineMode FreeMode(Entity p, in Hand h, Strand s) => s.Controlled && h.Secondary && InReach(p, s) ? VineMode.Follow : VineMode.Idle;

        void Hold(Entity p, ref Hand h, Strand s, double dt, bool outside, double spread)
        {
            List<Strand> all = StrandsOf(p);
            bool steering = h.Secondary && s.Controlled && InReach(p, s, 4);
            double wantX = (outside ? h.Cx : h.Mx) + spread;
            double wantY = outside ? h.Cy : h.My;
            for (int n = 0; n < s.Bonds.Count; n++)
            {
                if (!Validate(p, s, n, all, dt, out double capacity))
                {
                    n--;
                    continue;
                }
                VineBond b = s.Bonds[n];
                Weigh(b, p, capacity);
                if (b.Kind == HoldKind.Chunk && _chunks.Get(b.Target).Hot > 95)
                    s.Heat = DMath.Min(255, s.Heat + (_chunks.Get(b.Target).Hot - 85) * dt * 1.5);
                else if (b.Kind == HoldKind.Fighter && A.Statuses.Get(b.Target)[Status.Burning] > .05)
                    s.Heat = DMath.Min(255, s.Heat + 60 * dt);
                AttachPoint(b, out double ax, out double ay);
                if (DMath.Hypot(ax - s.BaseX, ay - s.BaseY) > s.MaxLaunchLen + 26)
                {
                    Unbind(p, s, b, false, severed: true);
                    n--;
                    continue;
                }
                if (_led.Add(KeyOf(b)) && !Drive(p, ref h, s, b, all, capacity, dt, wantX, wantY, ax, ay)) break;
            }
            s.Summarize();
            if (!s.IsBound)
            {
                s.Mode = FreeMode(p, h, s);
                return;
            }
            Drape(ref h, s, dt, steering);
        }

        /// <summary>
        /// Mối trói thứ n còn hợp lệ không? Vật đã chết/vỡ thì thả; địa hình vừa rời thành khối thì bám theo khối; đủ sức thì nhổ
        /// bật lên. capacity = tổng sức các dây đang cùng bám vật này.
        /// </summary>
        bool Validate(Entity p, Strand s, int n, List<Strand> all, double dt, out double capacity)
        {
            VineBond b = s.Bonds[n];
            capacity = 0;
            bool gone = b.Kind == HoldKind.Fighter
                ? !A.IsAlive(b.Target)
                : b.Kind == HoldKind.Chunk && !(_chunks.Alive(b.Target) && _chunks.Get(b.Target).Live > 0);
            if (gone)
            {
                Unbind(p, s, b, true);
                return false;
            }
            if (b.Kind == HoldKind.Terrain)
            {
                if (G.At(b.AnchorX, b.AnchorY) == b.Mat)
                {
                    int heat = G.Heat[b.AnchorY * GW + b.AnchorX];
                    if (heat > 95) s.Heat = DMath.Min(255, s.Heat + (heat - 80) * dt * 1.6);
                }
                else
                {
                    Entity e = Inside(b.AnchorX, b.AnchorY) ? _chunks.ById(G.Dyn[b.AnchorY * GW + b.AnchorX]) : Entity.None;
                    if (!_chunks.Alive(e) || _chunks.Get(e).Live <= 0)
                    {
                        Unbind(p, s, b, true);
                        return false;
                    }
                    ref Chunk c = ref _chunks.Get(e);
                    VineBond nb = BondTo(e);
                    nb.LocalX = Clamp(b.AnchorX - c.Ox, c.X0, c.X1);
                    nb.LocalY = Clamp(b.AnchorY - c.Oy, c.Y0, c.Y1);
                    s.Bonds[n] = b = nb;
                }
            }
            TargetKey key = KeyOf(b);
            capacity = CapacityOn(all, key);
            if (b.Kind != HoldKind.Terrain || b.Immovable || FrameNow % 12 != 0) return true;
            TerrainBody body = Inspect(b.AnchorX, b.AnchorY);
            if (body == null)
            {
                Unbind(p, s, b, true);
                return false;
            }
            b.SetBody(body);
            Entity torn = TearOut(p, body, all, capacity);
            if (torn.IsNone) return true;
            ref Chunk k = ref _chunks.Get(torn);
            foreach (Strand o in all)
                for (int q = 0; q < o.Bonds.Count; q++)
                {
                    VineBond was = o.Bonds[q];
                    if (!KeyOf(was).Equals(key)) continue;
                    VineBond nb = BondTo(torn);
                    bool t = was.Kind == HoldKind.Terrain;
                    nb.LocalX = Clamp(t ? was.AnchorX : DMath.Round(k.Cx), k.X0, k.X1);
                    nb.LocalY = Clamp(t ? was.AnchorY : DMath.Round(k.Cy), k.Y0, k.Y1);
                    o.Bonds[q] = nb;
                }
            Fx.Ring(k.Cx, k.Cy, 18, 0x7ae891);
            Fx.Shake(3);
            return true;
        }

        readonly List<Pulling> _team = new List<Pulling>();

        /// <summary>Dây dẫn đầu tính lực cho cả nhóm cùng bám vật này. Trả về false nếu cả nhóm vừa phải thả.</summary>
        bool Drive(Entity p, ref Hand h, Strand lead, VineBond b, List<Strand> all, double capacity, double dt, double wantX, double wantY,
            double ax, double ay)
        {
            TargetKey key = KeyOf(b);
            _team.Clear();
            int active = 0;
            double baseX = 0, baseY = 0, arc = 0;
            foreach (Strand s in all)
                foreach (VineBond q in s.Bonds)
                {
                    if (!KeyOf(q).Equals(key)) continue;
                    bool on = h.Secondary && s.Controlled && InReach(p, s, 4);
                    _team.Add(new Pulling { S = s, B = q, Active = on });
                    if (on)
                    {
                        active++;
                        baseX += s.BaseX;
                        baseY += s.BaseY;
                        arc += s.MaxArcLen;
                    }
                }
            if (_team.Count >= 2 && b.Kind != HoldKind.Fighter && Strain(p, _team, b, dt, wantX, wantY)) return true;
            if (active > 1)
            {
                baseX /= active;
                baseY /= active;
                arc /= active;
            }
            else if (active == 0)
            {
                baseX = lead.BaseX;
                baseY = lead.BaseY;
                arc = lead.MaxArcLen;
            }
            ref Energy en = ref A.Energies.Get(p);
            double load = capacity > 0 ? Clamp(b.Mass / capacity, 0, 1) : 1;
            double grip = Clamp(1 - load * .7, .18, 1);
            CenterOf(b, out double cx, out double cy);
            if (b.Kind == HoldKind.Fighter)
                return DriveFighter(p, ref h, ref en, b, active, capacity, dt, wantX - baseX, wantY - baseY, baseX, baseY, arc, load, grip,
                    cx, cy);
            if (b.Kind == HoldKind.Chunk)
                return DriveChunk(p, ref h, ref en, b, active, capacity, dt, wantX - baseX, wantY - baseY, baseX, baseY, arc, load, grip,
                    cx, cy);
            if (active > 0 && en.Mana > .2)
            {
                en.Mana = DMath.Max(0, en.Mana - 2.2 * dt);
                Fx.Spark(ax, ay, 1, 0xff9d57, -16, .35, .35);
            }
            return true;
        }

        void DropTeam(Entity p)
        {
            foreach (Pulling q in _team.ToArray()) Unbind(p, q.S, q.B, true);
        }

        static double Along(double from, double d, double dist, double arc) => from + d / dist * DMath.Min(dist, arc);

        bool DriveFighter(Entity p, ref Hand h, ref Energy en, VineBond b, int active, double capacity, double dt, double dx, double dy,
            double baseX, double baseY, double arc, double load, double grip, double cx, double cy)
        {
            ref Body f = ref A.Bodies.Get(b.Target);
            A.Apply(b.Target, Status.Entangled, .25);
            if (!b.CanControl)
            {
                if (active > 0 && en.Mana > .2)
                {
                    en.Mana = DMath.Max(0, en.Mana - 3 * dt);
                    double off = h.Cx - cx, d0 = DMath.Or(Math.Abs(off), 1);
                    f.Vx += DMath.Sign(off) * DMath.Min(26 * (capacity / DMath.Max(1, b.Mass)), d0) * dt * 2.5;
                    Fx.Spark(cx, cy, 1, 0xff9d57, -16, .35, .35);
                }
                return true;
            }
            double upkeep = (active > 0 ? 3.2 + b.Mass * .028 : 1.5 + b.Mass * .012) * dt;
            if (en.Mana < upkeep)
            {
                DropTeam(p);
                return false;
            }
            en.Mana -= upkeep;
            double gx = b.HoldX, gy = b.HoldY;
            if (active > 0)
            {
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                gx = Clamp(Along(baseX, dx, d, arc), 10, GW - 16);
                gy = Clamp(Along(baseY, dy, d, arc), 10, GH - 30);
                foreach (Pulling q in _team)
                {
                    q.B.HoldX = gx;
                    q.B.HoldY = gy;
                }
            }
            double max = 290 * grip;
            double tvx = Clamp((gx - cx) * 11 * grip, -max, max);
            double tvy = Clamp((gy + load * 14 - cy) * 11 * grip, -max, max);
            double k = DMath.Min(1, dt * (14 * grip + 3));
            f.Vx += (tvx - f.Vx) * k;
            f.Vy += (tvy - f.Vy) * k - M.Rules.Gravity * A.StatusFactor(b.Target, ActorWorld.Factor.Gravity) * dt;
            if (DMath.Hypot(f.Vx, f.Vy) > 135)
            {
                ref Motor m = ref A.Motors.Get(b.Target);
                m.Stun = DMath.Max(m.Stun, .08);
            }
            return true;
        }

        bool DriveChunk(Entity p, ref Hand h, ref Energy en, VineBond b, int active, double capacity, double dt, double dx, double dy,
            double baseX, double baseY, double arc, double load, double grip, double cx, double cy)
        {
            ref Chunk c = ref _chunks.Get(b.Target);
            ref ChunkGrip g = ref E.Grip.Of(b.Target);
            if (!b.CanControl)
            {
                if (c.HeldBy == p) c.HeldBy = Entity.None;
                c.Vx *= 1 - .06 * Clamp(capacity / DMath.Max(1, b.Mass), .05, .95);
                if (active > 0 && en.Mana > .2)
                {
                    en.Mana = DMath.Max(0, en.Mana - 2.5 * dt);
                    Fx.Spark(cx, cy, 1, 0xff9d57, -16, .35, .35);
                }
                return true;
            }
            if (g.Tug && g.Holder == p)
            {
                double ox = h.Cx - cx;
                double oy = h.Cy - cy;
                double o = DMath.Or(DMath.Hypot(ox, oy), 1);
                double str = Clamp(capacity / DMath.Max(40, b.Mass) * DMath.Min(1, o / GripOps.PullDistance), .2, 1.5);
                g.HolderPull = new Pull { X = ox / o * str, Y = oy / o * str, Strength = str };
                return true;
            }
            if (!c.HeldBy.IsNone && c.HeldBy != p)
            {
                DropTeam(p);
                return false;
            }
            c.HeldBy = p;
            c.Owner = p;
            g.Grip = 1;
            double upkeep = (active > 0 ? 2.6 + b.Mass * .024 : 1.2 + b.Mass * .01) * dt;
            if (en.Mana < upkeep)
            {
                DropTeam(p);
                return false;
            }
            en.Mana -= upkeep;
            double gx = b.HoldX, gy = b.HoldY;
            if (active > 0)
            {
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                double share = _team.Count > active ? .22 : 1;          // còn dây giữ yên đầu kia thì chỉ nhích được một ít
                gx = Lerp(b.HoldX, Clamp(Along(baseX, dx, d, arc), 10, GW - 10), share);
                gy = Lerp(b.HoldY, Clamp(Along(baseY, dy, d, arc), 8, GH - 20), share);
                foreach (Pulling q in _team)
                {
                    q.B.HoldX = gx;
                    q.B.HoldY = gy;
                }
            }
            double max = 340 * grip;
            double tvx = Clamp((gx - cx) * 14 * grip, -max, max);
            double tvy = Clamp((gy + load * 12 - cy) * 14 * grip, -max, max);
            double k = DMath.Min(1, dt * (16 * grip + 4));
            c.Vx += (tvx - c.Vx) * k;
            c.Vy += (tvy - c.Vy) * k;
            if (FrameNow % 20 == 0)
            {
                c.Hit.Clear();
                c.Crush.Clear();
            }
            return true;
        }

        /// <summary>Căng thân dây từ gốc tới vật: chùng xuống theo tải, rung lên khi đang gắng sức.</summary>
        void Drape(ref Hand h, Strand s, double dt, bool steering)
        {
            double ex = 0, ey = 0;
            int used = 0;
            bool movable = s.Bonds.Exists(b => b.CanControl);
            foreach (VineBond b in s.Bonds)
                if (!movable || b.CanControl)
                {
                    AttachPoint(b, out double x, out double y);
                    ex += x;
                    ey += y;
                    used++;
                }
            ex /= used;
            ey /= used;
            s.CurLen = Clamp(DMath.Hypot(ex - s.BaseX, ey - s.BaseY) + 2, 6, s.MaxLaunchLen + 16);
            double snap = 0;
            foreach (VineBond b in s.Bonds) snap = DMath.Max(snap, b.Snap);
            bool straining = (!s.BoundCanControl && steering) || snap > .04;
            int n = s.Pts.Length - 1;
            for (int k = 1; k < n; k++)
            {
                double f = (double)k / n;
                double arch = DMath.Sin(f * Math.PI);
                double x = Lerp(s.BaseX, ex, f);
                double y = Lerp(s.BaseY, ey, f);
                if (straining)
                {
                    double jitter = 1.4 + snap * 1.8;
                    x += (steering ? Clamp((h.Cx - ex) * .08, -7, 7) * arch : 0) + (Rnd.Next() - .5) * jitter;
                    y += (steering ? Clamp((h.Cy - ey) * .08, -7, 7) * arch : 0) + (Rnd.Next() - .5) * jitter;
                }
                else if (s.BoundCanControl)
                    y += arch * (double.IsInfinity(s.BoundMass) ? 1 : s.BoundMass / DMath.Max(1,
                                        s.BoundCapacity)) * 7;    // trói thêm một vật bất động thì khối lượng là ∞: coi như chùng hết cỡ
                Ease(ref s.Pts[k].X, x, dt * 18);
                Ease(ref s.Pts[k].Y, y, dt * 18);
            }
            s.Tip.X = ex;
            s.Tip.Y = ey;
            SolveChain(s, ex, ey);
        }
    }
}
