using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using Battle.State;
using static Battle.Matter.GridSpec;

namespace Battle.Elements
{
    /// <summary>
    /// ĐẤT · Thạch. Độc quyền khối rắn: cắt địa hình thành khối, nắn thành khiên hoặc cầu, giữ tối đa hai khối bay quanh người,
    /// và kéo khối vào thân để bọc GIÁP ĐÁ thật (nặng hơn, lì hơn, vỡ thành mảnh).
    /// </summary>
    public sealed class EarthKit : ElementKit
    {
        static readonly GrainEffect Shrapnel = new GrainEffect { Damage = .35, Push = 7, Stun = .08 };
        readonly ComponentPool<EarthHand> _pool;
        readonly ChunkOps _chunks;
        readonly GripOps _grip;
        readonly bool[] _holds;
        readonly List<int> _cells = new List<int>(), _lift = new List<int>();
        readonly HashSet<int> _set = new HashSet<int>();
        readonly int _grabMin, _grabMax, _punchMin, _punchMax, _maxOrbit;
        readonly double _punch, _punchPerTier;

        public EarthKit(ElementsWorld e) : base(e, Element.Earth)
        {
            _pool = e.World.Pool<EarthHand>();
            _chunks = M.Chunks;
            _grip = e.Grip;
            _holds = e.Model.ElementOf(Element.Earth).Holds;
            _grabMin = (int)Def.Number("grabMinCells");
            _grabMax = (int)Def.Number("grabMaxCells");
            _punchMin = (int)Def.Number("punchMinCells");
            _punchMax = (int)Def.Number("punchMaxCells");
            _maxOrbit = (int)Def.Number("maxOrbit");
            _punch = Def.Number("punchDamage");
            _punchPerTier = Def.Number("punchDamagePerArmorTier");
        }

        public ref EarthHand Of(Entity p) => ref _pool.Get(p);
        public int MaxOrbit => _maxOrbit;
        public override void Attach(Entity p) => _pool.Add(p, default);

        public override void Detach(Entity p)
        {
            DropOrbit(p);
            _pool.Remove(p);
        }

        public override void Reset(Entity p)
        {
            DropOrbit(p);
            ref EarthHand s = ref Of(p);
            s.Sculpting = false;
            s.SculptChunk = Entity.None;
        }

        public override void WriteState(StateWriter w, Entity p)
        {
            ref EarthHand s = ref Of(p);
            int n = 0;
            for (int k = 0; k < s.Orbit.Count; k++)
                if (_chunks.Alive(s.Orbit[k])) n++;
            w.I32(n, "orbit#");
            for (int k = 0; k < s.Orbit.Count; k++)
                if (_chunks.Alive(s.Orbit[k])) w.I32(E.Refs.Chunk(s.Orbit[k]), "orbit");
            w.Bool(s.Sculpting, "sculpt");
            if (s.Sculpting)
            {
                w.F64(s.SculptX, "sculpt.x");
                w.F64(s.SculptY, "sculpt.y");
                w.I32(E.Refs.Chunk(s.SculptChunk), "sculpt.chunk");
            }
        }

        public override void ReadState(StateReader r, Entity p)
        {
            ref EarthHand s = ref Of(p);
            s = default;
            int n = r.I32();
            for (int k = 0; k < n; k++) s.Orbit.Add(E.Refs.Chunk(r.I32()));
            s.Sculpting = r.Bool();
            if (s.Sculpting)
            {
                s.SculptX = r.F64();
                s.SculptY = r.F64();
                s.SculptChunk = E.Refs.Chunk(r.I32());
            }
        }

        // ---------------------------------------------------------------- khối bay quanh người
        void DropOrbit(Entity p)
        {
            ref EarthHand s = ref Of(p);
            for (int k = 0; k < s.Orbit.Count; k++)
                if (_chunks.Pool.Has(s.Orbit[k]))
                {
                    ref Chunk c = ref _chunks.Get(s.Orbit[k]);
                    _grip.Of(s.Orbit[k]).OrbitBy = Entity.None;
                    c.HeldBy = Entity.None;
                    c.Vx *= .25;
                    c.Vy = DMath.Max(0, c.Vy * .25);
                }
            s.Orbit.Clear();
        }

