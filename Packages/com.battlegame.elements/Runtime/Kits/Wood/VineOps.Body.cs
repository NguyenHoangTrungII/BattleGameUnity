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
        // ================================================================ mọc từ đất
        sealed class Patch
        {
            public readonly List<(int x, int y)> Cells = new List<(int, int)>();
            public int MinX = int.MaxValue, MaxX = -1, MinY = int.MaxValue, SumX, SumY;
            public bool Fertile;
            public double Cx => (double)SumX / Cells.Count;
            public int SpanX => MaxX - MinX + 1;
        }

        /// <summary>Các mảnh đất/bùn rời nhau trong vùng tay.</summary>
        List<Patch> SoilPatches(double cx, double cy, double r)
        {
            var found = new List<Patch>();
            int x0 = Math.Max(4, DMath.Floor(cx - r));
            int x1 = Math.Min(GW - 5, DMath.Ceil(cx + r));
            int y0 = Math.Max(2, DMath.Floor(cy - r));
            int y1 = Math.Min(GH - 13, DMath.Ceil(cy + r));
            int w = x1 - x0 + 1;
            int h = y1 - y0 + 1;
            if (w <= 0 || h <= 0) return found;
            var mask = new byte[w * h];
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                {
                    double dx = x + .5 - cx, dy = y + .5 - cy;
                    byte m = G.Mat[y * GW + x];
                    if (dx * dx + dy * dy <= r * r && IsSoil(m)) mask[(y - y0) * w + x - x0] = m;
                }
            var queue = new List<int>();
            for (int s = 0; s < mask.Length; s++)
            {
                if (mask[s] == 0) continue;
                var c = new Patch { Fertile = mask[s] == Mat.Mud };
                queue.Clear();
                queue.Add(s);
                mask[s] = 0;
                for (int q = 0; q < queue.Count; q++)
                {
                    int lx = queue[q] % w;
                    int ly = queue[q] / w;
                    int gx = x0 + lx;
                    int gy = y0 + ly;
                    c.Cells.Add((gx, gy));
                    c.SumX += gx;
                    c.SumY += gy;
                    c.MinX = Math.Min(c.MinX, gx);
                    c.MaxX = Math.Max(c.MaxX, gx);
                    c.MinY = Math.Min(c.MinY, gy);
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = lx + dx, ny = ly + dy;
                            if ((dx == 0 && dy == 0) || nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                            int n = ny * w + nx;
                            if (mask[n] == 0) continue;
                            c.Fertile |= mask[n] == Mat.Mud;
                            mask[n] = 0;
                            queue.Add(n);
                        }
                }
                found.Add(c);
            }
            return found;
        }

        public bool Open(int x, int y)
        {
            if (x < 4 || x >= GW - 4 || y < 2 || y >= GH - 13) return false;
            int i = y * GW + x;
            byte m = G.Mat[i];
            return G.Dyn[i] == 0 && (m == 0 || m == Mat.Water || T.Kind[m] == 5);
        }

        bool PickRoot(Patch c, double refX, out int rx, out int ry, out int sx, out int sy)
        {
            rx = ry = sx = sy = 0;
            double best = 1e9;
            bool any = false;
            foreach ((int x, int y) in c.Cells)
                for (int d = 0; d < 4; d++)
                {
                    int dx = d == 1 ? 1 : d == 2 ? -1 : 0;
                    int dy = d == 0 ? -1 : d == 3 ? 1 : 0;
                    int nx = x + dx;
                    int ny = y + dy;
                    if (!Open(nx, ny)) continue;
                    double score = Math.Abs(nx - refX) + (dy == -1 ? 0 : dy == 0 ? 5 : 14) + (ny - c.MinY) * .5;
                    if (score < best)
                    {
                        best = score;
                        rx = nx;
                        ry = ny;
                        sx = x;
                        sy = y;
                        any = true;
                    }
                }
            return any;
        }

        /// <summary>Bấm vào đất: một mảnh liền mọc một dây to cỡ mảnh đất đó; nhiều mảnh rời thì mỗi mảnh một dây nhỏ.</summary>
        public bool Sprout(Entity p, ref Hand h)
        {
            List<Patch> patches = SoilPatches(h.Cx, h.Cy, h.R);
            if (patches.Count == 0) return false;
            ref WoodHand w = ref _pool.Get(p);
            int cluster = ++w.NextCluster;
            bool single = patches.Count == 1, any = false;
            ref Energy en = ref A.Energies.Get(p);
            foreach (Patch c in patches)
            {
                if (!PickRoot(c, single ? h.Cx : c.Cx, out int rx, out int ry, out int sx, out int sy)) continue;
                int area = c.Cells.Count;
                double root = Math.Sqrt(area);
                int width = single ? DMath.Clamp(DMath.Round(c.SpanX * .68), 2, 14) : DMath.Clamp(DMath.Round(c.SpanX * .65), 1, 6);
                int height = single ? DMath.Clamp(DMath.Round(18 + root * 2.8), 20, 50) : DMath.Clamp(DMath.Round(11 + root * 2.9), 12, 40);
                int rest = c.Fertile ? DMath.Round(height * 1.25) : height;
                int arc = single
                    ? DMath.Clamp(DMath.Round(_reach * 1.32), 140, 225)
                    : DMath.Clamp(DMath.Round(52 + root * 22), 68, DMath.Round(_reach * 1.25));
                int launch = single ? DMath.Clamp(arc + 115, 210, 320) : DMath.Clamp(DMath.Round(arc + 35 + root * 14), 105, 280);
                double cost = DMath.Min(12, 1.5 + area * .06);
                if (en.Mana < cost) continue;
                en.Mana -= cost;
                var s = new Strand
                {
                    Cluster = cluster,
                    Single = single,
                    Area = area,
                    Fertile = c.Fertile,
                    SoilX = sx,
                    SoilY = sy,
                    BaseX = rx,
                    BaseY = ry,
                    Width = width,
                    RestLen = rest,
                    MaxArcLen = arc,
                    MaxLaunchLen = launch,
                    CurLen = 2,
                    Mode = VineMode.Grow,
                    LaunchGoalLen = rest
                };
                for (int k = 0; k < s.Pts.Length; k++) s.Pts[k] = new VinePoint { X = rx, Y = ry };
                Paint(s);
                if (s.Cells.Count > 0)
                {
                    w.Strands.Add(s);
                    any = true;
                }
            }
            if (w.Strands.Count > 10)
            {
                int extra = w.Strands.Count - 10;
                List<Strand> dropped = w.Strands.GetRange(0, extra);
                w.Strands.RemoveRange(0, extra);
                foreach (Strand d in dropped)
                    if (d.IsBound) Unbind(p, d, true);
            }
            if (any)
            {
                Fx.Ring(h.Cx, h.Cy, h.R, 0x47b863);
                Fx.Spark(h.Cx, h.Cy, 8, 0xb5f5c0, -24);
            }
            return any;
        }

        // ================================================================ xương sống
        /// <summary>Giữ các đốt đúng chiều dài, gốc cố định ở đất, ngọn ở (x, y) (FABRIK: kéo từ ngọn về rồi từ gốc ra).</summary>
        static void SolveChain(Strand s, double x, double y)
        {
            VinePoint[] p = s.Pts;
            int n = p.Length - 1;
            double seg = DMath.Max(.8, s.CurLen / n);
            for (int it = 0; it < 3; it++)
            {
                p[n].X = x;
                p[n].Y = y;
                for (int k = n - 1; k >= 1; k--) Pull(ref p[k], p[k + 1], seg);
                p[0].X = s.BaseX;
                p[0].Y = s.BaseY;
                for (int k = 1; k <= n; k++) Pull(ref p[k], p[k - 1], seg);
            }
        }

        static void Pull(ref VinePoint a, in VinePoint to, double seg)
        {
            double dx = a.X - to.X;
            double dy = a.Y - to.Y;
            double d = DMath.Or(DMath.Hypot(dx, dy), .001);
            a.X = to.X + dx / d * seg;
            a.Y = to.Y + dy / d * seg;
        }

        // ================================================================ vẽ thành pixel
        readonly HashSet<int> _owned = new HashSet<int>(), _onPath = new HashSet<int>();
        readonly List<int> _spine = new List<int>();

        public int WriteVine(int x, int y, double heat)
        {
            if (!Open(x, y)) return -1;
            int i = y * GW + x;
            G.Set(i, Mat.Vine);
            if (heat > 12) G.SetHeat(i, Math.Min(255, (int)heat));
            return i;
        }

        bool Dab(Strand s, int x, int y, bool spine)
        {
            if (x < 4 || x >= GW - 4 || y < 2 || y >= GH - 13) return false;
            int i = y * GW + x;
            if (!_owned.Contains(i))
            {
                if (G.Mat[i] != Mat.Vine)
                {
                    if (WriteVine(x, y, s.Heat) < 0) return false;
                    _owned.Add(i);
                    s.Cells.Add(i);
                }
                if (_onPath.Add(i)) s.Path.Add(i);
            }
            if (spine) _spine.Add(i);
            return true;
        }

        /// <summary>Vẽ xương sống thành dải VINE liền nhau từ gốc. Bị vật cản chặn thì dừng ở đó và ghi lại chỗ chạm.</summary>
        void Paint(Strand s)
        {
            s.Cells.Clear();
            s.Path.Clear();
            s.End.Clear();
            s.Blocked = false;
            _owned.Clear();
            _onPath.Clear();
            _spine.Clear();
            VinePoint[] p = s.Pts;
            int n = p.Length - 1;
            int cx = DMath.Round(s.BaseX);
            int cy = DMath.Round(s.BaseY);
            if (!Dab(s, cx, cy, true)) return;
            int flare = Math.Max(0, DMath.Round(s.Width) >> 1);         // gốc loe theo mặt đất, để tải của cả dây chia cho nhiều ô
            for (int d = 1; d >= -1; d -= 2) for (int t = 1; t <= flare; t++)
                {
                    int x = cx + d * t;
                    byte below = cy + 1 < GH ? G.Mat[(cy + 1) * GW + x] : (byte)0;
                    if (!(T.Kind[below] == 2 || below == Mat.Mud) || !Dab(s, x, cy, false)) break;
                }
            double thin = s.CurLen > s.RestLen ? DMath.Max(.55, s.RestLen / s.CurLen) : 1;    // dây bị kéo dài thì mảnh đi
            for (int k = 1; k <= n; k++)
            {
                int tx = DMath.Clamp(DMath.Round(p[k].X), 4, GW - 5);
                int ty = DMath.Clamp(DMath.Round(p[k].Y), 2, GH - 14);
                int w = Math.Max(1, DMath.Round(s.Width * thin * (1 - (double)k / n * .58)));
                int lo = -((w - 1) / 2);
                int hi = DMath.Ceil((w - 1) / 2.0);
                bool blocked = false;
                for (int guard = 0; (cx != tx || cy != ty) && guard < 80; guard++)
                {
                    int dx = tx - cx, dy = ty - cy, sx = 0, sy = 0;
                    if (Math.Abs(dx) >= Math.Abs(dy)) sx = Math.Sign(dx); else sy = Math.Sign(dy);
                    int nx = cx + sx, ny = cy + sy;
                    if (!Dab(s, nx, ny, true))
                    {
                        int ax = sx == 0 ? Math.Sign(dx) : 0;
                        int ay = sy == 0 ? Math.Sign(dy) : 0;
                        if ((ax != 0 || ay != 0) && Dab(s, cx + ax, cy + ay, true))
                        {
                            sx = ax;
                            sy = ay;
                            nx = cx + sx;
                            ny = cy + sy;
                        }
                        else
                        {
                            if (Inside(nx, ny))
                            {
                                s.Blocked = true;
                                s.BlockedX = nx;
                                s.BlockedY = ny;
                                s.BlockedChunk = G.Dyn[ny * GW + nx];
                            }
                            blocked = true;
                            break;
                        }
                    }
                    cx = nx;
                    cy = ny;
                    if (w <= 1) continue;
                    int ox = sx == 0 ? 1 : 0, oy = sy == 0 ? 1 : 0;
                    for (int t = 1; t <= hi; t++)
                        if (!Dab(s, cx + ox * t, cy + oy * t, false)) break;
                    for (int t = -1; t >= lo; t--)
                        if (!Dab(s, cx + ox * t, cy + oy * t, false)) break;
                }
                if (!blocked) continue;
                if (!s.IsBound)
                    for (int m = k; m <= n; m++)
                    {
                        p[m].X = cx;
                        p[m].Y = cy;
                    }
                break;
            }
            for (int u = Math.Max(0, _spine.Count - 3); u < _spine.Count; u++) s.End.Add(_spine[u]);
        }

        /// <summary>Xoá các pixel dây này đã vẽ; trả về bao nhiêu ô đã cháy, đã hoá gỗ, và nhiệt cao nhất.</summary>
        void Erase(Strand s, out int burned, out int lignified, out int hottest)
        {
            burned = lignified = hottest = 0;
            foreach (int i in s.Cells)
            {
                byte m = G.Mat[i];
                if (m == Mat.Vine)
                {
                    if (G.Heat[i] > hottest) hottest = G.Heat[i];
                    G.Set(i, 0);
                }
                else if (m == Mat.Wood) lignified++;
                else if (m == Mat.Fire) burned++;
            }
            s.Cells.Clear();
        }

        // ================================================================ dây có bị cắt không
        struct Cut
        {
            public bool Severed, RootLost;
            public double Far, FarX, FarY;
            public int Stamp;
        }

        /// <summary>
        /// Loang trên lưới từ gốc theo chính thân dây. Không tới được ngọn (hay khối đang trói) nghĩa là dây đã bị cắt ngang.
        /// </summary>
        Cut Audit(Strand s)
        {
            var ok = new Cut { Far = s.CurLen, FarX = s.BaseX, FarY = s.BaseY };
            if (s.Path.Count < 3 || s.End.Count == 0) return ok;
            int[] mark = M.Marks.Mark, stack = M.Marks.Stack;
            int body = M.Marks.Next();
            int seen = M.Marks.Next();
            int end = M.Marks.Next();
            int head = 0;
            int tail = 0;
            foreach (int i in s.End) mark[i] = end;
            foreach (int i in s.Path)
                if (IsVineOrWood(i) && mark[i] != end) mark[i] = body;
            foreach (int i in s.Path)
            {
                if (!IsVineOrWood(i) || !(DMath.Hypot(i % GW - s.BaseX, i / GW - s.BaseY) <= 2.5)) continue;
                bool isEnd = mark[i] == end;
                mark[i] = seen;
                stack[tail++] = i;
                if (isEnd) return ok;
            }
            if (tail == 0) return new Cut { Severed = true, RootLost = true, FarX = s.BaseX, FarY = s.BaseY };
            bool reached = false;
            var c = new Cut { FarX = s.BaseX, FarY = s.BaseY, Stamp = seen };
            while (head < tail)
            {
                int i = stack[head++], x = i % GW, y = i / GW;
                double d = DMath.Hypot(x - s.BaseX, y - s.BaseY);
                if (d > c.Far)
                {
                    c.Far = d;
                    c.FarX = x;
                    c.FarY = y;
                }
                for (int q = 0; q < 4; q++)
                {
                    int j = q == 0 ? i - 1 : q == 1 ? i + 1 : q == 2 ? i - GW : i + GW;
                    if (j < 0 || j >= N) continue;
                    if (G.Dyn[j] != 0 && HoldsChunk(s, G.Dyn[j])) reached = true;
                    if (mark[j] == end)
                    {
                        if (IsVineOrWood(j))
                        {
                            reached = true;
                            mark[j] = seen;
                            stack[tail++] = j;
                        }
                    }
                    else if (mark[j] == body)
                    {
                        mark[j] = seen;
                        stack[tail++] = j;
                    }
                }
            }
            c.Severed = !reached;
            return c;
        }

        bool IsVineOrWood(int i) => G.Mat[i] == Mat.Vine || G.Mat[i] == Mat.Wood;

        bool HoldsChunk(Strand s, int id)
        {
            foreach (VineBond b in s.Bonds)
                if (b.Kind == HoldKind.Chunk && b.ChunkId == id && _chunks.Alive(b.Target)) return true;
            return false;
        }

        // ================================================================ bụi dây và hoá gỗ
        /// <summary>Mọc một bụi dây leo quấn quanh (cx, cy). Chỉ mọc được nơi có đất, bùn hoặc dây leo sẵn.</summary>
        public int Wrap(double cx, double cy, int most)
        {
            bool anchor = false;
            Disc.Cursor it = new Disc(cx, cy, 9).Cells();
            while (it.Next())
                if (IsSoil(G.Mat[it.I]) || G.Mat[it.I] == Mat.Vine) anchor = true;
            if (!anchor) return 0;
            int placed = 0;
            var cands = new List<(double score, int order, int i)>();
            for (int pass = 0; pass < 8 && placed < most; pass++)
            {
                cands.Clear();
                it = new Disc(cx, cy - 4, 9).Cells();
                while (it.Next())
                {
                    int i = it.I, x = it.X, y = it.Y;
                    if (y > cy + 2 || !Open(x, y)) continue;
                    if (IsSoil(G.Mat[i + GW]) || G.Mat[i + GW] == Mat.Vine || G.Mat[i - 1] == Mat.Vine || G.Mat[i + 1] == Mat.Vine
                        || G.Mat[i - GW] == Mat.Vine)
                        cands.Add((Math.Abs(x - cx) * 1.3 + Math.Abs(y - (cy - 4)) + Rnd.Next() * 4, cands.Count, i));
                }
                if (cands.Count == 0) break;
                cands.Sort();
                int take = Math.Min(Math.Min(cands.Count, 3), most - placed);
                for (int k = 0; k < take; k++)
                {
                    WriteVine(cands[k].i % GW, cands[k].i / GW, 0);
                    placed++;
                }
            }
            return placed;
        }

        /// <summary>Số ô dây leo quấn quanh một người.</summary>
        public int VineAround(Entity f)
        {
            ref Body b = ref A.Bodies.Get(f);
            int x0 = Math.Max(4, DMath.Floor(b.X) - 2);
            int x1 = Math.Min(GW - 5, DMath.Floor(b.X + b.W) + 2);
            int y0 = Math.Max(1, DMath.Floor(b.Y) - 2);
            int y1 = Math.Min(GH - 2, DMath.Floor(b.Y + b.H) + 2);
            int n = 0;
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    if (G.Mat[y * GW + x] == Mat.Vine) n++;
            return n;
        }

        public bool NearAnyone(int x, int y)
        {
            for (int n = 0; n < A.Characters.Count; n++)
            {
                Entity f = A.Characters[n];
                if (!A.IsAlive(f)) continue;
                ref Body b = ref A.Bodies.Get(f);
                if (x >= DMath.Floor(b.X) - 1 && x <= DMath.Floor(b.X + b.W) + 1 && y >= DMath.Floor(b.Y) - 1
                    && y <= DMath.Floor(b.Y + b.H) + 1)
                    return true;
            }
            return false;
        }

        /// <summary>Giữ chuột trên dây có sẵn: biến dây mềm thành gỗ cứng, từ gần tay ra.</summary>
        public void Lignify(Entity p, ref Hand h)
        {
            var cands = new List<(double d, int order, int i)>();
            Disc.Cursor it = new Disc(h.Cx, h.Cy, h.R).Cells();
            while (it.Next())
                if (G.Mat[it.I] == Mat.Vine && G.Dyn[it.I] == 0 && G.Pocc[it.I] == 0 && !NearAnyone(it.X, it.Y))
                    cands.Add((DMath.Hypot(it.X - h.Cx, it.Y - h.Cy), cands.Count, it.I));
            cands.Sort();
            ref Energy en = ref A.Energies.Get(p);
            for (int k = 0; k < cands.Count && k < 10 && en.Mana >= .22; k++)
            {
                en.Mana -= .22;
                int i = cands[k].i;
                G.Set(i, Mat.Wood);
                Fx.Spark(i % GW + .5, i / GW + .5, 1, 0xd8b47c, -14, .3, .3);
            }
        }
    }
}
