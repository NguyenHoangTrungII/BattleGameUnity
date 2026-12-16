using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Elements
{
    public sealed partial class VineOps
    {
        // ================================================================ thả
        /// <summary>
        /// Thả một vật khỏi dây. silent = không hiệu ứng, vật rơi xuống; (fx, fy) = cú vẩy để ném theo; severed = dây vừa bị cắt đứt,
        /// hiệu ứng trói mất ngay. p = None khi đang xoá sạch tay.
        /// </summary>
        bool Unbind(Entity p, Strand s, VineBond b, bool silent, bool flick = false, double fx = 0, double fy = 0, bool severed = false)
        {
            int at = s.Bonds.IndexOf(b);
            if (at < 0) return false;
            bool could = b.CanControl;
            double load = b.Capacity > 0 ? Clamp(b.Mass / b.Capacity, 0, 1) : 1;
            double grip = Clamp(1 - load * .7, .2, 1);
            s.Bonds.RemoveAt(at);
            s.Summarize();
            if (!s.IsBound)
            {
                if (s.Mode == VineMode.Bound)
                    s.Mode = !severed && s.Controlled && !p.IsNone && E.HandPool.Get(p).Secondary && InReach(p, s)
                        ? VineMode.Follow
                        : VineMode.Idle;
                s.Settled = false;
            }
            bool fast = flick && DMath.Hypot(fx, fy) > 65;
            bool shared = !p.IsNone && HeldByAnother(p, b);
            if (b.Kind == HoldKind.Chunk && _chunks.Alive(b.Target) && !shared)
            {
                ref Chunk c = ref _chunks.Get(b.Target);
                if (c.HeldBy == p || p.IsNone) c.HeldBy = Entity.None;
                if (!silent && !severed && could)
                {
                    c.Owner = p;
                    E.Grip.Of(b.Target).Grip = 1;
                    c.Hit.Clear();
                    c.Crush.Clear();
                    if (fast)
                    {
                        c.Vx = Clamp(c.Vx * .55 + fx * .85 * grip, -420, 420);
                        c.Vy = Clamp(c.Vy * .55 + fy * .85 * grip - 25, -360, 360);
                    }
                }
                else if (silent || severed)
                {
                    c.Vx *= .35;
                    c.Vy = DMath.Max(0, c.Vy * .35);
                }
                if (!silent)
                {
                    Fx.Ring(c.Cx, c.Cy, 16, 0x7ae891);
                    Fx.Spark(c.Cx, c.Cy, 8, 0xb5f5c0);
                }
            }
            else if (b.Kind == HoldKind.Fighter && A.IsAlive(b.Target) && !shared)
            {
                ref Body f = ref A.Bodies.Get(b.Target);
                if (severed) A.Statuses.Get(b.Target).Remove(Status.Entangled);
                else if (!silent && could)
                {
                    if (fast)
                    {
                        f.Vx = Clamp(f.Vx * .6 + fx * .7 * grip, -340, 340);
                        f.Vy = Clamp(f.Vy * .6 + fy * .7 * grip - 25, -300, 300);
                    }
                    if (DMath.Hypot(f.Vx, f.Vy) > 130)
                    {
                        ref Motor m = ref A.Motors.Get(b.Target);
                        m.Stun = DMath.Max(m.Stun, .25);
                    }
                }
                if (!silent)
                {
                    Fx.Ring(f.Cx, f.Cy, 16, 0x7ae891);
                    Fx.Spark(f.Cx, f.Cy, 8, 0xb5f5c0);
                }
            }
            else if (!silent)
            {
                bool t = b.Kind == HoldKind.Terrain;
                double x = t ? b.AnchorX : s.BaseX;
                double y = t ? b.AnchorY : s.BaseY;
                Fx.Ring(x, y, 13, 0x7ae891);
                Fx.Spark(x, y, 6, 0xb5f5c0);
            }
            return true;
        }

        bool HeldByAnother(Entity p, VineBond b)
        {
            foreach (Strand s in StrandsOf(p))
                foreach (VineBond o in s.Bonds)
                    if (o != b && o.Kind == b.Kind && b.Kind != HoldKind.Terrain && o.Target == b.Target) return true;
            return false;
        }

        public bool Unbind(Entity p, Strand s, bool silent, bool flick = false, double fx = 0, double fy = 0, bool severed = false)
        {
            if (!s.IsBound) return false;
            bool any = false;
            foreach (VineBond b in s.Bonds.ToArray()) any |= Unbind(p, s, b, silent, flick, fx, fy, severed);
            return any;
        }

        /// <summary>Thả mọi vật các dây này đang trói, ném theo cú vẩy nếu đang giữ chuột phải.</summary>
        public bool UnbindAll(Entity p, in Hand h, List<Strand> list, bool silent)
        {
            double fx = 0, fy = 0;
            bool flick = !silent && h.Secondary;
            if (flick) RawFlick(p, h, out fx, out fy);
            bool any = false;
            foreach (Strand s in list) any |= Unbind(p, s, silent, flick, fx, fy);
            return any;
        }

        /// <summary>Khối đã vỡ hoặc rời tay: mọi dây bỏ mối trói với nó.</summary>
        internal void ChunkGone(Entity chunk)
        {
            for (int n = 0; n < _pool.Count; n++)
                foreach (Strand s in _pool.Get(_pool[n]).Strands)
                {
                    int before = s.Bonds.Count;
                    for (int k = before - 1; k >= 0; k--)
                        if (s.Bonds[k].Kind == HoldKind.Chunk && s.Bonds[k].Target == chunk) s.Bonds.RemoveAt(k);
                    if (s.Bonds.Count != before) s.Summarize();
                }
        }

        // ================================================================ trói
        public struct Touch
        {
            public Strand Strand;
            public VineContact Contact;
        }

        sealed class Group
        {
            public VineContact First;
            public TerrainBody Body;
            public readonly List<Strand> Strands = new List<Strand>();
            public readonly Dictionary<Strand, VineContact> At = new Dictionary<Strand, VineContact>();
        }

        /// <summary>Gom các cặp (dây, vật chạm) theo từng vật rồi trói: dây nào chạm vật nào thì trói đúng vật đó.</summary>
        public bool Bind(Entity p, List<Touch> touches)
        {
            var groups = new List<Group>();
            foreach (Touch t in touches)
            {
                VineContact c = t.Contact;
                TerrainBody body = c.Body ?? (c.Kind == HoldKind.Terrain && !IsFluid(c.Mat) ? Inspect((int)c.X, (int)c.Y) : null);
                Group g = groups.Find(q => q.First.Kind == c.Kind && (c.Kind == HoldKind.Terrain ? q.First.Mat == c.Mat
                    && ((q.Body != null && body != null && q.Body.Key.Equals(body.Key))
                    || DMath.Hypot(q.First.X - c.X, q.First.Y - c.Y) <= 14) : q.First.Target == c.Target));
                if (g == null) groups.Add(g = new Group { First = c, Body = body });
                if (!g.Strands.Contains(t.Strand)) g.Strands.Add(t.Strand);
                g.At[t.Strand] = c;
            }
            bool any = false;
            foreach (Group g in groups) any |= Bind(p, g);
            return any;
        }

        static bool Same(VineBond b, VineContact c, TerrainBody body)
        {
            if (b.Kind != c.Kind) return false;
            if (b.Kind != HoldKind.Terrain) return b.Target == c.Target;
            if (b.Mat != c.Mat) return false;
            return body != null ? b.BodyKey.Equals(body.Key) : DMath.Hypot(b.AnchorX - c.X, b.AnchorY - c.Y) <= 16;
        }

        struct Grasp
        {
            public double X, Y;
            public bool Local;
            public double LocalX, LocalY;
        }

        bool Bind(Entity p, Group g)
        {
            VineContact c = g.First;
            TerrainBody body = g.Body;
            List<Strand> all = StrandsOf(p);
            if (c.Kind == HoldKind.Terrain && !IsFluid(c.Mat) && body == null) return false;
            // dây khác đã trói sẵn vật này: cùng góp sức
            var pairs = new List<(Strand s, VineBond b)>();
            foreach (Strand s in all)
                if (!g.Strands.Contains(s))
                    foreach (VineBond b in s.Bonds)
                        if (Same(b, c, body)) pairs.Add((s, b));
            var team = new List<Strand>();
            var grasp = new Dictionary<Strand, Grasp>();
            foreach ((Strand s, VineBond b) in pairs)
            {
                if (!team.Contains(s)) team.Add(s);
                AttachPoint(b, out double ax, out double ay);
                bool t = b.Kind == HoldKind.Terrain;
                grasp[s] = new Grasp { X = t ? b.AnchorX : ax, Y = t ? b.AnchorY : ay, Local = !t, LocalX = b.LocalX, LocalY = b.LocalY };
            }
            foreach (Strand s in g.Strands)
            {
                if (!team.Contains(s)) team.Add(s);
                VineContact at = g.At[s];
                grasp[s] = new Grasp { X = at.X, Y = at.Y };
            }
            double capacity = 0;
            foreach (Strand s in team) capacity += PullOf(s) / Math.Max(1, s.Bonds.Count + (pairs.Exists(q => q.s == s) ? 0 : 1));
            VineBond spec = Grip(p, g, all, capacity, out bool done);
            if (spec == null) return done;
            foreach (Strand s in team)
            {
                VineBond b = spec.Clone();
                Grasp at = grasp[s];
                if (b.Kind == HoldKind.Terrain)
                {
                    b.AnchorX = DMath.Round(at.X);
                    b.AnchorY = DMath.Round(at.Y);
                }
                else if (b.Kind == HoldKind.Chunk)
                {
                    if (_chunks.Alive(b.Target))
                    {
                        ref Chunk k = ref _chunks.Get(b.Target);
                        b.LocalX = Clamp(at.Local ? at.LocalX : DMath.Round(at.X - k.Ox), k.X0, k.X1);
                        b.LocalY = Clamp(at.Local ? at.LocalY : DMath.Round(at.Y - k.Oy), k.Y0, k.Y1);
                    }
                }
                else
                {
                    ref Body f = ref A.Bodies.Get(b.Target);
                    b.LocalX = Clamp(at.X - f.Cx, -4, 4);
                    b.LocalY = Clamp(at.Y - f.Cy, -7, 7);
                }
                Weigh(b, p, capacity);
                int old = s.Bonds.FindIndex(q => Same(q, c, body));
                if (old >= 0) s.Bonds[old] = b; else s.Bonds.Add(b);
                s.Mode = VineMode.Bound;
                s.Settled = false;
                s.Windup = 0;
                s.Summarize();
            }
            return true;
        }

        void Weigh(VineBond b, Entity p, double capacity)
        {
            b.Mass = MassOf(b, p);
            b.Capacity = capacity;
            b.CanControl = b.Kind != HoldKind.Terrain && b.Mass <= capacity;
        }

        /// <summary>
        /// Khép dây lên vật: người thì trói, khối nhẹ thì giành quyền điều khiển, mảng địa hình đủ nhẹ thì nhổ bật thành khối.
        /// null + done = đã xong mà không cần trói (hút nước).
        /// </summary>
        VineBond Grip(Entity p, Group g, List<Strand> all, double capacity, out bool done)
        {
            VineContact c = g.First;
            TerrainBody body = g.Body;
            done = false;
            if (c.Kind == HoldKind.Fighter)
            {
                double mass = MassOfFighter(c.Target);
                A.Apply(c.Target, Status.Entangled, 2);
                ref Body f = ref A.Bodies.Get(c.Target);
                Fx.Ring(f.Cx, f.Cy, 18, mass <= capacity ? 0x7ae891 : 0xff9d57);
                Fx.Spark(f.Cx, f.Cy, 10, 0xb5f5c0, -20);
                return new VineBond { Kind = HoldKind.Fighter, Target = c.Target, HoldX = f.Cx, HoldY = f.Cy };
            }
            if (c.Kind == HoldKind.Chunk)
            {
                // khối chạm ở khung trước vừa vỡ mất: dây khép vào khoảng không, bước kế tiếp tự thả
                if (!_chunks.Alive(c.Target)) return new VineBond { Kind = HoldKind.Chunk, Target = c.Target, ChunkId = c.Key.A };
                ref Chunk k = ref _chunks.Get(c.Target);
                double mass = MassOfChunk(c.Target) + (!k.HeldBy.IsNone && k.HeldBy != p ? 120 : 0);
                if (mass <= capacity && (k.HeldBy.IsNone || k.HeldBy == p))
                {
                    k.HeldBy = p;
                    k.Owner = p;
                    E.Grip.Of(c.Target).Grip = 1;
                    k.Hit.Clear();
                    k.Crush.Clear();
                }
                Fx.Ring(k.Cx, k.Cy, 18, mass <= capacity ? 0x7ae891 : 0xff9d57);
                Fx.Spark(k.Cx, k.Cy, 10, 0xb5f5c0, -20);
                return BondTo(c.Target);
            }
            if (c.Mat == Mat.Water)                                     // hút nước: dây to ra và màu mỡ hơn
            {
                int drunk = 0;
                Disc.Cursor it = new Disc(c.X, c.Y, 6).Cells();
                while (it.Next())
                    if (drunk < 10 && G.Mat[it.I] == Mat.Water && G.Dyn[it.I] == 0)
                    {
                        G.Set(it.I, 0);
                        drunk++;
                    }
                foreach (Strand s in g.Strands)
                {
                    s.Fertile = true;
                    s.Width = DMath.Min(14, s.Width + 1);
                }
                Fx.Ring(c.X, c.Y, 15, 0x3f9bff);
                Fx.Spark(c.X, c.Y, 8, 0xa9d6ff, -25);
                done = true;
                return null;
            }
            if (IsFluid(c.Mat))                                         // lửa, dung nham: bám được nhưng dây bén lửa
            {
                int x = (int)c.X, y = (int)c.Y;
                foreach (Strand s in g.Strands) s.Heat = 255;
                Fx.Ring(x, y, 16, 0xff7a2f);
                Fx.Spark(x, y, 10, 0xffd27a, -30);
                return new VineBond
                {
                    Kind = HoldKind.Terrain,
                    Mat = c.Mat,
                    AnchorX = x,
                    AnchorY = y,
                    BodyKey = TargetKey.Spot(c.Mat, x, y),
                    TotalMass = double.PositiveInfinity,
                    ExactMass = double.PositiveInfinity,
                    Immovable = true,
                    X0 = x - 3,
                    X1 = x + 3,
                    Y0 = y - 3,
                    Y1 = y + 3
                };
            }
            Entity torn = TearOut(p, body, all, capacity);
            if (!torn.IsNone)
            {
                ref Chunk k = ref _chunks.Get(torn);
                Fx.Ring(k.Cx, k.Cy, 18, 0x7ae891);
                Fx.Spark(k.Cx, k.Cy, 10, 0xb5f5c0, -24);
                Fx.Shake(3);
                return BondTo(torn);
            }
            var b = new VineBond { Kind = HoldKind.Terrain, Mat = body.Mat, AnchorX = (int)c.X, AnchorY = (int)c.Y };
            b.SetBody(body);
            Fx.Ring(c.X, c.Y, 16, 0xff9d57);
            Fx.Spark(c.X, c.Y, 8, 0xffd27a, -16);
            return b;
        }

        VineBond BondTo(Entity chunk)
        {
            ref Chunk c = ref _chunks.Get(chunk);
            return new VineBond { Kind = HoldKind.Chunk, Target = chunk, ChunkId = c.Id, HoldX = c.Cx, HoldY = c.Cy };
        }

        readonly List<int> _torn = new List<int>();

        /// <summary>Đủ sức thì nhổ cả mảng địa hình thành khối rắn, chừa lại đất ngay gốc các dây.</summary>
        Entity TearOut(Entity p, TerrainBody body, List<Strand> strands, double capacity)
        {
            if (body.Immovable || !(body.TotalMass <= capacity)) return Entity.None;
            _torn.Clear();
            foreach (int i in body.Cells)
            {
                int x = i % GW, y = i / GW;
                bool root = false;
                foreach (Strand s in strands)
                    if (Math.Abs(x - s.SoilX) <= 1 && Math.Abs(y - s.SoilY) <= 1)
                    {
                        root = true;
                        break;
                    }
                if (!root) _torn.Add(i);
            }
            if (_torn.Count < 3) return Entity.None;
            Entity e = _chunks.Make(_torn, heldBy: p, owner: p);
            G.Dirty = true;
            return e;
        }
    }
}