        public override void ChunkGone(Entity chunk)
        {
            Entity by = _grip.Of(chunk).OrbitBy;
            if (_pool.Has(by)) Of(by).Orbit.Remove(chunk);
        }

        void Orbit(Entity p, ref EarthHand s, in Tick tick)
        {
            for (int k = s.Orbit.Count - 1; k >= 0; k--)
                if (!_chunks.Alive(s.Orbit[k]) || _grip.Of(s.Orbit[k]).OrbitBy != p) s.Orbit.RemoveAt(k);
            int n = s.Orbit.Count;
            if (n == 0) return;
            ref Body b = ref BodyOf(p);
            ref Energy en = ref EnergyOf(p);
            double px = b.Cx, py = b.Cy, dt = tick.Dt;
            for (int k = 0; k < s.Orbit.Count; k++)
            {
                Entity e = s.Orbit[k];
                ref Chunk c = ref _chunks.Get(e);
                double upkeep = (1.1 + c.Live * .016) * dt;
                if (en.Mana < upkeep)
                {
                    _grip.Of(e).OrbitBy = Entity.None;
                    c.HeldBy = Entity.None;
                    s.Orbit.RemoveAt(k--);
                    continue;
                }
                en.Mana -= upkeep;
                double ang = tick.Frame * .05 + k * (Math.PI * 2 / n);
                double tx = Clamp(px + DMath.Cos(ang) * 28, 12, GW - 13);
                double ty = Clamp(py - 20 + DMath.Sin(ang) * 10, 10, GH - 26);
                double ease = 1 / (1 + c.Live / 150.0);
                double cx = c.Cx, cy = c.Cy;
                c.Vx += (Clamp((tx - cx) * 14 * ease, -240, 240) - c.Vx) * DMath.Min(1, dt * 14);
                c.Vy += (Clamp((ty - cy) * 14 * ease, -240, 240) - c.Vy) * DMath.Min(1, dt * 14);
            }
        }

        /// <summary>Lấy lại khối đang bay quanh người nếu tay ở gần nó.</summary>
        bool TakeFromOrbit(Entity p, ref Hand h)
        {
            ref EarthHand s = ref Of(p);
            int pick = -1;
            double near = h.R + 14;
            for (int k = 0; k < s.Orbit.Count; k++)
            {
                if (!_chunks.Alive(s.Orbit[k])) continue;
                ref Chunk c = ref _chunks.Get(s.Orbit[k]);
                double d = DMath.Hypot(c.Cx - h.Cx, c.Cy - h.Cy);
                if (d < near)
                {
                    near = d;
                    pick = k;
                }
            }
            if (pick < 0) return false;
            Entity e = s.Orbit[pick];
            s.Orbit.RemoveAt(pick);
            ref Chunk q = ref _chunks.Get(e);
            ref ChunkGrip g = ref _grip.Of(e);
            g.OrbitBy = Entity.None;
            g.Grip = 1;
            q.HeldBy = p;
            q.Owner = p;
            h.Chunk = e;
            Fx.Spark(q.Cx, q.Cy, 8, 0xf0d3a8);
            return true;
        }

        /// <summary>Thả nhẹ trên không: khối ở lại bay quanh người thay vì rơi.</summary>
        public override bool KeepChunkOnLetGo(Entity p, ref Hand h, in Release g)
        {
            Entity e = h.Chunk;
            if (g.Interrupted || g.Speed >= 90 || !_chunks.Alive(e)) return false;
            ref ChunkGrip k = ref _grip.Of(e);
            if (k.Tug || k.Caught) return false;
            ref EarthHand s = ref Of(p);
            if (s.Orbit.Count >= _maxOrbit) return false;
            ref Chunk c = ref _chunks.Get(e);
            ref Body b = ref BodyOf(p);
            if (c.Cy >= b.Y + b.H - 2) return false;
            k.OrbitBy = p;
            k.Grip = 1;
            c.HeldBy = p;
            c.Owner = p;
            c.Vx *= .25;
            c.Vy *= .25;
            s.Orbit.Add(e);
            h.Chunk = Entity.None;
            Fx.Spark(c.Cx, c.Cy, 6, 0xf0d3a8);
            return true;
        }

