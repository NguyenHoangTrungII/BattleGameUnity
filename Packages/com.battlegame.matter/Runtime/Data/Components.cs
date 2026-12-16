using System;
using Battle.Ecs;

namespace Battle.Matter
{
    /// <summary>
    /// Thân thể trong thế giới pixel: hộp AABB (góc trên-trái, px lưới). Ai có component này thì hạt, chất lỏng và khối rơi
    /// tránh/đỡ/đẩy được — võ sĩ hộp, boss nhiều chi hay nhân vật giải phẫu đều chỉ cần chừng này.
    /// </summary>
    public struct Body
    {
        public double X, Y, W, H, Vx, Vy;
        public bool Ground;
        /// <summary>Thân đang đỡ khối tĩnh phía trên (kết cấu tính thân là gối đỡ), và vị trí lúc đỡ.</summary>
        public bool Propping;
        public int PropX, PropY;

        public double Cx => X + W / 2;
        public double Cy => Y + H / 2;
        public int X0 => Numerics.DMath.Floor(X);
        public int X1 => Numerics.DMath.Floor(X + W - .001);
        public int Y0 => Numerics.DMath.Floor(Y);
        public int Y1 => Numerics.DMath.Floor(Y + H - .001);
        public bool Contains(int x, int y) => x >= X0 && x <= X1 && y >= Y0 && y <= Y1;
    }

    /// <summary>Khối rắn 2D đang rơi/bay. Toạ độ ô lưu theo chỗ tách ra, (Ox, Oy) là quãng đã đi.</summary>
    public struct Chunk
    {
        /// <summary>Mã ghi vào lưới Dyn (1..65000, quay vòng).</summary>
        public ushort Id;
        public int N, Live;
        public short[] Xs, Ys, SegTop;
        public byte[] Mats, Heats;
        public int Ox, Oy;
        public double Vx, Vy, AccX, AccY;
        /// <summary>Nhiệt cao nhất trong khối (0..255). Có thể lẻ khi khối đang được nung dần.</summary>
        public double Hot;
        /// <summary>Đang nằm trong tay ai (khối theo tay, không rơi) · ai đã phóng ra (không tự trúng mình).</summary>
        public Entity HeldBy, Owner;
        public EntitySet Hit, Crush;                                    // đã trúng / đã đè: mỗi thân chỉ tính một lần mỗi cú ném
        /// <summary>Các ô mặt đáy (chỉ số ô), tính lại khi NeedFaces.</summary>
        public int[] Faces;
        public int FaceCount;
        public bool NeedFaces;
        public int X0, X1, Y0, Y1;
        /// <summary>Đã đáp đất hoặc vỡ; thực thể bị dọn ở cuối pha Rigid.</summary>
        public bool Dead;

        public double Cx => (X0 + X1) / 2.0 + Ox + .5;
        public double Cy => (Y0 + Y1) / 2.0 + Oy + .5;
        public int Left => X0 + Ox;
        public int Right => X1 + Ox;
        public int Top => Y0 + Oy;
        public int Bottom => Y1 + Oy;
    }

    /// <summary>Tập thực thể nhỏ, giữ thứ tự thêm (duyệt tất định). Dùng trong component; truyền đi thì nhớ dùng ref.</summary>
    public struct EntitySet
    {
        Entity[] _a;
        int _n;
        public int Count => _n;
        public Entity this[int k] => _a[k];

        public bool Contains(Entity e)
        {
            for (int k = 0; k < _n; k++)
                if (_a[k] == e) return true;
            return false;
        }

        public bool Add(Entity e)
        {
            if (Contains(e)) return false;
            if (_a == null) _a = new Entity[4];
            else if (_n == _a.Length) Array.Resize(ref _a, _n * 2);
            _a[_n++] = e;
            return true;
        }

        public void RemoveAt(int k)
        {
            _n--;
            for (; k < _n; k++) _a[k] = _a[k + 1];
        }

        public bool Remove(Entity e)
        {
            for (int k = 0; k < _n; k++)
                if (_a[k] == e)
                {
                    RemoveAt(k);
                    return true;
                }
            return false;
        }

        public void Clear() => _n = 0;
    }
}
