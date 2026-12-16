using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.State;

namespace Battle.Bosses
{
    /// <summary>Gắn lên nhân vật là boss. Mọi thứ thay đổi của boss nằm trong một <see cref="BossState"/>.</summary>
    public struct Boss { public BossState State; }

    /// <summary>
    /// Người lái boss. Có component này thì AI nhường quyền, gỡ ra thì AI lái tiếp. Người chơi, tay cầm hay gói tin mạng chỉ cần ghi
    /// vào đây mỗi khung; cùng chuỗi đầu vào thì cùng kết quả.
    /// </summary>
    public struct BossPilot
    {
        /// <summary>−1..1. Boss treo trần: dời điểm rình. Boss đi bộ: đi trái/phải.</summary>
        public double DirX, DirY;
        /// <summary>Con trỏ (ô lưới) và cỡ tay.</summary>
        public double AimX, AimY, Radius;
        /// <summary>Nút đang GIỮ. Engine tự tách lúc bấm và lúc thả.</summary>
        public bool Primary, Secondary, Melee, Mobility;
        /// <summary>Ra một đòn theo tên trong WantTime giây tới (nút Đạo diễn, kịch bản kiểm thử).</summary>
        public MoveDef Want;
        public double WantTime;
        public bool Cancel, IgnoreCooldown;

        public bool Down(BossButton b) => b switch
        {
            BossButton.Primary => Primary,
            BossButton.Secondary => Secondary,
            BossButton.Melee => Melee,
            _ => Mobility
        };
    }

    /// <summary>Tay của người lái: con trỏ đã giới hạn trong tầm với, vết tay để đo cú vẩy, và các lần bấm đang chờ.</summary>
    public sealed class PilotHand
    {
        public const int TrailMax = 6;
        public double X, Y, R = 11;
        public readonly double[] TrailX = new double[TrailMax], TrailY = new double[TrailMax];
        public readonly int[] TrailFrame = new int[TrailMax];
        public int TrailCount;
        public readonly bool[] Down = new bool[4];
        /// <summary>Bấm sớm một chút vẫn ra đòn: mỗi nút nhớ lần bấm trong vài phần mười giây.</summary>
        public readonly double[] Press = new double[4];

        internal void Push(double x, double y, int frame)
        {
            if (TrailCount == TrailMax)
            {
                for (int k = 1; k < TrailMax; k++)
                {
                    TrailX[k - 1] = TrailX[k];
                    TrailY[k - 1] = TrailY[k];
                    TrailFrame[k - 1] = TrailFrame[k];
                }
                TrailCount--;
            }
            TrailX[TrailCount] = x;
            TrailY[TrailCount] = y;
            TrailFrame[TrailCount++] = frame;
        }

        internal void ClearPress()
        {
            for (int k = 0; k < 4; k++) Press[k] = 0;
        }

        internal void Sync(StateSync s)
        {
            s.F64(ref X, "x");
            s.F64(ref Y, "y");
            s.F64(ref R, "r");
            s.I32(ref TrailCount, "trail#");
            for (int k = 0; k < TrailCount; k++)
            {
                s.F64(ref TrailX[k], "trail.x");
                s.F64(ref TrailY[k], "trail.y");
                s.I32(ref TrailFrame[k], "trail.f");
            }
            for (int k = 0; k < 4; k++)
            {
                s.Bool(ref Down[k], "down");
                s.F64(ref Press[k], "press");
            }
        }
    }

    // ------------------------------------------------------------------ chi
    /// <summary>Một chi: dải pixel vật chất thật trên lưới, xoá và vẽ lại mỗi khung theo dáng mới.</summary>
    public abstract class Limb
    {
        public readonly LimbDef Def;
        public readonly int Side;
        public readonly string Name;
        public int Width;
        public double TipX, TipY, Heat;
        /// <summary>
        /// Ô tự mọc ra · mọi ô chi đi qua (kể cả ô có sẵn cùng chất) · vài ô ngọn. Kiểm đứt bằng cách loang từ gốc tới ngọn.
        /// </summary>
        public readonly List<int> Cells = new List<int>(), Path = new List<int>(), End = new List<int>();

        protected Limb(LimbDef def, int side, string name)
        {
            Def = def;
            Side = side;
            Name = name;
            Width = def.Width;
        }

        protected void SyncBody(StateSync s)
        {
            s.I32(ref Width, "width");
            s.F64(ref TipX, "tipX");
            s.F64(ref TipY, "tipY");
            s.F64(ref Heat, "heat");
            s.Cells(Cells, "cells");
            s.Cells(Path, "path");
            s.Cells(End, "end");
        }
    }

