using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>
    /// Kết cấu: mọi ô tĩnh phải nối được về nền móng, và phải chịu nổi tải đè lên. Mảng mất neo thành khối rơi; chỗ quá tải
    /// mỏi dần rồi vỡ; nhịp vươn quá xa thì gãy. Chỉ tính lại khi lưới báo hình dạng hoặc tải đã đổi.
    /// </summary>
    sealed class StructureSystem : ISystem
    {
        /// <summary>Tải lớn nhất một hạt rời chịu được trước khi bị ép phọt ra.</summary>
        const double RubbleCap = 30;
        const int LoadRecheck = 20, OverloadRecheck = 15;

        readonly MatterWorld _m;
        readonly CellGrid _g;
        readonly MaterialTable _t;
        readonly SimRandom _rnd;
        readonly byte[] _mat, _kind, _gnd;
        readonly float[] _load, _hang;
        readonly byte[] _seen = new byte[N], _held = new byte[N];
        readonly int[] _stack = new int[N];
        int _sp;
        readonly float[] _colLoad = new float[GW], _segLoad = new float[GW];
        readonly bool[] _sup = new bool[GW];

        readonly short[] _left = new short[GW], _right = new short[GW], _segOf = new short[GW], _segA = new short[GW],
            _segB = new short[GW];

        readonly List<int> _heldList = new List<int>(), _onRubble = new List<int>(), _piece = new List<int>(), _solid = new List<int>(),
            _fails = new List<int>(), _squeeze = new List<int>();

        readonly List<(int x, int y, bool slab)> _breaks = new List<(int, int, bool)>();

        public StructureSystem(MatterWorld m)
        {
            _m = m;
            _g = m.Cells;
            _t = m.Table;
            _rnd = m.Random;
            _mat = _g.Mat;
            _kind = _t.Kind;
            _gnd = _g.Grounded;
            _load = _g.Load;
            _hang = _g.Hang;
        }

        public void Update(in Tick tick)
        {
            int since = tick.Frame - _g.LastStructFrame;
            if (_g.Dirty && (tick.Frame % 3 == 0 || _g.Urgent))
            {
                _g.Dirty = false;
                _g.Urgent = false;
                _g.LoadDirty = false;
                Analyze(tick.Frame);
            }
            else if ((_g.LoadDirty && since >= LoadRecheck) || (_g.Overloaded > 0 && since >= OverloadRecheck))
            {
                _g.LoadDirty = false;
                Analyze(tick.Frame);
            }
        }

        /// <summary>Ô tĩnh thuộc kết cấu (ô đang được giữ bằng lực ngoài thì không tính).</summary>
        bool Solid(int i) => _kind[_mat[i]] == 2 && _held[i] == 0;

        void Analyze(int frame)
        {
            _m.Stats.StructureRuns++;
            _heldList.Clear();
            for (int k = 0; k < _m.Ports.Held.Count; k++) _m.Ports.Held[k].Collect(_heldList);
            for (int k = 0; k < _heldList.Count; k++) _held[_heldList[k]] = 1;
            Anchor();
            if (_m.Switches.Structure) Carry(frame);
            else
            {
                _g.Overloaded = 0;
                _g.OverTiles.Clear();
            }
            for (int k = 0; k < _heldList.Count; k++) _held[_heldList[k]] = 0;
        }

        // ================================================================ 1. neo: loang từ nền móng, mảng nào không tới được thì rơi
        void Push(int i)
        {
            _seen[i] = 1;
            _stack[_sp++] = i;
        }

        void Flood(List<int> collect)
        {
            while (_sp > 0)
            {
                int i = _stack[--_sp];
                collect?.Add(i);
                int x = i % GW;
                if (x > 0 && _seen[i - 1] == 0 && Solid(i - 1)) Push(i - 1);
                if (x < GW - 1 && _seen[i + 1] == 0 && Solid(i + 1)) Push(i + 1);
                if (i >= GW && _seen[i - GW] == 0 && Solid(i - GW)) Push(i - GW);
                if (i < N - GW && _seen[i + GW] == 0 && Solid(i + GW)) Push(i + GW);
            }
        }

        void Anchor()
        {
            Array.Clear(_seen, 0, N);
            _sp = 0;
            for (int k = 0; k < _g.Bedrock.Count; k++) Push(_g.Bedrock[k]);
            for (int n = 0; n < _m.Bodies.Count; n++)                   // nhân vật đỡ khối trên đầu
            {
                Entity e = _m.Bodies[n];
                ref Body b = ref _m.Bodies.Get(e);
                b.Propping = false;
                if (!_m.IsAlive(e)) continue;
                int y = DMath.Floor(b.Y) - 1;
                if (y < 0) continue;
                for (int x = b.X0; x <= b.X1; x++)
                {
                    int i = y * GW + x;
                    if (i >= 0 && i < N && Solid(i) && _seen[i] == 0)
                    {
                        Push(i);
                        b.Propping = true;
                    }
                }
                b.PropX = DMath.Floor(b.X);
                b.PropY = DMath.Floor(b.Y);
            }
            Flood(null);
            // Mảng tựa trên hạt rời chỉ tính là có chỗ dựa nếu cột hạt đó chạm nền hoặc chạm mảng đã neo. Lặp lại vì mảng vừa
            // neo được có thể đỡ thêm mảng khác.
            _onRubble.Clear();
            for (int i = GW; i < N - GW; i++)
                if (_kind[_mat[i]] == 2 && _seen[i] == 0 && _held[i] == 0 && _g.IsLoose(i + GW)) _onRubble.Add(i);
            bool changed = true;
            for (int pass = 0; changed && pass < 8; pass++)
            {
                changed = false;
                for (int n = 0; n < _onRubble.Count; n++)
                {
                    int i = _onRubble[n];
                    if (_seen[i] != 0) continue;
                    int j = i + GW;
                    while (j < N && _g.IsLoose(j)) j += GW;
                    if (j >= N || _mat[j] == Mat.Bed || (Solid(j) && _seen[j] != 0))
                    {
                        Push(i);
                        changed = true;
                    }
                }
                if (changed) Flood(null);
            }
            for (int i = 0; i < N; i++)
            {
                if (_kind[_mat[i]] != 2 || _seen[i] != 0 || _held[i] != 0) continue;
                _piece.Clear();
                _solid.Clear();
                Push(i);
                Flood(_piece);
                bool tough = false;
                for (int k = 0; k < _piece.Count; k++)
                {
                    int c = _piece[k];
                    if (_mat[c] != Mat.Vine)
                    {
                        _solid.Add(c);
                        tough |= _t.NoCrumble[_mat[c]];
                    }
                }
                if (_solid.Count == 0)
                {
                    for (int k = 0; k < _piece.Count; k++)
                    {
                        int c = _piece[k];
                        _g.Set(c, 0);
                        _m.Fx.Spark(c % GW + .5, c / GW + .5, 1, 0x6ed485, -10, chance: .15);
                    }
                    continue;
                }                                                       // dây leo đứt gốc thì tan
                for (int k = 0; k < _piece.Count; k++)
                    if (_mat[_piece[k]] == Mat.Vine) _g.Set(_piece[k], 0);
                if (_solid.Count < 8 && !tough)
                {
                    for (int k = 0; k < _solid.Count; k++) _g.Set(_solid[k], Mat.Gravel);
                    continue;
                }                                                       // mẩu vụn thì nát
                _m.Chunks.Make(_solid);
            }
        }

        // ================================================================ 2. tải: dồn từ trên xuống các gối đỡ
        /// <summary>Ô ngay dưới (chất mb, vị trí b) có đỡ được không.</summary>
        bool Supports(byte mb, int b) => mb == Mat.Bed || ((_kind[mb] == 2 || _kind[mb] == 3) && _gnd[b] != 0);

        void SetStress(int i, double ratio)
        {
            byte s = (byte)(int)DMath.Min(255, ratio * 170);
            byte o = _g.Stress[i];
            if (o == s) return;
            _g.Stress[i] = s;
            if (s >= 110 || o >= 110) _g.Repaint[TileOf(i)] = 1;        // vết nứt hiện/mất
        }

        void Carry(int frame)
        {
            double scale = DMath.Min(4, DMath.Max(.25, (frame - _g.LastStructFrame) / 15.0));
            _g.LastStructFrame = frame;
            int top = 0;                                                // bỏ qua bầu trời: bắt đầu từ hàng cao nhất có vật nặng
            for (; top < GH - 1; top++)
            {
                int row = top * GW;
                bool any = false;
                for (int x = 4; x < GW - 4; x++)
                {
                    byte m = _mat[row + x];
                    if (m != 0 && _kind[m] != 5 && _kind[m] != 6)
                    {
                        any = true;
                        break;
                    }
                }
                if (any) break;
            }
            Array.Clear(_load, top * GW, N - top * GW);
            Array.Clear(_hang, top * GW, N - top * GW);
            Array.Clear(_colLoad, 0, GW);
            _g.Overloaded = 0;
            _g.OverTiles.Clear();
            _breaks.Clear();
            _fails.Clear();
            _squeeze.Clear();
            HangUp(top);
            PressDown(top, scale);
            for (int k = 0; k < _squeeze.Count; k++)                    // hạt rời bị ép phọt sang hai bên
            {
                int j = _squeeze[k];
                byte mj = _mat[j];
                if (_kind[mj] != 3) continue;
                _g.Set(j, 0);
                _m.Spawn(j % GW + .5, j / GW + .5, mj, (_rnd.Next() < .5 ? -1 : 1) * (60 + _rnd.Next() * 60), -20 - _rnd.Next() * 30);
            }
            if (_breaks.Count > 0)                                      // nhịp gãy: cắt một đường nứt lên xuyên tấm
            {
                for (int k = 0; k < _breaks.Count; k++)
                {
                    (int bx, int by, bool slab) = _breaks[k];
                    int y = by, lim = slab ? 48 : 1;
                    for (int n = 0; y >= 0 && n < lim && Solid(y * GW + bx); n++, y--)
                    {
                        int i = y * GW + bx;
                        _g.Set(i, _mat[i] == Mat.Vine ? Mat.Empty : Mat.Gravel);
                    }
                    _m.Fx.Spark(bx, by, 4, 0xcfd2ea);
                }
                _g.Urgent = true;
                _g.Dirty = true;
                _m.Fx.Shake(4);                                         // tính lại ngay khung sau để mảnh đứt rơi liền
            }
            else if (_fails.Count > 0)                                  // ô bị nghiền thành sỏi
            {
                for (int k = 0; k < _fails.Count; k++)
                {
                    int i = _fails[k];
                    if (!_t.NoCrumble[_mat[i]]) _g.Set(i, _mat[i] == Mat.Vine ? Mat.Empty : Mat.Gravel);
                    _g.Fatigue[i] = 0;
                    _m.Fx.Spark(i % GW + .5, i / GW - .5, 2, 0xcfd2ea, chance: .3);
                }
                _m.Fx.Shake(3);
            }
        }

        // Lượt 1, từ dưới lên: dãy nào có đường xuống đất, và mỗi ô đang treo bao nhiêu bên dưới.
        void HangUp(int top)
        {
            for (int y = GH - 2; y >= top; y--)
            {
                int row = y * GW, x = 0;
                for (int xx = 0; xx < GW; xx++)
                {
                    int i = row + xx;
                    if (_kind[_mat[i]] == 3) _gnd[i] = (byte)(Supports(_mat[i + GW], i + GW) ? 1 : 0);
                }
                while (x < GW)
                {
                    if (!Solid(row + x))
                    {
                        x++;
                        continue;
                    }
                    int xa = x;
                    while (x < GW && Solid(row + x)) x++;
                    int xb = x - 1;
                    byte grounded = 0;
                    for (int xx = xa; xx <= xb && grounded == 0; xx++)
                    {
                        int b = row + GW + xx;
                        if (Supports(_mat[b], b)) grounded = 1;
                    }
                    for (int xx = xa; xx <= xb; xx++)
                    {
                        int i = row + xx;
                        _gnd[i] = grounded;
                        if (grounded != 0)
                        {
                            if (_hang[i] != 0) _load[i] = (float)((double)_load[i] + _hang[i]);
                            continue;
                        }
                        byte m = _mat[i];
                        double h = _t.Weight[m] + _hang[i];
                        if (h > _t.Tens[m])
                        {
                            _breaks.Add((xx, y, false));
                            continue;
                        }                                               // đứt vì kéo: phần treo rời ra
                        if (y > 0 && Solid(i - GW)) _hang[i - GW] = (float)(_hang[i - GW] + h);
                    }
                }
            }
        }

        // Lượt 2, từ trên xuống: trọng lượng dồn về gối đỡ; kiểm sức chịu và độ vươn.
        void PressDown(int top, double scale)
        {
            for (int y = top; y < GH - 1; y++)
            {
                int row = y * GW;
                for (int c = 0; c < GW; c++)                            // trọng lượng bản thân + hạt rời, chất lỏng nằm bên trên
                {
                    int i = row + c;
                    byte m = _mat[i], kd = _kind[m];
                    if (kd == 3 || kd == 4) _colLoad[c] = (float)(_colLoad[c] + _t.Weight[m]);
                    else if (kd == 2)
                    {
                        if (_gnd[i] != 0) _load[i] = (float)(_load[i] + (_colLoad[c] + _t.Weight[m]));
                        _colLoad[c] = 0;
                    }
                    else _colLoad[c] = 0;
                }
                int x = 0;
                while (x < GW)
                {
                    if (!Solid(row + x))
                    {
                        x++;
                        continue;
                    }
                    int xa = x;
                    while (x < GW && Solid(row + x)) x++;
                    int xb = x - 1;
                    if (_gnd[row + xa] == 0)
                    {
                        for (int xx = xa; xx <= xb; xx++)
                        {
                            int i = row + xx;
                            SetStress(i, _hang[i] / _t.Tens[_mat[i]]);
                        }
                        continue;
                    }
                    Run(row, y, xa, xb, scale);
                }
            }
        }

        /// <summary>Một dãy ô liền nhau: chia thành các gối (đoạn có chỗ dựa) và phần vươn, phần vươn trao tải cho gối gần nhất.</summary>
        void Run(int row, int y, int xa, int xb, double scale)
        {
            for (int xx = xa; xx <= xb; xx++)
            {
                int b = row + GW + xx;
                _sup[xx] = Supports(_mat[b], b);
            }
            int segs = 0;
            for (int xx = xa; xx <= xb; xx++)
            {
                if (!_sup[xx]) continue;
                if (xx == xa || !_sup[xx - 1])
                {
                    _segA[segs] = (short)xx;
                    _segLoad[segs] = 0;
                    segs++;
                }
                _segOf[xx] = (short)(segs - 1);
                _segB[segs - 1] = (short)xx;
            }
            int last = -1;
            for (int xx = xa; xx <= xb; xx++)
            {
                if (_sup[xx]) last = xx;
                _left[xx] = (short)last;
            }
            last = -1;
            for (int xx = xb; xx >= xa; xx--)
            {
                if (_sup[xx]) last = xx;
                _right[xx] = (short)last;
            }
            for (int xx = xa; xx <= xb; xx++)
            {
                if (_sup[xx]) continue;
                int i = row + xx;
                byte m = _mat[i];
                double dl = _left[xx] >= 0 ? xx - _left[xx] : 1e9;
                double dr = _right[xx] >= 0 ? _right[xx] - xx : 1e9;
                double d = DMath.Min(dl, dr);
                double reach = _t.Span[m] * (1 - _t.HeatWeak[m] * .5 * _g.Heat[i] / 255);
                SetStress(i, d / reach);
                if (d > reach && d - 1 <= reach) _breaks.Add((xx, y, true));
                double load = _load[i];
                if (dl < dr) AddSeg(_left[xx], load);
                else if (dr < dl) AddSeg(_right[xx], load);
                else
                {
                    AddSeg(_left[xx], load / 2);
                    AddSeg(_right[xx], load / 2);
                }
            }
            for (int s = 0; s < segs; s++)                              // trải đều theo bề rộng gối
            {
                if (_segLoad[s] == 0) continue;
                double share = (double)_segLoad[s] / (_segB[s] - _segA[s] + 1);
                for (int xx = _segA[s]; xx <= _segB[s]; xx++) _load[row + xx] = (float)(_load[row + xx] + share);
            }
            for (int xx = xa; xx <= xb; xx++)
            {
                if (!_sup[xx]) continue;
                int i = row + xx;
                byte m = _mat[i], mb = _mat[i + GW];
                double load = _load[i];
                double r = load / (_t.Cap[m] * (1 - _t.HeatWeak[m] * _g.Heat[i] / 255));
                SetStress(i, r);
                if (_kind[mb] == 2) _load[i + GW] = (float)(_load[i + GW] + load);
                else if (_kind[mb] == 3 && load > RubbleCap) _squeeze.Add(i + GW);
                if (r > 1)
                {
                    _g.Overloaded++;
                    _g.OverTiles.Add(TileOf(i));
                    _g.Fatigue[i] = (float)DMath.Min(255, _g.Fatigue[i] + ((r - 1) * 60 + 4) * scale);
                    if (r > 1.6 || _g.Fatigue[i] >= 200) _fails.Add(i);
                }
                else if (_g.Fatigue[i] > 0) _g.Fatigue[i] = (float)DMath.Max(0, _g.Fatigue[i] - 3 * scale);
            }
        }

        void AddSeg(int at, double load)
        {
            if (at < 0) return;
            int s = _segOf[at];
            _segLoad[s] = (float)(_segLoad[s] + load);
        }
    }
}
