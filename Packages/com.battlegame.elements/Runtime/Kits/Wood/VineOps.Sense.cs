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
        // ================================================================ cân vật
        public double MassOfFighter(Entity f)
        {
            ref Body b = ref A.Bodies.Get(f);
            double mass = b.W * b.H * .55 / A.Characters.Get(f).Def.Knock;
            if (A.Armors.Has(f))
                for (int k = A.Armors.Get(f).Count; k > 0; k--) mass += T.Weight[Mat.Stone];
            double knock = A.StatusFactor(f, ActorWorld.Factor.Knock);
            if (knock > 0 && knock < .99) mass /= knock;
            return mass;
        }

        double MassOfChunk(Entity e)
        {
            if (!_chunks.Alive(e)) return 0;
            ref Chunk c = ref _chunks.Get(e);
            double mass = 0;
            for (int k = 0; k < c.N; k++)
                if (c.Mats[k] != 0) mass += T.Weight[c.Mats[k]] != 0 ? T.Weight[c.Mats[k]] : 1;
            return mass;
        }

        /// <summary>Khối lượng phải thắng để điều khiển vật (khối đang nằm trong tay người khác nặng thêm).</summary>
        double MassOf(VineBond b, Entity p)
        {
            if (b.Kind == HoldKind.Fighter) return MassOfFighter(b.Target);
            if (b.Kind == HoldKind.Terrain) return b.TotalMass;
            if (!_chunks.Alive(b.Target)) return 0;
            double m = MassOfChunk(b.Target);
            Entity by = _chunks.Get(b.Target).HeldBy;
            return !by.IsNone && by != p ? m + 120 : m;
        }

        readonly int[] _seen = new int[N];
        int _seenStamp;
        readonly List<int> _queue = new List<int>(), _body = new List<int>();

        /// <summary>
        /// Khảo sát vật địa hình đồng chất tại (gx, gy): gồm những ô nào, nặng bao nhiêu, dính vào xung quanh chặt cỡ nào. Quá to
        /// hoặc chạm nền móng thì coi như không nhấc được.
        /// </summary>
        TerrainBody Inspect(int gx, int gy, int most = 1200)
        {
            byte m = G.At(gx, gy);
            byte kind = T.Kind[m];
            if (m == 0 || m == Mat.Vine || kind == 5) return null;
            if (m == Mat.Bed)
                return new TerrainBody
                {
                    Mat = m,
                    Key = TargetKey.Spot(m, gx, gy),
                    ExactMass = double.PositiveInfinity,
                    TotalMass = double.PositiveInfinity,
                    Immovable = true,
                    Cx = gx,
                    Cy = gy,
                    X0 = gx - 3,
                    X1 = gx + 3,
                    Y0 = gy - 3,
                    Y1 = gy + 3
                };
            if (kind == 4 || kind == 6)
                return new TerrainBody
                {
                    Mat = m,
                    Key = TargetKey.Spot(m, gx, gy),
                    Cells = new[] { gy * GW + gx },
                    ExactMass = T.Weight[m] != 0 ? T.Weight[m] : 1,
                    TotalMass = double.PositiveInfinity,
                    Immovable = true,
                    Cx = gx,
                    Cy = gy,
                    X0 = gx - 2,
                    X1 = gx + 2,
                    Y0 = gy - 2,
                    Y1 = gy + 2
                };
            bool loose = kind == 3, capped = false, bed = false;
            int stamp = ++_seenStamp;
            int limit = loose ? Math.Min(most, 48) : most;
            int min = int.MaxValue;
            long sumX = 0, sumY = 0;
            double mass = 0, bond = 0, above = 0;
            var r = new TerrainBody { Mat = m, X0 = gx, X1 = gx, Y0 = gy, Y1 = gy };
            _queue.Clear();
            _body.Clear();
            _queue.Add(gy * GW + gx);
            _seen[gy * GW + gx] = stamp;
            for (int h = 0; h < _queue.Count; h++)
            {
                if (_body.Count >= limit)
                {
                    capped = !loose;
                    break;
                }
                int i = _queue[h], x = i % GW, y = i / GW;
                if (G.Dyn[i] != 0 || G.Pocc[i] != 0) continue;
                _body.Add(i);
                double w = T.Weight[loose ? G.Mat[i] : m];
                mass += w != 0 ? w : loose ? .6 : 1;
                if (i < min) min = i;
                sumX += x;
                sumY += y;
                if (x < r.X0) r.X0 = x;
                if (x > r.X1) r.X1 = x;
                if (y < r.Y0) r.Y0 = y;
                if (y > r.Y1) r.Y1 = y;
                for (int q = 0; q < 4; q++)
                {
                    int j = q == 0 ? i - 1 : q == 1 ? i + 1 : q == 2 ? i - GW : i + GW;
                    if (j < 0 || j >= N) continue;
                    int nx = j % GW, ny = j / GW;
                    if (q < 2 && ny != y && !M.Rules.JsParity) continue;
                    byte nm = G.Mat[j];
                    if (loose)
                    {
                        if (nx >= 4 && nx < GW - 4 && ny >= 2 && ny < GH - 13 && _seen[j] != stamp && T.Kind[nm] == 3
                            && DMath.Hypot(nx - gx, ny - gy) <= 9)
                        {
                            _seen[j] = stamp;
                            _queue.Add(j);
                        }
                        continue;
                    }
                    if (nm == m && _seen[j] != stamp && G.Dyn[j] == 0 && G.Pocc[j] == 0)
                    {
                        _seen[j] = stamp;
                        _queue.Add(j);
                    }
                    else if (nm == Mat.Bed)
                    {
                        bed = true;
                        bond += 600;
                    }
                    else if (nm != m && T.Kind[nm] == 2 && nm != Mat.Vine)
                        bond += DMath.Min(T.Tens[m], T.Tens[nm]) * (q == 3 ? .08 : .25);    // tựa lên trụ bên dưới dính nhẹ hơn dính cạnh
                }
            }
            int count = _body.Count != 0 ? _body.Count : 1;
            r.Cells = _body.ToArray();
            r.Cx = (double)sumX / count;
            r.Cy = (double)sumY / count;
            r.ExactMass = mass;
            r.Key = !capped && min != int.MaxValue ? TargetKey.Body(m, min) : TargetKey.Spot(m, gx, gy);
            if (loose)
            {
                r.TotalMass = mass;
                return r;
            }
            foreach (int i in r.Cells)                                  // tải đang đè lên trên
            {
                int up = i - GW;
                if (up < 0 || _seen[up] == stamp) continue;
                byte um = G.Mat[up];
                if (T.Kind[um] == 2 && um != Mat.Vine) above += G.Load[up] != 0 ? G.Load[up] : T.Weight[um];
                else if (T.Kind[um] == 3 || T.Kind[um] == 4) above += T.Weight[um];
            }
            r.Immovable = capped || bed;
            double total = mass + above + bond;
            r.TotalMass = r.Immovable ? DMath.Max(999, total) : total;
            return r;
        }

        // ================================================================ dây đang chạm gì
        struct Found
        {
            public VineContact Contact;
            public double Score;
            public int Order;
        }

        readonly List<Found> _found = new List<Found>();
        readonly Dictionary<int, TerrainBody> _known = new Dictionary<int, TerrainBody>();

        /// <summary>
        /// Mọi vật riêng biệt mà ngọn dây đang chạm, gần nhất trước: người, khối rắn, từng mảng địa hình. Bỏ qua vật đã trói.
        /// </summary>
        public List<VineContact> Contacts(Entity p, Strand s)
        {
            _found.Clear();
            _known.Clear();
            VinePoint[] pts = s.Pts;
            int n = pts.Length - 1;
            VinePoint tip = pts[n];
            int from = Math.Max(1, DMath.Floor(n * .35));
            for (int q = 0; q < A.Characters.Count; q++)
            {
                Entity f = A.Characters[q];
                if (f == p || !A.IsAlive(f)) continue;
                ref Body b = ref A.Bodies.Get(f);
                double cx = b.Cx;
                double cy = b.Cy;
                double d = DMath.Hypot(cx - tip.X, cy - tip.Y);
                for (int k = from; k <= n; k++) d = DMath.Min(d, SegmentDistance(cx, cy, pts[k - 1], pts[k]));
                if (d <= 11 + s.Width * .35)
                    Candidate(s,
                        new VineContact { Kind = HoldKind.Fighter, Target = f, X = cx, Y = cy, Key = TargetKey.Fighter(E.Refs.Body(f)) },
                        d - 3);
            }
            if (s.Blocked && s.BlockedChunk != 0)
            {
                Entity e = _chunks.ById(s.BlockedChunk);
                if (_chunks.Alive(e) && _chunks.Get(e).Live > 0) Candidate(s, ChunkContact(e), -2);
            }
            for (int q = 0; q < _chunks.Pool.Count; q++)
            {
                Entity e = _chunks.Pool[q];
                ref Chunk c = ref _chunks.Get(e);
                if (c.Dead || c.Live <= 0) continue;
                double d = DMath.Hypot(tip.X - Clamp(tip.X, c.Left, c.Right + 1), tip.Y - Clamp(tip.Y, c.Top, c.Bottom + 1));
                if (d <= 8 + s.Width * .35) Candidate(s, ChunkContact(e), d - 2);
            }
            if (s.Blocked && s.BlockedChunk == 0) TerrainAt(s, s.BlockedX, s.BlockedY, 0);
            int r = DMath.Round(5 + s.Width * .36);
            for (int y = Math.Max(0, DMath.Floor(tip.Y - r)); y <= Math.Min(GH - 1, DMath.Ceil(tip.Y + r)); y++)
                for (int x = Math.Max(0, DMath.Floor(tip.X - r)); x <= Math.Min(GW - 1, DMath.Ceil(tip.X + r)); x++)
                {
                    double d = DMath.Hypot(x + .5 - tip.X, y + .5 - tip.Y);
                    if (d <= r + .5) TerrainAt(s, x, y, d);
                }
            VinePoint a = pts[n - 1];
            int w = Math.Max(2, DMath.Round(2 + s.Width * .3));         // cả đoạn ngọn cuối, khi thân dây ép sát vào góc hai vật
            for (int y = Math.Max(0,
                DMath.Floor(DMath.Min(a.Y, tip.Y) - w)); y <= Math.Min(GH - 1, DMath.Ceil(DMath.Max(a.Y, tip.Y) + w)); y++)
                for (int x = Math.Max(0,
                    DMath.Floor(DMath.Min(a.X, tip.X) - w)); x <= Math.Min(GW - 1, DMath.Ceil(DMath.Max(a.X, tip.X) + w)); x++)
                {
                    double d = SegmentDistance(x + .5, y + .5, a, tip);
                    if (d <= w) TerrainAt(s, x, y, d + .5);
                }
            _found.Sort((u, v) => u.Score != v.Score ? u.Score.CompareTo(v.Score) : u.Order.CompareTo(v.Order));
            var list = new List<VineContact>(_found.Count);
            foreach (Found f in _found) list.Add(f.Contact);
            return list;
        }

        VineContact ChunkContact(Entity e)
        {
            ref Chunk c = ref _chunks.Get(e);
            return new VineContact { Kind = HoldKind.Chunk, Target = e, X = c.Cx, Y = c.Cy, Key = TargetKey.Chunk(c.Id) };
        }

        void Candidate(Strand s, VineContact c, double score)
        {
            foreach (VineBond b in s.Bonds)
                if (KeyOf(b).Equals(c.Key)) return;
            for (int k = 0; k < _found.Count; k++)
            {
                if (!_found[k].Contact.Key.Equals(c.Key)) continue;
                if (score < _found[k].Score) _found[k] = new Found { Contact = c, Score = score, Order = _found[k].Order };
                return;
            }
            _found.Add(new Found { Contact = c, Score = score, Order = _found.Count });
        }

        void TerrainAt(Strand s, int x, int y, double score)
        {
            if (!Inside(x, y) || !(DMath.Hypot(x - s.BaseX, y - s.BaseY) > 6)) return;
            int i = y * GW + x;
            byte m = G.Mat[i];
            if (m == 0 || m == Mat.Vine || T.Kind[m] == 5 || G.Dyn[i] != 0) return;
            if (IsFluid(m))
            {
                Candidate(s, new VineContact { Kind = HoldKind.Terrain, X = x, Y = y, Mat = m, Key = TargetKey.Spot(m, x >> 3, y >> 3) },
                    score);
                return;
            }
            if (!_known.TryGetValue(i, out TerrainBody b))
            {
                b = Inspect(x, y);
                if (b != null)
                    foreach (int c in b.Cells) _known[c] = b;
                _known[i] = b;
            }
            if (b != null) Candidate(s, new VineContact { Kind = HoldKind.Terrain, X = x, Y = y, Mat = m, Key = b.Key, Body = b }, score);
        }

        static bool IsFluid(byte m) => m == Mat.Water || m == Mat.Lava || m == Mat.Fire;

        // ================================================================ quất trúng địch
        /// <summary>Thân dây (từ 1/3 trở ra ngọn) chạm địch: quật nhẹ và trói chậm; đang phóng thì mạnh hơn.</summary>
        bool Lash(Entity p, Strand s, bool launch)
        {
            VinePoint[] pts = s.Pts;
            int n = pts.Length - 1;
            int from = Math.Max(1, DMath.Floor(n * .35));
            bool any = false;
            for (int q = 0; q < A.Characters.Count; q++)
            {
                Entity f = A.Characters[q];
                if (!A.IsEnemy(p, f)) continue;
                ref Body b = ref A.Bodies.Get(f);
                double cx = b.Cx, cy = b.Cy;
                for (int k = from; k <= n; k++)
                {
                    if (!(SegmentDistance(cx, cy, pts[k - 1], pts[k]) <= (launch ? 10 : 8) + s.Width * .3)) continue;
                    if (Strike(p, s, f, pts[k].X, pts[k].Y, launch)) any = true;
                    break;
                }
            }
            return any;
        }

        bool Strike(Entity p, Strand s, Entity f, double x, double y, bool launch)
        {
            double cooling = s.HitLeft(f), hold = launch ? 2.8 : 2.2;
            A.Apply(f, Status.Entangled, hold);
            if (cooling > 0) return false;
            s.SetHit(f, launch ? .4 : .45);
            double side = s.BaseX - A.Bodies.Get(f).Cx;
            int dir = side > 0 ? 1 : side < 0 ? -1 : A.Motors.Get(p).Face;
            A.Hit(f, new Blow(launch ? 8 : 4, Element.Wood, dir * (launch ? 115 : 65), launch ? -65 : -35, launch ? .3 : .18));
            A.Apply(f, Status.Entangled, hold);
            Fx.Ring(x, y, launch ? 18 : 13, 0x47b863);
            Fx.Spark(x, y, launch ? 12 : 6, 0xb5f5c0, -20);
            if (launch)
            {
                Fx.HitStop(2);
                Fx.Shake(5);
            }
            return true;
        }
    }
}