    /// <summary>Chân: bám địa hình và giữ Lõi.</summary>
    public sealed class Leg : Limb
    {
        public readonly int Slot;
        public bool Alive, Fertile;
        /// <summary>Ô địa hình đang bám, ô trống kề nó mà chân mọc ra, và chất của chỗ bám.</summary>
        public int FootX, FootY, StartX, StartY;
        public byte Anchor;
        public double KneeX, KneeY, RegrowTime;
        /// <summary>
        /// Đứt gốc trong vỏ: vẫn tính là đang bám thêm chừng này giây · vừa phóng chân xa: được căng quá tầm chừng này giây.
        /// </summary>
        public double HoldTime, StretchTime;
        /// <summary>Lần mọc tới là phóng chân: tầm tìm chỗ bám, số giây được căng, chỉ nhận chỗ cao hơn Lõi chừng này ô.</summary>
        public double BurstReach, BurstStretch, BurstUp;
        /// <summary>Bị công cụ thử nghiệm chặt: vỏ bọc gốc không cứu.</summary>
        public bool ForceCut;
        public Leg(LimbDef def, int side, int slot, string name) : base(def, side, name) { Slot = slot; }

        internal void Sync(StateSync s)
        {
            s.Bool(ref Alive, "alive");
            s.Bool(ref Fertile, "fertile");
            s.I32(ref FootX, "footX");
            s.I32(ref FootY, "footY");
            s.I32(ref StartX, "startX");
            s.I32(ref StartY, "startY");
            s.U8(ref Anchor, "anchor");
            s.F64(ref KneeX, "kneeX");
            s.F64(ref KneeY, "kneeY");
            s.F64(ref RegrowTime, "regrowT");
            s.F64(ref HoldTime, "holdT");
            s.F64(ref StretchTime, "stretchT");
            s.F64(ref BurstReach, "burstReach");
            s.F64(ref BurstStretch, "burstStretch");
            s.F64(ref BurstUp, "burstUp");
            s.Bool(ref ForceCut, "forceCut");
            SyncBody(s);
        }
    }

    /// <summary>Tay: cầm khối rắn hoặc trói người. Chỉ hiện ra trong lúc ra đòn.</summary>
    public sealed class Arm : Limb
    {
        public bool Active;
        public double RootX, RootY;
        public Entity Chunk, Bound;
        public Arm(LimbDef def, int side, string name) : base(def, side, name) { }

        internal void Sync(StateSync s, StateRefs r)
        {
            s.Bool(ref Active, "active");
            s.F64(ref RootX, "rootX");
            s.F64(ref RootY, "rootY");
            r.Chunk(s, ref Chunk, "chunk");
            r.Body(s, ref Bound, "bound");
            SyncBody(s);
        }
    }

    // ------------------------------------------------------------------ đòn
    /// <summary>Trí nhớ riêng của đòn đang ra, mới tinh mỗi lần ra đòn. Mỗi boss có lớp con chứa các trường đòn của nó cần.</summary>
    public abstract class MoveMemory { public abstract void Sync(StateSync s, StateRefs r); }

    /// <summary>Trí nhớ riêng của một boss suốt trận (mạng tơ, túi bụng, đàn ong…).</summary>
    public abstract class BossMemory { public abstract void Sync(StateSync s, StateRefs r); }

    /// <summary>Đòn đang ra: máy trạng thái theo bước (Sub), T = số giây nhịp đòn ở bước này.</summary>
    public sealed class BossMove
    {
        public MoveDef Def;
        public int Sub;
        public double T, X, Y, Ring;
        /// <summary>Bên ra đòn (−1 trái, +1 phải, 0 = chưa chọn).</summary>
        public int Side;
        /// <summary>Đòn tăng tốc thân treo (đu, lao) · đòn tự lái thân đi bộ với vận tốc này (NaN = đi theo điểm rình).</summary>
        public double Speed = 1, Drive = double.NaN;
        /// <summary>Nút mà người lái đã bấm để ra đòn (−1 = AI hoặc ra theo tên).</summary>
        public int Button = -1;
        public MoveMemory Memory;
    }

    /// <summary>Toàn bộ trạng thái của một boss trong trận.</summary>
    public sealed class BossState
    {
        public readonly BossDef Def;
        public readonly DifficultyDef Difficulty;
        /// <summary>Nhân vật mang trạng thái này.</summary>
        public readonly Entity Self;
        public BossNumbers Numbers => Difficulty.Numbers;
        public readonly Leg[] Legs;
        public readonly Arm[] Arms;

        // ---- thế
        /// <summary>Đang treo được bằng chân. Boss đi bộ: luôn false.</summary>
        public bool Suspended;
        /// <summary>
        /// Giây Lõi còn hở · sát thương vừa ăn, quên dần · giây còn được kéo lên dù thiếu chân · giây rơi lại không hở Lõi.
        /// </summary>
        public double Stagger, Threat, Lift, LandImmune;
        /// <summary>Máu đã mất trong lần hở Lõi này.</summary>
        public double WindowDamage;
        /// <summary>Điểm rình: nơi Lõi muốn tới.</summary>
        public double GoalX, GoalY;
        /// <summary>Boss tự làm đau mình: không qua giáp, không nhân hệ số hở Lõi.</summary>
        public bool SelfHit;

