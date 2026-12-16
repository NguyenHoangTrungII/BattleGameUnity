using System;
using Battle.Ecs;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>Ghi các ô mà thân đang chiếm vào lưới, để hạt, chất lỏng và khí không chảy vào người.</summary>
    public sealed class OccupancySystem : ISystem
    {
        readonly MatterWorld _m;
        public OccupancySystem(MatterWorld m) { _m = m; }

        public void Update(in Tick tick)
        {
            CellGrid g = _m.Cells;
            for (int k = 0; k < g.Occupied.Count; k++) g.Pocc[g.Occupied[k]] = 0;
            g.Occupied.Clear();
            for (int n = 0; n < _m.Bodies.Count; n++)
            {
                Entity e = _m.Bodies[n];
                ref Body b = ref _m.Bodies.Get(e);
                if (!_m.IsAlive(e))
                {
                    if (b.Propping)
                    {
                        b.Propping = false;
                        g.Dirty = true;
                    }
                    continue;
                }
                // bước ra khỏi dưới khối đang đỡ
                if (b.Propping && (DMath.Floor(b.X) != b.PropX || DMath.Floor(b.Y) != b.PropY)) g.Dirty = true;
                int x0 = b.X0, x1 = b.X1, y0 = b.Y0, y1 = b.Y1;
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                        if (Inside(x, y))
                        {
                            int i = y * GW + x;
                            g.Pocc[i] = 1;
                            g.Occupied.Add(i);
                        }
                g.Wake(x0, y0 - 1);
                g.Wake(x1, y0 - 1);
                g.Wake(x0, y1);
                g.Wake(x1, y1);
            }
        }
    }

    /// <summary>Hạt đang bay: rơi, hoặc theo bàn tay đang lái; trúng địch thì gây hậu quả; chạm vật cứng thì lắng thành ô.</summary>
    sealed class GrainSystem : ISystem
    {
        readonly MatterWorld _m;
        public GrainSystem(MatterWorld m) { _m = m; }

        public void Update(in Tick tick)
        {
            GrainBuffer grains = _m.Grains;
            IGrainPort port = _m.Ports.Grain;
            double dt = tick.Dt;
            for (int n = 0; n < grains.Count; n++)                      // Count tăng trong lúc duyệt: hạt mới sinh cũng được đi ngay
            {
                ref Grain p = ref grains.Items[n];
                if (p.HitCooldown > 0) p.HitCooldown--;
                if (!p.SteeredBy.IsNone)
                {
                    if (!port.SteerTarget(ref p, out double tx, out double ty)) p.SteeredBy = Entity.None;
                    else
                    {
                        double dx = tx - p.X;
                        double dy = ty - p.Y;
                        double k = DMath.Min(1, dt * 16);
                        p.Vx += (dx * 13 - p.Vx) * k;
                        p.Vy += (dy * 13 - p.Vy) * k;
                        if (p.SteerLife >= 0 && --p.SteerLife <= 0)
                        {
                            p.Dead = true;
                            continue;
                        }
                    }
                }
                if (_m.Switches.Gravity && p.SteeredBy.IsNone) p.Vy += _m.Rules.GrainGravity * dt;
                Move(ref p, dt);
                if (!p.Dead) port.Moved(ref p);
            }
            grains.Sweep();
        }

        void Move(ref Grain p, double dt)
        {
            CellGrid g = _m.Cells;
            MaterialTable t = _m.Table;
            IBodyPort body = _m.Ports.Body;
            int steps = Math.Max(1, DMath.Ceil(DMath.Max(Math.Abs(p.Vx), Math.Abs(p.Vy)) * dt));
            double sx = p.Vx * dt / steps, sy = p.Vy * dt / steps;
            for (int s = 0; s < steps; s++)
            {
                double nx = p.X + sx, ny = p.Y + sy;
                int ix = DMath.Floor(nx), iy = DMath.Floor(ny);
                if (ix < 0 || ix >= GW || iy >= GH)
                {
                    p.Dead = true;
                    return;
                }
                if (iy >= 0)
                {
                    if (!p.Owner.IsNone && body.CombatOn && p.HitCooldown == 0 && DMath.Hypot(p.Vx, p.Vy) > (p.SteeredBy.IsNone ? 50 : 32))
                    {
                        for (int n = 0; n < _m.Bodies.Count; n++)
                        {
                            Entity f = _m.Bodies[n];
                            if (!body.IsHostile(p.Owner, f) || !_m.Bodies.Get(f).Contains(ix, iy)) continue;
                            body.GrainHit(p, f);
                            if (!p.SteeredBy.IsNone)
                            {
                                p.HitCooldown = 10;
                                p.Vx *= .35;
                                p.Vy *= .35;
                                return;
                            }                                           // dải đang cầm quất tiếp
                            _m.Stats.GrainsSpent[p.Mat]++;
                            p.Dead = true;
                            return;                                     // hạt ném thì tan khi trúng
                        }
                    }
                    int j = iy * GW + ix;
                    byte gm = g.Mat[j];
                    if (!p.SteeredBy.IsNone)
                    {
                        _m.Ports.Grain.SteerThrough(p, j, gm);
                        if (t.Blocks[gm] || g.Dyn[j] != 0)              // trượt qua gờ thay vì dính lại
                        {
                            int u = Math.Max(0, DMath.Floor(p.Y) - 1) * GW + DMath.Floor(p.X);
                            if (!t.Blocks[g.Mat[u]] && g.Dyn[u] == 0)
                            {
                                p.Vy = -120;
                                p.Vx *= .6;
                            }
                            else
                            {
                                p.Vx *= -.3;
                                p.Vy *= -.3;
                            }
                            return;
                        }
                        p.X = nx;
                        p.Y = ny;
                        continue;
                    }
                    // tia cắt đi xuyên chất mềm
                    if (p.Lance != 0 && gm != 0 && gm != Mat.Bed && t.Hard[gm] > 0 && t.Hard[gm] <= 1.5 && g.Dyn[j] == 0)
                    {
                        g.Set(j, 0);
                        p.Lance--;
                        _m.Fx.Spark(ix, iy, 1, 0xa9d6ff, chance: .4);
                        if (p.Lance > 0)
                        {
                            p.X = nx;
                            p.Y = ny;
                            continue;
                        }
                    }
                    bool solid = (gm != 0 && t.Kind[gm] != 5) || g.Dyn[j] != 0;
                    bool inBody = g.Pocc[j] != 0 && !(!p.Owner.IsNone && _m.Bodies.Has(p.Owner) && _m.Bodies.Get(p.Owner).Contains(ix, iy));
                    if (solid || inBody)
                    {
                        _m.Settle(p);
                        p.Dead = true;
                        return;
                    }
                }
                p.X = nx;
                p.Y = ny;
            }
        }
    }
}