        // ---------------------------------------------------------------- cắt và cầm
        /// <summary>
        /// Cắt đất đá trong vùng tay thành một khối. Chỉ phần không có gì tựa lên (hoặc tựa lên phần cũng đang bị cắt) mới nhấc
        /// ra được.
        /// </summary>
        void Grab(Entity p, ref Hand h)
        {
            if (TakeFromOrbit(p, ref h) || _grip.TryCatch(p, ref h)) return;
            int r = (int)h.R;
            int cx = DMath.Round(h.Cx);
            int cy = DMath.Round(h.Cy);
            _cells.Clear();
            for (int y = Math.Max(2, cy - r); y <= Math.Min(GH - 14, cy + r); y++)
                for (int x = Math.Max(5, cx - r); x <= Math.Min(GW - 6, cx + r); x++)
                {
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r) continue;
                    int i = y * GW + x;
                    if (_holds[G.Mat[i]] && G.Dyn[i] == 0 && G.Pocc[i] == 0) _cells.Add(i);
                }
            if (_cells.Count > _grabMax)                                // quá to: giữ những ô gần tâm nhất
            {
                var keys = new long[_cells.Count];
                for (int k = 0; k < keys.Length; k++)
                {
                    int dx = _cells[k] % GW - cx, dy = _cells[k] / GW - cy;
                    keys[k] = (long)(dx * dx + dy * dy) << 20 | (uint)k;
                }
                int[] order = _cells.ToArray();
                Array.Sort(keys, order);
                _cells.Clear();
                for (int k = 0; k < _grabMax; k++) _cells.Add(order[k]);
                _cells.Sort();
            }
            _lift.Clear();
            _set.Clear();
            foreach (int i in _cells)
            {
                int up = i - GW;
                byte g = G.Mat[up];
                if (_set.Contains(up) || !(g == Mat.Bed || M.Table.Kind[g] == 2 || G.Dyn[up] != 0))
                {
                    _set.Add(i);
                    _lift.Add(i);
                }
            }
            if (_lift.Count < _grabMin) return;
            ref Energy en = ref EnergyOf(p);
            double cost = DMath.Min(16, 3 + _lift.Count * .04);
            if (en.Mana < cost) return;
            en.Mana -= cost;
            Harden(_lift);
            h.Chunk = _chunks.Make(_lift, heldBy: p, owner: p);
            G.Dirty = true;
            Fx.Shake(3);
            Fx.Spark(cx, cy, 10, 0xf0d3a8, -30);
        }

        /// <summary>Sỏi và bùn bị nén lại thành đá khi vào khối.</summary>
        void Harden(List<int> cells)
        {
            foreach (int i in cells)
                if (M.Table.Kind[G.Mat[i]] == 3) G.Mat[i] = Mat.Stone;
        }

        /// <summary>Kéo khối sát thân: rút từng pixel của nó thành Giáp Đá.</summary>
        void Siphon(Entity p, ref Hand h)
        {
            Entity e = h.Chunk;
            if (!_chunks.Alive(e) || _grip.Of(e).Tug || A.Armors.Get(p).Count >= StoneArmor.Max) return;
            ref Body b = ref BodyOf(p);
            if (DMath.Hypot(h.Cx - b.Cx, h.Cy - b.Cy) > 15) return;
            ref Chunk c = ref _chunks.Get(e);
            int taken = 0;
            for (int k = c.N - 1; k >= 0 && taken < 7 && A.Armors.Get(p).Count < StoneArmor.Max; k--)
            {
                if (c.Mats[k] == 0) continue;
                int heat = c.Heats[k];
                _chunks.RemoveCell(ref c, k);
                A.Stone.Add(p, heat);
                taken++;
            }
            if (c.Live <= 0) _chunks.Kill(e);
        }

        public override void PrimaryDown(Entity p, ref Hand h) => Grab(p, ref h);

        public override void Hold(Entity p, ref Hand h, in Tick tick)
        {
            ref EarthHand s = ref Of(p);
            Orbit(p, ref s, tick);
            if (!h.Primary)
            {
                if (h.Secondary && !s.Sculpting) Extrude(p, ref h);
                return;
            }
            if (!_chunks.Alive(h.Chunk)) h.Chunk = Entity.None;
            if (h.Chunk.IsNone) Grab(p, ref h);
            if (h.Chunk.IsNone) return;
            if (h.Secondary && s.Sculpting && !_grip.Of(h.Chunk).Tug)
            {
                ref Chunk c = ref _chunks.Get(h.Chunk);
                c.Vx *= .6;
                c.Vy *= .6;
                return;
            }
            _grip.Hold(p, ref h, tick.Dt);
            Siphon(p, ref h);
        }

