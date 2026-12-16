using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>
    /// Chuyển động khối rắn. Khối chỉ rơi thẳng thì đi đường nhanh (chở người, gạt chất lỏng); khối bị cầm hoặc bị ném thì
    /// đi từng ô theo hai trục, đập trúng ai thì gây sát thương, đập tường thì đục và đáp.
    /// </summary>
    sealed class ChunkSystem : ISystem
    {
        enum By { None, Solid, Chunk, Holder, Fighter }

        readonly MatterWorld _m;
        readonly ChunkOps _ops;
        readonly CellGrid _g;
        readonly ComponentPool<Chunk> _pool;
        readonly ComponentPool<Body> _bodies;
        readonly MaterialTable _t;
        readonly SimRandom _rnd;
        readonly List<int> _loose = new List<int>(), _carried = new List<int>();
        readonly List<Entity> _hit = new List<Entity>(), _riders = new List<Entity>();
        readonly Func<Entity, Entity, int> _lowestFirst;

        public ChunkSystem(MatterWorld m)
        {
            _m = m;
            _ops = m.Chunks;
            _g = m.Cells;
            _pool = m.Chunks.Pool;
            _bodies = m.Bodies;
            _t = m.Table;
            _rnd = m.Random;
            _lowestFirst = (a, b) => _pool.Get(b).Bottom - _pool.Get(a).Bottom;
        }

        public void Update(in Tick tick)
        {
            _pool.StableSort(_lowestFirst);                             // khối dưới đi trước để chừa chỗ cho khối trên
            if (_m.Switches.Gravity)
                for (int n = 0; n < _pool.Count; n++)
                {
                    Entity e = _pool[n];
                    if (!_pool.Get(e).Dead) Step(e, tick.Dt);
                }
            _ops.Sweep();
        }

        void Step(Entity e, double dt)
        {
            ref Chunk c = ref _pool.Get(e);
            if (!c.HeldBy.IsNone || Math.Abs(c.Vx) > 1 || c.Vy < 0) Fly(e, ref c, dt); else Fall(e, ref c, dt);
        }

        // ================================================================ rơi thẳng
        void Fall(Entity e, ref Chunk c, double dt)
        {
            byte[] grid = _g.Mat;
            ushort[] dyn = _g.Dyn;
            c.Vy = DMath.Min(c.Vy + _m.Rules.Gravity * dt, 320);
            c.AccY += c.Vy * dt;
            int steps = DMath.Floor(c.AccY);
            c.AccY -= steps;
            while (steps-- > 0 && !c.Dead)
            {
                if (c.NeedFaces) _ops.ComputeFaces(ref c);
                if (c.Live <= 0)
                {
                    _ops.Kill(e);
                    return;
                }
                bool blocked = false;
                int restOn = 0;
                _carried.Clear();
                for (int f = 0; f < c.FaceCount; f++)
                {
                    int k = c.Faces[f];
                    int x = c.Xs[k] + c.Ox;
                    int ny = c.Ys[k] + c.Oy + 1;
                    if (ny >= GH)
                    {
                        blocked = true;
                        break;
                    }
                    int j = ny * GW + x;
                    byte m = grid[j];
                    if (m != 0 && _t.Blocks[m])
                    {
                        // hạt rời kẹt trong hốc của chính khối này: nó tựa lên khối, đi theo khối, không đỡ được khối
                        if (_t.Kind[m] == 3)
                        {
                            int q = j;
                            while (q < N && _t.Kind[grid[q]] == 3) q += GW;
                            if (q < N && dyn[q] == c.Id)
                            {
                                _carried.Add(j);
                                continue;
                            }
                        }
                        blocked = true;
                        break;
                    }
                    if (dyn[j] != 0 && dyn[j] != c.Id) restOn = dyn[j];
                }
                if (blocked)
                {
                    _ops.Land(e);
                    return;
                }
                for (int n = 0; n < _carried.Count; n++)
                {
                    int q = _carried[n];
                    while (q < N && _t.Kind[grid[q]] == 3)
                    {
                        byte m = grid[q];
                        _g.Set(q, 0);
                        _m.Spawn(q % GW + .5, q / GW + .5, m, (_rnd.Next() - .5) * 30, c.Vy);
                        q += GW;
                    }
                }
                if (restOn != 0)
                {
                    Entity o = _ops.ById(restOn);
                    c.Vy = o.IsNone ? 0 : DMath.Min(c.Vy, _pool.Get(o).Vy);
                    c.AccY = 0;
                    return;
                }
                if (PressBodies(e, ref c))
                {
                    _ops.Land(e);
                    return;
                }
                if (c.NeedFaces) continue;
                _riders.Clear();                                        // ai đứng trên khối thì đi xuống cùng khối
                for (int n = 0; n < _bodies.Count; n++)
                {
                    Entity p = _bodies[n];
                    ref Body b = ref _bodies.Get(p);
                    if (!_m.IsAlive(p) || b.Vy < 0) continue;
                    int fy = DMath.Floor(b.Y + b.H - .001) + 1;
                    if (fy >= GH) continue;
                    for (int x = b.X0; x <= b.X1; x++)
                        if (x >= 0 && x < GW && fy >= 0 && dyn[fy * GW + x] == c.Id)
                        {
                            _riders.Add(p);
                            break;
                        }
                }
                MoveDown(ref c);
                for (int n = 0; n < _riders.Count; n++)
                {
                    ref Body b = ref _bodies.Get(_riders[n]);
                    if (!_m.Blocked(b, b.X, b.Y + 1, c.Id))
                    {
                        b.Y += 1;
                        b.Ground = true;
                        if (b.Vy < 0) b.Vy = 0;
                    }
                }
            }
        }

        /// <summary>Khối đè lên thân: đánh, đẩy xuống, hoặc kẹp sát đất. Trả về true nếu khối bị thân chặn lại.</summary>
        bool PressBodies(Entity e, ref Chunk c)
        {
            bool stop = false;
            for (int n = 0; n < _bodies.Count; n++)
            {
                Entity p = _bodies[n];
                if (!_m.IsAlive(p) || !Touches(ref c, _bodies.Get(p))) continue;
                ref Body b = ref _bodies.Get(p);
                if (c.Vy > 60 && c.Hit.Add(p))
                    _m.Ports.Body.Hit(p, new Blow(DMath.Min(_m.Rules.ChunkDamageMax, 3 + c.Live / 50.0), kx: 0, ky: c.Vy, stun: .3));
                if (!_m.Blocked(b, b.X, b.Y + 1, c.Id))
                {
                    b.Y += 1;
                    if (b.Vy < c.Vy) b.Vy = c.Vy;
                    continue;
                }
                if (c.Crush.Add(p))
                {
                    _m.Ports.Body.Chip(p, _m.Rules.CrushDamage, Element.Neutral);
                    _m.Fx.Shake(8);
                    _m.Fx.Spark(b.Cx, b.Y, 10, 0xffffff);
                }
                if (c.Vy > 120)
                {
                    ShatterAround(ref c, b);
                    _ops.ComputeFaces(ref c);
                    continue;
                }
                int dir = b.Cx < (c.X0 + c.X1) / 2.0 + c.Ox ? -1 : 1;
                bool moved = false;
                for (int d = 1; d <= 14 && !moved; d++) for (int s = 0; s < 2; s++)
                    {
                        double nx = b.X + (s == 0 ? dir : -dir) * d;
                        if (!_m.Blocked(b, nx, b.Y) && !Overlaps(ref c, nx, b.Y, b.W, b.H, 1, 0))
                        {
                            b.X = nx;
                            moved = true;
                            break;
                        }
                    }
                if (!moved) stop = true;
            }
            return stop;
        }

        bool Touches(ref Chunk c, in Body b)
        {
            int x0 = b.X0, x1 = b.X1, y0 = b.Y0, y1 = b.Y1;
            if (x1 < c.Left || x0 > c.Right || y1 < c.Top + 1 || y0 > c.Bottom + 1) return false;
            for (int f = 0; f < c.FaceCount; f++)
            {
                int k = c.Faces[f];
                if (c.Mats[k] == 0) continue;
                int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy + 1;
                if (x >= x0 && x <= x1 && y >= y0 && y <= y1) return true;
            }
            return false;
        }

        static bool Overlaps(ref Chunk c, double rx, double ry, double w, double h, int dy, int dx)
        {
            int x0 = DMath.Floor(rx);
            int x1 = DMath.Floor(rx + w - .001);
            int y0 = DMath.Floor(ry);
            int y1 = DMath.Floor(ry + h - .001);
            if (x1 < c.Left + dx || x0 > c.Right + dx || y1 < c.Top + dy || y0 > c.Bottom + dy) return false;
            for (int k = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                int x = c.Xs[k] + c.Ox + dx, y = c.Ys[k] + c.Oy + dy;
                if (x >= x0 && x <= x1 && y >= y0 && y <= y1) return true;
            }
            return false;
        }

        void MoveDown(ref Chunk c)
        {
            byte[] grid = _g.Mat;
            ushort[] dyn = _g.Dyn;
            for (int f = 0; f < c.FaceCount; f++)                       // gạt chất lỏng và khí lên khoảng trống khối để lại phía trên
            {
                int k = c.Faces[f];
                int x = c.Xs[k] + c.Ox;
                int j = (c.Ys[k] + c.Oy + 1) * GW + x;
                byte m = grid[j];
                if (m == 0) continue;
                int ti = (c.SegTop[k] + c.Oy) * GW + x;
                if (m != Mat.Fire && m != Mat.Vine && ti >= 0 && grid[ti] == 0)
                {
                    grid[ti] = m;
                    _g.Life[ti] = _g.Life[j];
                    _g.Heat[ti] = _g.Heat[j];
                    _g.Wake(ti);
                }
                grid[j] = 0;
                _g.Life[j] = 0;
                _g.Heat[j] = 0;
                _g.Wake(j);
            }
            _ops.ClearCover(ref c);
            c.Oy++;
            for (int k = 0; k < c.N; k++)
                if (c.Mats[k] != 0)
                {
                    int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy;
                    if (Inside(x, y)) dyn[y * GW + x] = c.Id;
                }
            for (int f = 0; f < c.FaceCount; f++)
            {
                int k = c.Faces[f];
                _g.Wake(c.Xs[k] + c.Ox, c.SegTop[k] + c.Oy - 2);
                _g.Wake(c.Xs[k] + c.Ox, c.Ys[k] + c.Oy + 1);
            }
        }

        /// <summary>Đè mạnh: phần khối quanh thân vỡ thành sỏi.</summary>
        void ShatterAround(ref Chunk c, in Body b)
        {
            int xa = DMath.Floor(b.X) - 2;
            int xb = DMath.Floor(b.X + b.W) + 2;
            for (int k = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy;
                if (x < xa || x > xb) continue;
                _ops.RemoveCell(ref c, k);
                _m.Spawn(x + .5, y - .5, Mat.Gravel, (_rnd.Next() - .5) * 90, -_rnd.Next() * 60);
            }
        }

        // ================================================================ bay tự do / trong tay
        void Fly(Entity e, ref Chunk c, double dt)
        {
            bool held = !c.HeldBy.IsNone;
            if (!held)
            {
                c.Vy = DMath.Min(c.Vy + _m.Rules.Gravity * dt, 380);
                c.Vx *= .994;
            }
            c.AccX += c.Vx * dt;
            c.AccY += c.Vy * dt;
            int sx = (int)c.AccX, sy = (int)c.AccY;
            c.AccX -= sx;
            c.AccY -= sy;
            int max = held ? 14 : 18;
            sx = DMath.Clamp(sx, -max, max);
            sy = DMath.Clamp(sy, -max, max);
            int nx = Math.Abs(sx);
            int ny = Math.Abs(sy);
            int dx = Math.Sign(sx);
            int dy = Math.Sign(sy);
            while ((nx > 0 || ny > 0) && !c.Dead)
            {
                if (nx >= ny && nx > 0)
                {
                    nx--;
                    By by = TryStep(e, ref c, dx, 0);
                    if (by == By.None) continue;
                    if (!c.HeldBy.IsNone)
                    {
                        c.Vx = 0;
                        c.AccX = 0;
                        nx = 0;
                    }
                    else if (Math.Abs(c.Vx) > 130 && (by == By.Solid || by == By.Fighter))
                    {
                        double cx = c.Cx, cy = c.Cy;
                        if (by == By.Solid)
                            _m.Carve(DMath.Round(cx + dx * DMath.Max(3, (c.X1 - c.X0) / 2.0)), DMath.Round(cy), 5, 2.4, 1, 110);
                        _ops.Land(e);
                        return;
                    }
                    else
                    {
                        c.Vx *= -.18;
                        c.AccX = 0;
                        nx = 0;
                    }
                }
                else if (ny > 0)
                {
                    ny--;
                    By by = TryStep(e, ref c, 0, dy);
                    if (by == By.None) continue;
                    if (!c.HeldBy.IsNone || dy < 0)
                    {
                        c.Vy = 0;
                        c.AccY = 0;
                        ny = 0;
                    }
                    else
                    {
                        _ops.Land(e);
                        return;
                    }
                }
            }
        }

        /// <summary>Dịch khối một ô. Trả về thứ chặn nó; None = đã dịch.</summary>
        By TryStep(Entity e, ref Chunk c, int dx, int dy)
        {
            byte[] grid = _g.Mat;
            ushort[] dyn = _g.Dyn;
            double speed = DMath.Hypot(c.Vx, c.Vy);
            bool ploughs = !c.HeldBy.IsNone || speed > 70;
            _loose.Clear();
            for (int k = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                int nx = c.Xs[k] + c.Ox + dx, ny = c.Ys[k] + c.Oy + dy;
                if (nx < 4 || nx >= GW - 4 || ny < 1 || ny >= GH - 1) return By.Solid;
                int j = ny * GW + nx;
                byte m = grid[j];
                if (dyn[j] != 0 && dyn[j] != c.Id) return By.Chunk;
                if (m != 0 && _t.Blocks[m])
                {
                    if (_t.Kind[m] == 3 && ploughs)
                    {
                        _loose.Add(j);
                        continue;
                    }
                    return By.Solid;
                }
            }
            _hit.Clear();
            for (int n = 0; n < _bodies.Count; n++)
            {
                Entity p = _bodies[n];
                ref Body b = ref _bodies.Get(p);
                if (!_m.IsAlive(p) || !Overlaps(ref c, b.X, b.Y, b.W, b.H, dy, dx)) continue;
                if (_m.Ports.Chunk.IsHolder(e, p)) return By.Holder;
                _hit.Add(p);
            }
            for (int n = 0; n < _hit.Count; n++)
                if (PushBody(ref c, _hit[n], dx, dy, speed)) return By.Fighter;

            for (int k = 0; k < c.N; k++)
                if (c.Mats[k] != 0)
                {
                    int i = (c.Ys[k] + c.Oy) * GW + c.Xs[k] + c.Ox;
                    if (dyn[i] == c.Id) dyn[i] = 0;
                }
            for (int n = 0; n < _loose.Count; n++)                      // hất sỏi/bùn trên đường đi thành hạt bay
            {
                int j = _loose[n];
                byte mj = grid[j];
                if (_t.Kind[mj] != 3) continue;
                int h = _g.Heat[j];
                _g.Set(j, 0);
                _m.Spawn(j % GW + .5, j / GW + .5, mj, c.Vx * .5 + (_rnd.Next() - .5) * 70, c.Vy * .5 - 40 - _rnd.Next() * 40, c.Owner,
                    heat: h);
            }
            c.Ox += dx;
            c.Oy += dy;
            for (int k = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy, i = y * GW + x;
                byte gm = grid[i];
                if (gm != 0)
                {
                    int h = _g.Heat[i];
                    grid[i] = 0;
                    _g.Life[i] = 0;
                    _g.Heat[i] = 0;
                    if (_t.Kind[gm] == 4)
                        _m.Spawn(x + .5, y + .5, gm, c.Vx * .4 + (_rnd.Next() - .5) * 60, -40 - _rnd.Next() * 50, heat: h);
                    _g.Wake(i);
                }
                dyn[i] = c.Id;
            }
            _g.Wake(c.Left - 1, c.Top - 1);
            _g.Wake(c.Right + 1, c.Bottom + 1);
            _g.Wake(c.Left - 1, c.Bottom + 1);
            _g.Wake(c.Right + 1, c.Top - 1);
            return By.None;
        }

        /// <summary>Khối bay đập vào thân: đánh một lần, rồi đẩy thân đi cùng. Trả về true nếu thân kẹt và chặn khối.</summary>
        bool PushBody(ref Chunk c, Entity p, int dx, int dy, double speed)
        {
            ref Body b = ref _bodies.Get(p);
            IBodyPort port = _m.Ports.Body;
            bool hostile = c.Owner.IsNone || port.IsHostile(c.Owner, p);
            if (hostile && speed > 65 && c.Hit.Add(p))
            {
                bool hot = c.Hot > 140;
                bool landed = port.Hit(p, new Blow(DMath.Clamp(3 + c.Live / 26.0 + speed / 55, 5, 24), hot ? Element.Fire : Element.Earth,
                    c.Vx * .82 + dx * 60, DMath.Min(-55, c.Vy * .45 - 45), .34));
                if (landed && hot) port.Ignite(p, 2);
                if (landed) _m.Fx.HitStop(speed > 180 ? 3 : 2);
                _m.Fx.Shake(DMath.Min(10, 4 + speed / 45));
            }
            if (!_m.Blocked(b, b.X + dx, b.Y + dy, c.Id))
            {
                b.X += dx;
                b.Y += dy;
                return false;
            }
            int aside = b.Cx < c.Cx ? -2 : 2;
            if (dy > 0 && !_m.Blocked(b, b.X + aside, b.Y, c.Id))
            {
                b.X += aside;
                return false;
            }
            if (hostile && speed > 85 && c.Crush.Add(p))
            {
                port.Chip(p, _m.Rules.CrushDamage, Element.Earth);
                _m.Fx.HitStop(3);
                _m.Fx.Shake(8);
                _m.Fx.Spark(b.Cx, b.Cy, 12, 0xffd9a0);
            }
            return true;
        }
    }
}
