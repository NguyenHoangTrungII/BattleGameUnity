using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Fx;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Elements
{
    /// <summary>
    /// CƠ CHẾ DÂY LEO, chia file theo việc: VineOps (dùng chung, tầm với, chọn cụm) · VineOps.Body (mọc, uốn, vẽ thành pixel,
    /// kiểm đứt) · VineOps.Sense (cân vật, tìm vật đang chạm) · VineOps.Bond (trói, thả) · VineOps.Strain (kéo căng bẻ gãy) ·
    /// VineOps.Step (mỗi khung). WoodKit chỉ nối các nút bấm vào đây.
    /// </summary>
    public sealed partial class VineOps
    {
        readonly ElementsWorld E;
        readonly ActorWorld A;
        readonly MatterWorld M;
        readonly CellGrid G;
        readonly MaterialTable T;
        readonly ChunkOps _chunks;
        readonly SimRandom Rnd;
        readonly FxEmitter Fx;
        readonly ComponentPool<WoodHand> _pool;
        readonly double _reach;

        internal VineOps(ElementsWorld e, double reach)
        {
            E = e;
            A = e.Actors;
            M = e.Matter;
            G = M.Cells;
            T = M.Table;
            _chunks = M.Chunks;
            Rnd = M.Random;
            Fx = M.Fx;
            _pool = e.World.Pool<WoodHand>();
            _reach = reach;
        }

        static double Clamp(double v, double a, double b) => DMath.Clamp(v, a, b);
        static double Lerp(double a, double b, double t) => DMath.Lerp(a, b, t);
        int FrameNow => E.Clock.Frame;
        static bool IsSoil(byte m) => m == Mat.Dirt || m == Mat.Mud;
        List<Strand> StrandsOf(Entity p) => _pool.Get(p).Strands;

        // ---------------------------------------------------------------- tầm với, sức kéo
        /// <summary>Gốc dây có nằm trong bán kính điều khiển không.</summary>
        public bool InReach(Entity p, Strand s, double extra = 0)
        {
            ref Body b = ref A.Bodies.Get(p);
            return DMath.Hypot(s.BaseX - b.Cx, s.BaseY - b.Cy) <= _reach + extra;
        }

        /// <summary>Sức kéo của một dây, suy từ bảng vật chất (VINE chịu được bao nhiêu) và tiết diện thật.</summary>
        double PullOf(Strand s) =>
            (T.Cap[Mat.Vine] * .35 + T.Tens[Mat.Vine] * .04) * DMath.Pow(DMath.Max(1, s.Width), .85) * (s.Fertile ? 1.25 : 1);

        /// <summary>Tốc độ vẩy của con trỏ thô (kể cả phần vung ra ngoài tầm với).</summary>
        public void RawFlick(Entity p, in Hand h, out double vx, out double vy)
        {
            ref WoodHand w = ref _pool.Get(p);
            if (w.RawCount < 2)
            {
                E.Hands.Flick(h, out vx, out vy);
                return;
            }
            TrailPoint a = w.Raw[0], b = w.Raw[w.RawCount - 1];
            double dt = DMath.Max(Engine.TickSeconds, (b.Frame - a.Frame) * Engine.TickSeconds);
            vx = Clamp((b.X - a.X) / dt, -760, 760);
            vy = Clamp((b.Y - a.Y) / dt, -760, 760);
        }

        static double SegmentDistance(double px, double py, in VinePoint a, in VinePoint b)
        {
            double vx = b.X - a.X;
            double vy = b.Y - a.Y;
            double len = vx * vx + vy * vy;
            if (len == 0) return DMath.Hypot(px - a.X, py - a.Y);
            double t = Clamp(((px - a.X) * vx + (py - a.Y) * vy) / len, 0, 1);
            return DMath.Hypot(px - (a.X + t * vx), py - (a.Y + t * vy));
        }

        // ---------------------------------------------------------------- mối trói: khoá, tâm, điểm bám, khung bao
        public TargetKey KeyOf(VineBond b) => b.Kind == HoldKind.Fighter ? TargetKey.Fighter(E.Refs.Body(b.Target))
            : b.Kind == HoldKind.Chunk ? TargetKey.Chunk(b.ChunkId)
            : b.BodyKey;

        /// <summary>Tổng sức của mọi dây cùng bám một vật (dây giữ nhiều vật thì chia đều sức).</summary>
        double CapacityOn(List<Strand> strands, TargetKey key)
        {
            double cap = 0;
            foreach (Strand s in strands)
                foreach (VineBond b in s.Bonds)
                    if (KeyOf(b).Equals(key)) cap += PullOf(s) / s.Bonds.Count;
            return cap;
        }

        public int BondsOn(List<Strand> strands, TargetKey key)
        {
            int n = 0;
            foreach (Strand s in strands)
                foreach (VineBond b in s.Bonds)
                    if (KeyOf(b).Equals(key)) n++;
            return n;
        }

        public void CenterOf(VineBond b, out double x, out double y)
        {
            if (b.Kind == HoldKind.Fighter)
            {
                ref Body f = ref A.Bodies.Get(b.Target);
                x = f.Cx;
                y = f.Cy;
            }
            else if (b.Kind == HoldKind.Chunk)
            {
                ref Chunk c = ref _chunks.Get(b.Target);
                x = c.Cx;
                y = c.Cy;
            }
            else
            {
                x = (b.X0 + b.X1) / 2.0 + .5;
                y = (b.Y0 + b.Y1) / 2.0 + .5;
            }
        }

        /// <summary>Điểm bám riêng của dây trên vật: mỗi dây giữ đúng đầu của mình.</summary>
        public void AttachPoint(VineBond b, out double x, out double y)
        {
            if (b.Kind == HoldKind.Fighter)
            {
                ref Body f = ref A.Bodies.Get(b.Target);
                x = f.Cx + b.LocalX;
                y = f.Cy + b.LocalY;
            }
            else if (b.Kind == HoldKind.Chunk)
            {
                ref Chunk c = ref _chunks.Get(b.Target);
                x = b.LocalX + c.Ox + .5;
                y = b.LocalY + c.Oy + .5;
            }
            else
            {
                x = b.AnchorX + .5;
                y = b.AnchorY + .5;
            }
        }

        public void BoxOf(VineBond b, out double x0, out double y0, out double x1, out double y1)
        {
            if (b.Kind == HoldKind.Fighter)
            {
                ref Body f = ref A.Bodies.Get(b.Target);
                x0 = f.X;
                y0 = f.Y;
                x1 = f.X + f.W;
                y1 = f.Y + f.H;
            }
            else if (b.Kind == HoldKind.Chunk)
            {
                ref Chunk c = ref _chunks.Get(b.Target);
                x0 = c.Left;
                y0 = c.Top;
                x1 = c.Right + 1;
                y1 = c.Bottom + 1;
            }
            else
            {
                x0 = b.X0;
                y0 = b.Y0;
                x1 = b.X1 + 1;
                y1 = b.Y1 + 1;
            }
        }

        // ---------------------------------------------------------------- cụm dây
        /// <summary>Các cụm có gốc trong tầm với.</summary>
        public List<VineCluster> ClustersInReach(Entity p)
        {
            var all = new List<VineCluster>();
            List<Strand> strands = StrandsOf(p);
            foreach (Strand s in strands)
            {
                if (!InReach(p, s)) continue;
                VineCluster c = all.Find(q => q.Id == s.Cluster);
                if (c == null) all.Add(c = new VineCluster { Id = s.Cluster });
                c.Strands.Add(s);
                foreach (VinePoint q in s.Pts) c.Grow(q.X, q.Y, q.X, q.Y);
                foreach (VineBond b in s.Bonds)
                {
                    if (BondsOn(strands, KeyOf(b)) == 1)
                    {
                        BoxOf(b, out double x0, out double y0, out double x1, out double y1);
                        c.Grow(x0, y0, x1, y1);
                    }
                    else
                    {
                        AttachPoint(b, out double ax, out double ay);
                        c.Grow(ax - 4, ay - 4, ax + 4, ay + 4);
                    }
                }
            }
            return all;
        }

        /// <summary>
        /// Mọi cụm trong tầm có thân, ngọn hoặc vật đang trói chạm vùng tay tại (x, y). Rỗng = đang trỏ vào khoảng không.
        /// </summary>
        public List<VineCluster> ClustersUnderHand(Entity p, in Hand h, double x, double y)
        {
            var picked = new List<VineCluster>();
            ref Body me = ref A.Bodies.Get(p);
            if (DMath.Hypot(x - me.Cx, y - me.Cy) > _reach) return picked;
            double r = h.R != 0 ? h.R : 11;
            List<Strand> strands = StrandsOf(p);
            foreach (VineCluster c in ClustersInReach(p))
                if (Touches(c, strands, x, y, r)) picked.Add(c);
            return picked;
        }

        bool Touches(VineCluster c, List<Strand> strands, double x, double y, double r)
        {
            foreach (Strand s in c.Strands)
            {
                double near = r + DMath.Max(1.5, s.Width * .45);
                for (int k = 1; k < s.Pts.Length; k++)
                    if (SegmentDistance(x, y, s.Pts[k - 1], s.Pts[k]) <= near) return true;
                foreach (VineBond b in s.Bonds)
                {
                    if (BondsOn(strands, KeyOf(b)) > 1)
                    {
                        AttachPoint(b, out double ax, out double ay);
                        if (DMath.Hypot(x - ax, y - ay) <= r + 6) return true;
                    }
                    else
                    {
                        BoxOf(b, out double x0, out double y0, out double x1, out double y1);
                        if (DMath.Hypot(x - Clamp(x, x0, x1), y - Clamp(y, y0, y1)) <= r + 3) return true;
                    }
                }
                VinePoint tip = s.Tip;
                double top = DMath.Min(tip.Y, s.BaseY - s.RestLen);
                double span = r + DMath.Max(2, s.Width * .45);
                if (Math.Abs(x - s.BaseX) <= span && y <= s.BaseY + 4 && y >= top - 24) return true;
                if (Math.Abs(x - tip.X) <= span && y <= tip.Y + 8 && y >= tip.Y - 24) return true;
            }
            return false;
        }
    }
}
