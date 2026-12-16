using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Fx;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>Công tắc của Sandbox; trong trận luôn bật cả ba.</summary>
    public sealed class MatterSwitches { public bool Gravity = true, Heat = true, Structure = true; }

    /// <summary>Số đếm để kiểm thử và cân bằng. Không ảnh hưởng mô phỏng, không nằm trong mã băm.</summary>
    public sealed class MatterStats
    {
        public readonly int[] Reactions, Transitions;
        public readonly uint[] GrainsSpent;
        public int StructureRuns;

        internal MatterStats(MaterialTable t)
        {
            Reactions = new int[t.Reactions.Length];
            Transitions = new int[t.Transitions.Length];
            GrainsSpent = new uint[t.Count];
        }

        public void Clear()
        {
            Array.Clear(Reactions, 0, Reactions.Length);
            Array.Clear(Transitions, 0, Transitions.Length);
            Array.Clear(GrainsSpent, 0, GrainsSpent.Length);
            StructureRuns = 0;
        }
    }

    /// <summary>
    /// CỬA VÀO DUY NHẤT của module Vật chất cho các module khác: đọc lưới, sinh hạt, đục, tách khối, ghi gió.
    /// Ai cần đổi thế giới pixel thì gọi ở đây, không tự sửa mảng.
    /// </summary>
    public sealed class MatterWorld
    {
        public readonly World World;
        public readonly MaterialTable Table;
        public readonly PhysicsRules Rules;
        public readonly CellGrid Cells;
        public readonly GrainBuffer Grains;
        public readonly ForceField Force;
        public readonly ChunkOps Chunks;
        public readonly SimRandom Random;
        public readonly FxEmitter Fx;
        public readonly MatterPorts Ports;
        public readonly MatterSwitches Switches = new MatterSwitches();
        public readonly MatterStats Stats;
        public readonly CellMarks Marks = new CellMarks();
        public readonly ComponentPool<Body> Bodies;

        internal MatterWorld(World world, GameModel model)
        {
            World = world;
            Table = model.Materials;
            Rules = model.Physics;
            Cells = new CellGrid(Table);
            Grains = new GrainBuffer();
            Force = new ForceField();
            Random = new SimRandom();
            Fx = new FxEmitter(world);
            Ports = new MatterPorts(world);
            Stats = new MatterStats(Table);
            Bodies = world.Pool<Body>();
            Chunks = new ChunkOps(this);
        }

        // ---------------------------------------------------------------- hạt
        /// <summary>Phóng một hạt vào thế giới. Trả về chỉ số hạt; −1 nếu kho đầy (khi đó hạt lắng thẳng xuống lưới, không mất).</summary>
        public int Spawn(double x, double y, byte mat, double vx, double vy, Entity owner = default, bool thrown = false,
            GrainEffect effect = null, Element element = Element.None, int heat = 0)
        {
            var g = new Grain
            {
                X = x,
                Y = y,
                Vx = vx,
                Vy = vy,
                Mat = mat,
                Owner = owner,
                Thrown = thrown,
                Effect = effect,
                Element = element,
                Heat = heat
            };
            if (!Grains.Full) return Grains.Add(g);
            Settle(g);
            return -1;
        }

        /// <summary>Hạt dừng lại thành ô: chỗ nó đứng, hoặc ô trống gần nhất phía trên.</summary>
        internal void Settle(in Grain g)
        {
            int px = DMath.Floor(g.X), py = DMath.Floor(g.Y);
            if (px < 4 || px >= GW - 4) return;
            if (py >= GH) py = GH - 1;
            while (py >= 0 && Cells.BlocksGrain(py * GW + px)) py--;
            if (py < 0) return;
            int i = py * GW + px;
            Cells.Set(i, g.Mat, g.Mat == Mat.Fire ? 50 : 0);
            int src = Table.HeatSource[g.Mat];
            if (src != 0) Cells.Heat[i] = (byte)src;
            else if (g.Heat != 0) Cells.Heat[i] = (byte)g.Heat;
        }

        /// <summary>Tuổi ngẫu nhiên trong khoảng (0 nếu chất không có tuổi).</summary>
        public int RollLife(in LifeRange r) => r.Set ? Random.Range(r.Min, r.Max) : 0;

        // ---------------------------------------------------------------- đục
        /// <summary>
        /// Đục một hố tròn: lực giảm dần từ tâm, thắng độ cứng thì ô văng (xác suất <paramref name="eject"/> thành hạt bay),
        /// gần thắng thì nứt thành sỏi. Chất lỏng bắn tung chứ không mất. Khối đang bay cũng bị đục.
        /// </summary>
        public void Carve(int cx, int cy, double r, double power, double eject, double speed)
        {
            if (!Rules.JsParity) r = DMath.Round(r);
            CarveGround(cx, cy, r, power, eject, speed);
            CarveChunks(cx, cy, r, power, eject, speed);
        }

        /// <summary>
        /// Biến chạy để kiểu double là cố ý: bản JS duyệt ô từ (tâm − bán kính), nên bán kính LẺ cho toạ độ lẻ và gần như không ô địa
        /// hình nào bị đục. Cờ "jsParity" trong rules.json giữ nguyên lỗi đó cho các vết so với bản JS; game tắt cờ, bán kính đã được
        /// làm tròn ở <see cref="Carve"/> nên Hỏa Cầu khoét đất thật.
        /// </summary>
        void CarveGround(int cx, int cy, double r, double power, double eject, double speed)
        {
            byte[] grid = Cells.Mat, kind = Table.Kind;
            double r2 = r * r;
            for (double y = DMath.Max(0, cy - r); y <= DMath.Min(GH - 1, cy + r); y++)
                for (double x = DMath.Max(0, cx - r); x <= DMath.Min(GW - 1, cx + r); x++)
                {
                    double dx = x - cx, dy = y - cy, d2 = dx * dx + dy * dy;
                    if (d2 > r2) continue;
                    double at = y * GW + x;
                    int i = (int)at;
                    if (i != at) continue;
                    byte m = grid[i];
                    if (m == 0 || m == Mat.Bed) continue;
                    double d = Math.Sqrt(d2), a = d != 0 ? d : 1;
                    if (kind[m] == 4)
                    {
                        int h0 = Cells.Heat[i];
                        Cells.Set(i, 0);
                        Spawn(x + .5, y + .5, m, dx / a * speed * .5, dy / a * speed * .5 - speed * .3, heat: h0);
                        continue;
                    }
                    if (kind[m] >= 5)
                    {
                        Cells.Set(i, 0);
                        continue;
                    }
                    double f = power * (1 - d / r), h = Table.Hard[m];
                    if (f >= h)
                    {
                        Cells.Set(i, 0);
                        if (m == Mat.Vine) Fx.Spark(x + .5, y + .5, 1, 0x6ed485, -20, chance: .25);
                        else if (Random.Next() < eject)
                            Spawn(x + .5, y + .5, kind[m] == 3 ? m : Mat.Gravel, dx / a * speed * (.3 + Random.Next() * .7),
                                dy / a * speed * (.3 + Random.Next() * .7) - speed * .35);
                    }
                    else if (f >= h * .5 && kind[m] == 2 && !Table.NoCrumble[m] && m != Mat.Vine) Cells.Set(i, Mat.Gravel);
                }
        }

        void CarveChunks(int cx, int cy, double r, double power, double eject, double speed)
        {
            double r2 = r * r;
            ComponentPool<Chunk> pool = Chunks.Pool;
            for (int n = 0; n < pool.Count; n++)
            {
                Entity e = pool[n];
                ref Chunk c = ref pool.Get(e);
                if (c.Dead || c.Right < cx - r || c.Left > cx + r || c.Bottom < cy - r || c.Top > cy + r) continue;
                for (int k = 0; k < c.N; k++)
                {
                    if (c.Mats[k] == 0) continue;
                    int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy;
                    double dx = x - cx, dy = y - cy, d2 = dx * dx + dy * dy;
                    if (d2 > r2) continue;
                    double d = Math.Sqrt(d2);
                    double f = power * (1 - d / r);
                    double a = d != 0 ? d : 1;
                    if (f < Table.Hard[c.Mats[k]] * .5) continue;
                    Chunks.RemoveCell(ref c, k);
                    if (Random.Next() < eject) Spawn(x + .5, y + .5, Mat.Gravel, dx / a * speed * .6, dy / a * speed * .6 + c.Vy * .5);
                }
                if (c.Live <= 0) Chunks.Kill(e);
            }
        }

        // ---------------------------------------------------------------- thân thể
        /// <summary>Thân đặt ở (x, y) có bị ô cứng hoặc khối rắn chặn không (bỏ qua khối mang mã ignoreChunk).</summary>
        public bool Blocked(in Body b, double x, double y, int ignoreChunk = 0)
        {
            int x0 = DMath.Floor(x);
            int x1 = DMath.Floor(x + b.W - .001);
            int y0 = DMath.Floor(y);
            int y1 = DMath.Floor(y + b.H - .001);
            for (int yy = y0; yy <= y1; yy++)
            {
                if (yy >= GH) return true;
                if (yy < 0) continue;
                for (int xx = x0; xx <= x1; xx++)
                {
                    if (xx < 0 || xx >= GW) return true;
                    int i = yy * GW + xx;
                    if (Table.Blocks[Cells.Mat[i]]) return true;
                    int d = Cells.Dyn[i];
                    if (d != 0 && d != ignoreChunk) return true;
                }
            }
            return false;
        }

        public bool IsAlive(Entity body) => Ports.Body.IsAlive(body);

        // ---------------------------------------------------------------- dọn sân
        /// <summary>Xoá mọi vật động: hạt, khối, gió. Lưới giữ nguyên.</summary>
        public void ClearDynamic()
        {
            Grains.Clear();
            Chunks.DestroyAll();
            Force.Clear();
        }

        /// <summary>Đưa đồng hồ kết cấu về 0 trước một trận mới.</summary>
        public void ResetClock()
        {
            Array.Clear(Cells.Upd, 0, N);
            Cells.LastStructFrame = 0;
            Cells.Urgent = false;
            Cells.LoadDirty = false;
            Cells.Dirty = false;
            Chunks.NextId = 1;
        }
    }
}
