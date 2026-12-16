using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.State;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>Trí nhớ của Nhện Rễ Cổ Thụ: mạng tơ, nhựa, vỏ, và những cột trần sắp sập.</summary>
    public sealed class SpiderMemory : BossMemory
    {
        /// <summary>Một sợi tơ VINE thật nối trần với nền. Live = số ô còn nguyên, đếm lại mỗi 10 khung.</summary>
        public sealed class Strand
        {
            public int Id, Live;
            public readonly List<int> Cells = new List<int>();
            public double Age, Flash;
        }

        /// <summary>Một cột trần sắp sập xuống đầu con mồi; Left = giây còn lại.</summary>
        public sealed class Fall
        {
            public int X, Y;
            public byte Material;
            public double Left, Total;
        }

        // ---- mạng tơ
        public readonly List<Strand> Strands = new List<Strand>();
        /// <summary>Ô → mã sợi tơ đang phủ nó (0 = không).</summary>
        public readonly byte[] Mask = new byte[N];
        public int StrandSeq;
        /// <summary>Tơ vừa rung: ai chạm, ở đâu, còn nhớ trong bao lâu.</summary>
        public Entity TremorBy;
        public double TremorX, TremorY, TremorTime;
        /// <summary>Người vừa chạm tơ thì một lúc sau mới tính lần chạm nữa.</summary>
        public readonly List<(Entity who, double left)> Calm = new List<(Entity, double)>();

        // ---- thân
        public readonly List<Fall> Falls = new List<Fall>();
        public double CollapseTime = 2.5;
        public bool[] SeenAlive = System.Array.Empty<bool>();
        public double ShakeCooldown, HugTime, PopCooldown, AirTime, GroundTime;
        public double SapPause, LastHp = double.NaN, FreshTime, DouseCooldown, ShedCooldown;
        /// <summary>Vừa bứt chân cháy ở phía này (0 = không): đu tơ né sang phía kia.</summary>
        public int DodgeSide;
        public double DodgeTime;
        /// <summary>Vỏ loé sáng khi chặn đòn (chỉ để vẽ).</summary>
        public double BarkFlash;
        public double ClimbX;
        public int ClimbFrame = -1000;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.List(Strands, t => {
                s.I32(ref t.Id, "id");
                s.I32(ref t.Live, "live");
                s.F64(ref t.Age, "age");
                s.F64(ref t.Flash, "flash");
                s.Cells(t.Cells, "cells");
                foreach (int i in t.Cells)                              // ô có thể đã thuộc về sợi giăng sau
                {
                    bool mine = Mask[i] == t.Id;
                    s.Bool(ref mine, "mine");
                    if (s.Reading && mine) Mask[i] = (byte)t.Id;
                }
            }, "strands");
            s.I32(ref StrandSeq, "seq");
            r.Body(s, ref TremorBy, "tremor");
            s.F64(ref TremorX, "tremor.x");
            s.F64(ref TremorY, "tremor.y");
            s.F64(ref TremorTime, "tremor.t");
            int calm = s.Count(Calm.Count, "calm");
            if (s.Reading) Calm.Clear();
            for (int k = 0; k < calm; k++)
            {
                (Entity who, double left) c = s.Reading ? default : Calm[k];
                r.Body(s, ref c.who, "calm");
                s.F64(ref c.left, "calm.t");
                if (s.Reading) Calm.Add(c);
            }
            s.List(Falls, f => {
                s.I32(ref f.X, "x");
                s.I32(ref f.Y, "y");
                s.U8(ref f.Material, "mat");
                s.F64(ref f.Left, "left");
                s.F64(ref f.Total, "total");
            }, "falls");
            s.F64(ref CollapseTime, "collapseT");
            int legs = s.Count(SeenAlive.Length, "seen");
            if (s.Reading) SeenAlive = new bool[legs];
            for (int k = 0; k < legs; k++) s.Bool(ref SeenAlive[k], "seen");
            s.F64(ref ShakeCooldown, "shakeCd");
            s.F64(ref HugTime, "hugT");
            s.F64(ref PopCooldown, "popCd");
            s.F64(ref AirTime, "airT");
            s.F64(ref GroundTime, "groundT");
            s.F64(ref SapPause, "sapPause");
            s.F64(ref LastHp, "sapHp");
            s.F64(ref FreshTime, "freshT");
            s.F64(ref DouseCooldown, "douseCd");
            s.F64(ref ShedCooldown, "shedCd");
            s.I32(ref DodgeSide, "dodge");
            s.F64(ref DodgeTime, "dodgeT");
            s.F64(ref BarkFlash, "barkT");
            s.F64(ref ClimbX, "climbX");
            s.I32(ref ClimbFrame, "climbF");
        }
    }

    /// <summary>Trí nhớ của đòn đang ra.</summary>
    public sealed class SpiderMove : MoveMemory
    {
        /// <summary>Giăng tơ: số ô vừa giăng · cọc rễ: số ô gỗ đã mọc.</summary>
        public int Grown;
        /// <summary>Bẻ đá: khối đang bẻ và vết nứt đã chạy tới đâu (0..1).</summary>
        public Entity Chunk;
        public double Snap;
        /// <summary>Trói kén: con mồi đã khoá, và có phải vồ theo tơ rung không (gần như không gồng).</summary>
        public Entity Prey;
        public bool Fast;

        public override void Sync(StateSync s, StateRefs r)
        {
            s.I32(ref Grown, "grown");
            r.Chunk(s, ref Chunk, "chunk");
            s.F64(ref Snap, "snap");
            r.Body(s, ref Prey, "prey");
            s.Bool(ref Fast, "fast");
        }
    }
}
