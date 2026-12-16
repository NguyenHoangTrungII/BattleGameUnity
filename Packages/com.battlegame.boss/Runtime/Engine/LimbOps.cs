using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Fx;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>
    /// CHI — pixel vật chất thật nối Lõi với địa hình. Mỗi khung: kiểm đứt trên lưới, xoá, tính lại dáng, rồi mọc lại từ gốc tới ngọn.
    /// Chém, đốt, đục hay làm mất chỗ bám đều làm chi đứt thật, không có "máu của chi".
    /// </summary>
    public sealed class LimbOps
    {
        readonly ElementsWorld _e;
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly CellGrid _g;
        readonly FxEmitter _fx;
        readonly int[] _mark, _queue;
        readonly HashSet<int> _owned = new HashSet<int>(), _onPath = new HashSet<int>();
        readonly List<int> _spine = new List<int>();
        readonly List<(int x, int y)> _tops = new List<(int, int)>();
        readonly (double x, double y)[] _way = new (double, double)[3];

        internal LimbOps(ElementsWorld e)
        {
            _e = e;
            _a = e.Actors;
            _m = e.Matter;
            _g = _m.Cells;
            _fx = _m.Fx;
            _mark = _m.Marks.Mark;
            _queue = _m.Marks.Stack;
        }

        /// <summary>Ô mọc chi được: trống, có nước hoặc khí, không có khối đang bay.</summary>
        public bool Open(int x, int y) => _e.Vines.Open(x, y);

        /// <summary>Mọc một ô vật chất. Trả về chỉ số ô, −1 nếu không mọc được.</summary>
        public int Grow(int x, int y, byte mat, double heat = 0)
        {
            if (!Open(x, y)) return -1;
            int i = y * GW + x;
            _g.Set(i, mat);
            if (heat > 12) _g.SetHeat(i, Math.Min(255, (int)heat));
            return i;
        }

        // ---------------------------------------------------------------- tìm chỗ bám
        struct Foothold
        {
            public int FootX, FootY, StartX, StartY;
            public byte Mat;
        }

        bool Anchorable(LimbDef d, int x, int y)
        {
            if (x < 4 || x >= GW - 4 || y < 2 || y >= GH - 6) return false;
            int i = y * GW + x;
            return _g.Dyn[i] == 0 && d.AnchorOk[_g.Mat[i]];
        }

        /// <summary>Ô trống kề ô bám để mọc gốc chân, ưu tiên phía Lõi.</summary>
        bool OpenBeside(int x, int y, int side, double ux, double uy, out int ox, out int oy)
        {
            for (int k = 0; k < 5; k++)
            {
                ox = k == 0 ? x - DMath.Round(ux) : k == 3 ? x - side : k == 4 ? x + side : x;
                oy = k == 0 ? y - DMath.Round(uy) : k == 1 ? y + 1 : k == 2 ? y - 1 : y;
                if (Open(ox, oy) && Math.Abs(ox - x) + Math.Abs(oy - y) == 1) return true;
            }
            ox = oy = 0;
            return false;
        }

        /// <summary>
        /// Bắn tia quanh hướng của chân, tìm chỗ bám tốt nhất. up > 0: chỉ nhận chỗ cao hơn Lõi chừng đó ô, càng cao càng tốt.
        /// </summary>
        bool FindFoothold(LimbDef d, double cx, double cy, int side, int slot, double reach, out Foothold best, double up = 0)
        {
            LegSlot q = d.Slots[slot];
            double aim = up != 0 ? -Math.PI / 2 + side * (.18 + .16 * slot) : side < 0 ? q.AngleLeft : q.AngleRight;
            double bestScore = -1e9;
            bool found = false;
            best = default;
            foreach (double turn in d.Rays)
            {
                double angle = aim + turn;
                double ux = DMath.Cos(angle);
                double uy = DMath.Sin(angle);
                for (double dist = d.RayFrom; dist <= reach; dist += d.RayStep)
                {
                    int x = DMath.Round(cx + ux * dist);
                    int y = DMath.Round(cy + uy * dist);
                    if (x < 4 || x >= GW - 4 || y < 2 || y >= GH - 6) break;
                    if (!Anchorable(d, x, y)) continue;
                    if (!OpenBeside(x, y, side, ux, uy, out int ox, out int oy)) break;
                    if (up != 0 && y > cy - up) continue;
                    byte m = _g.Mat[y * GW + x];
                    double score = up != 0
                        ? d.AnchorScore[m] + (cy - y)
                        : d.AnchorScore[m] - Math.Abs(dist - q.Ideal) * d.DistanceCost - Math.Abs(turn) * d.AngleCost
                        - (y > cy + q.AvoidBelow ? q.AvoidBelowCost : 0) - (y < cy - q.AvoidAbove ? q.AvoidAboveCost : 0);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        found = true;
                        best = new Foothold { FootX = x, FootY = y, StartX = ox, StartY = oy, Mat = m };
                    }
                    break;
                }
            }
            return found;
        }

        static void Plant(Leg l, in Foothold f)
        {
            l.Alive = true;
            l.FootX = f.FootX;
            l.FootY = f.FootY;
            l.StartX = f.StartX;
            l.StartY = f.StartY;
            l.Anchor = f.Mat;
            l.Fertile = l.Def.Fertile[f.Mat];
            l.Width = l.Fertile ? l.Def.WidthFertile : l.Def.Width;
        }

        /// <summary>Khớp gối đẩy ra ngoài và lên trên đường thẳng gốc → thân, cho ra dáng chân đốt.</summary>
        static void Bend(Leg l, double bx, double by)
        {
            LimbDef d = l.Def;
            double ax = l.StartX;
            double ay = l.StartY;
            double mx = (ax + bx) * .5;
            double my = (ay + by) * .5;
            double dx = bx - ax;
            double dy = by - ay;
            double len = DMath.Or(DMath.Hypot(dx, dy), 1);
            double bend = DMath.Clamp(d.KneeBase + len * d.KneePerLength, d.KneeMin, d.KneeMax);
            double nx = -dy / len;
            double ny = dx / len;
            int sign = ny < 0 ? 1 : -1;
            l.KneeX = DMath.Clamp(mx + nx * sign * bend * d.KneeOut + l.Side * d.KneeSide, 6, GW - 7);
            l.KneeY = DMath.Clamp(my + ny * sign * bend * d.KneeUp - d.Slots[l.Slot].KneeLift, 6, GH - 16);
            l.TipX = bx;
            l.TipY = by;
        }

        /// <summary>Lúc mới ra sân: bám hết các chân tìm được chỗ.</summary>
        internal void PlantAll(BossState b, double cx, double cy)
        {
            foreach (Leg l in b.Legs)
            {
                if (!FindFoothold(l.Def, cx, cy, l.Side, l.Slot, l.Def.ReachSpawn, out Foothold f)) continue;
                Plant(l, f);
                Bend(l, cx + l.Side * l.Def.AttachX, cy + l.Def.Slots[l.Slot].AttachY);
                PaintLeg(l, 0);
            }
        }

        // ---------------------------------------------------------------- vẽ chi lên lưới
        bool Dab(Limb v, int x, int y, double heat, bool spine)
        {
            if (x < 4 || x >= GW - 4 || y < 2 || y >= GH - 13) return false;
            int i = y * GW + x;
            if (!_owned.Contains(i))
            {
                if (_g.Mat[i] != v.Def.Material)
                {
                    if (Grow(x, y, v.Def.Material, heat) < 0) return false;
                    _owned.Add(i);
                    v.Cells.Add(i);
                }
                if (_onPath.Add(i)) v.Path.Add(i);
            }
            if (spine) _spine.Add(i);
            return true;
        }

        /// <summary>Vẽ đường gấp khúc thành dải 4-liền; gặp vật cản không lách được thì dừng, phần ngọn còn lại coi như chưa mọc.</summary>
        bool Paint(Limb v, double heat)
        {
            v.Cells.Clear();
            v.Path.Clear();
            v.End.Clear();
            _owned.Clear();
            _onPath.Clear();
            _spine.Clear();
            int cx = DMath.Clamp(DMath.Round(_way[0].x), 4, GW - 5);
            int cy = DMath.Clamp(DMath.Round(_way[0].y), 2, GH - 14);
            if (!Dab(v, cx, cy, heat, true)) return false;
            int lo = -((v.Width - 1) / 2), hi = v.Width / 2;
            for (int w = 1; w < _way.Length; w++)
            {
                int tx = DMath.Clamp(DMath.Round(_way[w].x), 4, GW - 5);
                int ty = DMath.Clamp(DMath.Round(_way[w].y), 2, GH - 14);
                for (int guard = 0; (cx != tx || cy != ty) && guard < 180; guard++)
                {
                    int dx = tx - cx, dy = ty - cy;
                    bool flat = Math.Abs(dx) >= Math.Abs(dy);
                    int sx = flat ? Math.Sign(dx) : 0;
                    int sy = flat ? 0 : Math.Sign(dy);
                    if (!Dab(v, cx + sx, cy + sy, heat, true))
                    {
                        int ax = sx == 0 ? Math.Sign(dx) : 0;
                        int ay = sy == 0 ? Math.Sign(dy) : 0;           // lách theo trục kia
                        if ((ax == 0 && ay == 0) || !Dab(v, cx + ax, cy + ay, heat, true)) break;
                        sx = ax;
                        sy = ay;
                    }
                    cx += sx;
                    cy += sy;
                    if (v.Width <= 1) continue;
                    int ox = sx == 0 ? 1 : 0, oy = sy == 0 ? 1 : 0;
                    for (int t = 1; t <= hi && Dab(v, cx + ox * t, cy + oy * t, heat, false); t++) { }
                    for (int t = -1; t >= lo && Dab(v, cx + ox * t, cy + oy * t, heat, false); t--) { }
                }
            }
            for (int k = Math.Max(0, _spine.Count - 3); k < _spine.Count; k++) v.End.Add(_spine[k]);
            return v.Cells.Count > 0;
        }

        bool PaintLeg(Leg l, double heat)
        {
            _way[0] = (l.StartX, l.StartY);
            _way[1] = (l.KneeX, l.KneeY);
            _way[2] = (l.TipX, l.TipY);
            return Paint(l, heat);
        }

        /// <summary>Cuối khung: vẽ chân theo chỗ mới của thân, rồi vẽ tay mọc từ đỉnh chân (hoặc từ thân).</summary>
        internal void PaintAll(BossState b, double cx, double cy)
        {
            _tops.Clear();
            foreach (Leg l in b.Legs)
            {
                if (!l.Alive) continue;
                Bend(l, DMath.Clamp(DMath.Round(cx + l.Side * l.Def.AttachX), 5, GW - 6),
                    DMath.Clamp(DMath.Round(cy + l.Def.Slots[l.Slot].AttachY), 4, GH - 15));
                if (!PaintLeg(l, l.Heat) || l.End.Count == 0) continue;
                int tip = l.End[l.End.Count - 1];
                _tops.Add((tip % GW, tip / GW));
            }
            foreach (Arm arm in b.Arms)
            {
                if (!arm.Active) continue;
                LimbDef d = arm.Def;
                if (d.RootFrom >= 0)
                {
                    if (_tops.Count == 0)
                    {
                        ReleaseArms(b, true);
                        return;
                    }                                                   // không còn chân để mọc tay
                    (int x, int y) best = _tops[0];
                    double bd = 1e9;
                    foreach ((int x, int y) t in _tops)
                    {
                        double dist = DMath.Hypot(t.x - (cx + arm.Side * d.RootX), t.y - cy);
                        if (dist < bd)
                        {
                            bd = dist;
                            best = t;
                        }
                    }
                    arm.RootX = best.x;
                    arm.RootY = best.y;
                }
                else
                {
                    arm.RootX = DMath.Clamp(DMath.Round(cx + arm.Side * d.RootX), 5, GW - 6);
                    arm.RootY = DMath.Clamp(DMath.Round(cy + d.RootY), 4, GH - 15);
                }
                _way[0] = (arm.RootX, arm.RootY);
                _way[1] = ((arm.RootX + arm.TipX) * .5, (arm.RootY + arm.TipY) * .5 - d.Bow);
                _way[2] = (arm.TipX, arm.TipY);
                Paint(arm, arm.Heat);
            }
        }

        // ---------------------------------------------------------------- kiểm đứt
        /// <summary>Kết quả kiểm: đứt chưa, mất luôn gốc không, và chỗ xa nhất còn nối với gốc (chỗ đứt).</summary>
        struct Cut
        {
            public bool Severed, RootLost;
            public double X, Y;
        }

        Cut[] _cuts = new Cut[16];

        /// <summary>
        /// Loang trên lưới thật từ gốc theo các ô của chi: không tới được ngọn nghĩa là chi đã bị cắt ngang. heldId: khối tay đang cầm tính
        /// như một phần bàn tay (khối trượt đè lên pixel tay thì tay vẫn liền).
        /// </summary>
        Cut Audit(Limb v, double rootX, double rootY, int heldId = 0)
        {
            var whole = new Cut { X = rootX, Y = rootY };
            List<int> path = v.Path;
            if (path.Count < 3 || v.End.Count == 0) return whole;
            byte[] grid = _g.Mat;
            ushort[] dyn = _g.Dyn;
            bool[] conducts = v.Def.Conducts;
            bool Live(int i) => conducts[grid[i]] || (heldId != 0 && dyn[i] == heldId);
            int inside = _m.Marks.Next();
            int seen = _m.Marks.Next();
            int end = _m.Marks.Next();
            int head = 0;
            int tail = 0;
            for (int k = 0; k < v.End.Count; k++) _mark[v.End[k]] = end;
            for (int k = 0; k < path.Count; k++)
                if (Live(path[k]) && _mark[path[k]] != end) _mark[path[k]] = inside;
            for (int k = 0; k < path.Count; k++)
            {
                int i = path[k];
                if (!Live(i)) continue;
                int x = i % GW, y = i / GW;
                if (DMath.Hypot(x - rootX, y - rootY) > v.Def.RootRadius) continue;
                bool isEnd = _mark[i] == end;
                _mark[i] = seen;
                _queue[tail++] = i;
                if (isEnd) return new Cut { X = x, Y = y };
            }
            if (tail == 0) return new Cut { Severed = true, RootLost = true, X = rootX, Y = rootY };
            bool reached = false;
            double far = 0;
            var cut = new Cut { Severed = true, X = rootX, Y = rootY };
            while (head < tail)
            {
                int i = _queue[head++], x = i % GW, y = i / GW;
                double d = DMath.Hypot(x - rootX, y - rootY);
                if (d > far)
                {
                    far = d;
                    cut.X = x;
                    cut.Y = y;
                }
                for (int k = 0; k < 4; k++)
                {
                    int j = k == 0 ? i - 1 : k == 1 ? i + 1 : k == 2 ? i - GW : i + GW;
                    if (j < 0 || j >= N) continue;
                    int mk = _mark[j];
                    if (mk == end)
                    {
                        if (Live(j))
                        {
                            reached = true;
                            _mark[j] = seen;
                            _queue[tail++] = j;
                        }
                    }
                    else if (mk == inside)
                    {
                        _mark[j] = seen;
                        _queue[tail++] = j;
                    }
                }
            }
            cut.Severed = !reached;
            return cut;
        }

        struct Wear { public int Burnt, Heat; }

        /// <summary>Xoá pixel của chi, đếm số ô đã cháy và nhiệt cao nhất. Phần gốc trong vỏ cách nhiệt thì không tính.</summary>
        Wear Clear(Limb v, double cx = 0, double cy = 0, double insulate = 0)
        {
            var w = new Wear();
            double r2 = insulate * insulate;
            LimbDef d = v.Def;
            for (int k = 0; k < v.Cells.Count; k++)
            {
                int i = v.Cells[k];
                byte m = _g.Mat[i];
                double dx = i % GW - cx, dy = i / GW - cy;
                bool shut = insulate > 0 && dx * dx + dy * dy <= r2;
                if (m == d.Material)
                {
                    if (!shut && _g.Heat[i] > w.Heat) w.Heat = _g.Heat[i];
                    _g.Set(i, 0);
                }
                else if (d.Burns && m == d.BurnInto && !shut) w.Burnt++;
            }
            v.Cells.Clear();
            return w;
        }

        static bool BurntOut(LimbDef d, in Wear w) => d.Burns && (w.Burnt >= d.BurnCells || w.Heat >= d.BurnHeat);

        static double RegrowBase(BossState b) => double.IsNaN(b.Difficulty.RegrowCap)
            ? b.Numbers.Regrow
            : DMath.Min(b.Difficulty.RegrowCap, b.Numbers.Regrow);

        /// <summary>Đầu khung: kiểm đứt MỌI chi trước khi xoá bất kỳ pixel nào, rồi mới xoá và xử lý chi đứt.</summary>
        internal void Settle(BossState b, double cx, double cy)
        {
            int legs = b.Legs.Length, arms = b.Arms.Length;
            if (_cuts.Length < legs + arms) _cuts = new Cut[legs + arms];
            for (int k = 0; k < legs; k++)
            {
                Leg l = b.Legs[k];
                if (l.Alive)
                    _cuts[k] = Anchorable(l.Def, l.FootX, l.FootY)
                        ? Audit(l, l.StartX, l.StartY)
                        : new Cut { Severed = true, RootLost = true, X = l.StartX, Y = l.StartY };
            }
            for (int k = 0; k < arms; k++)
            {
                Arm a = b.Arms[k];
                if (a.Active) _cuts[legs + k] = Audit(a, a.RootX, a.RootY, _m.Chunks.Alive(a.Chunk) ? _m.Chunks.Get(a.Chunk).Id : 0);
            }
            for (int k = 0; k < legs; k++)
                if (b.Legs[k].Alive) SettleLeg(b, b.Legs[k], _cuts[k], cx, cy);
            for (int k = 0; k < arms; k++)
                if (b.Arms[k].Active) SettleArm(b, b.Arms[k], _cuts[legs + k]);
        }

        void SettleLeg(BossState b, Leg l, in Cut cut, double cx, double cy)
        {
            LimbDef d = l.Def;
            Wear w = Clear(l, cx, cy, d.InsulateR);
            bool burnt = BurntOut(d, w), forced = l.ForceCut;
            l.ForceCut = false;
            if (!cut.Severed && !burnt)
            {
                l.Heat = Math.Max(0, w.Heat - 2);
                return;
            }
            l.Alive = false;
            l.RegrowTime = RegrowBase(b) + (l.Fertile ? 0 : d.RegrowBare) + (burnt ? d.RegrowBurnt : 0);
            if (d.GuardR > 0 && !forced && !cut.RootLost && DMath.Hypot(cut.X - l.TipX, cut.Y - l.TipY) < d.GuardR)
            {
                l.RegrowTime = d.GuardRegrow;                           // đứt sát thân, trong vỏ: mọc lại gần như ngay
                if (d.GuardHold != 0) l.HoldTime = d.GuardRegrow + d.GuardHold;
            }
            _fx.Spark(cut.X, cut.Y, 10, burnt ? d.BurnRgb : d.CutRgb, -24);
            _fx.Ring(cut.X, cut.Y, 12, burnt ? d.BurnRgb : d.CutRingRgb);
        }

        void SettleArm(BossState b, Arm arm, in Cut cut)
        {
            LimbDef d = arm.Def;
            Wear w = Clear(arm);
            if (!cut.Severed && !BurntOut(d, w))
            {
                arm.Heat = Math.Max(0, w.Heat - 2);
                return;
            }
            _fx.Spark(cut.X, cut.Y, 10, d.CutRgb, -24);
            _fx.Ring(cut.X, cut.Y, 14, d.CutRingRgb);
            DropHeld(b, arm, d.SeverKeep, d.SeverFall, true);
            Unbind(arm);
            arm.Chunk = arm.Bound = Entity.None;
            arm.Active = false;
            if (b.Move == null || !b.Move.Def.Arms) return;
            ReleaseArms(b, true);                                       // tay đứt giữa đòn: rơi vật, hủy đòn
            b.Move = null;
            b.Cooldown = d.InterruptCooldown;
            b.Tell = d.InterruptTell;
        }

        void Unbind(Arm arm)
        {
            if (arm.Def.Binds is Status s && _a.IsAlive(arm.Bound)) _a.Statuses.Get(arm.Bound).Remove(s);
        }

        // ---------------------------------------------------------------- buông
        /// <summary>Tay buông khối đang cầm. loose: khối mất chủ và gần như rơi thẳng. Đang giằng co mà buông thì thua.</summary>
        void DropHeld(BossState b, Arm arm, double keep, double fall, bool loose)
        {
            Entity e = arm.Chunk;
            if (!_m.Chunks.Alive(e)) return;
            Entity me = b.Self;
            ref ChunkGrip g = ref _e.Grip.Of(e);
            if (g.Tug && g.Holder == me)
            {
                _e.Grip.Win(e, g.Challenger, me, true);
                return;
            }
            ref Chunk c = ref _m.Chunks.Get(e);
            if (c.HeldBy != me) return;
            c.HeldBy = Entity.None;
            if (!loose) return;
            c.Owner = Entity.None;
            c.Vx *= keep;
            c.Vy = DMath.Max(fall, c.Vy * keep);
        }

        public void ReleaseArms(BossState b, bool loose)
        {
            foreach (Arm arm in b.Arms)
            {
                Clear(arm);
                arm.Active = false;
                DropHeld(b, arm, arm.Def.ReleaseKeep, arm.Def.ReleaseFall, loose);
                arm.Chunk = Entity.None;
                if (loose) Unbind(arm);
                arm.Bound = Entity.None;
            }
        }

        /// <summary>Boss gục: thả hết, xoá mọi pixel chi.</summary>
        internal void ReleaseAll(BossState b)
        {
            ReleaseArms(b, true);
            foreach (Leg l in b.Legs)
            {
                Clear(l);
                l.Alive = false;
            }
            b.Tell = "";
        }

        // ---------------------------------------------------------------- hồi chân, bước chân
        internal void RegrowAndStep(BossState b, double cx, double cy, double dt)
        {
            foreach (Leg l in b.Legs)
            {
                LimbDef d = l.Def;
                if (!l.Alive)
                {
                    l.RegrowTime -= dt;
                    if (l.RegrowTime > 0 || b.Stagger > d.RegrowMaxStagger) continue;
                    double reach = l.BurstReach != 0 ? l.BurstReach : d.ReachRegrow;
                    if ((l.BurstUp != 0 && FindFoothold(d, cx, cy, l.Side, l.Slot, reach, out Foothold f, l.BurstUp))
                        || FindFoothold(d, cx, cy, l.Side, l.Slot, reach, out f))
                    {
                        Plant(l, f);
                        l.Heat = 0;
                        l.StretchTime = l.BurstStretch;
                        _fx.Spark(f.FootX, f.FootY, 5, d.RegrowRgb, -14);
                    }
                    else l.RegrowTime = d.RegrowRetry;
                    l.BurstReach = l.BurstStretch = l.BurstUp = 0;
                }
                else if (l.StretchTime > 0) l.StretchTime -= dt;        // vừa phóng chân xa: cho căng một lúc
                else if (DMath.Hypot(l.FootX - cx, l.FootY - cy) > b.Numbers.StepReach)
                {
                    if (FindFoothold(d, cx, cy, l.Side, l.Slot, d.ReachStep, out Foothold f)) Plant(l, f);
                    else
                    {
                        l.Alive = false;
                        l.RegrowTime = d.RegrowLost;
                    }
                }
            }
        }

        /// <summary>Tự bứt bỏ một chân. burnt: hồi lâu hơn, như chân cháy.</summary>
        internal bool Shed(BossState b, Leg l, bool burnt)
        {
            if (!l.Alive) return false;
            LimbDef d = l.Def;
            Clear(l);
            l.Alive = false;
            l.RegrowTime = RegrowBase(b) + (l.Fertile ? 0 : d.RegrowBare) + (burnt ? d.RegrowBurnt : 0);
            _fx.Spark(l.KneeX, l.KneeY, 10, burnt ? d.BurnRgb : d.CutRgb, -24);
            _fx.Ring(l.KneeX, l.KneeY, 12, burnt ? d.BurnRgb : d.CutRingRgb);
            return true;
        }

        /// <summary>Mọc lại ngay tối đa n chân đã đứt, chân bám đất màu mỡ trước.</summary>
        internal int RegrowNow(BossState b, double n, double reach, double stretch, double up)
        {
            int k = 0;
            for (int pass = 0; pass < 2; pass++)
                foreach (Leg l in b.Legs)
                {
                    if (l.Alive || l.Fertile != (pass == 0)) continue;
                    if (k >= n) return k;
                    l.RegrowTime = 0;
                    l.BurstReach = reach;
                    l.BurstStretch = stretch;
                    l.BurstUp = up;
                    k++;
                }
            return k;
        }

        /// <summary>Công cụ thử nghiệm: chặt ngang gối, giống một nhát chém thật.</summary>
        internal void CutAtKnee(Leg l, int sparks, int rgb)
        {
            int kx = DMath.Round(l.KneeX), ky = DMath.Round(l.KneeY);
            l.ForceCut = true;
            for (int y = ky - 5; y <= ky + 5; y++) for (int x = kx - 5; x <= kx + 5; x++)
                    if (_g.At(x, y) == l.Def.Material) _g.Set(y * GW + x, 0);
            _fx.Spark(kx, ky, sparks, rgb, -25);
        }

        /// <summary>Ô chi còn sống: boss giữ chi bằng cơ, nên bộ giải kết cấu không tính tải và không bẻ.</summary>
        internal void Collect(BossState b, List<int> into)
        {
            foreach (Leg l in b.Legs) Collect(l, into);
            foreach (Arm arm in b.Arms) Collect(arm, into);
        }

        void Collect(Limb v, List<int> into)
        {
            for (int k = 0; k < v.Cells.Count; k++)
                if (_g.Mat[v.Cells[k]] == v.Def.Material) into.Add(v.Cells[k]);
        }
    }
}
