using System;
using Battle.Ecs;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>
    /// Automaton tế bào: rơi, chảy, bốc lên, cháy, truyền nhiệt, phản ứng. Chỉ đọc bảng vật chất và bảng phản ứng — không có
    /// dòng mã nào gọi tên một chất cụ thể, nên thêm chất mới không phải sửa ở đây.
    /// </summary>
    sealed class CellSystem : ISystem
    {
        static readonly int[] Around = { -1, 1, -GW, GW };
        readonly MatterWorld _m;
        readonly CellGrid _g;
        readonly MaterialTable _t;
        readonly SimRandom _rnd;
        readonly byte[] _mat, _life, _heat, _upd, _kind;
        readonly ushort[] _dyn;
        readonly double[] _dens, _move, _cool, _cond;

        public CellSystem(MatterWorld m)
        {
            _m = m;
            _g = m.Cells;
            _t = m.Table;
            _rnd = m.Random;
            _mat = _g.Mat;
            _life = _g.Life;
            _heat = _g.Heat;
            _upd = _g.Upd;
            _dyn = _g.Dyn;
            _kind = _t.Kind;
            _dens = _t.Density;
            _move = _t.MoveChance;
            _cool = _t.Cool;
            _cond = _t.Conduct;
        }

        // Duyệt từ dưới lên; mỗi khung đảo chiều trái/phải để chất lỏng không lệch về một bên. Chỉ duyệt mảng đang thức.
        public void Update(in Tick tick)
        {
            byte stamp = (byte)(tick.Frame % 255 + 1);
            bool flip = (tick.Frame & 1) == 0;
            byte[] awake = _g.Awake;
            for (int ty = TH - 1; ty >= 0; ty--)
            {
                int top = Math.Max(1, ty * TS);
                int bottom = Math.Min(GH - 2, ty * TS + TS - 1);
                for (int y = bottom; y >= top; y--) for (int n = 0; n < TW; n++)
                    {
                        int tx = flip ? n : TW - 1 - n;
                        if (awake[ty * TW + tx] == 0) continue;
                        int x0 = tx * TS;
                        for (int k = 0; k < TS; k++)
                        {
                            int x = flip ? x0 + k : x0 + TS - 1 - k;
                            if (x < 4 || x >= GW - 4) continue;
                            int i = y * GW + x;
                            if (_mat[i] == 0 && _heat[i] == 0) continue;    // đường tắt: ô trống nguội không có việc gì
                            Step(y, i, stamp);
                        }
                    }
            }
        }

        void Step(int y, int i, byte stamp)
        {
            if (_upd[i] == stamp) return;
            byte m = _mat[i];
            if (_m.Switches.Heat)
            {
                int h = _heat[i], src = _t.HeatSource[m];
                if (src != 0 && h < src) _heat[i] = (byte)(h = src);
                if (h != 0)
                {
                    if (m == 0) _heat[i] = 0;
                    else
                    {
                        if (h > 12)
                        {
                            double to = h * .88;
                            Conduct(i - 1, to);
                            Conduct(i + 1, to);
                            Conduct(i - GW, to);
                            Conduct(i + GW, to);
                        }
                        if (_rnd.Next() < _cool[m])
                        {
                            _heat[i] = (byte)(h - 1);
                            _g.HeatChanged(i, h, h - 1);
                        }
                        _g.Keep(i);
                        int tk = _t.TransitionOf[m];
                        if (tk >= 0 && h > _t.Transitions[tk].Above && _rnd.Next() < _t.Transitions[tk].Chance)
                        {
                            Transform(i, tk);
                            return;
                        }
                    }
                }
            }
            if (_t.Reacts[m] && React(i, m)) return;
            switch (_kind[m])
            {
                case 3: Powder(i, m, stamp); break;
                case 4: Liquid(i, m, stamp); break;
                case 5: Gas(y, i, m, stamp); break;
                case 6: Flame(i, m, stamp); break;
            }
        }

        // ---------------------------------------------------------------- nhiệt và phản ứng
        void Conduct(int j, double target)
        {
            double c = _cond[_mat[j]];
            if (c == 0) return;
            int h = _heat[j];
            if (!(h + 1 < target)) return;
            int nh = (int)(h + DMath.Max(1, (target - h) * c));
            if (nh > 255) nh = 255;
            _heat[j] = (byte)nh;
            _g.HeatChanged(j, h, nh);
            if (h == 0) _g.Wake(j);
        }

        bool React(int i, byte m)
        {
            int row = m * _t.Count;
            for (int q = 0; q < 4; q++)
            {
                int j = i + Around[q], k = _t.ReactionOf[row + _mat[j]];
                if (k < 0 || _dyn[j] != 0) continue;
                ReactionDef r = _t.Reactions[k];
                if (r.Chance < 1 && _rnd.Next() >= r.Chance) continue;
                if (r.ChangesA)
                {
                    _g.Set(i, r.ATo, _m.RollLife(r.ALife));
                    if (r.AHeat >= 0) _heat[i] = (byte)r.AHeat;
                }
                if (r.ChangesB)
                {
                    _g.Set(j, r.BTo, _m.RollLife(r.BLife));
                    if (r.BHeat >= 0) _heat[j] = (byte)r.BHeat;
                }
                _m.Stats.Reactions[k]++;
                return true;
            }
            return false;
        }

        void Transform(int i, int tk)
        {
            TransitionDef t = _t.Transitions[tk];
            _g.Set(i, t.To, _m.RollLife(t.Life));
            if (t.Releases)
                for (int q = 0; q < 3; q++)
                {
                    int j = q == 0 ? i - GW : q == 1 ? i - 1 : i + 1;
                    if (_g.CanRise(j))
                    {
                        _g.Set(j, t.Release, _rnd.Range(60, 100));
                        break;
                    }
                }
            _m.Stats.Transitions[tk]++;
        }

        // ---------------------------------------------------------------- chuyển động theo thể
        void Powder(int i, byte m, byte stamp)
        {
            if (!_m.Switches.Gravity) return;
            int b = i + GW;
            double d = _dens[m];
            if (_g.CanEnter(b, d))
            {
                Slide(i, b, stamp);
                return;
            }
            if (_rnd.Next() < _move[m])
            {
                int s = _rnd.Next() < .5 ? -1 : 1;
                if (_g.CanEnter(i + s, d) && _g.CanEnter(b + s, d))
                {
                    Slide(i, b + s, stamp);
                    return;
                }
                if (_g.CanEnter(i - s, d) && _g.CanEnter(b - s, d)) Slide(i, b - s, stamp);
            }
        }

        void Slide(int i, int to, byte stamp)
        {
            _g.Swap(i, to, stamp);
            if (_g.IsStatic(i - GW)) _g.Dirty = true;
        }                                                               // cục đá tựa lên đống sỏi vừa mất chỗ tựa

        void Liquid(int i, byte m, byte stamp)
        {
            DecayRule dc = _t.Defs[m].Decay;
            if (dc != null && _rnd.Next() < dc.Chance)                  // dòng mỏng lẻ loi đông lại (dung nham → đá)
            {
                int n = 0;
                if (_mat[i - 1] == m) n++;
                if (_mat[i + 1] == m) n++;
                if (_mat[i - GW] == m) n++;
                if (_mat[i + GW] == m) n++;
                if (n < dc.Below)
                {
                    _g.Set(i, dc.To);
                    if (dc.Heat >= 0) _heat[i] = (byte)dc.Heat;
                    return;
                }
            }
            if (!_m.Switches.Gravity || _rnd.Next() > _move[m]) return;
            int b = i + GW;
            double d = _dens[m];
            if (_g.CanEnter(b, d))
            {
                _g.Swap(i, b, stamp);
                return;
            }
            int s = _rnd.Next() < .5 ? -1 : 1;
            if (_g.CanEnter(i + s, d) && _g.CanEnter(b + s, d))
            {
                _g.Swap(i, b + s, stamp);
                return;
            }
            if (_g.CanEnter(i - s, d) && _g.CanEnter(b - s, d))
            {
                _g.Swap(i, b - s, stamp);
                return;
            }
            for (int q = 0; q < 2; q++)
            {
                int dd = q == 0 ? s : -s, n = 0;
                while (n < _t.Disperse[m] && _g.CanEnter(i + dd * (n + 1), d)) n++;
                if (n > 0)
                {
                    _g.Swap(i, i + dd * n, stamp);
                    return;
                }
            }
        }

        bool Burn(int i)
        {
            int lf = _life[i] - 1;
            _life[i] = (byte)(lf < 0 ? 0 : lf);
            return lf > 0;
        }

        void Gas(int y, int i, byte m, byte stamp)
        {
            if (y <= 2)
            {
                _g.Set(i, 0);
                return;
            }
            if (!Burn(i))
            {
                CondenseRule c = _t.Defs[m].Condense;
                if (c != null && y < c.MaxY && _rnd.Next() < c.Chance) _g.Set(i, c.To); else _g.Set(i, 0);
                return;
            }
            _g.Keep(i);
            int u = i - GW, s = _rnd.Next() < .5 ? -1 : 1;
            if (_rnd.Next() < .45 && _g.CanRise(i + s))
            {
                _g.Swap(i, i + s, stamp);
                return;
            }
            if (_rnd.Next() < _move[m])
            {
                if (_g.CanRise(u + s))
                {
                    _g.Swap(i, u + s, stamp);
                    return;
                }
                if (_g.CanRise(u)) _g.Swap(i, u, stamp);
            }
        }

        void Flame(int i, byte m, byte stamp)
        {
            if (!Burn(i))
            {
                _g.Set(i, 0);
                return;
            }
            _g.Keep(i);
            EmitRule em = _t.Defs[m].Emit;
            if (em != null && _rnd.Next() < em.Chance && _g.CanRise(i - GW)) _g.Set(i - GW, em.To, _m.RollLife(em.Life));
            int s = _rnd.Next() < .5 ? -1 : 1;
            if (_rnd.Next() < _move[m] && _g.CanRise(i - GW))
            {
                _g.Swap(i, i - GW, stamp);
                return;
            }
            if (_rnd.Next() < .2 && _g.CanRise(i + s)) _g.Swap(i, i + s, stamp);
        }
    }

    /// <summary>Chốt tick: các mảng ô dần ngủ lại nếu không còn gì động đậy.</summary>
    sealed class SettleSystem : ISystem
    {
        readonly CellGrid _g;
        public SettleSystem(MatterWorld m) { _g = m.Cells; }

        public void Update(in Tick tick)
        {
            for (int t = 0; t < _g.Awake.Length; t++)
                if (_g.Awake[t] != 0)
                {
                    _g.Awake[t]--;
                    _g.Repaint[t] = 1;
                }
            for (int k = 0; k < _g.OverTiles.Count; k++) _g.Repaint[_g.OverTiles[k]] = 1;
        }
    }
}
