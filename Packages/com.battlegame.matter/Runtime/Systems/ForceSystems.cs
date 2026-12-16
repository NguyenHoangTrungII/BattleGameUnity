using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    // Trường lực tác động theo thứ tự cố định trong pha Field. Module khác muốn vật của mình cưỡi gió (đạn…) thì thêm một
    // system vào khoảng giữa OnBodies và OnChunks — không phải sửa ở đây.
    public static class FieldOrder { public const int OnCells = 0, OnGrains = 10, OnBodies = 20, OnShots = 30, OnChunks = 40, Decay = 100; }

    /// <summary>Gió tác động lên vật chất trong lưới: khí và lửa trôi theo, hạt rời và chất lỏng ở bề mặt bị giật thành hạt bay.</summary>
    sealed class WindCellSystem : ISystem
    {
        readonly MatterWorld _m;
        public WindCellSystem(MatterWorld m) { _m = m; }

        public void Update(in Tick tick)
        {
            ForceField f = _m.Force;
            List<int> active = f.Active;
            if (active.Count == 0) return;
            byte stamp = (byte)(tick.Frame % 255 + 1);
            int live = 0;
            for (int n = 0; n < active.Count; n++)
            {
                int k = active[n];
                double vx = f.X[k], vy = f.Y[k], m = DMath.Hypot(vx, vy);
                if (m < 6)
                {
                    f.X[k] = f.Y[k] = 0;
                    f.On[k] = false;
                    continue;
                }
                Blow(k, vx, vy, m, stamp);
                active[live++] = k;
            }
            active.RemoveRange(live, active.Count - live);
        }

        static bool InsideGrid(int j)
        {
            int x = j % GW, y = j / GW;
            return j >= 0 && x >= 4 && x < GW - 4 && y >= 1 && y < GH - 1;
        }

        bool Gaseous(int j)
        {
            byte k = _m.Table.Kind[_m.Cells.Mat[j]];
            return k == 5 || k == 6;
        }

        bool Open(int j)
        {
            byte q = _m.Cells.Mat[j];
            return q == 0 || _m.Table.Kind[q] == 5;
        }

        // Duyệt ô lực từ phía cuối gió; cả dãy khí phía trước dịch như một khối nên đám mây dày vẫn trôi chứ không kẹt.
        void Blow(int k, double vx, double vy, double m, byte stamp)
        {
            CellGrid g = _m.Cells;
            byte[] grid = g.Mat;
            SimRandom rnd = _m.Random;
            int x0 = k % FW * FS, y0 = k / FW * FS;
            bool horiz = Math.Abs(vx) >= Math.Abs(vy);
            int step = horiz ? DMath.Sign(vx) : DMath.Sign(vy) * GW;
            int gasMove = Math.Min(3, DMath.Ceil(m / 120));
            for (int u = 0; u < FS; u++) for (int v = 0; v < FS; v++)
                {
                    int x = horiz ? (vx > 0 ? x0 + FS - 1 - u : x0 + u) : x0 + v;
                    int y = horiz ? y0 + v : (vy > 0 ? y0 + FS - 1 - u : y0 + u);
                    if (x < 4 || x >= GW - 4 || y < 1 || y >= GH - 1) continue;
                    int i = y * GW + x;
                    byte mt = grid[i];
                    double b = _m.Table.Blow[mt];
                    if (b == 0 || g.Dyn[i] != 0 || g.Upd[i] == stamp) continue;
                    byte kd = _m.Table.Kind[mt];
                    if (kd == 5 || kd == 6)
                    {
                        if (rnd.Next() >= DMath.Min(.9, m * b / 220)) continue;
                        int c = i;
                        for (int n = 0; n < gasMove; n++)
                        {
                            int e = c + step, run = 0;
                            while (run < 8 && InsideGrid(e) && Gaseous(e) && g.Dyn[e] == 0)
                            {
                                e += step;
                                run++;
                            }
                            if (!InsideGrid(e) || !g.CanRise(e)) break;
                            for (int q = e; q != c; q -= step) g.Swap(q - step, q, stamp);
                            c += step;
                        }
                    }
                    else if (m * b > ForceField.TearAt)
                    {
                        int j = i + step;
                        if (!InsideGrid(j) || !(Open(j) || Open(i - GW))) continue;    // chỉ lớp lộ ra ngoài bị giật
                        if (rnd.Next() >= DMath.Min(.5, (m * b - ForceField.TearAt) / 300)) continue;
                        int h = g.Heat[i];
                        g.Set(i, 0);
                        _m.Spawn(x + .5, y + .5, mt, vx * b * (.5 + rnd.Next() * .5), vy * b * (.5 + rnd.Next() * .5) - 30 * rnd.Next(),
                            heat: h);
                    }
                }
        }
    }

    sealed class WindGrainSystem : ISystem
    {
        readonly MatterWorld _m;
        public WindGrainSystem(MatterWorld m) { _m = m; }

        public void Update(in Tick tick)
        {
            ForceField f = _m.Force;
            if (f.Active.Count == 0) return;
            GrainBuffer grains = _m.Grains;
            for (int n = 0; n < grains.Count; n++)
            {
                ref Grain p = ref grains.Items[n];
                int k = f.At(p.X, p.Y);
                if (k < 0) continue;
                double b = DMath.Or(_m.Table.Blow[p.Mat], .35);
                p.Vx += f.X[k] * tick.Dt * ForceField.OnGrain * b;
                p.Vy += f.Y[k] * tick.Dt * ForceField.OnGrain * b;
            }
        }
    }

    /// <summary>Gió đẩy thân: lấy trung bình ba điểm dọc thân; thổi lên thì có trần để không bắn vọt.</summary>
    sealed class WindBodySystem : ISystem
    {
        readonly MatterWorld _m;
        public WindBodySystem(MatterWorld m) { _m = m; }

        public void Update(in Tick tick)
        {
            ForceField f = _m.Force;
            if (f.Active.Count == 0) return;
            for (int n = 0; n < _m.Bodies.Count; n++)
            {
                Entity e = _m.Bodies[n];
                if (!_m.IsAlive(e)) continue;
                ref Body p = ref _m.Bodies.Get(e);
                double ax = 0, ay = 0;
                for (int q = 0; q < 3; q++)
                {
                    int k = f.At(p.X + p.W / 2, p.Y + (q == 0 ? 3 : q == 1 ? p.H / 2 : p.H - 2));
                    if (k >= 0)
                    {
                        ax += f.X[k] / 3.0;
                        ay += f.Y[k] / 3.0;
                    }
                }
                if (ax == 0 && ay == 0) continue;
                double km = _m.Ports.Body.WindFactor(e) * tick.Dt * ForceField.OnFighter;
                p.Vx = DMath.Clamp(p.Vx + ax * km, -260, 260);
                if (ay < 0) p.Vy = DMath.Min(p.Vy, DMath.Max(p.Vy + ay * km, ForceField.LiftCap)); else p.Vy += ay * km;
            }
        }
    }

    sealed class WindChunkSystem : ISystem
    {
        readonly MatterWorld _m;
        public WindChunkSystem(MatterWorld m) { _m = m; }

        public void Update(in Tick tick)
        {
            ForceField f = _m.Force;
            if (f.Active.Count == 0) return;
            ComponentPool<Chunk> pool = _m.Chunks.Pool;
            for (int n = 0; n < pool.Count; n++)
            {
                ref Chunk c = ref pool.Get(pool[n]);
                if (c.Dead || !c.HeldBy.IsNone) continue;
                int k = f.At(c.Cx, c.Cy);
                if (k < 0) continue;
                double g = tick.Dt * ForceField.OnRigid / (1 + c.Live / 28.0);
                c.Vx += f.X[k] * g;
                c.Vy += f.Y[k] * g;
            }
        }
    }

    sealed class WindDecaySystem : ISystem
    {
        readonly MatterWorld _m;
        public WindDecaySystem(MatterWorld m) { _m = m; }

        public void Update(in Tick tick)
        {
            ForceField f = _m.Force;
            for (int n = 0; n < f.Active.Count; n++)
            {
                int k = f.Active[n];
                f.X[k] = (float)(f.X[k] * ForceField.Keep);
                f.Y[k] = (float)(f.Y[k] * ForceField.Keep);
            }
        }
    }
}