        // ---- đòn
        public BossMove Move;
        public double Cooldown, CooldownMax;
        /// <summary>Chỉ số trong Def.Phases, −1 = pha đầu.</summary>
        public int Phase = -1;
        /// <summary>1 = pha đầu, 2 = pha giữa, 3 = pha cuối.</summary>
        public int Stage => Phase < 0 ? 1 : 1 + Def.Phases.Length - Phase;
        public string Tell = "";
        public double TellTime;

        // ---- mắt: đối thủ, tay và thân, tính lại đầu mỗi khung; không có đối thủ thì nhớ chỗ cuối cùng
        public Entity Foe;
        public double FoeX, FoeY, FoeDistance, HandX, HandY, HandR = 11, Cx, Cy, HpShare = 1, Tempo = 1, Dt;

        // ---- người lái
        public PilotHand Hand = new PilotHand();
        public Entity Lock;
        public double AimX, AimY;

        public BossMemory Own;

        internal BossState(Entity self, BossDef def, DifficultyDef difficulty, BossMemory own)
        {
            Self = self;
            Def = def;
            Difficulty = difficulty;
            Own = own;
            Cooldown = def.FirstDelay;
            Suspended = def.Body.Hangs;
            var legs = new List<Leg>();
            var arms = new List<Arm>();
            foreach (LimbDef d in def.Limbs)
                for (int k = 0; k < d.Sides.Length; k++)
                    if (!d.Supports) arms.Add(new Arm(d, d.Sides[k], d.Label + " " + d.SideNames[k]));
                    else
                        for (int q = 0; q < d.Slots.Length; q++)
                            legs.Add(new Leg(d, d.Sides[k], q, d.SideNames[k] + " " + d.Slots[q].Name));
            Legs = legs.ToArray();
            Arms = arms.ToArray();
        }

        public int LegsAlive
        {
            get
            {
                int n = 0;
                foreach (Leg l in Legs)
                    if (l.Alive) n++;
                return n;
            }
        }

        /// <summary>Ra đòn được không: boss treo phải đang treo, boss đi bộ phải không hở Lõi.</summary>
        public bool CanAct => Def.Body.Hangs ? Suspended : Stagger <= 0;

        internal void Sync(StateSync s, StateRefs r, System.Func<MoveMemory> newMove)
        {
            s.Bool(ref Suspended, "suspended");
            s.F64(ref Stagger, "stagger");
            s.F64(ref Threat, "threat");
            s.F64(ref Lift, "lift");
            s.F64(ref LandImmune, "landImmune");
            s.F64(ref WindowDamage, "winDmg");
            s.F64(ref GoalX, "goalX");
            s.F64(ref GoalY, "goalY");
            s.F64(ref Cooldown, "cd");
            s.F64(ref CooldownMax, "cdMax");
            s.I32(ref Phase, "phase");
            s.Str(ref Tell);
            s.F64(ref TellTime, "tellT");
            r.Body(s, ref Foe, "foe");
            s.F64(ref FoeX, "fx");
            s.F64(ref FoeY, "fy");
            s.F64(ref FoeDistance, "foeDist");
            s.F64(ref HandX, "ax");
            s.F64(ref HandY, "ay");
            s.F64(ref HandR, "handR");
            s.F64(ref Cx, "cx");
            s.F64(ref Cy, "cy");
            s.F64(ref HpShare, "hpFrac");
            s.F64(ref Tempo, "tempo");
            s.F64(ref Dt, "dt");
            Hand.Sync(s);
            r.Body(s, ref Lock, "lock");
            s.F64(ref AimX, "aimX");
            s.F64(ref AimY, "aimY");
            foreach (Leg l in Legs)
            {
                s.Enter("leg");
                l.Sync(s);
                s.Leave();
            }
            foreach (Arm a in Arms)
            {
                s.Enter("arm");
                a.Sync(s, r);
                s.Leave();
            }
            bool moving = Move != null;
            s.Bool(ref moving, "move");
            if (!moving) Move = null;
            else
            {
                BossMove m = s.Reading ? Move = new BossMove { Memory = newMove() } : Move;
                int which = s.Reading ? 0 : m.Def.Index;
                s.I32(ref which, "move.id");
                m.Def = Def.Moves[which];
                s.I32(ref m.Sub, "move.sub");
                s.F64(ref m.T, "move.t");
                s.F64(ref m.X, "move.x");
                s.F64(ref m.Y, "move.y");
                s.F64(ref m.Ring, "move.ring");
                s.I32(ref m.Side, "move.side");
                s.F64(ref m.Speed, "move.speed");
                s.F64(ref m.Drive, "move.drive");
                s.I32(ref m.Button, "move.btn");
                s.Enter("mem");
                m.Memory.Sync(s, r);
                s.Leave();
            }
            s.Enter("own");
            Own.Sync(s, r);
            s.Leave();
        }
    }
}