        // ---------------------------------------------------------------- chuột phải
        public override bool SecondaryDown(Entity p, ref Hand h)
        {
            if (_chunks.Alive(h.Chunk))
            {
                ref EarthHand s = ref Of(p);
                s.Sculpting = true;
                s.SculptX = h.Cx;
                s.SculptY = h.Cy;
                s.SculptChunk = h.Chunk;
            }
            return false;
        }

        /// <summary>Kéo rồi thả = nắn khối theo đường kéo; bấm nhanh = nghiền thành bão sỏi.</summary>
        public override void SecondaryUp(Entity p, ref Hand h, bool live)
        {
            ref EarthHand s = ref Of(p);
            bool on = s.Sculpting;
            Entity was = s.SculptChunk;
            s.Sculpting = false;
            s.SculptChunk = Entity.None;
            if (!live || !on || !_chunks.Alive(h.Chunk) || h.Chunk != was) return;
            double dx = h.Cx - s.SculptX;
            double dy = h.Cy - s.SculptY;
            double d = DMath.Hypot(dx, dy);
            if (d >= 12) Sculpt(ref h, dx / d, dy / d, d); else Crush(p, ref h);
        }

        /// <summary>Nắn khối thành tấm dài theo hướng (ux, uy). Không mất pixel nào: phần thừa rơi ra thành sỏi.</summary>
        void Sculpt(ref Hand h, double ux, double uy, double length)
        {
            Entity e = h.Chunk;
            ref Chunk c = ref _chunks.Get(e);
            if (_grip.Of(e).Tug || c.Live < 12) return;
            double cx = c.Cx, cy = c.Cy;
            int live = c.Live;
            int l = DMath.Clamp(DMath.Round(length), 12, Math.Min(44, DMath.Round(live / 2.0)));
            int thick = Math.Max(2, DMath.Ceil((double)live / l));
            double px = -uy, py = ux;
            for (int k = 0; k < c.N; k++)
                if (c.Mats[k] != 0) Cover(ref c, k, 0);
            _cells.Clear();
            _set.Clear();
            for (int a = -(l / 2); a <= DMath.Ceil(l / 2.0) && _cells.Count < live; a++)
                for (int b = -(thick / 2); b <= DMath.Ceil(thick / 2.0) && _cells.Count < live; b++)
                {
                    int gx = DMath.Clamp(DMath.Round(cx + ux * a + px * b), 5, GW - 6);
                    int gy = DMath.Clamp(DMath.Round(cy + uy * a + py * b), 3, GH - 14);
                    int i = gy * GW + gx;
                    if (_set.Contains(i) || G.Dyn[i] != 0 || G.Pocc[i] != 0 || (G.Mat[i] != 0 && M.Table.Kind[G.Mat[i]] < 4)) continue;
                    _set.Add(i);
                    _cells.Add(i);
                }
            if (_cells.Count < 8)
            {
                for (int k = 0; k < c.N; k++)
                    if (c.Mats[k] != 0) Cover(ref c, k, c.Id);
                return;
            }
            for (int k = 0, n = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                if (n++ >= _cells.Count)
                    M.Spawn(cx + (Rnd.Next() - .5) * 6, cy + (Rnd.Next() - .5) * 6, Mat.Gravel, (Rnd.Next() - .5) * 60,
                        -30 - Rnd.Next() * 40, element: Element.Earth, heat: c.Heats[k]);
            }
            _chunks.Reshape(e, _cells);
            Fx.Ring(cx, cy, DMath.Min(26, l * .55), 0xf0d3a8);
            Fx.Spark(cx, cy, 10, 0xf0d3a8);
        }

        void Cover(ref Chunk c, int k, ushort id)
        {
            int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy;
            if (Inside(x, y) && (id != 0 || G.Dyn[y * GW + x] == c.Id)) G.Dyn[y * GW + x] = id;
        }

