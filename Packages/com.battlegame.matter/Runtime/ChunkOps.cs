using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>Một ô vật chất đang rời khỏi lưới.</summary>
    public struct LooseCell
    {
        public int X, Y;
        public byte Mat, Heat;
    }

    /// <summary>
    /// Sổ đánh dấu ô dùng chung cho các phép loang: "ô i thuộc lượt này" khi Mark[i] == tem của lượt. Mỗi lượt xin tem mới nên
    /// không bao giờ phải xoá cả mảng.
    /// </summary>
    public sealed class CellMarks
    {
        public readonly int[] Mark = new int[N], Stack = new int[N];
        int _stamp = 1;
        public int Next() => ++_stamp;
    }

    /// <summary>Tạo, bớt ô, phá và cho đáp đất các khối rắn. Chuyển động mỗi khung nằm ở ChunkSystem.</summary>
    public sealed class ChunkOps
    {
        readonly MatterWorld _m;
        public readonly ComponentPool<Chunk> Pool;
        readonly Dictionary<int, Entity> _byId = new Dictionary<int, Entity>();
        internal int NextId = 1;
        readonly CellMarks _marks;
        readonly int[] _mark;
        readonly int[] _count;

        internal ChunkOps(MatterWorld m)
        {
            _m = m;
            _marks = m.Marks;
            _mark = m.Marks.Mark;
            Pool = m.World.Pool<Chunk>();
            _count = new int[m.Table.Count];
        }

        public ref Chunk Get(Entity e) => ref Pool.Get(e);
        /// <summary>Khối còn tồn tại và chưa vỡ/đáp.</summary>
        public bool Alive(Entity e) => Pool.Has(e) && !Pool.Get(e).Dead;
        public Entity ById(int id) => _byId.TryGetValue(id, out Entity e) ? e : Entity.None;

        /// <summary>Tách các ô ra khỏi lưới thành một khối rắn.</summary>
        public Entity Make(List<int> cells, double vx = 0, double vy = 0, Entity heldBy = default, Entity owner = default)
        {
            CellGrid g = _m.Cells;
            int n = cells.Count;
            var c = new Chunk
            {
                Id = (ushort)NextId,
                N = n,
                Live = n,
                Xs = new short[n],
                Ys = new short[n],
                Mats = new byte[n],
                Heats = new byte[n],
                SegTop = new short[n],
                Vx = vx,
                Vy = vy,
                HeldBy = heldBy,
                Owner = owner,
                Faces = new int[n],
                NeedFaces = true,
                X0 = 1000000000,
                X1 = -1,
                Y0 = 1000000000,
                Y1 = -1
            };
            NextId = NextId >= 65000 ? 1 : NextId + 1;
            for (int k = 0; k < n; k++)
            {
                int i = cells[k], x = i % GW, y = i / GW;
                c.Xs[k] = (short)x;
                c.Ys[k] = (short)y;
                c.Mats[k] = g.Mat[i];
                c.Heats[k] = g.Heat[i];
                if (g.Heat[i] > c.Hot) c.Hot = g.Heat[i];
                g.Mat[i] = 0;
                g.Heat[i] = 0;
                g.Fatigue[i] = 0;
                g.Dyn[i] = c.Id;
                g.Wake(i);
                if (x < c.X0) c.X0 = x;
                if (x > c.X1) c.X1 = x;
                if (y < c.Y0) c.Y0 = y;
                if (y > c.Y1) c.Y1 = y;
            }
            Entity e = _m.World.Create();
            Pool.Add(e, c);
            _byId[c.Id] = e;
            _m.Ports.Chunk.Created(e);
            return e;
        }

        /// <summary>Dựng khối từ các ô KHÔNG nằm trong lưới (một nửa của khối vừa bị bẻ đôi, đốt xương boss vừa đúc).</summary>
        public Entity MakeFrom(List<LooseCell> cells, double vx, double vy, Entity owner, Entity heldBy = default)
        {
            int n = cells.Count;
            var c = new Chunk
            {
                Id = (ushort)NextId,
                N = n,
                Live = n,
                Xs = new short[n],
                Ys = new short[n],
                Mats = new byte[n],
                Heats = new byte[n],
                SegTop = new short[n],
                Vx = vx,
                Vy = vy,
                HeldBy = heldBy,
                Owner = owner,
                Faces = new int[n],
                NeedFaces = true,
                X0 = 1000000000,
                X1 = -1,
                Y0 = 1000000000,
                Y1 = -1
            };
            NextId = NextId >= 65000 ? 1 : NextId + 1;
            for (int k = 0; k < n; k++)
            {
                LooseCell q = cells[k];
                c.Xs[k] = (short)q.X;
                c.Ys[k] = (short)q.Y;
                c.Mats[k] = q.Mat;
                c.Heats[k] = q.Heat;
                if (q.Heat > c.Hot) c.Hot = q.Heat;
                if (Inside(q.X, q.Y))
                {
                    int i = q.Y * GW + q.X;
                    _m.Cells.Dyn[i] = c.Id;
                    _m.Cells.Wake(i);
                }
                if (q.X < c.X0) c.X0 = q.X;
                if (q.X > c.X1) c.X1 = q.X;
                if (q.Y < c.Y0) c.Y0 = q.Y;
                if (q.Y > c.Y1) c.Y1 = q.Y;
            }
            Entity e = _m.World.Create();
            Pool.Add(e, c);
            _byId[c.Id] = e;
            _m.Ports.Chunk.Created(e);
            return e;
        }

        /// <summary>Giải thể khối mà KHÔNG báo các tay đang giữ: dùng khi bên gọi tự bàn giao các ô và tay giữ sang khối mới.</summary>
        public void Dissolve(Entity e)
        {
            ref Chunk c = ref Pool.Get(e);
            ClearCover(ref c);
            c.Dead = true;
            c.HeldBy = Entity.None;
            _byId.Remove(c.Id);
        }

        public void RemoveCell(ref Chunk c, int k)
        {
            int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy;
            if (Inside(x, y))
            {
                int i = y * GW + x;
                if (_m.Cells.Dyn[i] == c.Id) _m.Cells.Dyn[i] = 0;
            }
            c.Mats[k] = 0;
            c.Live--;
            c.NeedFaces = true;
        }

        /// <summary>Khối biến mất tại chỗ (các ô còn lại mất theo: bên gọi phải tự phóng chúng thành hạt nếu muốn giữ vật chất).</summary>
        public void Kill(Entity e)
        {
            ref Chunk c = ref Pool.Get(e);
            for (int k = 0; k < c.N; k++)
                if (c.Mats[k] != 0) RemoveCell(ref c, k);
            _m.Ports.Chunk.Removed(e);
            c.Dead = true;
            _byId.Remove(c.Id);
        }

        /// <summary>
        /// Nắn khối thành hình mới: các ô còn lại dời tới <paramref name="to"/> theo đúng thứ tự. Bên gọi đã chắc các ô đích trống
        /// hoặc chỉ có chất lỏng/khí, và tự phóng phần vật chất thừa thành hạt.
        /// </summary>
        public void Reshape(Entity e, List<int> to)
        {
            ref Chunk c = ref Pool.Get(e);
            CellGrid g = _m.Cells;
            int m = to.Count, q = 0;
            var mats = new byte[m];
            var heats = new byte[m];
            ClearCover(ref c);
            for (int k = 0; k < c.N && q < m; k++)
                if (c.Mats[k] != 0)
                {
                    mats[q] = c.Mats[k];
                    heats[q++] = c.Heats[k];
                }
            c.N = c.Live = m;
            c.Ox = c.Oy = 0;
            c.Vx = c.Vy = 0;
            c.Xs = new short[m];
            c.Ys = new short[m];
            c.Mats = mats;
            c.Heats = heats;
            c.SegTop = new short[m];
            c.X0 = c.Y0 = 1000000000;
            c.X1 = c.Y1 = -1;
            c.NeedFaces = true;
            int faces = 0;
            var old = new int[m];
            for (int f = 0; f < c.FaceCount && faces < m; f++)
                if (c.Faces[f] < m) old[faces++] = c.Faces[f];
            c.Faces = old;
            c.FaceCount = faces;
            for (int k = 0; k < m; k++)
            {
                int i = to[k], x = i % GW, y = i / GW;
                c.Xs[k] = (short)x;
                c.Ys[k] = (short)y;
                if (g.Mat[i] != 0)
                {
                    if (_m.Table.Kind[g.Mat[i]] == 4)
                        _m.Spawn(x + .5, y - .5, g.Mat[i], (_m.Random.Next() - .5) * 40, -30, heat: g.Heat[i]);
                    g.Set(i, 0);
                }
                g.Dyn[i] = c.Id;
                g.Wake(i);
                if (x < c.X0) c.X0 = x;
                if (x > c.X1) c.X1 = x;
                if (y < c.Y0) c.Y0 = y;
                if (y > c.Y1) c.Y1 = y;
            }
        }

        internal void ClearCover(ref Chunk c)
        {
            ushort[] dyn = _m.Cells.Dyn;
            for (int k = 0; k < c.N; k++)
                if (c.Mats[k] != 0)
                {
                    int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy;
                    if (Inside(x, y) && dyn[y * GW + x] == c.Id) dyn[y * GW + x] = 0;
                }
        }

        /// <summary>Tìm các ô mặt đáy và đỉnh của cột ngay trên mỗi ô đó.</summary>
        internal void ComputeFaces(ref Chunk c)
        {
            int stamp = _marks.Next(), n = 0;
            for (int k = 0; k < c.N; k++)
                if (c.Mats[k] != 0) _mark[c.Ys[k] * GW + c.Xs[k]] = stamp;
            for (int k = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                int x = c.Xs[k], y = c.Ys[k];
                if (y + 1 < GH && _mark[(y + 1) * GW + x] == stamp) continue;
                int top = y;
                while (top > 0 && _mark[(top - 1) * GW + x] == stamp) top--;
                c.SegTop[k] = (short)top;
                c.Faces[n++] = k;
            }
            c.FaceCount = n;
            c.NeedFaces = false;
        }

        /// <summary>Đáp xuống: trả các ô về lưới, nứt và bắn mảnh theo tốc độ va. Khối lượng chỉ chuyển chỗ, không tự sinh ra.</summary>
        internal void Land(Entity e)
        {
            CellGrid g = _m.Cells;
            MaterialTable t = _m.Table;
            SimRandom rnd = _m.Random;
            byte[] grid = g.Mat;
            ref Chunk c = ref Pool.Get(e);
            double v = DMath.Hypot(c.Vx, c.Vy);
            c.Dead = true;
            _m.Ports.Chunk.Removed(e);
            _byId.Remove(c.Id);
            ClearCover(ref c);
            int stamp = _marks.Next();
            Array.Clear(_count, 0, _count.Length);
            for (int k = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy;
                if (x < 4 || x >= GW - 4 || y < 0 || y >= GH) continue;
                int i = y * GW + x;
                byte m = grid[i];
                if ((m == 0 || m == Mat.Vine || t.Kind[m] >= 4) && g.Dyn[i] == 0 && !BodyAt(x, y))
                {
                    grid[i] = c.Mats[k];
                    g.Life[i] = 0;
                    g.Heat[i] = c.Heats[k];
                    g.Fatigue[i] = 0;
                    g.Stress[i] = 0;
                    _mark[i] = stamp;
                    g.Wake(i);
                    _count[c.Mats[k]]++;
                }
                else
                    _m.Spawn(x + .5, Math.Max(1, y - 1), t.Kind[c.Mats[k]] == 3 ? c.Mats[k] : Mat.Gravel,
                        (rnd.Next() - .5) * 60 + c.Vx * .2, -40 - rnd.Next() * 60, heat: c.Heats[k]);
            }
            int main = Mat.Stone;
            for (int m = 0; m < _count.Length; m++)
                if (_count[m] > _count[main]) main = m;
            if (v > 100)                                                // đáp mạnh: nghiền mặt tiếp xúc, nứt theo đường
            {
                double p = DMath.Min(.85, (v - 100) / 320) * (t.Brittle[main] != 0 ? t.Brittle[main] : 1);
                int w = c.X1 - c.X0 + 1, y0 = c.Top, y1 = c.Bottom;
                if (v > 150)
                    for (int f = 0; f < c.FaceCount; f++)
                    {
                        int k = c.Faces[f];
                        if (c.Mats[k] != 0) Crack(c.Xs[k] + c.Ox, c.Ys[k] + c.Oy, stamp);
                    }
                int cracks = DMath.Round(p * DMath.Max(1, w / 14.0));
                for (int q = 0; q < cracks; q++)
                {
                    int xx = c.Left + 2 + DMath.Floor(rnd.Next() * Math.Max(1, w - 4));
                    for (int y = y0; y <= y1; y++)
                    {
                        xx += DMath.Floor(rnd.Next() * 3) - 1;
                        Crack(xx, y, stamp);
                        Crack(xx + 1, y, stamp);
                    }
                }
                for (int k = 0; k < c.N; k++)
                    if (c.Mats[k] != 0 && rnd.Next() < p * .12) Crack(c.Xs[k] + c.Ox, c.Ys[k] + c.Oy, stamp);
                int chips = (int)DMath.Min(90, (int)(c.Live * p * .08));
                for (int q = 0; q < chips; q++)
                {
                    int k = DMath.Floor(rnd.Next() * c.N);
                    if (c.Mats[k] == 0) continue;
                    int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy;
                    if (x < 4 || x >= GW - 4 || y < 0 || y >= GH) continue;
                    int i = y * GW + x;
                    if (_mark[i] != stamp || !(g.IsStatic(i) || grid[i] == Mat.Gravel) || t.NoCrumble[grid[i]]) continue;
                    g.Set(i, 0);
                    _mark[i] = 0;
                    _m.Spawn(x + .5, DMath.Max(1, y - .5), Mat.Gravel, (rnd.Next() - .5) * v * .7 + c.Vx * .25, -rnd.Next() * v * .5);
                }
            }
            _m.Fx.Shake(DMath.Min(12, v / 25 * DMath.Min(1.5, Math.Sqrt(c.Live / 200.0))));
            g.Dirty = true;
        }

        void Crack(int x, int y, int stamp)
        {
            if (x < 4 || x >= GW - 4 || y < 0 || y >= GH) return;
            int i = y * GW + x;
            if (_mark[i] == stamp && _m.Cells.IsStatic(i) && !_m.Table.NoCrumble[_m.Cells.Mat[i]]) _m.Cells.Set(i, Mat.Gravel);
        }

        bool BodyAt(int x, int y)
        {
            for (int n = 0; n < _m.Bodies.Count; n++)
            {
                Entity b = _m.Bodies[n];
                if (_m.IsAlive(b) && _m.Bodies.Get(b).Contains(x, y)) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- dọn
        readonly List<Entity> _dead = new List<Entity>();

        internal void Sweep()
        {
            for (int n = 0; n < Pool.Count; n++)
                if (Pool.Get(Pool[n]).Dead) _dead.Add(Pool[n]);
            for (int k = 0; k < _dead.Count; k++) _m.World.Destroy(_dead[k]);
            _dead.Clear();
        }

        internal void DestroyAll()
        {
            for (int n = 0; n < Pool.Count; n++) _dead.Add(Pool[n]);
            for (int k = 0; k < _dead.Count; k++) _m.World.Destroy(_dead[k]);
            _dead.Clear();
            _byId.Clear();
        }

        internal void Reindex()
        {
            _byId.Clear();
            for (int n = 0; n < Pool.Count; n++)
            {
                ref Chunk c = ref Pool.Get(Pool[n]);
                if (!c.Dead) _byId[c.Id] = Pool[n];
            }
        }
    }
}
