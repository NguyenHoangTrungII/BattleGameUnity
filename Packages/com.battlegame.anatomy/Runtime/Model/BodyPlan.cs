using System.Collections.Generic;
using Battle.Numerics;

namespace Battle.Anatomy
{
    /// <summary>Hình lúc lành của một đoạn thân.</summary>
    public sealed class PartPlan
    {
        public readonly PartDef Def;
        public readonly int W, H, PivX, PivY, Dens, Offset;
        public readonly byte[] Layer, R, G, B;
        public int Cells, Bone, Flesh, Tendon;
        /// <summary>Tổng trọng lượng mọi ô, và ô xa khớp nhất.</summary>
        public double Weight, MaxDist = 1;

        internal PartPlan(PartDef def, int dens, int offset)
        {
            Def = def;
            Dens = dens;
            Offset = offset;
            W = DMath.Round(def.Width * dens);
            H = DMath.Round(def.Height * dens);
            PivX = DMath.Round(def.PivotX * dens);
            PivY = DMath.Round(def.PivotY * dens);
            Layer = new byte[W * H];
            R = new byte[W * H];
            G = new byte[W * H];
            B = new byte[W * H];
        }

        internal void Measure(TissueDef[] tissues)
        {
            double sum = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    byte lv = Layer[y * W + x];
                    if (lv == Tissue.Empty) continue;
                    Cells++;
                    sum += tissues[lv].Weight;
                    MaxDist = DMath.Max(MaxDist, DMath.Hypot(x - PivX, y - PivY));
                    if (lv == Tissue.Bone || lv == Tissue.Spine || lv == Tissue.Cartilage) Bone++;
                    else if (lv == Tissue.Flesh) Flesh++;
                    else if (lv == Tissue.Tendon) Tendon++;
                }
            Weight = DMath.Max(.5, sum);
        }
    }

    /// <summary>Một mối nối giữa hai ô của hai đoạn thân cạnh nhau. Node = số thứ tự ô tính trên cả thân.</summary>
    public readonly struct Seam
    {
        public readonly int PartA, CellA, NodeA, PartB, CellB, NodeB;

        internal Seam(int partA, int cellA, int nodeA, int partB, int cellB, int nodeB)
        {
            PartA = partA;
            CellA = cellA;
            NodeA = nodeA;
            PartB = partB;
            CellB = cellB;
            NodeB = nodeB;
        }
    }

    /// <summary>
    /// Bản vẽ thân của một thể hình: hình 15 đoạn lúc lành và các mối nối giữa chúng. Không đổi sau khi dựng; nhiều thân dùng chung.
    /// </summary>
    public sealed class BodyPlan
    {
        public readonly BodyDef Def;
        public readonly BuildDef Build;
        public readonly int Dens;
        public readonly PartPlan[] Parts = new PartPlan[BodyDef.PartCount];
        /// <summary>Mọi ô của cả thân đánh số liền nhau: ô thứ n thuộc đoạn nào, là ô nào trong đoạn.</summary>
        public readonly int Nodes;
        public readonly byte[] NodePart;
        public readonly ushort[] NodeCell;
        public readonly Seam[] Seams;
        /// <summary>Các ô nối với ô n qua mối nối, và số thứ tự của từng mối nối đó.</summary>
        public readonly int[][] SeamNeighbors, SeamIndex;
        public readonly int[] JointSeams = new int[BodyDef.JointCount];
        public readonly int Brain, Heart, Lung, Spine;
        public readonly double Weight;

        static readonly int[] None = new int[0];

        internal BodyPlan(BodyDef def, BuildDef build, int dens)
        {
            Def = def;
            Build = build;
            Dens = dens;
            for (int k = 0; k < Parts.Length; k++)
            {
                Parts[k] = new PartPlan(def.Parts[k], dens, Nodes);
                new PartSculptor(Parts[k], build).Sculpt();
                Parts[k].Measure(def.Tissues);
                Nodes += Parts[k].Layer.Length;
                Weight += Parts[k].Weight;
            }
            NodePart = new byte[Nodes];
            NodeCell = new ushort[Nodes];
            foreach (PartPlan p in Parts)
                for (int i = 0; i < p.Layer.Length; i++)
                {
                    NodePart[p.Offset + i] = (byte)p.Def.Id;
                    NodeCell[p.Offset + i] = (ushort)i;
                    byte lv = p.Layer[i];
                    if (lv == Tissue.Brain) Brain++;
                    else if (lv == Tissue.Heart) Heart++;
                    else if (lv == Tissue.Lung) Lung++;
                    else if (lv == Tissue.Spine) Spine++;
                }
            Seams = Stitch(out SeamNeighbors, out SeamIndex);
        }

        // ------------------------------------------------------------------------------------------------ khâu các đoạn
        struct Cell
        {
            public int I;
            public double Wx, Wy;
        }

        /// <summary>Đặt thân ở tư thế chuẩn (mọi góc khớp bằng 0) rồi nối những ô của hai đoạn nằm sát nhau quanh khớp.</summary>
        Seam[] Stitch(out int[][] neighbors, out int[][] index)
        {
            var pose = new LivingBody(0, this, 240, 120, 1);
            SkeletonOps.SolveRestPose(pose);
            var seams = new List<Seam>();
            var near = new List<int>[Nodes];
            var bond = new List<int>[Nodes];
            var child = new List<Cell>();
            var parent = new List<Cell>();
            double touch = 1.20 / Dens;
            for (int k = 0; k < Parts.Length; k++)
            {
                PartDef d = Parts[k].Def;
                if (d.Parent == null) continue;
                BodyPart c = pose.Parts[d.Id];
                BodyPart p = pose.Parts[d.Parent.Value];
                CellsNearPivot(c, d.SeamRadius * Dens, child);
                CellsNear(p, c.Wx, c.Wy, d.SeamRadius + .65, parent);
                int count = 0;
                foreach (Cell a in child)
                    foreach (Cell b in parent)
                    {
                        if (DMath.Hypot(a.Wx - b.Wx, a.Wy - b.Wy) > touch) continue;
                        int na = p.Plan.Offset + b.I, nb = c.Plan.Offset + a.I;
                        Link(near, bond, na, nb, seams.Count);
                        seams.Add(new Seam(p.Idx, b.I, na, c.Idx, a.I, nb));
                        count++;
                    }
                JointSeams[(int)pose.Skeleton.Joints.Of(d.Id).Def.Id] = count;
            }
            neighbors = new int[Nodes][];
            index = new int[Nodes][];
            for (int n = 0; n < Nodes; n++)
            {
                neighbors[n] = near[n]?.ToArray() ?? None;
                index[n] = bond[n]?.ToArray() ?? None;
            }
            return seams.ToArray();
        }

        static void Link(List<int>[] near, List<int>[] bond, int a, int b, int seam)
        {
            (near[a] ??= new List<int>()).Add(b);
            (near[b] ??= new List<int>()).Add(a);
            (bond[a] ??= new List<int>()).Add(seam);
            (bond[b] ??= new List<int>()).Add(seam);
        }

        static void CellsNearPivot(BodyPart p, double radius, List<Cell> into)
        {
            into.Clear();
            for (int y = 0; y < p.H; y++)
                for (int x = 0; x < p.W; x++)
                {
                    int i = y * p.W + x;
                    if (p.OrigLayer[i] == Tissue.Empty || DMath.Hypot(x - p.PivX, y - p.PivY) > radius) continue;
                    Point at = p.ToWorld(x, y);
                    into.Add(new Cell { I = i, Wx = at.X, Wy = at.Y });
                }
        }

        static void CellsNear(BodyPart p, double wx, double wy, double radius, List<Cell> into)
        {
            into.Clear();
            for (int y = 0; y < p.H; y++)
                for (int x = 0; x < p.W; x++)
                {
                    int i = y * p.W + x;
                    if (p.OrigLayer[i] == Tissue.Empty) continue;
                    Point at = p.ToWorld(x, y);
                    if (DMath.Hypot(at.X - wx, at.Y - wy) <= radius) into.Add(new Cell { I = i, Wx = at.X, Wy = at.Y });
                }
        }
    }
}
