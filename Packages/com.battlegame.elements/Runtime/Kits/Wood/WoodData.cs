using System;
using System.Collections.Generic;
using Battle.Ecs;

namespace Battle.Elements
{
    public enum VineMode : byte { Grow = 0, Idle = 1, Follow = 2, Launch = 3, Retract = 4, Bound = 5 }

    /// <summary>Chuột phải đang điều khiển: một cụm, các cụm trong vùng tay, hay tất cả trong tầm.</summary>
    public enum VineScope : byte { None = 0, Single = 1, Group = 2, All = 3 }
    public enum HoldKind : byte { None = 0, Fighter = 1, Chunk = 2, Terrain = 3 }

    /// <summary>Danh tính của một vật: hai dây chạm cùng một vật thì ra cùng khoá, dù chạm ở hai đầu khác nhau.</summary>
    public readonly struct TargetKey : IEquatable<TargetKey>
    {
        public readonly byte Type;
        public readonly int A, B, C;

        TargetKey(byte t, int a, int b, int c)
        {
            Type = t;
            A = a;
            B = b;
            C = c;
        }

        public static TargetKey Fighter(int ordinal) => new TargetKey(1, ordinal, 0, 0);
        public static TargetKey Chunk(int id) => new TargetKey(2, id, 0, 0);
        /// <summary>Vật địa hình nhận diện bằng ô nhỏ nhất của nó.</summary>
        public static TargetKey Body(byte mat, int cell) => new TargetKey(3, mat, cell, 0);
        /// <summary>Không có hình dạng rõ (chất lỏng, nền móng): nhận diện bằng toạ độ.</summary>
        public static TargetKey Spot(byte mat, int x, int y) => new TargetKey(4, mat, x, y);
        public static TargetKey Raw(byte type, int a, int b, int c) => new TargetKey(type, a, b, c);
        public bool None => Type == 0;
        public bool Equals(TargetKey o) => Type == o.Type && A == o.A && B == o.B && C == o.C;
        public override bool Equals(object o) => o is TargetKey k && Equals(k);
        public override int GetHashCode() => ((Type * 397 ^ A) * 397 ^ B) * 397 ^ C;
    }

    /// <summary>Một vật địa hình đồng chất liền nhau: cân nặng bao nhiêu, dính chặt cỡ nào.</summary>
    public sealed class TerrainBody
    {
        public byte Mat;
        public TargetKey Key;
        /// <summary>Khối lượng riêng của nó · tổng lực cần để nhấc (cộng tải đè và độ bám vào xung quanh).</summary>
        public double ExactMass, TotalMass;
        public bool Immovable;
        public double Cx, Cy;
        public int X0, X1, Y0, Y1;
        public int[] Cells = Array.Empty<int>();
    }

    /// <summary>Vật mà dây đang chạm (chưa trói).</summary>
    public sealed class VineContact
    {
        public HoldKind Kind;
        public Entity Target;
        public byte Mat;
        public double X, Y;
        public TargetKey Key;
        public TerrainBody Body;
    }

    /// <summary>Một mối trói giữa dây và vật.</summary>
    public sealed class VineBond
    {
        public HoldKind Kind;
        public Entity Target;
        public int ChunkId;
        public byte Mat;
        /// <summary>Điểm bám trên địa hình · điểm bám trên khối/người (toạ độ của vật).</summary>
        public int AnchorX, AnchorY;
        public double LocalX, LocalY;
        /// <summary>Chỗ đang giữ vật lơ lửng.</summary>
        public double HoldX, HoldY;
        public TargetKey BodyKey;
        public double TotalMass, ExactMass;
        public bool Immovable;
        public int X0, X1, Y0, Y1;
        public double Mass, Capacity;
        public bool CanControl;
        /// <summary>Tiến độ bẻ gãy 0..1 và đường nứt (đường nứt chỉ để vẽ).</summary>
        public double Snap;
        public bool HasCrack;
        public double Cx0, Cy0, Cx1, Cy1;
        public VineBond Clone() => (VineBond)MemberwiseClone();

