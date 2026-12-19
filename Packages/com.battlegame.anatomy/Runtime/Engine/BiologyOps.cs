using System.Collections.Generic;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Sự sống của từng ô và của cả người: chảy máu, ướt, cháy, thở, và còn đứng hay đã phải bò.</summary>
    sealed class BiologyOps
    {
        readonly BodyWorld _w;
        public BiologyOps(BodyWorld w) { _w = w; }

        // ------------------------------------------------------------------------------------------------ sức khoẻ chung
        /// <summary>Còn mấy chân, mấy tay dùng được → đứng, què, bò hay nằm bất động; và còn bao nhiêu sức đi.</summary>
        public void Evaluate(LivingBody b)
        {
            if (!b.Alive)
            {
                b.Posture = Posture.Dead;
                b.MoveCap = 0;
                return;
            }
            double frontLeg = _w.Skeleton.LegSupport(b, Side.Front);
            double backLeg = _w.Skeleton.LegSupport(b, Side.Back);
            double frontArm = _w.Skeleton.ArmSupport(b, Side.Front);
            double backArm = _w.Skeleton.ArmSupport(b, Side.Back);
            int legs = (frontLeg >= 0.35 ? 1 : 0) + (backLeg >= 0.35 ? 1 : 0);
            double breath = b.Oxygen < 45 ? Clamp(.55 + b.Oxygen / 45 * .45, .55, 1) : 1;
            if (legs == 2)
            {
                b.Posture = Posture.Stand;
                b.MoveCap = Clamp(0.45 + 0.55 * ((frontLeg + backLeg) * 0.5), 0.45, 1) * breath;
            }
            else if (legs == 1)
            {
                b.Posture = Posture.Limp;
                b.MoveCap = (0.28 + 0.16 * Max(frontLeg, backLeg)) * breath;
            }
            else if (frontArm >= 0.30 || backArm >= 0.30)
            {
                b.Posture = Posture.Crawl;
                b.MoveCap = Clamp(0.12 + 0.08 * (frontArm + backArm), 0.12, 0.28) * breath;
            }
            else
            {
                b.Posture = Posture.Immobile;
                b.MoveCap = 0;
            }
        }

        // ------------------------------------------------------------------------------------------------ lửa, nước, giáp đá, hồi phục
        /// <summary>Nung nóng một vùng tròn.</summary>
        public bool Heat(MicroGrid g, double wx, double wy, double radius, double power)
        {
            var brush = new Brush(g, wx, wy, radius);
            if (!brush.Touches) return false;
            bool touched = false;
            for (int y = brush.Y0; y <= brush.Y1; y++)
                for (int x = brush.X0; x <= brush.X1; x++)
                {
                    int i = y * g.W + x;
                    double d2 = brush.Distance2(x, y);
                    if (d2 > brush.R2 || g.Layer[i] == 0) continue;
                    g.Heat[i] = (float)Min(255, g.Heat[i] + power * (.5 + .5 * (1 - Sqrt(d2) / brush.R)));
                    touched = true;
                }
            if (touched) Wake(g);
            return touched;
        }

        /// <summary>Tạt nước một vùng tròn: dập nóng, thấm vào da thịt và vải.</summary>
        public bool Wet(MicroGrid g, double wx, double wy, double radius, double amount)
        {
            var brush = new Brush(g, wx, wy, radius);
            if (!brush.Touches) return false;
            IBodyHost host = _w.Host;
            bool touched = false;
            for (int y = brush.Y0; y <= brush.Y1; y++)
                for (int x = brush.X0; x <= brush.X1; x++)
                {
                    int i = y * g.W + x;
                    if (brush.Distance2(x, y) > brush.R2 || g.Layer[i] == 0) continue;
                    touched = true;
                    g.Wet[i] = (float)Min(255, g.Wet[i] + amount);
                    if (g.Heat[i] <= 50) continue;
                    g.Heat[i] = (float)Max(0, (double)g.Heat[i] - 125);
                    if (host.Random() >= .2) continue;
                    Point p = g.ToWorld(x, y);
                    host.Splash(Spray.Steam, p.X, p.Y, (host.Random() - .5) * 14, -22);
                }
            if (touched) Wake(g);
            return touched;
        }

        void Wake(MicroGrid g)
        {
            _w.Tissue.WeighWater(g);
            g.Awake = true;
            g.Version++;
        }

        struct Slot
        {
            public BodyPart Part;
            public int X, Y, I;
            public double D;
        }

        readonly List<Slot> _slots = new List<Slot>();

        /// <summary>Đắp đá lên thân quanh một điểm, từ chỗ gần nhất ra. Trả về số ô đã đắp.</summary>
        public int CoatStone(LivingBody b, double wx, double wy, double radius, int quota = 16)
        {
            if (!b.Alive) return 0;
            _slots.Clear();
            foreach (BodyPart p in b.Parts.Order)
            {
                if (p.Id == PartId.Cloak) continue;
                LocalPoint at = p.ToLocal(wx, wy);
                double r = radius * p.Dens;
                int x0 = System.Math.Max(0, Floor(at.Lx - r));
                int x1 = System.Math.Min(p.W - 1, Ceil(at.Lx + r));
                int y0 = System.Math.Max(0, Floor(at.Ly - r));
                int y1 = System.Math.Min(p.H - 1, Ceil(at.Ly + r));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        double d2 = (x - at.Lx) * (x - at.Lx) + (y - at.Ly) * (y - at.Ly);
                        if (d2 > r * r || p.Layer[y * p.W + x] != 0) continue;
                        _slots.Add(new Slot { Part = p, X = x, Y = y, I = y * p.W + x, D = d2 / (p.Dens * p.Dens) });
                    }
            }
            _slots.Sort((a, c) =>
                a.D != c.D ? a.D.CompareTo(c.D) : a.Part.Id != c.Part.Id ? a.Part.Id.CompareTo(c.Part.Id) : a.I.CompareTo(c.I));
            int placed = 0;
            foreach (Slot s in _slots)
            {
                if (placed >= quota) break;
                BodyPart p = s.Part;
                if (!HasLiveNeighbor(b, p, s.X, s.Y) || p.OrigLayer[s.I] == 0 && _w.Host.Random() > .32) continue;
                int shade = ((s.X * 13 + s.Y * 29) & 15) - 7;
                Put(p, s.I, Tissue.Stone, (byte)(106 + shade), (byte)(114 + shade), (byte)(154 + shade));
                p.Version++;
                placed++;
            }
            if (placed > 0) _w.Connectivity.Refresh(b);
            return placed;
        }

        static void Put(BodyPart p, int i, byte layer, byte r, byte g, byte b)
        {
            p.Layer[i] = layer;
            p.R[i] = r;
            p.G[i] = g;
            p.B[i] = b;
            p.Load[i] = p.Fatigue[i] = p.Heat[i] = p.Wet[i] = p.Soot[i] = p.Bleed[i] = 0;
            p.Stress[i] = p.Exposed[i] = 0;
            p.AirDirty = true;
        }

        static bool HasLiveNeighbor(LivingBody b, BodyPart p, int x, int y)
        {
            int w = p.W, i = y * w + x;
            if (x > 0 && p.Layer[i - 1] != 0 || x < w - 1 && p.Layer[i + 1] != 0) return true;
            if (y > 0 && p.Layer[i - w] != 0 || y < p.H - 1 && p.Layer[i + w] != 0) return true;
            BodyPlan plan = b.Plan;
            int[] near = plan.SeamNeighbors[p.Plan.Offset + i];
            int[] seam = plan.SeamIndex[p.Plan.Offset + i];
            for (int k = 0; k < near.Length; k++)
                if (b.SeamAlive[seam[k]] != 0 && b.Parts.Order[plan.NodePart[near[k]]].Layer[plan.NodeCell[near[k]]] != 0) return true;
            return false;
        }

        /// <summary>Chữa lành quanh một điểm: mô mọc lại từ chỗ còn sống, mối nối dính lại, thêm máu và hơi.</summary>
        public bool Heal(LivingBody b, double wx, double wy, double radius)
        {
            if (!b.Alive) return false;
            b.Blood = Min(100, b.Blood + 1.8);
            b.Oxygen = Min(100, b.Oxygen + 1.8);
            double reach = radius + 2.5;
            bool changed = false;
            foreach (BodyPart p in b.Parts.Order) changed |= HealPart(b, p, wx, wy, reach);
            Seam[] seams = b.Plan.Seams;
            for (int k = 0; k < seams.Length; k++)
            {
                if (b.SeamAlive[k] != 0) continue;
                BodyPart pa = b.Parts.Order[seams[k].PartA];
                BodyPart pb = b.Parts.Order[seams[k].PartB];
                if (pa.Layer[seams[k].CellA] == 0 || pb.Layer[seams[k].CellB] == 0) continue;
                Point at = pa.ToWorld(seams[k].CellA % pa.W, seams[k].CellA / pa.W);
                if (Hypot(at.X - wx, at.Y - wy) > reach) continue;
                b.SeamAlive[k] = 1;
                changed = true;
            }
            if (changed) _w.Connectivity.Refresh(b);
            else _w.Skeleton.SyncJoints(b);
            return changed;
        }

        bool HealPart(LivingBody b, BodyPart p, double wx, double wy, double reach)
        {
            LocalPoint at = p.ToLocal(wx, wy);
            double r = reach * p.Dens;
            if (at.Lx < -r || at.Lx >= p.W + r || at.Ly < -r || at.Ly >= p.H + r) return false;
            bool grown = false, visible = false;
            for (int y = 0; y < p.H; y++)
                for (int x = 0; x < p.W; x++)
                {
                    if ((x - at.Lx) * (x - at.Lx) + (y - at.Ly) * (y - at.Ly) > r * r) continue;
                    int i = y * p.W + x;
                    if (p.Layer[i] != 0) visible |= Soothe(p, i);
                    else if (p.OrigLayer[i] != 0 && HasLiveNeighbor(b, p, x, y) && _w.Host.Random() < .42)
                    {
                        Put(p, i, p.OrigLayer[i], p.Plan.R[i], p.Plan.G[i], p.Plan.B[i]);
                        p.StumpOpen[i] = 0;
                        grown = visible = true;
                    }
                }
            if (visible) p.Version++;
            return grown;
        }

        static bool Soothe(BodyPart p, int i)
        {
            bool visible = p.Fatigue[i] > 0 || p.Heat[i] > 0 || p.Soot[i] > 0 || p.Bleed[i] > 0;
            p.Fatigue[i] = (float)Max(0, (double)p.Fatigue[i] - 35);
            p.Heat[i] = (float)Max(0, (double)p.Heat[i] - 45);
            p.Soot[i] = (float)Max(0, (double)p.Soot[i] - 40);
            p.Bleed[i] = 0;
            if (p.Fatigue[i] >= 10) return visible;
            p.Exposed[i] = 0;
            if (p.StumpOpen[i] != 0)                                    // mặt cắt đã liền da
            {
                p.StumpOpen[i] = 0;
                p.AirDirty = true;
            }
            return visible;
        }

        // ------------------------------------------------------------------------------------------------ mỗi khung
        double _dt, _velX;
        int _bleeders, _melted;
        bool _lost, _active, _visible;

        public void Step(LivingBody b, double dt)
        {
            if (!b.Alive) return;
            int bleeders = 0;
            bool lost = false;
            foreach (BodyPart p in b.Parts.Order)
            {
                StepCells(p, b, dt, b.Vx);
                lost |= _lost;
                bleeders += _bleeders;
            }
            if (bleeders > 0)
            {
                b.Blood = Max(0, b.Blood - Min(5.2, bleeders * .045) * dt);
                lost |= b.Blood <= 0;
            }
            lost |= Breathe(b, dt);
            if (lost) _w.Connectivity.Solve(b);
            else
            {
                _w.Skeleton.SyncJoints(b);
                Evaluate(b);
            }
        }

        /// <summary>Hết hơi dần khi đầu ngập nước hoặc phổi hỏng. True = vừa cạn.</summary>
        bool Breathe(LivingBody b, double dt)
        {
            bool under = _w.Host.IsWater(b.Parts.Head.Wx, b.Parts.Head.Wy - 1);
            if (b.LungFrac < .35 || under)
            {
                double drain = (under ? 9.5 : 0) + (b.LungFrac < .35 ? (1 - b.LungFrac / .35) * 10 + 3.5 : 0);
                b.Oxygen = Max(0, b.Oxygen - drain * dt);
                return b.Oxygen <= 0;
            }
            bool sprinting = b.Locomotion.Gait.SprintFrac > 0.35 && Abs(b.Vx) > 32;
            if (b.Oxygen < 100 && !sprinting) b.Oxygen = Min(100, b.Oxygen + 8 * b.LungFrac * (Abs(b.Vx) < 18 ? 1.0 : 0.38) * dt);
            return false;
        }

        /// <summary>Một khung của các ô trong lưới. <paramref name="b"/> = null với mảnh rời (không truyền nhiệt qua khớp).</summary>
        public bool StepCells(MicroGrid g, LivingBody b, double dt, double velX)
        {
            _bleeders = _melted = 0;
            _lost = _active = _visible = false;
            if (!g.Awake || g.LiveCount == 0) return false;
            _dt = dt;
            _velX = velX;
            for (int y = 0; y < g.H; y++)
                for (int x = 0; x < g.W; x++)
                {
                    int i = y * g.W + x;
                    if (g.Layer[i] == 0) continue;
                    if (g.Bleed[i] > 0) Bleed(g, x, y, i);
                    if (g.Wet[i] > 0) Soak(g, x, y, i);
                    if (g.Heat[i] > 0) Burn(g, b, x, y, i);
                }
            _w.Tissue.WeighWater(g);
            g.Awake = _active;
            if (_visible) g.Version++;
            if (_melted > 0 && _w.Host.Random() < .35) _w.Host.Note("MỠ CHẢY THÀNH DẦU", g.Wx, g.Wy, 0xf4d35e);
            return _lost;
        }

        void Bleed(MicroGrid g, int x, int y, int i)
        {
            if (g.Heat[i] >= _w.Def.Tissues[g.Layer[i]].IgniteAt && g.Wet[i] < 20)    // đang cháy: vết thương bị đốt kín
            {
                g.Bleed[i] = 0;
                _visible = true;
                return;
            }
            if (!_w.Tissue.IsOpenWound(g, x, y))
            {
                g.Bleed[i] = 0;
                _visible |= g.Exposed[i] != 0;
                g.Exposed[i] = 0;
                return;
            }
            double was = g.Bleed[i];
            g.Bleed[i] = (float)Max(0, was - _dt * .48);
            _bleeders++;
            _active |= g.Bleed[i] > 0;
            _visible |= was > .5 != g.Bleed[i] > .5;
            IBodyHost host = _w.Host;
            if (host.Random() >= .02) return;
            Point p = g.ToWorld(x, y);
            host.Splash(Spray.Blood, p.X, p.Y, _velX * .2 + (host.Random() - .5) * 14, 4 - host.Random() * 10);
        }

        void Soak(MicroGrid g, int x, int y, int i)
        {
            IBodyHost host = _w.Host;
            int was = (int)g.Wet[i] >> 4;
            if (g.Heat[i] > 20)
            {
                g.Heat[i] = (float)Max(0, g.Heat[i] - g.Wet[i] * .65);
                g.Wet[i] = (float)Max(0, (double)g.Wet[i] - 20);
                _visible = true;
                if (host.Random() < .14)
                {
                    Point p = g.ToWorld(x, y);
                    host.Splash(Spray.Steam, p.X, p.Y, (host.Random() - .5) * 10, -18);
                }
            }
            g.Wet[i] = (float)Max(0, g.Wet[i] - 4.5 * _dt);
            if (g.Soot[i] > 0)
            {
                g.Soot[i] = (float)Max(0, g.Soot[i] - 40 * _dt);
                _visible = true;
            }
            if (g.Bleed[i] > 0) g.Bleed[i] = (float)Max(0, g.Bleed[i] - 1.5 * _dt);
            if (g.Wet[i] > 115 && host.Random() < .004)
            {
                g.Wet[i] = (float)((double)g.Wet[i] - 28);
                Point p = g.ToWorld(x, y);
                host.Splash(Spray.Water, p.X, p.Y, _velX * .2 + (host.Random() - .5) * 8, 12);
            }
            _visible |= was != (int)g.Wet[i] >> 4;
            _active |= g.Wet[i] > 0;
        }

        void Burn(MicroGrid g, LivingBody b, int x, int y, int i)
        {
            IBodyHost host = _w.Host;
            byte lv = g.Layer[i];
            double was = g.Heat[i];
            if (was > 55 && host.Random() < .32)
            {
                Conduct(g, x, y, was);
                if (b != null) ConductSeam(b, (BodyPart)g, i);
            }
            if (g.Heat[i] >= _w.Def.Tissues[lv].IgniteAt && g.Wet[i] < 20 && Char(g, x, y, i, lv)) return;
            g.Heat[i] = (float)Max(0, g.Heat[i] - (lv == Tissue.Cloth && g.Heat[i] > 140 ? 4 : 18) * _dt);
            if (was > 78 || g.Heat[i] > 78) _visible |= (int)was >> 3 != (int)g.Heat[i] >> 3;
            _active |= g.Heat[i] > 0;
        }

        /// <summary>Nhiệt lan sang một ô kề chọn ngẫu nhiên.</summary>
        void Conduct(MicroGrid g, int x, int y, double heat)
        {
            int dir = (int)(_w.Host.Random() * 4);
            int nx = x + (dir == 1 ? -1 : dir == 2 ? 1 : 0);
            int ny = y + (dir == 0 ? -1 : dir == 3 ? 1 : 0);
            if (nx < 0 || nx >= g.W || ny < 0 || ny >= g.H) return;
            int j = ny * g.W + nx;
            byte lv = g.Layer[j];
            if (lv == 0 || g.Heat[j] >= heat) return;
            double rate = lv == Tissue.Cloth ? .36 : lv == Tissue.Fat ? .14 : lv == Tissue.Stone ? .1 : .24;
            g.Heat[j] = (float)Min(255, g.Heat[j] + (heat - g.Heat[j]) * rate);
            _active = true;
        }

        static void ConductSeam(LivingBody b, BodyPart p, int i)
        {
            BodyPlan plan = b.Plan;
            int[] near = plan.SeamNeighbors[p.Plan.Offset + i];
            int[] seam = plan.SeamIndex[p.Plan.Offset + i];
            for (int k = 0; k < near.Length; k++)
            {
                if (b.SeamAlive[seam[k]] == 0) continue;
                BodyPart q = b.Parts.Order[plan.NodePart[near[k]]];
                int c = plan.NodeCell[near[k]];
                if (q.Layer[c] == 0 || q.Heat[c] >= p.Heat[i]) continue;
                q.Heat[c] = (float)Min(255, q.Heat[c] + ((double)p.Heat[i] - q.Heat[c]) * .22);
                q.Awake = true;
            }
        }

        /// <summary>Ô đang cháy: ám muội, mỏi dần tới khi rụi. True = vừa cháy rụi.</summary>
        bool Char(MicroGrid g, int x, int y, int i, byte lv)
        {
            IBodyHost host = _w.Host;
            g.Soot[i] = (float)Min(255, g.Soot[i] + 115 * _dt);
            g.Bleed[i] = 0;
            double rate = lv == Tissue.Fat ? 115 : lv == Tissue.Cloth ? 95 : lv == Tissue.Bone || lv == Tissue.Spine ? 28 : 55;
            g.Fatigue[i] = (float)(g.Fatigue[i] + rate * _dt);
            _visible = true;
            if (host.Random() < .05)
            {
                Point p = g.ToWorld(x, y);
                Spray kind = host.Random() < .6 ? Spray.Fire : Spray.Smoke;
                host.Splash(kind, p.X, p.Y, _velX * .15 + (host.Random() - .5) * 14, -22 - host.Random() * 14);
            }
            if (g.Fatigue[i] < 200) return false;
            bool melt = _w.Def.Tissues[lv].Melts;
            if (melt) _melted++;
            _w.Tissue.Break(g, x, y, _velX * .2, -14, 0, melt);
            return _lost = true;
        }
    }
}
