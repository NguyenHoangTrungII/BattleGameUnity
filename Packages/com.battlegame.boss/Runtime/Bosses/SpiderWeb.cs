using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>Mạng tơ cảm rung: dò đường, giăng, trông mạng và gỡ.</summary>
    public sealed partial class SpiderScript
    {
        static readonly int[] AroundPrey = { 24, -24, 38, -38, 14, -14, 52, -52 }, UnderHand = { 0, 6, -6 };
        readonly List<(int x, int y)> _line = new List<(int, int)>();
        bool Trembling => S.TremorTime > 0 && A.IsAlive(S.TremorBy);

        bool WebNear(double x, double y, double r)
        {
            for (int yy = Math.Max(0, DMath.Round(y - r)); yy <= Math.Min(GH - 1, DMath.Round(y + r)); yy += 2)
                for (int xx = Math.Max(0, DMath.Round(x - r)); xx <= Math.Min(GW - 1, DMath.Round(x + r)); xx += 2)
                    if (S.Mask[yy * GW + xx] != 0 && G.Mat[yy * GW + xx] == Mat.Vine) return true;
            return false;
        }

        /// <summary>
        /// Chỗ đặt chân sợi: bề mặt đầu tiên dưới mục tiêu, lệch ra hai bên (AI giăng quanh con mồi chứ không giăng lên người).
        /// Đường sợi bị
        /// chặn quá sớm thì bỏ chỗ đó.
        /// </summary>
        Spot? PlanStrand(double tx, double ty, bool byHand)
        {
            foreach (int off in byHand ? UnderHand : AroundPrey)
            {
                int bx = DMath.Round(Clamp(tx + off, 10, GW - 11));
                int by = SurfaceBelow(bx, Math.Max(6, DMath.Round(ty) - 10));
                if (by >= GH - 2 || by <= Cy || DMath.Hypot(bx - Cx, by - Cy) > Reach + 60) continue;
                if (!byHand && WebNear(bx, by - 12, 12)) continue;
                if (!TraceStrand(bx, by - 1, out bool blocked) || _line.Count < 24) continue;
                (int x, int y) end = _line[_line.Count - 1];
                if (DMath.Hypot(end.x - bx, end.y - (by - 1)) > 20 && !(blocked && _line.Count >= 40)) continue;
                return new Spot(bx, by - 1);
            }
            return null;
        }

        bool Passable(int x, int y) => Open(x, y) || G.At(x, y) == Mat.Vine;

        /// <summary>
        /// Đường sợi, ghi vào _line: từ trần ngay dưới chân gần nhất (để lửa chạy dọc tơ lên tới chân) chéo xuống chân sợi,
        /// 4-liền, xuyên qua
        /// dây leo sẵn có, dừng ở vật rắn đầu tiên.
        /// </summary>
        bool TraceStrand(int bx, int by, out bool blocked)
        {
            blocked = false;
            _line.Clear();
            int topX = bx + (Cx >= bx ? 26 : -26);
            Leg near = null;
            double nearD = 46;
            foreach (Leg l in B.Legs)
                if (l.Alive && Math.Abs(l.FootX - topX) < nearD)
                {
                    nearD = Math.Abs(l.FootX - topX);
                    near = l;
                }
            if (near != null) topX = near.FootX + (near.FootX < bx ? 2 : -2);
            topX = DMath.Clamp(topX, 6, GW - 7);
            int ty = DMath.Round(DMath.Min(Cy, by - 24));
            while (ty > 4 && Passable(topX, ty)) ty--;                  // xuyên qua chân mình, buộc vào trần thật
            if (ty <= 4) return false;
            int x0 = topX;
            int y0 = ty + 1;
            int n = Math.Max(Math.Max(Math.Abs(bx - x0), Math.Abs(by - y0)), 1);
            int lx = x0;
            int ly = y0;
            if (!Passable(x0, y0)) return false;
            _line.Add((x0, y0));
            for (int k = 1; k <= n; k++)
            {
                int x = DMath.Round(x0 + (double)((bx - x0) * k) / n);
                int y = DMath.Round(y0 + (double)((by - y0) * k) / n);
                if (x == lx && y == ly) continue;
                if (x != lx && y != ly)                                 // nối 4-liền để sợi là một dải dây leo liền
                {
                    if (!Passable(x, ly))
                    {
                        blocked = true;
                        return true;
                    }
                    _line.Add((x, ly));
                }
                if (!Passable(x, y))
                {
                    blocked = true;
                    return true;
                }                                                       // vướng cầu, trụ, nền: buộc luôn vào đó
                _line.Add((x, y));
                lx = x;
                ly = y;
            }
            return true;
        }

        /// <summary>Giăng sợi theo đường đã dò, chỉ ghi vào ô trống. Trả về số ô đã giăng.</summary>
        int SpinStrand(int bx, int by)
        {
            if (!TraceStrand(bx, by, out _)) return 0;
            var t = new SpiderMemory.Strand { Flash = .35 };
            foreach ((int x, int y) in _line)
            {
                if (G.At(x, y) == Mat.Vine) continue;
                int i = Grow(x, y, Mat.Vine);
                if (i >= 0) t.Cells.Add(i);
            }
            if (t.Cells.Count < 10)
            {
                foreach (int i in t.Cells) G.Set(i, 0);
                return 0;
            }
            t.Id = S.StrandSeq = S.StrandSeq % 250 + 1;
            t.Live = t.Cells.Count;
            foreach (int i in t.Cells) S.Mask[i] = (byte)t.Id;
            S.Strands.Add(t);
            while (S.Strands.Count > N.WebMax) DropStrand(S.Strands[0], true);
            StructureChanged(false);
            return t.Cells.Count;
        }

        /// <summary>wither: sợi héo rụng; không thì phần còn lại thành dây leo thường.</summary>
        void DropStrand(SpiderMemory.Strand t, bool wither)
        {
            for (int k = 0; k < t.Cells.Count; k++)
            {
                int i = t.Cells[k];
                if (S.Mask[i] == t.Id) S.Mask[i] = 0;
                if (!wither || G.Mat[i] != Mat.Vine) continue;
                G.Set(i, 0);
                if (k % 9 == 0) Fx.Spark(i % GW, i / GW, 1, 0x7ae891, 12, .3);
            }
            S.Strands.Remove(t);
        }

        /// <summary>Mỗi khung: sợi già hoặc đứt quá nửa thì rụng; ai chạm tơ thì nhện biết, đang rảnh là vồ ngay.</summary>
        void TendWeb()
        {
            for (int k = 0; k < S.Strands.Count; k++)
            {
                SpiderMemory.Strand t = S.Strands[k];
                t.Age += Dt;
                t.Flash = DMath.Max(0, t.Flash - Dt);
                if (Frame % 10 == 0)
                {
                    t.Live = 0;
                    foreach (int i in t.Cells)
                        if (G.Mat[i] == Mat.Vine) t.Live++;
                }
                bool cut = t.Live < t.Cells.Count * .3;
                if (!cut && (t.Age <= N.WebLife || CeilingFalls)) continue;
                DropStrand(t, !cut);
                k--;
            }
            if (S.TremorTime > 0) S.TremorTime -= Dt;
            for (int k = S.Calm.Count - 1; k >= 0; k--)
                if (S.Calm[k].left - Dt <= 0) S.Calm.RemoveAt(k); else S.Calm[k] = (S.Calm[k].who, S.Calm[k].left - Dt);
            if (S.Strands.Count == 0) return;
            foreach (Entity f in Enemies())
            {
                if (S.Calm.Exists(c => c.who == f) || InCocoon(f)) continue;
                int at = TouchedWeb(BodyOf(f));
                if (at < 0) continue;
                foreach (SpiderMemory.Strand t in S.Strands)
                    if (t.Id == S.Mask[at])
                    {
                        t.Flash = .5;
                        break;
                    }
                S.TremorBy = f;
                S.TremorX = at % GW;
                S.TremorY = at / GW;
                S.TremorTime = .9;
                S.Calm.Add((f, .6));
                if (B.Move == null && !Piloted) B.Cooldown = DMath.Min(B.Cooldown, .12);
            }
        }

        int TouchedWeb(in Body f)
        {
            int x1 = Math.Min(GW - 1, DMath.Floor(f.X + f.W));
            int y1 = Math.Min(GH - 1, DMath.Floor(f.Y + f.H));
            for (int y = Math.Max(0, DMath.Floor(f.Y)); y <= y1; y++)
                for (int x = Math.Max(0, DMath.Floor(f.X)); x <= x1; x++)
                    if (S.Mask[y * GW + x] != 0 && G.Mat[y * GW + x] == Mat.Vine) return y * GW + x;
            return -1;
        }
    }
}
