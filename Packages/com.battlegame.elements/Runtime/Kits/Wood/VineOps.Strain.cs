using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Elements
{
    public sealed partial class VineOps
    {
        struct Pulling
        {
            public Strand S;
            public VineBond B;
            public double X, Y, Fx, Fy;
            public bool Active;
        }

        /// <summary>
        /// Hai dây trở lên cùng bám một vật: đo lực kéo căng và uốn giữa hai đầu bám, so với sức chịu của tiết diện giữa.
        /// Vượt ngưỡng đủ lâu thì vật nứt rồi gãy đôi. Trả về true nếu vừa gãy.
        /// </summary>
        bool Strain(Entity p, List<Pulling> team, VineBond cur, double dt, double wantX, double wantY)
        {
            int n = team.Count;
            ref var en = ref A.Energies.Get(p);
            int active = 0;
            foreach (Pulling q in team)
                if (q.Active) active++;
            if (active == 0 || en.Mana < .3) return Relax(team, dt);
            double ax = 0, ay = 0;
            for (int k = 0; k < n; k++)
            {
                Pulling q = team[k];
                AttachPoint(q.B, out q.X, out q.Y);
                team[k] = q;
                if (q.Active)
                {
                    ax += q.X;
                    ay += q.Y;
                }
            }
            ax /= active;
            ay /= active;
            double fx = 0, fy = 0;                                      // dây đang kéo: lực theo hướng con trỏ
            for (int k = 0; k < n; k++)
            {
                Pulling q = team[k];
                if (!q.Active) continue;
                double cap = PullOf(q.S) / Math.Max(1, q.S.Bonds.Count);
                double dx = active == 1 ? wantX - q.X : wantX - ax;
                double dy = active == 1 ? wantY - q.Y : wantY - ay;
                double d = DMath.Hypot(dx, dy);
                double mag = Clamp(d / 24, 0, 1);
                q.Fx = d > 1 ? dx / d * cap * mag : 0;
                q.Fy = d > 1 ? dy / d * cap * mag : 0;
                team[k] = q;
                fx += q.Fx;
                fy += q.Fy;
            }
            double pull = DMath.Hypot(fx, fy);
            if (pull < 15) return Relax(team, dt);
            for (int k = 0; k < n; k++)                                 // dây giữ yên: phản lực ngược lại
            {
                Pulling q = team[k];
                if (q.Active) continue;
                double react = DMath.Min(PullOf(q.S) / Math.Max(1, q.S.Bonds.Count), pull / (n - active));
                q.Fx = -(fx / pull) * react;
                q.Fy = -(fy / pull) * react;
                team[k] = q;
            }
            bool terrain = cur.Kind == HoldKind.Terrain;
            byte mat = terrain ? cur.Mat : FirstMat(cur.Target);
            double span = DMath.Max(20, T.Span[mat] != 0 ? T.Span[mat] : 30);
            double force = 0;
            double ux = 0;
            double uy = 0;
            double midX = 0;
            double midY = 0;
            bool any = false;
            for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++)
                {
                    Pulling a = team[i], b = team[j];
                    double dx = b.X - a.X;
                    double dy = b.Y - a.Y;
                    double sep = DMath.Hypot(dx, dy);
                    if (sep < 10) continue;
                    double vx = dx / sep, vy = dy / sep, wx = -vy, wy = vx;
                    double tension = DMath.Max(0, b.Fx * vx + b.Fy * vy - (a.Fx * vx + a.Fy * vy)) * .5;
                    double lever = 1 + Clamp(sep / (span * 2), 0, 1.2);
                    double bend = Math.Abs((b.Fx - a.Fx) * wx + (b.Fy - a.Fy) * wy) * .5 * lever;
                    double heavy = 0;
                    if (terrain && active >= 2)
                    {
                        double across = Math.Abs(fx * wx + fy * wy);
                        double along = Math.Abs(fx * vx + fy * vy);
                        heavy = (across * .62 + along * .38) * Clamp(sep / (span * 1.35), .4, 1.35);
                    }
                    double f = DMath.Max(tension + bend * .85, heavy);
                    if (any && !(f > force)) continue;
                    any = true;
                    force = f;
                    ux = vx;
                    uy = vy;
                    midX = (a.X + b.X) / 2;
                    midY = (a.Y + b.Y) / 2;
                }
            if (!any || force < 20) return Relax(team, dt);
            Section cut = terrain ? CutTerrain(cur, team, midX, midY, ux, uy) : CutChunk(cur, midX, midY, ux, uy, mat);
            if (cut.Thick < 1) return Relax(team, dt);
            double limit = T.NoCrumble[cut.Mat]
                ? double.PositiveInfinity
                : Math.Max(2, cut.Thick) * T.Tens[cut.Mat] * (1 - T.HeatWeak[cut.Mat] * (cut.Heat / 255)) * .42;
            double strain = limit > 0 ? force / limit : 0;
            if (strain < .75) return Relax(team, dt);

            en.Mana = DMath.Max(0, en.Mana - 3.2 * dt);
            double snap = strain >= 1
                ? DMath.Min(1, cur.Snap + dt * (.75 + DMath.Min(2.5, (strain - 1) * 2.2)))
                : DMath.Min(.35, cur.Snap + dt * .45);
            double nx = -uy;
            double ny = ux;
            double lo = cut.Lo <= cut.Hi ? cut.Lo : -3;
            double hi = cut.Lo <= cut.Hi ? cut.Hi : 3;
            foreach (Pulling q in team)
            {
                VineBond b = q.B;
                b.Snap = snap;
                b.HasCrack = true;
                b.Cx0 = midX + nx * lo;
                b.Cy0 = midY + ny * lo;
                b.Cx1 = midX + nx * hi;
                b.Cy1 = midY + ny * hi;
            }
            if (terrain)
            {
                byte stress = (byte)Math.Min(255, DMath.Round(132 + snap * 123));
                byte tired = (byte)Math.Min(255, DMath.Round(snap * 210));
                foreach (int i in _band)
                {
                    if (G.Stress[i] < stress) G.Stress[i] = stress;
                    if (G.Fatigue[i] < tired) G.Fatigue[i] = tired;
                    G.Repaint[TileOf(i)] = 1;
                }
            }
            Fx.SparkIn(midX - 2, midY - 2, 4, 4, 1, snap > .5 ? 0xffd9a0 : 0xcfd2ea, -22, .45, .35 + snap * .55);
            if (!(snap >= 1 && strain >= 1)) return false;
            return terrain ? Fracture(p, team, midX, midY) : Split(p, team, cur.Target, midX, midY, ux, uy);
        }

        static bool Relax(List<Pulling> team, double dt)
        {
            foreach (Pulling q in team)
            {
                q.B.Snap = DMath.Max(0, q.B.Snap - dt * .9);
                if (q.B.Snap <= .01) q.B.HasCrack = false;
            }
            return false;
        }

        byte FirstMat(Entity e)
        {
            ref Chunk c = ref _chunks.Get(e);
            for (int k = 0; k < c.N; k++)
                if (c.Mats[k] != 0) return c.Mats[k];
            return Mat.Stone;
        }

        // ---------------------------------------------------------------- tiết diện giữa hai đầu bám
        struct Section
        {
            public int Thick;
            public double Heat, Lo, Hi;
            public byte Mat;
        }

        readonly List<int> _band = new List<int>();
        readonly HashSet<int> _bins = new HashSet<int>();

        Section CutTerrain(VineBond cur, List<Pulling> team, double midX, double midY, double ux, double uy)
        {
            var c = new Section { Lo = 1e9, Hi = -1e9 };
            _band.Clear();
            _bins.Clear();
            TerrainBody body = Inspect(cur.AnchorX, cur.AnchorY);
            if (body == null) return c;
            double heat = 0;
            c.Mat = body.Mat;
            foreach (int i in body.Cells)
            {
                double x = i % GW + .5;
                double y = i / GW + .5;
                double rx = x - midX;
                double ry = y - midY;
                if (Math.Abs(rx * ux + ry * uy) > 1.25) continue;
                bool anchor = false;
                foreach (Pulling q in team)
                    if (DMath.Hypot(x - q.X, y - q.Y) < 3)
                    {
                        anchor = true;
                        break;
                    }
                if (anchor) continue;
                double side = rx * -uy + ry * ux;
                _band.Add(i);
                _bins.Add(DMath.Round(side));
                if (side < c.Lo) c.Lo = side;
                if (side > c.Hi) c.Hi = side;
                heat += G.Heat[i];
            }
            c.Thick = _bins.Count;
            c.Heat = _band.Count > 0 ? heat / _band.Count : 0;
            return c;
        }

        Section CutChunk(VineBond cur, double midX, double midY, double ux, double uy, byte mat)
        {
            var c = new Section { Lo = 1e9, Hi = -1e9, Mat = mat };
            _bins.Clear();
            ref Chunk k = ref _chunks.Get(cur.Target);
            double heat = 0;
            int count = 0;
            for (int n = 0; n < k.N; n++)
            {
                if (k.Mats[n] == 0) continue;
                double rx = k.Xs[n] + k.Ox + .5 - midX;
                double ry = k.Ys[n] + k.Oy + .5 - midY;
                if (Math.Abs(rx * ux + ry * uy) > 1.25) continue;
                double side = rx * -uy + ry * ux;
                _bins.Add(DMath.Round(side));
                if (side < c.Lo) c.Lo = side;
                if (side > c.Hi) c.Hi = side;
                heat += k.Heats[n];
                count++;
                c.Mat = k.Mats[n];
            }
            c.Thick = _bins.Count;
            c.Heat = count > 0 ? heat / count : 0;
            return c;
        }

        // ---------------------------------------------------------------- gãy
        /// <summary>Thanh địa hình gãy: dải giữa thành sỏi, hai nửa tự thành hai vật riêng với khối lượng riêng.</summary>
        bool Fracture(Entity p, List<Pulling> team, double midX, double midY)
        {
            int broken = 0;
            foreach (int i in _band)
            {
                byte m = G.Mat[i];
                if (m == 0 || m == Mat.Bed || m == Mat.Vine || T.NoCrumble[m] || G.Dyn[i] != 0) continue;
                int heat = G.Heat[i];
                if (M.Grains.Count < MaxGrains - 40 && Rnd.Next() < .42)
                {
                    G.Set(i, 0);
                    M.Spawn(i % GW + .5, i / GW + .5, Mat.Gravel, (Rnd.Next() - .5) * 85, -25 - Rnd.Next() * 55, heat: heat);
                }
                else G.Set(i, Mat.Gravel);
                broken++;
            }
            if (broken == 0) return false;
            G.Dirty = true;
            G.Urgent = true;
            Crackle(midX, midY);
            foreach (Pulling q in team)
            {
                if (q.B.Kind != HoldKind.Terrain) continue;
                q.B.Snap = 0;
                q.B.HasCrack = false;
                TerrainBody body = Inspect(q.B.AnchorX, q.B.AnchorY);
                if (body == null) Unbind(p, q.S, q.B, true); else q.B.SetBody(body);
            }
            List<Strand> all = StrandsOf(p);
            foreach (Pulling q in team)
            {
                if (!q.S.Bonds.Contains(q.B)) continue;
                Weigh(q.B, p, CapacityOn(all, KeyOf(q.B)));
                q.S.Summarize();
            }
            return true;
        }

        void Crackle(double x, double y)
        {
            Fx.HitStop(3);
            Fx.Shake(8);
            Fx.Ring(x, y, 22, 0xf0d3a8);
            Fx.Spark(x, y, 16, 0xffd9a0, -30);
        }

        /// <summary>Khối đang giữ gãy đôi; mỗi dây theo nửa mà nó đang bám.</summary>
        bool Split(Entity p, List<Pulling> team, Entity chunk, double midX, double midY, double ux, double uy)
        {
            ref Chunk c = ref _chunks.Get(chunk);
            var left = new List<LooseCell>();
            var right = new List<LooseCell>();
            var crack = new List<LooseCell>();
            for (int k = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy;
                double side = (x + .5 - midX) * ux + (y + .5 - midY) * uy;
                (side < -.75 ? left : side > .75 ? right : crack).Add(new LooseCell { X = x, Y = y, Mat = c.Mats[k], Heat = c.Heats[k] });
            }
            if (left.Count < 6 || right.Count < 6) return false;
            double vx = c.Vx, vy = c.Vy;
            _chunks.Dissolve(chunk);
            E.Grip.Of(chunk).Tug = false;
            foreach (LooseCell q in crack)
                if (M.Grains.Count < MaxGrains - 20 && !T.NoCrumble[q.Mat])
                    M.Spawn(q.X + .5, q.Y + .5, Mat.Gravel, (Rnd.Next() - .5) * 90, -25 - Rnd.Next() * 50, heat: q.Heat);
                else left.Add(q);
            Entity a = _chunks.MakeFrom(left, vx - ux * 48, vy - uy * 48 - 18, p);
            Entity b = _chunks.MakeFrom(right, vx + ux * 48, vy + uy * 48 - 18, p);
            var moved = new List<(Strand s, VineBond b)>();
            foreach (Pulling q in team)
            {
                Entity half = (q.X - midX) * ux + (q.Y - midY) * uy <= 0 ? a : b;
                ref Chunk k = ref _chunks.Get(half);
                VineBond nb = BondTo(half);
                nb.LocalX = Clamp(DMath.Round(q.X - k.Ox), k.X0, k.X1);
                nb.LocalY = Clamp(DMath.Round(q.Y - k.Oy), k.Y0, k.Y1);
                int at = q.S.Bonds.IndexOf(q.B);
                if (at >= 0) q.S.Bonds[at] = nb; else q.S.Bonds.Add(nb);
                int was = moved.FindIndex(m => m.s == q.S);
                if (was >= 0) moved[was] = (q.S, nb); else moved.Add((q.S, nb));
            }
            List<Strand> all = StrandsOf(p);
            foreach ((Strand s, VineBond nb) in moved)
            {
                Weigh(nb, p, CapacityOn(all, KeyOf(nb)));
                if (nb.CanControl) _chunks.Get(nb.Target).HeldBy = p;
                s.Summarize();
            }
            Crackle(midX, midY);
            return true;
        }
    }
}
