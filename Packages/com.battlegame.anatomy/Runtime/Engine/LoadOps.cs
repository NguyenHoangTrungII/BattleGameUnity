using System;
using System.Collections.Generic;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Trọng lượng truyền dọc cơ thể: đầu và tay dồn xuống mình, mình dồn xuống đùi, cẳng chân, bàn chân. Xương gánh chính, cơ đỡ thêm.
    /// Quá tải lâu thì mỏi rồi gãy kín dưới da; chi treo quá nặng thì đứt ở khớp.
    /// </summary>
    sealed class LoadOps
    {
        readonly BodyWorld _w;
        readonly List<int> _seamCells = new List<int>();
        public LoadOps(BodyWorld w) { _w = w; }

        double _scale;
        bool _broke;

        public void Step(LivingBody b, double dt)
        {
            if (!b.Alive) return;
            _scale = dt * 16;
            _broke = false;
            PartSet p = b.Parts;
            double head = Press(b, p.Head, 0);
            p.Cloak.OverloadedCount = 0;                                // áo choàng treo trên vai, không phải cột chịu nén
            double front = Arm(b, Side.Front), back = Arm(b, Side.Back);
            double torso = Press(b, p.Torso, head + (front + back) * .7);
            Legs(b, torso);
            foreach (BodyPart part in p.Order) _broke |= TearOff(b, part);

            if (_broke)
            {
                _w.Connectivity.Solve(b, new Point(b.Vx * .2, 8));
                _w.Host.Note("GÃY VÌ QUÁ TẢI", b.X, b.Y + 4, 0xff5c6c);
            }
            else _w.Skeleton.SyncJoints(b);
        }

        /// <summary>Tay treo trên vai: mỗi đoạn chỉ truyền lên một phần.</summary>
        double Arm(LivingBody b, Side side)
        {
            double hand = Press(b, b.Parts.Hand[side], 0);
            double forearm = Press(b, b.Parts.Forearm[side], hand * .4);
            return Press(b, b.Parts.UpperArm[side], forearm * .5);
        }

        void Legs(LivingBody b, double torso)
        {
            Locomotion loc = b.Locomotion;
            bool front = _w.Skeleton.LegSupport(b, Side.Front) >= 0.35;
            bool back = _w.Skeleton.LegSupport(b, Side.Back) >= 0.35;
            int standing = b.Ground ? (front ? 1 : 0) + (back ? 1 : 0) : 0;
            double shock = Max(0, loc.LandingShock) * 0.24;
            double total = standing > 0 ? torso + shock : 0;
            double frontShare = standing == 2 ? 0.5 : front ? 1.0 : 0.0;
            double backShare = standing == 2 ? 0.5 : back ? 1.0 : 0.0;
            double fnFront = loc.FrontFoot.Fn, fnBack = loc.BackFoot.Fn;
            if (standing == 2 && fnFront + fnBack > 1)    // chia theo lực thật ở hai bàn chân, nên né chân đau thì chân đó nhẹ đi
            {
                frontShare = fnFront / (fnFront + fnBack);
                backShare = fnBack / (fnFront + fnBack);
            }
            Leg(b, Side.Front, front, total * frontShare, loc.Gait.StepShock.Front * 0.24);
            Leg(b, Side.Back, back, total * backShare, loc.Gait.StepShock.Back * 0.24);
        }

        void Leg(LivingBody b, Side side, bool ok, double load, double step)
        {
            double thigh = Press(b, b.Parts.Thigh[side], ok ? load + step * 0.65 : 0);
            double shin = Press(b, b.Parts.Shin[side], ok ? thigh + step * 0.30 : 0);
            Press(b, b.Parts.Foot[side], ok ? shin : 0);
        }

        /// <summary>Đè <paramref name="top"/> kg lên đoạn thân từ phía trên. Trả về tải truyền tiếp xuống dưới.</summary>
        double Press(LivingBody b, BodyPart p, double top) => Press(p, top, b.Vx);

        double Press(MicroGrid g, double top, double velX)
        {
            TissueOps tissue = _w.Tissue;
            TissueDef[] def = _w.Def.Tissues;
            int dens = g.Dens, d2 = dens * dens;
            double running = top, tired = 0;
            int overloaded = 0, live = 0;
            bool visible = false;
            for (int y = 0; y < g.H; y++)
            {
                double weight = 0, bone = 0, soft = 0;
                int row = y * g.W, count = 0;
                for (int i = row; i < row + g.W; i++)
                {
                    byte lv = g.Layer[i];
                    if (lv == Tissue.Empty) continue;
                    weight += (def[lv].Weight + tissue.WaterWeight(lv, g.Wet[i])) / d2;
                    double cap = tissue.Cap(g, i) / dens;
                    if (def[lv].Structural) bone += cap;
                    else if (lv != Tissue.Cloth) soft += cap;
                    count++;
                }
                if (count == 0) continue;
                running += weight;
                bool skeleton = bone > 1e-3;
                double ratio = running / (skeleton ? bone + 0.35 * soft : Max(1.0, soft * 1.15));
                for (int x = 0; x < g.W; x++)
                {
                    int i = row + x;
                    byte lv = g.Layer[i];
                    if (lv == Tissue.Empty) continue;
                    if (Strain(g, x, y, Share(lv, def[lv], skeleton, ratio), velX, ref overloaded, ref visible)) continue;
                    tired += g.Fatigue[i];
                    live++;
                }
            }
            g.OverloadedCount = overloaded;
            g.AvgFatigue = live > 0 ? tired / live : 0;
            if (visible) g.Version++;
            return running;
        }

        /// <summary>Ô này gánh bao nhiêu phần tải của hàng. Vải không gánh gì cho tới khi xương bên dưới đã hỏng.</summary>
        static double Share(byte lv, TissueDef t, bool skeleton, double ratio)
        {
            if (lv == Tissue.Cloth) return !skeleton || ratio > 1.25 ? ratio : 0;
            return !skeleton || t.Structural ? ratio : ratio * 0.28;
        }

        /// <summary>Tích ứng suất và mệt mỏi cho một ô. True = ô vừa gãy.</summary>
        bool Strain(MicroGrid g, int x, int y, double share, double velX, ref int overloaded, ref bool visible)
        {
            int i = y * g.W + x;
            double cap = _w.Tissue.Cap(g, i);
            double load = Max(g.Load[i] * .68, share * cap);
            double ratio = load / cap;
            g.Load[i] = (float)load;
            int old = g.Stress[i];
            int stress = Math.Max(Round(old * .84), Clamp(Round(ratio * 170), 0, 255));
            if (stress != old)
            {
                g.Stress[i] = (byte)stress;
                visible |= stress >= 128 || old >= 128;
            }
            double was = g.Fatigue[i];
            if (ratio > 1.0)
            {
                overloaded++;
                g.Fatigue[i] = (float)Min(255, was + ((ratio - 1) * 58 + 5) * (1 - _w.Def.Tissues[g.Layer[i]].Flex) * _scale);
                visible |= (int)g.Fatigue[i] != (int)was;
                if (ratio <= 1.65 && g.Fatigue[i] < 200) return false;
                _w.Tissue.Break(g, x, y, velX * .3, -10, 0);
                return _broke = true;
            }
            if (was > 0 && ratio < .72 && was < 130)
            {
                g.Fatigue[i] = (float)Max(0, was - .8 * _scale);
                visible |= was > 20 != g.Fatigue[i] > 20 || Abs(was - g.Fatigue[i]) >= 4;
            }
            return false;
        }

        /// <summary>Đoạn thân quá nặng so với các mối nối còn lại ở khớp thì đứt ra.</summary>
        bool TearOff(LivingBody b, BodyPart p)
        {
            if (p.Id == PartId.Torso || p.Id == PartId.Cloak || p.LiveCount < 4) return false;
            double pull = p.LiveWeight / (p.Dens * p.Dens) * (p.Id == PartId.Head ? 0.55 : 0.72);
            double hold = 0;
            _seamCells.Clear();
            Seam[] seams = b.Plan.Seams;
            for (int k = 0; k < seams.Length; k++)
            {
                if (seams[k].PartB != p.Idx || b.SeamAlive[k] == 0) continue;
                if (b.Parts.Order[seams[k].PartA].Layer[seams[k].CellA] == 0 || p.Layer[seams[k].CellB] == 0) continue;
                hold += _w.Tissue.Tension(p, seams[k].CellB) / p.Dens;
                _seamCells.Add(seams[k].CellB);
            }
            if (_seamCells.Count == 0 || hold <= 0 || pull <= hold) return false;
            double ratio = pull / hold;
            bool torn = false;
            foreach (int c in _seamCells)
            {
                p.Stress[c] = 255;
                p.Fatigue[c] = (float)Min(255, p.Fatigue[c] + ((ratio - 1) * 75 + 14) * _scale);
                p.Version++;
                if (ratio <= 1.75 && p.Fatigue[c] < 200) continue;
                _w.Tissue.Break(p, c % p.W, c / p.W, b.Vx * .3, 10, 3.5);
                torn = true;
            }
            return torn;
        }

        /// <summary>Mảnh rời chỉ phải tính khi đang cháy, ướt hoặc đang quá tải.</summary>
        public void StepPieces(double dt)
        {
            _scale = dt * 16;
            for (int k = _w.Pieces.Count - 1; k >= 0; k--)
            {
                RigidPiece r = _w.Pieces[k];
                if (r.Dead || !r.Awake && r.OverloadedCount == 0) continue;
                _broke = false;
                Press(r, 0, r.Vx);
                if (_broke) _w.Connectivity.SolvePiece(r, new Point(0, 12));
            }
        }
    }
}
