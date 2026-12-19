using System;
using System.Collections.Generic;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Phần nào của thân còn dính với tim và não. Vi điểm ảnh nối nhau trong một đoạn, các đoạn nối nhau qua mối nối ở khớp; cụm nào
    /// không còn đường về thân chính thì rơi ra thành một mảnh rời. Mất tim, mất não hay gãy cột sống thì cả người rã ra.
    /// </summary>
    sealed class ConnectivityOps
    {
        readonly BodyWorld _w;
        public ConnectivityOps(BodyWorld w) { _w = w; }

        /// <summary>Một cụm ô nối liền nhau: các ô nằm trong _queue từ Start, dài Count.</summary>
        struct Cluster
        {
            public int Start, Count, Brain, Heart, Lung, Spine;
            public double SumY;
            public double MeanY => SumY / Max(1, Count);
        }

        /// <summary>Một ô đã rời khỏi thân, theo toạ độ thế giới.</summary>
        struct LooseCell
        {
            public double Wx, Wy;
            public byte Layer, R, G, B, Stress, Exposed;
            public float Fatigue, Heat, Wet, Soot, Bleed;

            public LooseCell(MicroGrid g, int i, Point at)
            {
                Wx = at.X;
                Wy = at.Y;
                Layer = g.Layer[i];
                R = g.R[i];
                G = g.G[i];
                B = g.B[i];
                Stress = g.Stress[i];
                Exposed = g.Exposed[i];
                Fatigue = g.Fatigue[i];
                Heat = g.Heat[i];
                Wet = g.Wet[i];
                Soot = g.Soot[i];
                Bleed = g.Bleed[i];
            }
        }

        readonly List<Cluster> _clusters = new List<Cluster>();
        readonly List<LooseCell> _loose = new List<LooseCell>();
        int[] _seen = new int[0], _queue = new int[0];

        // ------------------------------------------------------------------------------------------------ thân còn sống
        /// <summary>Tính lại sau khi thân mất ô. <paramref name="impulse"/> là hướng của cú đánh (mảnh văng theo hướng đó).</summary>
        public void Solve(LivingBody b, Point? impulse = null)
        {
            FindClusters(b);
            int main = MainCluster();
            MeasureVitals(b, main);
            string fatal = CauseOfDeath(b);
            if (_clusters.Count > 0)
            {
                int cutDir = impulse == null ? b.Face : Sign(impulse.Value.X) is int s && s != 0 ? s : b.Face;
                if (_clusters.Count > 1) OpenStumps(b);
                for (int c = 0; c < _clusters.Count; c++)
                    if (fatal.Length > 0 || c != main) Detach(b, _clusters[c], c == main, fatal.Length > 0, impulse, cutDir);
                if (fatal.Length > 0)
                {
                    b.Alive = false;
                    b.Fatal = fatal;
                    b.Posture = Posture.Dead;
                }
                else if (_clusters.Count > 1) OpenWounds(b, _clusters[main]);
            }
            Measure(b);
        }

        /// <summary>Chỉ đo lại (lúc vừa tạo thân).</summary>
        public void Refresh(LivingBody b)
        {
            FindClusters(b);
            MeasureVitals(b, MainCluster());
            Measure(b);
        }

        void FindClusters(LivingBody b)
        {
            BodyPlan plan = b.Plan;
            if (_seen.Length < plan.Nodes)
            {
                _seen = new int[plan.Nodes];
                _queue = new int[plan.Nodes];
            }
            Array.Clear(_seen, 0, plan.Nodes);
            _clusters.Clear();
            int tail = 0;
            for (int start = 0; start < plan.Nodes; start++)
            {
                if (_seen[start] != 0 || b.Parts.Order[plan.NodePart[start]].Layer[plan.NodeCell[start]] == Tissue.Empty) continue;
                var c = new Cluster { Start = tail };
                Visit(start, ref tail);
                for (int head = c.Start; head < tail; head++) Spread(b, _queue[head], ref c, ref tail);
                c.Count = tail - c.Start;
                _clusters.Add(c);
            }
        }

        void Visit(int node, ref int tail)
        {
            _seen[node] = 1;
            _queue[tail++] = node;
        }

        void Spread(LivingBody b, int node, ref Cluster c, ref int tail)
        {
            BodyPlan plan = b.Plan;
            BodyPart p = b.Parts.Order[plan.NodePart[node]];
            int i = plan.NodeCell[node], x = i % p.W, y = i / p.W;
            switch (p.Layer[i])
            {
                case Tissue.Brain: c.Brain++; break;
                case Tissue.Heart: c.Heart++; break;
                case Tissue.Lung: c.Lung++; break;
                case Tissue.Spine: c.Spine++; break;
            }
            c.SumY += p.Wy + (double)(y - p.PivY) / p.Dens;
            if (x > 0 && p.Layer[i - 1] != 0 && _seen[node - 1] == 0) Visit(node - 1, ref tail);
            if (x < p.W - 1 && p.Layer[i + 1] != 0 && _seen[node + 1] == 0) Visit(node + 1, ref tail);
            if (y > 0 && p.Layer[i - p.W] != 0 && _seen[node - p.W] == 0) Visit(node - p.W, ref tail);
            if (y < p.H - 1 && p.Layer[i + p.W] != 0 && _seen[node + p.W] == 0) Visit(node + p.W, ref tail);
            int[] near = plan.SeamNeighbors[node];
            int[] seam = plan.SeamIndex[node];
            for (int k = 0; k < near.Length; k++)
            {
                int v = near[k];
                if (b.SeamAlive[seam[k]] == 0 || _seen[v] != 0) continue;
                if (b.Parts.Order[plan.NodePart[v]].Layer[plan.NodeCell[v]] != 0) Visit(v, ref tail);
            }
        }

        /// <summary>Cụm giữ tim và não là thân chính. −1 = không còn gì.</summary>
        int MainCluster()
        {
            int main = -1;
            double best = -1;
            for (int k = 0; k < _clusters.Count; k++)
            {
                Cluster c = _clusters[k];
                double score = c.Heart * 10 + c.Brain * 10 + c.Lung * 4 + c.Spine * 2 + c.Count * .01;
                if (score <= best) continue;
                best = score;
                main = k;
            }
            return main;
        }

        void MeasureVitals(LivingBody b, int main)
        {
            Cluster c = main < 0 ? default : _clusters[main];
            b.BrainFrac = (double)c.Brain / Math.Max(1, b.Plan.Brain);
            b.HeartFrac = (double)c.Heart / Math.Max(1, b.Plan.Heart);
            b.LungFrac = (double)c.Lung / Math.Max(1, b.Plan.Lung);
            b.SpineFrac = (double)c.Spine / Math.Max(1, b.Plan.Spine);
        }

        static string CauseOfDeath(LivingBody b)
        {
            if (b.BrainFrac < .35 && b.HeartFrac >= .35) return "ĐỨT CỔ / MẤT NÃO";
            if (b.HeartFrac < .35) return "VỠ TIM / MẤT NGỰC";
            if (b.SpineFrac < .62) return "GÃY ĐỨT CỘT SỐNG";
            if (b.Blood <= 0) return "MẤT MÁU QUÁ NHIỀU";
            return b.Oxygen <= 0 ? "SUY HÔ HẤP / VỠ PHỔI" : "";
        }

        /// <summary>Mối nối còn một bên: bên còn lại là mặt cắt hở, chảy máu mạnh.</summary>
        void OpenStumps(LivingBody b)
        {
            foreach (Seam s in b.Plan.Seams)
            {
                BodyPart pa = b.Parts.Order[s.PartA];
                BodyPart pb = b.Parts.Order[s.PartB];
                bool liveA = pa.Layer[s.CellA] != 0;
                bool liveB = pb.Layer[s.CellB] != 0;
                if (liveA && !liveB) OpenStump(pa, s.CellA);
                if (liveB && !liveA) OpenStump(pb, s.CellB);
            }
        }

        void OpenStump(BodyPart p, int i)
        {
            TissueDef t = _w.Def.Tissues[p.Layer[i]];
            if (!t.Organic) return;
            p.Exposed[i] = 1;
            p.StumpOpen[i] = 1;
            p.Version++;
            if (!t.Bleeds) return;
            p.Bleed[i] = (float)Max(p.Bleed[i], 5.0);
            p.Awake = true;
        }

        void Detach(LivingBody b, in Cluster c, bool isMain, bool fatal, Point? impulse, int cutDir)
        {
            BodyPlan plan = b.Plan;
            double ang = b.Parts.Order[DominantPart(b, c)].Ang;
            _loose.Clear();
            for (int k = 0; k < c.Count; k++)
            {
                int node = _queue[c.Start + k], i = plan.NodeCell[node];
                BodyPart p = b.Parts.Order[plan.NodePart[node]];
                _loose.Add(new LooseCell(p, i, p.ToWorld(i % p.W, i / p.W)));
                p.Layer[i] = Tissue.Empty;
                p.Load[i] = p.Fatigue[i] = p.Heat[i] = p.Wet[i] = p.Bleed[i] = 0;
                p.Stress[i] = p.Exposed[i] = 0;
                p.Version++;
            }
            if (_loose.Count < 2) return;
            // chân còn đứng: khuỵu tại chỗ
            if (fatal && c.MeanY > b.Y + 10.5) SpawnPiece(b.Plan.Dens, new Point(-cutDir * 12, -3), -cutDir * 2.2, ang);
            else if (impulse != null)
            {
                double mul = isMain ? .45 : .95;
                var push = new Point(impulse.Value.X * mul, Min(-18, impulse.Value.Y * .6 - 18));
                SpawnPiece(b.Plan.Dens, push, cutDir * (isMain ? 3.0 : 5.5), ang);
            }
            else SpawnPiece(b.Plan.Dens, new Point((_w.Host.Random() - .5) * 28, -12), null, ang);
        }

        int DominantPart(LivingBody b, in Cluster c)
        {
            var count = new int[BodyDef.PartCount];
            for (int k = 0; k < c.Count; k++) count[b.Plan.NodePart[_queue[c.Start + k]]]++;
            int best = 0;
            for (int k = 1; k < count.Length; k++)
                if (count[k] > count[best]) best = k;
            return best;
        }

        /// <summary>Sau khi mất một phần thân: mọi mô vừa lộ ra ngoài không khí đều là vết thương hở.</summary>
        void OpenWounds(LivingBody b, in Cluster main)
        {
            BodyPlan plan = b.Plan;
            foreach (BodyPart p in b.Parts.Order) _w.Tissue.FloodAir(p);
            for (int k = 0; k < main.Count; k++)
            {
                int node = _queue[main.Start + k], i = plan.NodeCell[node];
                BodyPart p = b.Parts.Order[plan.NodePart[node]];
                TissueDef t = _w.Def.Tissues[p.Layer[i]];
                if (!t.Organic) continue;
                bool open = _w.Tissue.IsOpenWound(p, i % p.W, i / p.W);
                if (!open && LostNeighbor(b, node))
                {
                    open = true;
                    p.StumpOpen[i] = 1;
                }
                if (!open) continue;
                p.Exposed[i] = 1;
                p.Version++;
                if (!t.Bleeds) continue;
                p.Bleed[i] = (float)Max(p.Bleed[i], 5.5);
                p.Awake = true;
            }
        }

        static bool LostNeighbor(LivingBody b, int node)
        {
            foreach (int v in b.Plan.SeamNeighbors[node])
            {
                BodyPart p = b.Parts.Order[b.Plan.NodePart[v]];
                int i = b.Plan.NodeCell[v];
                if (p.Layer[i] == 0 && p.OrigLayer[i] != 0) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------------------------------------ đo lại từng đoạn
        void Measure(LivingBody b)
        {
            foreach (BodyPart p in b.Parts.Order)
            {
                MeasurePart(p);
                _w.Hull.Trace(p);
            }
            _w.Skeleton.SyncJoints(b);
            _w.Biology.Evaluate(b);
        }

        void MeasurePart(BodyPart p)
        {
            int live = 0, bone = 0, flesh = 0, tendon = 0, stone = 0;
            double dry = 0;
            double wet = 0;
            double stoneW = 0;
            double muscleW = 0;
            double fatW = 0;
            double boneW = 0;
            double sumX = 0;
            double sumY = 0;
            double rigid = 0;
            double rock = 0;
            for (int y = 0; y < p.H; y++)
                for (int x = 0; x < p.W; x++)
                {
                    int i = y * p.W + x;
                    byte lv = p.Layer[i];
                    if (lv == Tissue.Empty) continue;
                    double weight = _w.Def.Tissues[lv].Weight;
                    double water = _w.Tissue.WaterWeight(lv, p.Wet[i]);
                    double w = weight + water;
                    double d = Hypot(x - p.PivX, y - p.PivY);
                    live++;
                    dry += weight;
                    wet += water;
                    sumX += x * w;
                    sumY += y * w;
                    switch (lv)
                    {
                        case Tissue.Stone:
                            stoneW += weight;
                            stone++;
                            rock = Max(rock, d);
                            break;
                        case Tissue.Bone:
                        case Tissue.Spine:
                        case Tissue.Cartilage:
                            boneW += weight;
                            bone++;
                            rigid = Max(rigid, d);
                            break;
                        case Tissue.Flesh:
                            muscleW += weight;
                            flesh++;
                            rigid = Max(rigid, d * .78);
                            break;
                        case Tissue.Tendon:
                            muscleW += weight;
                            tendon++;
                            rigid = Max(rigid, d * .85);
                            break;
                        case Tissue.Fat:
                            fatW += weight;
                            rigid = Max(rigid, d * .7);
                            break;
                        case Tissue.Skin: rigid = Max(rigid, d * .78); break;
                    }
                }
            double total = dry + wet;
            p.LiveCount = live;
            p.LiveStone = stone;
            p.DryWeight = dry;
            p.WetWeight = wet;
            p.StoneWeight = stoneW;
            p.MuscleWeight = muscleW;
            p.FatWeight = fatW;
            p.BoneWeight = boneW;
            p.LiveWeight = total;
            p.ComLx = total > 0 ? sumX / total : p.PivX;
            p.ComLy = total > 0 ? sumY / total : p.PivY;
            p.LiveBone = bone;
            p.LiveFlesh = flesh;
            p.LiveTendon = tendon;
            p.RigidReach = Clamp(rigid / p.Plan.MaxDist, 0, 1);
            p.StoneReach = Clamp(rock / p.Plan.MaxDist, 0, 1);
        }

        // ------------------------------------------------------------------------------------------------ mảnh rời
        /// <summary>Gom các ô trong _loose thành một mảnh. Vụn vải hay một ô lẻ thì chỉ thành bụi.</summary>
        void SpawnPiece(int dens, Point? impulse, double? spin, double ang)
        {
            IBodyHost host = _w.Host;
            List<LooseCell> cells = _loose;
            if (cells.Count < 2 || cells.Count <= 3 && cells.TrueForAll(c => c.Layer == Tissue.Cloth))
            {
                foreach (LooseCell c in cells)
                {
                    double dvx = (impulse != null ? impulse.Value.X * .4 : 0) + (host.Random() - .5) * 34;
                    double dvy = -12 - host.Random() * 20;
                    host.Debris(c.Wx, c.Wy, c.R, c.G, c.B, dvx, dvy, dens);
                }
                return;
            }
            double cx = 0, cy = 0;
            foreach (LooseCell c in cells)
            {
                cx += c.Wx;
                cy += c.Wy;
            }
            cx /= cells.Count;
            cy /= cells.Count;

            double cs = Cos(-ang), sn = Sin(-ang);
            int minX = int.MaxValue;
            int maxX = int.MinValue;
            int minY = int.MaxValue;
            int maxY = int.MinValue;
            var at = new HullPoint[cells.Count];
            for (int k = 0; k < at.Length; k++)
            {
                double dx = cells[k].Wx - cx, dy = cells[k].Wy - cy;
                at[k] = new HullPoint(Round((dx * cs - dy * sn) * dens), Round((dx * sn + dy * cs) * dens));
                minX = Math.Min(minX, at[k].X);
                maxX = Math.Max(maxX, at[k].X);
                minY = Math.Min(minY, at[k].Y);
                maxY = Math.Max(maxY, at[k].Y);
            }
            var r = new RigidPiece(maxX - minX + 3, maxY - minY + 3, 1 - minX, 1 - minY, dens) { Wx = cx, Wy = cy, Ang = ang };
            r.Vx = Clamp((impulse != null ? impulse.Value.X : (host.Random() - .5) * 35) + (host.Random() - .5) * 14, -180, 180);
            r.Vy = Clamp(impulse != null ? impulse.Value.Y : -18 - host.Random() * 20, -160, 110);
            r.Vang = spin ?? (host.Random() < .5 ? -1 : 1) * (3 + host.Random() * 5);
            for (int k = 0; k < at.Length; k++) Place(r, at[k], cells[k]);
            r.Version++;
            _w.Hull.TraceRim(r);
            if (r.LiveCount >= 2) _w.Pieces.Add(r);
        }

        void Place(RigidPiece r, HullPoint at, in LooseCell c)
        {
            int i = (at.Y + r.PivY) * r.W + at.X + r.PivX;
            TissueDef[] tissues = _w.Def.Tissues;
            if (r.Layer[i] != 0 && tissues[r.Layer[i]].Vital != Vital.None && tissues[c.Layer].Vital == Vital.None) return;
            r.Layer[i] = c.Layer;
            r.R[i] = c.R;
            r.G[i] = c.G;
            r.B[i] = c.B;
            r.Fatigue[i] = c.Fatigue;
            r.Stress[i] = c.Stress;
            r.Heat[i] = c.Heat;
            r.Wet[i] = c.Wet;
            r.Soot[i] = c.Soot;
            r.Bleed[i] = c.Bleed;
            r.Exposed[i] = c.Exposed;
            if (c.Heat > 0 || c.Wet > 0 || c.Bleed > 0) r.Awake = true;
        }

        /// <summary>Mảnh rời vừa mất ô: còn liền thì đo lại, đứt thì tách thành nhiều mảnh.</summary>
        public void SolvePiece(RigidPiece r, Point? impulse = null)
        {
            var pieces = new List<List<int>>();
            FindPieces(r, pieces);
            if (pieces.Count == 1 && pieces[0].Count >= 2)
            {
                _w.Hull.TraceRim(r);
                r.Version++;
                return;
            }
            r.Dead = true;
            if (pieces.Count == 0) return;
            IBodyHost host = _w.Host;
            if (pieces.Count == 1)
            {
                int i = pieces[0][0];
                Point p = r.ToWorld(i % r.W, i / r.W);
                host.Debris(p.X, p.Y, r.R[i], r.G[i], r.B[i], r.Vx * .4, -12, r.Dens);
                return;
            }
            GridFrame frame = r.Frame;
            foreach (List<int> cells in pieces)
            {
                _loose.Clear();
                double cx = 0;
                foreach (int i in cells)
                {
                    _loose.Add(new LooseCell(r, i, frame.ToWorld(i % r.W, i / r.W)));
                    cx += _loose[_loose.Count - 1].Wx;
                }
                cx /= cells.Count;
                int outX = Sign(cx - r.Wx);
                if (outX == 0) outX = host.Random() < .5 ? 1 : -1;
                double vx = r.Vx * .65 + (impulse != null ? impulse.Value.X * .45 : 0) + outX * (18 + host.Random() * 24);
                double vy = r.Vy * .55 + (impulse != null ? impulse.Value.Y * .45 : 0) - (16 + host.Random() * 20);
                SpawnPiece(r.Dens, new Point(vx, vy), r.Vang + (host.Random() - .5) * 6, r.Ang);
            }
        }

        /// <summary>Các cụm ô liền nhau (tính cả chéo).</summary>
        static void FindPieces(RigidPiece r, List<List<int>> pieces)
        {
            var seen = new bool[r.Len];
            for (int s = 0; s < r.Len; s++)
            {
                if (r.Layer[s] == 0 || seen[s]) continue;
                var cells = new List<int> { s };
                seen[s] = true;
                for (int head = 0; head < cells.Count; head++)
                {
                    int x = cells[head] % r.W, y = cells[head] / r.W;
                    for (int ny = Math.Max(0, y - 1); ny <= Math.Min(r.H - 1, y + 1); ny++)
                        for (int nx = Math.Max(0, x - 1); nx <= Math.Min(r.W - 1, x + 1); nx++)
                        {
                            int j = ny * r.W + nx;
                            if (r.Layer[j] == 0 || seen[j]) continue;
                            seen[j] = true;
                            cells.Add(j);
                        }
                }
                pieces.Add(cells);
            }
        }
    }
}
