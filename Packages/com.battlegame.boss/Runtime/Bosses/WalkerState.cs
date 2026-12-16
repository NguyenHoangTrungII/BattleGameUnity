using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.State;

namespace Battle.Bosses
{
    /// <summary>
    /// Dáng cố định của một cây chân: chỗ gắn hông, chỗ đứng quen thuộc (tính từ tâm Lõi), chiều gập gối và chiều dài hai đốt.
    /// </summary>
    public sealed class PillarShape
    {
        public string Name;
        public double Hip, Home, Thigh, Shin;
        public int Bend;
        /// <summary>Chân sau: nằm ở lớp sâu, gối nhỏ hơn.</summary>
        public bool Back;
        /// <summary>Bề ngang đùi và cẳng (chỉ để vẽ).</summary>
        public double WideTop, WideLow;
        /// <summary>Bán kính mặt gối mà người leo đứng lên được.</summary>
        public double Deck => Back ? 11 : 13;
    }

    /// <summary>Trí nhớ của Cự Hành Cổ Cơ: bốn cây chân, ai đang bám, đá trần sắp rụng.</summary>
    public sealed class WalkerMemory : BossMemory
    {
        public static readonly PillarShape[] Shapes =
        {
            new PillarShape { Name = "Trước Trái", Hip = -82, Home = -116, Bend = 1, WideTop = 15, WideLow = 11, Thigh = 122, Shin = 118 },
            new PillarShape { Name = "Sau Trái", Hip = -24, Home = -48, Back = true, Bend = 1, WideTop = 12, WideLow = 9, Thigh = 118,
            Shin = 112 },
            new PillarShape { Name = "Trước Phải", Hip = 46, Home = 66, Bend = -1, WideTop = 15, WideLow = 11, Thigh = 122, Shin = 118 },
            new PillarShape { Name = "Sau Phải", Hip = 108, Home = 146, Back = true, Bend = -1, WideTop = 12, WideLow = 9, Thigh = 118,
            Shin = 112 }
        };

        /// <summary>Một cây chân: hông, gối, mũi chân; chỗ của gối và mũi chân ở khung trước để chở người bám.</summary>
        public sealed class Pillar
        {
            public double HipX, HipY, KneeX, KneeY, FootX, FootY, LastKneeX, LastKneeY, LastFootX;
            public double Hp, Heat, RepairTime, HitCooldown;
            /// <summary>Gối đã vỡ · đang bị một đòn lái trực tiếp · đang tự bước.</summary>
            public bool Broken, Locked, Stepping;
            public double StepTime, FromX, FromY, ToX, ToY;
            /// <summary>Vừa nhấc khỏi nước: còn nhỏ giọt chừng này giây · vừa trúng đòn thì loé.</summary>
            public double Drip, Flash;
            /// <summary>Giáp đá quanh gối và cáp dây leo dọc chân: pixel thật trên lưới, xoá và vẽ lại mỗi khung.</summary>
            public readonly List<int> Stone = new List<int>(), Cable = new List<int>();

            public void Sync(StateSync s)
            {
                s.F64(ref HipX, "hipX");
                s.F64(ref HipY, "hipY");
                s.F64(ref KneeX, "kneeX");
                s.F64(ref KneeY, "kneeY");
                s.F64(ref FootX, "footX");
                s.F64(ref FootY, "footY");
                s.F64(ref LastKneeX, "lastKneeX");
                s.F64(ref LastKneeY, "lastKneeY");
                s.F64(ref LastFootX, "lastFootX");
                s.F64(ref Hp, "hp");
                s.F64(ref Heat, "heat");
                s.F64(ref RepairTime, "repair");
                s.F64(ref HitCooldown, "hitCd");
                s.Bool(ref Broken, "broken");
                s.Bool(ref Locked, "locked");
                s.Bool(ref Stepping, "stepping");
                s.F64(ref StepTime, "stepT");
                s.F64(ref FromX, "fromX");
                s.F64(ref FromY, "fromY");
                s.F64(ref ToX, "toX");
                s.F64(ref ToY, "toY");
                s.F64(ref Drip, "drip");
                s.F64(ref Flash, "flash");
                s.Cells(Stone, "stone");
                s.Cells(Cable, "cable");
            }
        }

