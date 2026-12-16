using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.Numerics;
using Battle.State;

namespace Battle.Bosses
{
    /// <summary>Trí nhớ của Bách Túc Cổ Xương: chuỗi đốt xương và cách Hộp Sọ đang bay.</summary>
    public sealed class CentipedeMemory : BossMemory
    {
        /// <summary>Một đốt xương sườn: khối rắn thật mà Hộp Sọ đang kéo theo.</summary>
        public sealed class Segment
        {
            public Entity Chunk;
            public int InitialLive;
            /// <summary>Đốt gỗ khô dễ cháy, đốt đá phải nung chảy, đốt đất cũng như đá.</summary>
            public byte Material;
            public double HotFlash;
            /// <summary>Đang bị người chơi giằng co.</summary>
            public bool Tugged;
            /// <summary>Tâm khối lần nhìn gần nhất.</summary>
            public double X, Y;
        }

        /// <summary>Đốt đã rời thân (bị giật hoặc phóng đi): còn theo dõi một lúc để biết nó có bay ngược vào sọ không.</summary>
        public sealed class Loose
        {
            public Entity Chunk;
            public double Left;
        }

        /// <summary>Đầu → đuôi.</summary>
        public readonly List<Segment> Spine = new List<Segment>();
        public readonly List<Loose> Flying = new List<Loose>();
        /// <summary>Đã mọc đủ đốt lần đầu chưa.</summary>
        public bool Built;
        /// <summary>Độ cao rình, và độ cao mà đòn đang muốn (khi FollowY).</summary>
        public double HoverY, WantY;
        public bool FollowY;
        /// <summary>Vừa nối đốt xong: một lúc chưa bị đứt cột sống lại.</summary>
        public double ImmuneTime;
        /// <summary>Lực kéo ngược lên Hộp Sọ khi một đốt đang bị giằng co.</summary>
        public double PullX, PullY;
        /// <summary>Đã chạm đất sau khi đứt cột sống · loé khi chặn đòn · độ há của cặp ngàm (hai số sau chỉ để vẽ).</summary>
        public bool Landed;
        public double GuardFlash, JawOpen;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.List(Spine, g => {
                r.Chunk(s, ref g.Chunk, "chunk");
                s.I32(ref g.InitialLive, "live0");
                s.U8(ref g.Material, "mat");
                s.F64(ref g.HotFlash, "hot");
                s.Bool(ref g.Tugged, "tug");
                s.F64(ref g.X, "x");
                s.F64(ref g.Y, "y");
            }, "spine");
            s.List(Flying, g => { r.Chunk(s, ref g.Chunk, "chunk"); s.F64(ref g.Left, "left"); }, "flying");
            s.Bool(ref Built, "built");
            s.F64(ref HoverY, "hoverY");
            s.F64(ref WantY, "wantY");
            s.Bool(ref FollowY, "followY");
            s.F64(ref ImmuneTime, "immune");
            s.F64(ref PullX, "pullX");
            s.F64(ref PullY, "pullY");
            s.Bool(ref Landed, "landed");
            s.F64(ref GuardFlash, "guardFlash");
            s.F64(ref JawOpen, "jaw");
        }
    }

    /// <summary>Trí nhớ của đòn đang ra.</summary>
    public sealed class CentipedeMove : MoveMemory
    {
        public bool Ready;
        public int Dir = 1;
        /// <summary>Điểm quất, điểm đớp, hoặc tâm lồng · hướng lao.</summary>
        public double X, Y, Ux, Uy;
        /// <summary>Góc quay của bánh xe hay của lồng · bán kính lồng.</summary>
        public double Turn, Radius = 44;
        /// <summary>Bánh xe: bị tường chặn bao lâu rồi, và đã đạt tốc độ cao nhất bao nhiêu.</summary>
        public double Stalled, PeakSpeed;
        public bool Crushed;
        public EntitySet Hit;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.Bool(ref Ready, "ready");
            s.I32(ref Dir, "dir");
            s.F64(ref X, "x");
            s.F64(ref Y, "y");
            s.F64(ref Ux, "ux");
            s.F64(ref Uy, "uy");
            s.F64(ref Turn, "turn");
            s.F64(ref Radius, "radius");
            s.F64(ref Stalled, "stalled");
            s.F64(ref PeakSpeed, "peak");
            s.Bool(ref Crushed, "crushed");
            r.Bodies(s, ref Hit, "hit");
        }
    }
}
