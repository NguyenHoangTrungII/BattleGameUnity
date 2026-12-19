using System;
using System.Collections.Generic;
using Battle.Model;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>
    /// Lưới pixel — tài nguyên lớn nhất của thế giới. Ô KHÔNG phải thực thể: 122 880 ô nằm trong các mảng phẳng để vòng lặp
    /// đọc liền mạch. Mọi nơi ghi ô đều phải đi qua Set/Swap/SetHeat để ô ngủ và kết cấu được đánh thức đúng.
    /// </summary>
    public sealed class CellGrid
    {
        // ---- dữ liệu mỗi ô
        public readonly byte[] Mat = new byte[N], Life = new byte[N], Heat = new byte[N];
        /// <summary>Dấu "đã cập nhật trong khung này" để một hạt không rơi hai lần.</summary>
        public readonly byte[] Upd = new byte[N];
        /// <summary>Mã khối rắn đang phủ ô này (0 = không có).</summary>
        public readonly ushort[] Dyn = new ushort[N];
        /// <summary>1 = thân một nhân vật đang đứng ở ô này: hạt và chất lỏng không chảy vào.</summary>
        public readonly byte[] Pocc = new byte[N];
        // ---- kết cấu
        public readonly float[] Load = new float[N], Fatigue = new float[N], Hang = new float[N];
        public readonly byte[] Stress = new byte[N], Grounded = new byte[N];
        // ---- mỗi mảng 16×16
        public readonly byte[] Awake = new byte[TW * TH];
        /// <summary>Mảng cần vẽ lại dù không thức (vết nứt, đổi lớp xem). Chỉ để vẽ, mô phỏng không đọc.</summary>
        public readonly byte[] Repaint = new byte[TW * TH];

        /// <summary>
        /// Dirty: hình kết cấu đổi, tính lại trong ≤ 3 khung. LoadDirty: chỉ tải đổi, tính lại thưa hơn. Urgent: tính lại ngay
        /// khung sau.
        /// </summary>
        public bool Dirty, LoadDirty, Urgent;
        public int LastStructFrame, Overloaded;

        internal readonly List<int> Bedrock = new List<int>(), Occupied = new List<int>(), OverTiles = new List<int>();

        readonly MaterialTable _t;
        readonly byte[] _kind;
        readonly double[] _dens;

        public CellGrid(MaterialTable table)
        {
            _t = table;
            _kind = table.Kind;
            _dens = table.Density;
        }

        // ---------------------------------------------------------------- đọc
        /// <summary>Chất ở (x, y); ngoài biên trái/phải/dưới là nền móng, phía trên là trống.</summary>
        public byte At(int x, int y) => x < 0 || x >= GW || y >= GH ? Model.Mat.Bed : y < 0 ? Model.Mat.Empty : Mat[y * GW + x];
        public MaterialKind KindAt(int x, int y) => (MaterialKind)_kind[At(x, y)];
        public bool IsStatic(int i) => _kind[Mat[i]] == (byte)MaterialKind.Solid;
        public bool IsLoose(int i) => _kind[Mat[i]] == (byte)MaterialKind.Powder;

        /// <summary>Ô mà vật có khối lượng riêng <paramref name="density"/> chiếm được (trống, hoặc lỏng/khí nhẹ hơn).</summary>
        public bool CanEnter(int j, double density)
        {
            if (Dyn[j] != 0 || Pocc[j] != 0) return false;
            byte m = Mat[j];
            if (m == 0) return true;
            byte k = _kind[m];
            return (k == 4 || k == 5) && _dens[m] < density;
        }

        public bool CanRise(int j) => Dyn[j] == 0 && Pocc[j] == 0 && Mat[j] == 0;
        /// <summary>Hạt bay không vào được ô này.</summary>
        public bool BlocksGrain(int j) => (Mat[j] != 0 && _kind[Mat[j]] != 5) || Dyn[j] != 0 || Pocc[j] != 0;

        /// <summary>Ô đầu tiên từ y0 trở xuống mà nhân vật đứng lên được.</summary>
        public int SurfaceBelow(int x, int y0)
        {
            int y = Math.Max(0, y0);
            while (y < GH - 1 && !_t.Blocks[At(x, y)]) y++;
            return y;
        }

        /// <summary>
        /// Cụm không quá <see cref="DebrisCells"/> ô mà không dính vào đâu là vụn. Bên dưới có <see cref="RootedDepth"/> ô liền nhau thì
        /// khỏi dò nữa: đó là tường hay nền.
        /// </summary>
        const int DebrisCells = 10, RootedDepth = 6, DeepestPile = 24;
        readonly int[] _cluster = new int[DebrisCells];

        /// <summary>
        /// Ô rắn này chỉ là vụn rời: cột hạt đang rơi hay đọng trên đầu ai đó (bên dưới còn trống), hoặc một cụm nhỏ không dính vào đâu.
        /// Vụn rời không đỡ được người và không cản được lưỡi.
        /// </summary>
        public bool IsDebris(int x, int y)
        {
            int i = y * GW + x, under = i, deep = 0;
            while (deep < DeepestPile && under < N && Dyn[under] == 0 && IsLoose(under))
            {
                under += GW;
                deep++;
            }
            if (deep == DeepestPile || under >= N || Dyn[under] != 0) return false;
            if (!_t.Blocks[Mat[under]]) return true;
            while (deep < RootedDepth && under < N && Dyn[under] == 0 && _t.Blocks[Mat[under]])
            {
                under += GW;
                deep++;
            }
            return deep < RootedDepth && under < N && Dyn[under] == 0 && IsCluster(i);
        }

        bool IsCluster(int i)
        {
            int n = 1;
            _cluster[0] = i;
            for (int k = 0; k < n; k++)
            {
                int at = _cluster[k], x = at % GW;
                if (x == 0 || x == GW - 1 || at >= N - GW) return false;
                if (!Join(at - 1, ref n) || !Join(at + 1, ref n) || !Join(at + GW, ref n) || at >= GW && !Join(at - GW, ref n))
                    return false;
            }
            return true;
        }

        /// <summary>Thêm ô bên cạnh vào cụm. Sai = cụm quá lớn, hoặc tựa vào một khối: không phải vụn.</summary>
        bool Join(int j, ref int n)
        {
            if (Dyn[j] != 0) return false;
            if (!_t.Blocks[Mat[j]]) return true;
            for (int k = 0; k < n; k++)
                if (_cluster[k] == j) return true;
            if (n == DebrisCells) return false;
            _cluster[n++] = j;
            return true;
        }

        // ---------------------------------------------------------------- đánh thức
        public void Wake(int x, int y)
        {
            int tx = x >> TileShift, ty = y >> TileShift;
            if (tx < 0 || tx >= TW || ty < 0 || ty >= TH) return;
            int t = ty * TW + tx;
            Awake[t] = 30;
            int lx = x & (TS - 1), ly = y & (TS - 1);
            if (lx == 0 && tx > 0) Awake[t - 1] = 30;
            else if (lx == TS - 1 && tx < TW - 1) Awake[t + 1] = 30;
            if (ly == 0 && ty > 0) Awake[t - TW] = 30;
            else if (ly == TS - 1 && ty < TH - 1) Awake[t + TW] = 30;
        }

        public void Wake(int i) => Wake(i % GW, i / GW);

        /// <summary>Giữ mảng thức thêm vài khung (ô còn nóng, còn cháy).</summary>
        public void Keep(int i)
        {
            int t = TileOf(i);
            if (Awake[t] < 3) Awake[t] = 3;
        }

        // ---------------------------------------------------------------- ghi
        /// <summary>
        /// Đổi chất của một ô. Tuổi, mỏi, ứng suất về 0; nhiệt được GIỮ (dung nham nguội thành đá vẫn nóng), trừ ô trống.
        /// </summary>
        public void Set(int i, byte m, int life = 0)
        {
            byte o = Mat[i];
            Mat[i] = m;
            Life[i] = (byte)life;
            if (o != m)
            {
                Fatigue[i] = 0;
                Stress[i] = 0;
            }
            if (m == 0) Heat[i] = 0;
            byte ko = _kind[o], km = _kind[m];
            if (ko == 2 || km == 2 || ko == 3 || km == 3) Dirty = true;
            else if (ko == 4 || km == 4) LoadDirty = true;
            Wake(i);
        }

        public void Swap(int i, int j, byte stamp)
        {
            byte a = Mat[i];
            Mat[i] = Mat[j];
            Mat[j] = a;
            a = Life[i];
            Life[i] = Life[j];
            Life[j] = a;
            a = Heat[i];
            Heat[i] = Heat[j];
            Heat[j] = a;
            Upd[i] = stamp;
            Upd[j] = stamp;
            Wake(i);
            Wake(j);
            byte k = _kind[Mat[j]];
            if (k == 3 || k == 4) LoadDirty = true;
        }

        /// <summary>Sức chịu phụ thuộc nhiệt: báo tính lại tải khi vượt qua một nấc 32 độ.</summary>
        public void HeatChanged(int i, int before, int after)
        {
            if (_kind[Mat[i]] == 2 && before >> 5 != after >> 5) LoadDirty = true;
        }

        public void SetHeat(int i, int h)
        {
            int o = Heat[i];
            if (o == h) return;
            Heat[i] = (byte)h;
            HeatChanged(i, o, h);
            if (o == 0) Wake(i); else Keep(i);
        }

        // ---------------------------------------------------------------- dựng sân
        public void Clear()
        {
            Array.Clear(Mat, 0, N);
            Array.Clear(Life, 0, N);
            Array.Clear(Heat, 0, N);
            Array.Clear(Dyn, 0, N);
            Array.Clear(Pocc, 0, N);
            Array.Clear(Fatigue, 0, N);
            Array.Clear(Stress, 0, N);
            Occupied.Clear();
            OverTiles.Clear();
            Overloaded = 0;
        }

        public void Fill(int x0, int y0, int x1, int y1, byte m)
        {
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    if (Inside(x, y)) Mat[y * GW + x] = m;
        }

        public void FillHeat(int x0, int y0, int x1, int y1, int h)
        {
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    if (Inside(x, y)) Heat[y * GW + x] = (byte)h;
        }

        /// <summary>Gọi sau khi sửa lưới trực tiếp: ghi lại nền móng và đánh thức mọi thứ để cảnh tự lắng.</summary>
        public void Finish(bool asleep = false)
        {
            Reindex();
            byte v = (byte)(asleep ? 0 : 30);
            for (int t = 0; t < Awake.Length; t++)
            {
                Awake[t] = v;
                Repaint[t] = 1;
            }
            Dirty = true;
            Overloaded = 0;
            OverTiles.Clear();
        }

        internal void Reindex()
        {
            Bedrock.Clear();
            Occupied.Clear();
            for (int i = 0; i < N; i++)
            {
                if (Mat[i] == Model.Mat.Bed) Bedrock.Add(i);
                if (Pocc[i] != 0) Occupied.Add(i);
            }
        }

        public void RepaintAll()
        {
            for (int t = 0; t < Repaint.Length; t++) Repaint[t] = 1;
        }
    }
}