        public readonly Pillar[] Legs = { new Pillar(), new Pillar(), new Pillar(), new Pillar() };
        public readonly List<Rider> Riders = new List<Rider>();
        public readonly List<RoofFall> Falls = new List<RoofFall>();
        public bool Built;
        /// <summary>Tâm Lõi khung trước: để biết bệ gầm vừa dời đi bao nhiêu.</summary>
        public double LastX, LastY;
        /// <summary>Có người ở trên cao bao lâu rồi · còn bao lâu mới xả khí áp lại được · vừa đứng dậy thì một lúc chưa quỳ lại.</summary>
        public double HighTime, VentCooldown, ImmuneTime;
        public bool Landed;
        /// <summary>Chỉ để vẽ: giáp chặn đòn, Lõi trúng đòn trực diện, cả cỗ máy rung.</summary>
        public double GuardFlash, CoreFlash, Shudder;

        public int Broken
        {
            get
            {
                int n = 0;
                foreach (Pillar l in Legs)
                    if (l.Broken) n++;
                return n;
            }
        }

        public override void Sync(StateSync s, StateRefs r)
        {
            foreach (Pillar l in Legs)
            {
                s.Enter("leg");
                l.Sync(s);
                s.Leave();
            }
            s.List(Riders, q => q.Sync(s, r), "riders");
            s.List(Falls, f => f.Sync(s), "falls");
            s.Bool(ref Built, "built");
            s.F64(ref LastX, "lastX");
            s.F64(ref LastY, "lastY");
            s.F64(ref HighTime, "highT");
            s.F64(ref VentCooldown, "ventCd");
            s.F64(ref ImmuneTime, "immune");
            s.Bool(ref Landed, "landed");
            s.F64(ref GuardFlash, "guardFlash");
            s.F64(ref CoreFlash, "coreFlash");
            s.F64(ref Shudder, "shudder");
        }
    }

    /// <summary>Trí nhớ của đòn đang ra.</summary>
    public sealed class WalkerMove : MoveMemory
    {
        /// <summary>Chân đang dùng (−1 = chưa có) và hướng ra đòn.</summary>
        public int Leg = -1, Dir = 1;
        /// <summary>Từ (X0, Y0) tới (X1, Y1): chỗ nhấc và chỗ giáng, hai đầu đường quét, hay hai đầu đường tia.</summary>
        public double X0, Y0, X1, Y1;
        /// <summary>Độ cao lúc bắt đầu giáng · đầu tia đang rọi.</summary>
        public double DropY, BeamX, BeamY;
        /// <summary>Đại Bộ: thứ tự chân dậm, đang ở nhịp nào, và nhịp đó đã chạy bao lâu.</summary>
        public readonly List<int> Order = new List<int>();
        public int Beat;
        public double BeatTime;
        public EntitySet Hit;
        public readonly List<HitDelay> Burnt = new List<HitDelay>();

        public override void Sync(StateSync s, StateRefs r)
        {
            s.I32(ref Leg, "leg");
            s.I32(ref Dir, "dir");
            s.F64(ref X0, "x0");
            s.F64(ref Y0, "y0");
            s.F64(ref X1, "x1");
            s.F64(ref Y1, "y1");
            s.F64(ref DropY, "dropY");
            s.F64(ref BeamX, "beamX");
            s.F64(ref BeamY, "beamY");
            s.Cells(Order, "order");
            s.I32(ref Beat, "beat");
            s.F64(ref BeatTime, "beatT");
            r.Bodies(s, ref Hit, "hit");
            s.List(Burnt, b => b.Sync(s, r), "burnt");
        }
    }
}
