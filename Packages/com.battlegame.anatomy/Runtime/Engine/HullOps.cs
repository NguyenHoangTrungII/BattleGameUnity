using System.Collections.Generic;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Tìm đường viền của một lưới vi điểm ảnh, đủ thưa để dò va chạm nhanh mà không lọt gờ mỏng.</summary>
    sealed class HullOps
    {
        readonly List<HullPoint> _edge = new List<HullPoint>();
        readonly HullPoint[] _extreme = new HullPoint[8];
        float[] _gap = new float[256];

        /// <summary>Tám điểm cực theo tám hướng, rồi thêm dần điểm viền xa các điểm đã chọn nhất tới khi mọi khe đều dưới 0,55 ô.</summary>
        public void Trace(BodyPart p)
        {
            p.Hull.Clear();
            if (p.LiveCount == 0) return;
            CollectEdge(p);
            if (_edge.Count == 0) return;
            foreach (HullPoint e in _extreme)
            {
                bool near = false;
                foreach (HullPoint h in p.Hull) near |= Distance2(h, e) <= 1;
                if (!near) p.Hull.Add(e);
            }
            int max = p.Id == PartId.Torso ? 22 : p.Id == PartId.Head ? 16 : 14;
            Refine(p.Hull, max, 0.55 * p.Dens * (0.55 * p.Dens));
        }

        static int Distance2(HullPoint a, HullPoint b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

        void CollectEdge(MicroGrid g)
        {
            _edge.Clear();
            int w = g.W;
            int h = g.H;
            int minX = int.MaxValue;
            int maxX = int.MinValue;
            int minY = int.MaxValue;
            int maxY = int.MinValue;
            int topLeft = int.MaxValue;
            int topRight = int.MinValue;
            int bottomLeft = int.MaxValue;
            int bottomRight = int.MinValue;
            byte[] lay = g.Layer;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (lay[i] == Tissue.Empty) continue;
                    bool inner = x > 0 && x < w - 1 && y > 0 && y < h - 1;
                    if (inner && lay[i - 1] != 0 && lay[i + 1] != 0 && lay[i - w] != 0 && lay[i + w] != 0) continue;
                    var p = new HullPoint(x, y);
                    _edge.Add(p);
                    if (y < minY) Keep(ref minY, y, 0, p);
                    if (y > maxY) Keep(ref maxY, y, 1, p);
                    if (x < minX) Keep(ref minX, x, 2, p);
                    if (x > maxX) Keep(ref maxX, x, 3, p);
                    if (x + y < topLeft) Keep(ref topLeft, x + y, 4, p);
                    if (x - y > topRight) Keep(ref topRight, x - y, 5, p);
                    if (x - y < bottomLeft) Keep(ref bottomLeft, x - y, 6, p);
                    if (x + y > bottomRight) Keep(ref bottomRight, x + y, 7, p);
                }
        }

        void Keep(ref int best, int value, int slot, HullPoint p)
        {
            best = value;
            _extreme[slot] = p;
        }

        void Refine(List<HullPoint> hull, int max, double stop)
        {
            int n = _edge.Count;
            if (_gap.Length < n) _gap = new float[n * 2];
            for (int i = 0; i < n; i++)
            {
                double best = 1e9;
                foreach (HullPoint h in hull) best = Min(best, Distance2(_edge[i], h));
                _gap[i] = (float)best;
            }
            while (hull.Count < max)
            {
                int at = -1;
                double widest = stop;
                for (int i = 0; i < n; i++)
                    if (_gap[i] > widest)
                    {
                        widest = _gap[i];
                        at = i;
                    }
                if (at < 0) return;
                HullPoint p = _edge[at];
                hull.Add(p);
                for (int i = 0; i < n; i++)
                {
                    int d = Distance2(_edge[i], p);
                    if (d < _gap[i]) _gap[i] = d;
                }
            }
        }

        /// <summary>Viền thô của mảnh rời: ô xa điểm chốt nhất trong mỗi múi của 16 múi. Đếm luôn số ô còn lại.</summary>
        public void TraceRim(RigidPiece r)
        {
            var best = new HullPoint?[16];
            var far = new int[16];
            int live = 0, stone = 0;
            for (int y = 0; y < r.H; y++)
                for (int x = 0; x < r.W; x++)
                {
                    byte lv = r.Layer[y * r.W + x];
                    if (lv == Tissue.Empty) continue;
                    live++;
                    if (lv == Tissue.Stone) stone++;
                    int rx = x - r.PivX;
                    int ry = y - r.PivY;
                    int d2 = rx * rx + ry * ry;
                    int bin = (Floor((Atan2(ry, rx) + Pi) / (2 * Pi) * 16) % 16 + 16) % 16;
                    if (best[bin] != null && d2 <= far[bin]) continue;
                    best[bin] = new HullPoint(rx, ry);
                    far[bin] = d2;
                }
            r.LiveCount = live;
            r.LiveStone = stone;
            r.Rim.Clear();
            foreach (HullPoint? p in best)
                if (p != null) r.Rim.Add(p.Value);
        }
    }
}