        public void SetBody(TerrainBody b)
        {
            BodyKey = b.Key;
            TotalMass = b.TotalMass;
            ExactMass = b.ExactMass;
            Immovable = b.Immovable;
            X0 = b.X0;
            X1 = b.X1;
            Y0 = b.Y0;
            Y1 = b.Y1;
        }
    }

    public struct VinePoint { public double X, Y, Vx, Vy; }

    /// <summary>Một dây leo sống: xương sống <see cref="Segments"/> đốt, mỗi khung được vẽ lại thành pixel VINE thật trên lưới.</summary>
    public sealed class Strand
    {
        public const int Segments = 10;
        public int Cluster;
        public bool Single, Fertile;
        public int Area, SoilX, SoilY;
        public double BaseX, BaseY, Width, RestLen, MaxArcLen, MaxLaunchLen, CurLen;
        public readonly VinePoint[] Pts = new VinePoint[Segments + 1];
        /// <summary>Ô do dây này vẽ ra · mọi ô dây đi qua (cả ô VINE có sẵn) · 1–3 ô đầu ngọn (để biết dây có bị cắt ngang).</summary>
        public readonly List<int> Cells = new List<int>(), Path = new List<int>(), End = new List<int>();
        public VineMode Mode;
        public bool Settled, Controlled;
        public double LaunchVx, LaunchVy, LaunchGoalLen, LaunchT, HoldPeakT, Windup, Heat;
        public readonly List<(Entity who, double left)> HitCooldowns = new List<(Entity, double)>();
        public bool Blocked;
        public int BlockedX, BlockedY, BlockedChunk;
        public List<VineContact> Contacts = new List<VineContact>();
        public readonly List<VineBond> Bonds = new List<VineBond>();
        public double BoundMass, BoundCapacity;
        public bool BoundCanControl;

        public bool IsBound => Bonds.Count > 0;
        public ref VinePoint Tip => ref Pts[Segments];

        public double HitLeft(Entity e)
        {
            foreach ((Entity who, double left) in HitCooldowns)
                if (who == e) return left;
            return 0;
        }

        public void SetHit(Entity e, double left)
        {
            for (int k = 0; k < HitCooldowns.Count; k++)
                if (HitCooldowns[k].who == e)
                {
                    HitCooldowns[k] = (e, left);
                    return;
                }
            HitCooldowns.Add((e, left));
        }

        public void Summarize()
        {
            BoundMass = 0;
            BoundCapacity = 0;
            BoundCanControl = false;
            if (Bonds.Count == 0) return;
            foreach (VineBond b in Bonds)
            {
                BoundMass += b.Mass;
                BoundCanControl |= b.CanControl;
            }
            BoundCapacity = Bonds[0].Capacity;
        }
    }

    public struct WoodHand
    {
        public List<Strand> Strands;
        public bool Sprouted;
        public VineScope Scope, LastScope;
        public int NextCluster;
        public bool Grappling;
        public double GrappleX, GrappleY, GrappleT;
        /// <summary>Vết con trỏ chưa giới hạn tầm với: đo đà vẩy cả khi vung ra ngoài tầm.</summary>
        public TrailPoint[] Raw;
        public int RawCount;
        internal const int RawMax = 7;
        internal static WoodHand New() => new WoodHand { Strands = new List<Strand>(), Raw = new TrailPoint[RawMax] };

        internal void PushRaw(double x, double y, int frame)
        {
            if (RawCount == RawMax)
            {
                Array.Copy(Raw, 1, Raw, 0, RawMax - 1);
                RawCount--;
            }
            Raw[RawCount++] = new TrailPoint { X = x, Y = y, Frame = frame };
        }
    }

    /// <summary>Các dây cùng mọc ra trong một lần bấm, kèm khung bao (tính cả vật đang trói).</summary>
    public sealed class VineCluster
    {
        public int Id;
        public readonly List<Strand> Strands = new List<Strand>();
        public double MinX = 1e9, MaxX = -1e9, MinY = 1e9, MaxY = -1e9;

        internal void Grow(double x0, double y0, double x1, double y1)
        {
            if (x0 < MinX) MinX = x0;
            if (x1 > MaxX) MaxX = x1;
            if (y0 < MinY) MinY = y0;
            if (y1 > MaxY) MaxY = y1;
        }
    }
}