        void Crush(Entity p, ref Hand h)
        {
            Entity e = h.Chunk;
            ref Chunk c = ref _chunks.Get(e);
            double cx = c.Cx, cy = c.Cy;
            Aim m = Hands.AimFrom(p, h);
            for (int k = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                int x = c.Xs[k] + c.Ox;
                int y = c.Ys[k] + c.Oy;
                int heat = c.Heats[k];
                double sp = 240 + Rnd.Next() * 145;
                double spread = (Rnd.Next() - .5) * .45;
                double cs = DMath.Cos(spread);
                double sn = DMath.Sin(spread);
                _chunks.RemoveCell(ref c, k);
                M.Spawn(x + .5, y + .5, Mat.Gravel, (m.Ux * cs - m.Uy * sn) * sp, (m.Ux * sn + m.Uy * cs) * sp - 35, p, true, Shrapnel,
                    Element.Earth, heat);
            }
            _chunks.Kill(e);
            Fx.Shake(7);
            Fx.Spark(cx, cy, 14, 0xf0d3a8);
        }

        /// <summary>Tay trống giữ phải: đùn tường đá mọc từ nền, đội người đứng trên lên cao.</summary>
        void Extrude(Entity p, ref Hand h)
        {
            int r = Math.Max(3, DMath.Round(h.R * .45));
            int cx = DMath.Round(h.Cx);
            int cy = DMath.Round(h.Cy);
            int placed = 0;
            ref Energy en = ref EnergyOf(p);
            for (int y = Math.Min(GH - 13, cy + r); y >= Math.Max(12, cy - r); y--)
                for (int x = Math.Max(5, cx - r); x <= Math.Min(GW - 6, cx + r); x++)
                {
                    if (placed >= 14 || en.Mana < .3) break;
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r) continue;
                    int i = y * GW + x;
                    byte m = G.Mat[i];
                    if (G.Dyn[i] != 0) continue;
                    if (M.Table.Kind[m] == 3)
                    {
                        G.Set(i, Mat.Stone);
                        en.Mana -= .12;
                        placed++;
                        continue;
                    }
                    if (!(m == 0 || M.Table.Kind[m] >= 4) || !Rooted(x, y) || !LiftBodies(x, y)) continue;
                    G.Set(i, Mat.Stone);
                    en.Mana -= .2;
                    placed++;
                }
            if (placed > 0) Fx.Spark(cx, cy, 2, 0xc09060, -30, chance: .5);
        }

        bool Rooted(int x, int y)
        {
            for (int dy = -3; dy <= 3; dy++) for (int dx = -3; dx <= 3; dx++)
                {
                    MaterialKind k = G.KindAt(x + dx, y + dy);
                    if (k == MaterialKind.Bedrock || k == MaterialKind.Solid) return true;
                }
            return false;
        }

        bool LiftBodies(int x, int y)
        {
            bool free = true;
            for (int n = 0; n < A.Characters.Count; n++)
            {
                Entity f = A.Characters[n];
                ref Body b = ref BodyOf(f);
                if (!A.IsAlive(f) || !b.Contains(x, y)) continue;
                if (y >= b.Y + b.H - 4 && !M.Blocked(b, b.X, b.Y - 1))
                {
                    b.Y -= 1;
                    if (b.Vy > 0) b.Vy = 0;
                }
                else free = false;
            }
            return free;
        }

        public override void LetGo(Entity p, ref Hand h, in Release g)
        {
            if (!g.Interrupted) return;
            DropOrbit(p);
            ref EarthHand s = ref Of(p);
            s.Sculpting = false;
            s.SculptChunk = Entity.None;
        }

        // ---------------------------------------------------------------- F · Shift
        /// <summary>Có khối thì bắn khối như đại bác; không thì Nắm Đấm Đá, đấm văng cả mảng đất trước mặt.</summary>
        public override void Melee(Entity p, ref Hand h, in MeleeFrame f)
        {
            A.Apply(p, Status.Armored, .35);
            Aim m = f.Aim;
            int face = MotorOf(p).Face;
            if (_chunks.Alive(h.Chunk))
            {
                Entity e = h.Chunk;
                _grip.ReleaseHands(e);
                ref Chunk c = ref _chunks.Get(e);
                c.Owner = p;
                _grip.Of(e).Grip = 1;
                double sp = 450 / (1 + c.Live / 280.0);
                c.Vx = m.Ux * sp;
                c.Vy = m.Uy * sp - 25;
                c.Hit.Clear();
                c.Crush.Clear();
                Fx.HitStop(3);
                Fx.Shake(8);
                Fx.Spark(c.Cx, c.Cy, 14, 0xf0d3a8);
                Hands.Punch(p, m.Px + face * 10, m.Py, face, 0xf0d3a8);
                return;
            }
            ref EarthHand s = ref Of(p);
            if (s.Orbit.Count > 0)
            {
                int pick = 0;
                double near = 1e9;
                for (int k = 0; k < s.Orbit.Count; k++)
                {
                    if (!_chunks.Alive(s.Orbit[k])) continue;
                    ref Chunk o = ref _chunks.Get(s.Orbit[k]);
                    double dd = DMath.Hypot(o.Cx - h.Cx, o.Cy - h.Cy);
                    if (dd < near)
                    {
                        near = dd;
                        pick = k;
                    }
                }
                Entity e = s.Orbit[pick];
                s.Orbit.RemoveAt(pick);
                if (_chunks.Alive(e))
                {
                    Cannon(p, ref h, e);
                    Hands.Punch(p, m.Px + face * 10, m.Py, face, 0xf0d3a8);
                    return;
                }
            }
            int tier = A.Armors.Get(p).Tier;
            int sx0 = DMath.Clamp(DMath.Floor(f.X0), 5, GW - 6);
            int sx1 = DMath.Clamp(DMath.Ceil(f.X1) + 4, 5, GW - 6);
            _cells.Clear();
            for (int y = Math.Max(4, DMath.Floor(f.Y0) - 4); y <= Math.Min(GH - 14, DMath.Floor(f.Y1) - 1); y++)
                for (int x = sx0; x <= sx1; x++)
                {
                    int i = y * GW + x;
                    if (_holds[G.Mat[i]] && G.Dyn[i] == 0 && G.Pocc[i] == 0) _cells.Add(i);
                }
            if (_cells.Count >= _punchMin && _cells.Count <= _punchMax)
            {
                Harden(_cells);
                _chunks.Make(_cells, face * 350, -55, owner: p);
                G.Dirty = true;
                Fx.Shake(7);
                Fx.HitStop(2);
                Fx.Spark((sx0 + sx1) / 2.0, m.Py, 12, 0xf0d3a8);
            }
            else M.Carve(DMath.Round(f.Cx), DMath.Round(m.Py), 9 + tier, 3.2 + tier * .5, .65, 130);
            bool landed = false;
            List<Entity> foes = Do.Rent();
            Hands.FoesIn(p, f, foes);
            foreach (Entity v in foes)
                if (A.Hit(v, new Blow(_punch + tier * _punchPerTier, Element.Earth, face * (290 + tier * 40), -(95 + tier * 15), .42)))
                {
                    landed = true;
                    Fx.HitStop(3);
                }
            Do.Return(foes);
            int plates = A.Armors.Get(p).Count;
            if (landed && plates >= 6)
                A.Stone.Shatter(p, Math.Min(plates, 5 + tier * 3), f.Cx, m.Py, 230, coneX: face, coneY: -.2, spread: .7);
        }

        /// <summary>Bắn khối đang bay quanh người: tính đường đạn (bù trọng lực và lực cản) để đi qua đúng điểm con trỏ.</summary>
        void Cannon(Entity p, ref Hand h, Entity e)
        {
            _grip.ReleaseHands(e);
            ref Chunk c = ref _chunks.Get(e);
            c.Owner = p;
            _grip.Of(e).Grip = 1;
            double cx = c.Cx;
            double cy = c.Cy;
            double dx = h.Cx - cx;
            double dy = h.Cy - cy;
            double d = DMath.Or(DMath.Hypot(dx, dy), 1);
            double sp = 460 / (1 + c.Live / 280.0);
            double time = d / sp;
            double frames = time * 60;
            double damp = frames > 1 ? (1 - DMath.Pow(.994, frames)) / (frames * .006) : 1;
            double vx = dx / (time * damp);
            double vy = dy / time - .5 * M.Rules.Gravity * time;
            double v = DMath.Hypot(vx, vy);
            double cap = sp * 1.6;
            if (v > cap)
            {
                vx *= cap / v;
                vy *= cap / v;
            }
            c.Vx = vx;
            c.Vy = vy;
            c.Hit.Clear();
            c.Crush.Clear();
            Fx.HitStop(2);
            Fx.Shake(7);
            Fx.Spark(cx, cy, 12, 0xf0d3a8);
        }

        /// <summary>Trên không: Thiên Thạch Nện. Có giáp và trỏ ngang: Húc Địa Giáp. Còn lại: Dậm địa chấn.</summary>
        public override void Mobility(Entity p, ref Hand h, in Aim m)
        {
            A.Apply(p, Status.Armored, .55);
            ref Body b = ref BodyOf(p);
            ref StoneArmor a = ref A.Armors.Get(p);
            ref Motor mo = ref MotorOf(p);
            if (!b.Ground)
            {
                b.Vy = 420;
                b.Vx *= .3;
                if (a.Count >= 20) a.DiveSlam = true;
                Fx.Ring(m.Px, m.Py, 16, 0xc09060);
                return;
            }
            if (a.Count >= 30 && Math.Abs(m.Ux) > .55 && m.Uy < .35)
            {
                int dir = m.Ux > 0 ? 1 : m.Ux < 0 ? -1 : mo.Face;
                mo.Face = dir;
                b.Vx = dir * (310 + a.Tier * 25);
                b.Vy = -55;
                a.RamHit.Clear();
                a.RamTime = .38;
                Fx.Streak(m.Px, m.Py, m.Px - dir * 22, m.Py);
                return;
            }
            M.Carve(DMath.Round(m.Px), DMath.Round(b.Y + b.H + 1), 16, 3.2, .75, 160);
            double y = b.Y + b.H;
            Do.Hit(m.Px, y, 30, 7, 90, 240, new Cause(p, Element.Earth, mo.Face), .38);
            Fx.Ring(m.Px, b.Y + b.H, 30, 0xf0d3a8);
            Fx.Shake(8);
        }

        // ---------------------------------------------------------------- bot
        public override bool BotBreaksTug => true;
        public override void BotLosingTug(Entity p) => Bot.TapSecondary(p);

        bool BotSeize(Entity p, ref Hand h, ref BotMind a, double x, double y, Entity wanted)
        {
            Bot.PointAt(p, ref h, x, y);
            Bot.Primary(p, true);
            if (wanted.IsNone ? !h.Chunk.IsNone : h.Chunk == wanted)
            {
                BotOps.Begin(ref a, BotAct.Throw);
                a.Sub = 1;
                a.Finish = Rnd.Next() < .5 ? 0 : 2;
                return true;
            }
            Bot.Primary(p, false);
            return false;
        }

        public override bool BotReact(Entity p, ref Hand h, ref BotMind a, in BotView c, in Tick tick)
        {
            if (h.Chunk.IsNone && h.TugCooldown <= 0 && EnergyOf(p).Mana >= 30 && Rnd.Next() < .06)
            {
                for (int n = 0; n < _chunks.Pool.Count; n++)
                {
                    Entity e = _chunks.Pool[n];
                    ref Chunk k = ref _chunks.Get(e);
                    if (k.Dead || k.HeldBy.IsNone || _grip.Of(e).Tug || !A.IsEnemy(p, k.HeldBy)
                        || !(DMath.Hypot(k.Cx - c.Px, k.Cy - c.Py) < c.Reach - 6))
                        continue;
                    if (BotSeize(p, ref h, ref a, k.Cx, k.Cy, e)) return true;
                    break;
                }
            }
            if (!c.Threat.IsChunk || !h.Chunk.IsNone || c.Threat.Distance >= c.Reach - 6) return false;
            return BotSeize(p, ref h, ref a, c.Threat.X, c.Threat.Y, Entity.None);
        }

        public override void BotChoose(Entity p, ref Hand h, ref BotMind a, in BotView c, double roll, in Tick tick)
        {
            double mana = EnergyOf(p).Mana;
            int plates = A.Armors.Get(p).Count;
            if (Of(p).Orbit.Count > 0 && h.MeleeCooldown <= 0)
            {
                Bot.PointAt(p, ref h, c.Ox + BodyOf(c.Foe).Vx * .16, c.Oy - 8);
                Hands.Melee(p);
                a.Wait = .32;
                return;
            }
            if (c.Distance < 36 && h.MobilityCooldown <= 0 && mana >= 16 && roll < .35)
            {
                Bot.PointAt(p, ref h, c.Px, c.Py + 35);
                Hands.Mobility(p);
                a.Wait = .45;
                return;
            }
            if (plates >= 36 && c.Distance > 50 && c.Distance < 130 && h.MobilityCooldown <= 0 && mana >= 16 && roll < .32)
            {
                Bot.PointAt(p, ref h, c.Ox, c.Oy);
                Hands.Mobility(p);
                a.Wait = .45;
                return;
            }
            if (roll < .72)
            {
                h.R = Rnd.Range(9, 13);
                double sx = Clamp(c.Px + c.Dir * Rnd.Range(18, 56), 14, GW - 15);
                double sy = Math.Min(GH - 18, G.SurfaceBelow(DMath.Round(sx), DMath.Round(c.Py) - 36) + 4);
                BotOps.Begin(ref a, BotAct.Throw);
                a.Sub = 0;
                a.Tx = sx;
                a.Ty = sy;
                bool armor = plates < 36 && Rnd.Next() < .28;
                a.Finish = armor ? 3 : Rnd.Next() < .4 ? 0 : Rnd.Next() < .7 ? 1 : 2;
                return;
            }
            h.R = 12;
            double wx = Clamp(c.Px + c.Dir * 24, 14, GW - 15);
            double wy = G.SurfaceBelow(DMath.Round(wx), DMath.Round(c.Py) - 24);
            BotOps.Begin(ref a, BotAct.Extrude);
            a.Tx = wx;
            a.Ty = wy;
            h.Mx = wx;
            h.My = wy;
            Bot.Secondary(p, true);
        }

        public override void BotRun(Entity p, ref Hand h, ref BotMind a, in BotView c, in Tick tick)
        {
            double dt = tick.Dt, foeVx = BodyOf(c.Foe).Vx;
            if (a.Act == BotAct.Extrude)
            {
                Bot.MoveTo(ref h, a.Tx, a.Ty - DMath.Min(34, a.T * 68), 180, dt);
                if (!(a.T > .52 || EnergyOf(p).Mana < 10)) return;
                Bot.Secondary(p, false);
                if (c.Distance < 135 && h.MeleeCooldown <= 0 && Rnd.Next() < .65)
                {
                    Bot.PointAt(p, ref h, c.Ox, c.Oy);
                    Hands.Melee(p);
                }
                Bot.Stop(p, .35, .6);
                return;
            }
            if (a.Act != BotAct.Throw) return;
            if (a.Sub == 0)                                             // tới chỗ lấy đá
            {
                if (!Bot.MoveTo(ref h, a.Tx, a.Ty, 360, dt) && !(a.T > .25)) return;
                Bot.Primary(p, true);
                if (!h.Chunk.IsNone)
                {
                    a.Sub = 1;
                    a.T = 0;
                }
                else if (a.T > .42) Bot.Stop(p, .2, .35);
                return;
            }
            if (!_chunks.Alive(h.Chunk))
            {
                Bot.Stop(p);
                return;
            }
            if (a.Sub != 1)
            {
                Bot.MoveTo(ref h, c.Ox + foeVx * .22, c.Oy - 14, 480, dt);
                if (a.T > .15) Bot.Stop(p, .3, .55);
                return;
            }                                                           // vẩy ném
            if (a.Finish == 3)
            {
                Bot.MoveTo(ref h, c.Px, c.Py, 300, dt);
                if (a.T > .45 || A.Armors.Get(p).Count >= 60) Bot.Stop(p, .25, .45);
                return;
            }                                                           // bọc giáp
            Bot.MoveTo(ref h, c.Px + c.Dir * 32, c.Py - 30, 260, dt);
            if (!(a.T > .28)) return;
            if (a.Finish == 0 && h.MeleeCooldown <= 0)
            {
                Bot.PointAt(p, ref h, c.Ox + foeVx * .18, c.Oy - 12);
                Hands.Melee(p);
                Bot.Stop(p, .35, .6);
            }
            else if (a.Finish == 1)
            {
                Bot.PointAt(p, ref h, c.Ox + foeVx * .15, c.Oy - 6);
                Bot.TapSecondary(p);
                Bot.Stop(p, .3, .55);
            }
            else
            {
                a.Sub = 2;
                a.T = 0;
            }
        }
    }
}
