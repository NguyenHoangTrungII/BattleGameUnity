using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.State;

namespace Battle.Bosses
{
    /// <summary>Một vũ khí bầy vừa đúc: khối rắn thật, mang tính của chất đã gặm.</summary>
    public sealed class SwarmWeapon
    {
        public Entity Chunk;
        public int InitialLive;
        public byte Material;
        /// <summary>Đã phóng đi: từ đây nó vỡ hay cắm đất là chuyện bình thường, không gây phản chấn.</summary>
        public bool Thrown;
        /// <summary>Gỗ nhẹ nên nhanh, đá nặng nên chậm.</summary>
        public double Speed = 1;

        internal void Sync(StateSync s, StateRefs r)
        {
            r.Chunk(s, ref Chunk, "chunk");
            s.I32(ref InitialLive, "live0");
            s.U8(ref Material, "mat");
            s.Bool(ref Thrown, "thrown");
            s.F64(ref Speed, "speed");
        }
    }

    /// <summary>Trí nhớ của Đàn Đao Trùng. Bản thân đàn trùng chỉ để nhìn nên sống ở phần vẽ, không nằm trong mô phỏng.</summary>
    public sealed class BladeSwarmMemory : BossMemory
    {
        /// <summary>Vật chất bầy đã gặm, chờ đúc. Mỗi phần tử = chất + nhiệt × 256.</summary>
        public readonly List<int> Pouch = new List<int>();
        public readonly List<SwarmWeapon> Weapons = new List<SwarmWeapon>();
        /// <summary>Vừa hồi Lõi: một lúc chưa bị phản chấn lại.</summary>
        public double ImmuneTime;
        /// <summary>Độ cao lượn, và độ cao mà đòn đang muốn (khi FollowY: bám sát chuôi vũ khí).</summary>
        public double HoverY = 84, WantY;
        public bool FollowY, Landed;
        public double GuardFlash;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.Cells(Pouch, "pouch");
            int n = s.Count(Weapons.Count, "weapons");
            if (s.Reading) Weapons.Clear();
            for (int k = 0; k < n; k++)
            {
                SwarmWeapon w = s.Reading ? null : Weapons[k];
                s.Shared(ref w, q => q.Sync(s, r));
                if (s.Reading) Weapons.Add(w);
            }
            s.F64(ref ImmuneTime, "immune");
            s.F64(ref HoverY, "hoverY");
            s.F64(ref WantY, "wantY");
            s.Bool(ref FollowY, "followY");
            s.Bool(ref Landed, "landed");
            s.F64(ref GuardFlash, "guardFlash");
        }
    }

    /// <summary>Trí nhớ của đòn đang ra.</summary>
    public sealed class BladeSwarmMove : MoveMemory
    {
        /// <summary>Vũ khí của đòn này (Song Đao: A bên trái, B bên phải). Cùng đối tượng với danh sách Weapons của boss.</summary>
        public SwarmWeapon A, B;
        public int Dir = 1;
        /// <summary>Tâm kẹp của Song Đao, hoặc chỗ đang lao tới gặm (chất ở đó là Material).</summary>
        public double X, Y;
        public byte Material;
        /// <summary>Cự Kiếm: cột x đã chốt (NaN = chưa) và độ gồng 0..1.</summary>
        public double LockX = double.NaN, Charge;
        public bool Ready, Gnawed;
        public EntitySet Hit;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.Shared(ref A, q => q.Sync(s, r));
            s.Shared(ref B, q => q.Sync(s, r));
            s.I32(ref Dir, "dir");
            s.F64(ref X, "x");
            s.F64(ref Y, "y");
            s.U8(ref Material, "mat");
            s.F64(ref LockX, "lockX");
            s.F64(ref Charge, "charge");
            s.Bool(ref Ready, "ready");
            s.Bool(ref Gnawed, "gnawed");
            r.Bodies(s, ref Hit, "hit");
        }
    }
}
