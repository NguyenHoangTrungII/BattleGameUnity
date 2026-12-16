using System;
using System.Collections.Generic;
using Battle.Model;

namespace Battle.Bosses
{
    /// <summary>Nút của người lái boss, cùng thứ tự với nút của võ sĩ.</summary>
    public enum BossButton : byte { Primary = 0, Secondary = 1, Melee = 2, Mobility = 3 }

    /// <summary>Một đòn: chữ và số hiển thị. Cơ chế gắn vào lúc khởi động, xem <see cref="BossScript"/>.</summary>
    public sealed class MoveDef
    {
        public string Id, Label, Tell = "", Fail = "", MeterLabel = "";
        /// <summary>Thứ tự trong BossDef.Moves.</summary>
        public int Index;
        /// <summary>Bán kính vòng báo đòn lúc lấy đà (0 = không vẽ).</summary>
        public double Ring;
        /// <summary>Đòn dùng tay: tay đứt giữa chừng thì đòn hủy.</summary>
        public bool Arms;
        /// <summary>Tầm ngắm tối đa của người lái (NaN = không giới hạn).</summary>
        public double Range = double.NaN;
    }

    /// <summary>Luật AI: mỗi lượt quay một số, xét từ trên xuống, luật đầu tiên đạt thì ra đòn đó.</summary>
    public sealed class RuleDef
    {
        public MoveDef Move;
        /// <summary>Chỉ ra đòn khi số quay nhỏ hơn mức này.</summary>
        public double Below = double.NaN;
        /// <summary>Tên điều kiện, cài bằng mã trong lớp boss ("" = không cần).</summary>
        public string When = "";
    }

    public sealed class PhaseDef
    {
        public string Id, Label;
        public double Below, Tempo = double.NaN;
    }

    public sealed class ControlDef
    {
        public BossButton Button;
        public string Label, Hint = "", Fail = "";
        public MoveDef Move;
        /// <summary>Khác "": tên hàm chọn đòn theo tình huống, cài bằng mã.</summary>
        public string Pick = "";
    }

    public sealed class DifficultyDef
    {
        public string Id, Label;
        public double Hp, Tempo = double.NaN, TempoMul = 1, RegrowCap = double.NaN;
        public BossNumbers Numbers;
    }

    public sealed class ArmorRule
    {
        /// <summary>Bá thể: không bị choáng ngoài lúc hở Lõi.</summary>
        public bool Super = true;
        public double KnockMin = .95, ThreatDecay = 9, Guard = 1;
        /// <summary>Lõi hở thì sát thương lặt vặt cũng nhân hệ số.</summary>
        public bool ChipVulnerable;
    }

    /// <summary>Rơi mạnh xuống đất thì hở Lõi.</summary>
    public sealed class LandRule
    {
        public double Speed = 105, Stun = .45, DamageFrom = 90, DamagePer = .08, DamageMax = 18, DamageMin = 1, Shake = 8, RingR = 24,
            Immune;

        public bool Once;
        public Element Element = Element.Neutral;
        public int Sparks = 14, SparkRgb = 0xffffff, RingRgb = 0xffffff;
    }

    public sealed class BodyRule
    {
        /// <summary>true = treo bằng chân, false = đi bộ.</summary>
        public bool Hangs;
        /// <summary>Câu nhắc phím di chuyển cho người lái.</summary>
        public string Steer = "";

        // treo: lò xo kéo Lõi về điểm rình
        public double Stiffness = 6.2, PerLimb = 1.1, MaxVx = 170, MaxVy = 150, HangResponse = 8, StunDamp = .88, PilotSpeed = 110,
            PilotLead = 48;

        /// <summary>Vùng điểm rình hợp lệ, AI và người lái dùng chung.</summary>
        public double AreaX0 = 10, AreaX1 = 470, AreaY0 = 10, AreaY1 = 232;
        // mất treo: rơi tự do
        public double GroundDrag = 6, AirDrag = 1.2;
        // đi bộ
        public double Gain = 4, WalkSpeed = 60, WalkResponse = 6;
    }

    /// <summary>Hướng mọc của một chân. Góc tính bằng radian, 0 = sang phải, dương = xuống dưới.</summary>
    public sealed class LegSlot
    {
        public string Name;
        public double AngleLeft, AngleRight, Ideal, AttachY, KneeLift;
        public double AvoidBelow = double.NaN, AvoidBelowCost, AvoidAbove = double.NaN, AvoidAboveCost;
    }

    /// <summary>Một nhóm chi. Chân (support) giữ thân, tay (manipulator) cầm khối và trói người. Cả hai là pixel vật chất thật.</summary>
    public sealed class LimbDef
    {
        public string Id, Label, Unit, HudTag = "", Panel;
        public bool Supports;
        public byte Material;
        /// <summary>Chất nào còn tính là liền mạch khi kiểm đứt.</summary>
        public bool[] Conducts;
        public int[] Sides = { -1, 1 };
        public string[] SideNames = { "Trái", "Phải" };
        public double RootRadius = 2.8;
        public int Width = 3, WidthFertile = 3;
        public bool Burns;
        public byte BurnInto;
        public double BurnCells, BurnHeat;
        public int CutRgb = 0xffffff, CutRingRgb = 0xffffff;

        // ---- chân
        public bool[] AnchorOk, Fertile;
        public double[] AnchorScore;
        public LegSlot[] Slots = Array.Empty<LegSlot>();
        public double[] Rays = { -.42, -.24, -.1, 0, .1, .24, .42 };
        public double RayFrom = 20, RayStep = 4, DistanceCost = .45, AngleCost = 35;
        public double ReachSpawn = 132, ReachRegrow = 128, ReachStep = 124;
        public double RegrowBare = 1.2, RegrowBurnt = 1.8, RegrowRetry = .6, RegrowLost = 1.4, RegrowMaxStagger = .6;
        public double AttachX = 6;
        public double KneeBase = 16, KneePerLength = .18, KneeMin = 12, KneeMax = 30, KneeOut = .55, KneeUp = .75, KneeSide = 6;
        /// <summary>Đứt sát thân trong bán kính này thì mọc lại gần như ngay (0 = không có).</summary>
        public double GuardR, GuardRegrow, GuardHold;
        /// <summary>Gốc chân quanh Lõi không dẫn nhiệt ra cả chân (0 = không có).</summary>
        public double InsulateR;
        public int KneeRgb = 0xcccccc, KneeFertileRgb = 0xffffff, FootRgb = 0xd8b47c, BurnRgb = 0xff7a2f, RegrowRgb = 0xffffff;

        // ---- tay
        /// <summary>Trạng thái gắn lên người đang bị tay giữ (None nếu không có).</summary>
        public Status? Binds;
        /// <summary>Tay mọc từ đỉnh chân của nhóm này (−1 = mọc thẳng từ thân).</summary>
        public int RootFrom = -1;
        public double RootX = 6, RootY, Bow = 6;
        public double SeverKeep = .2, SeverFall = 15, ReleaseKeep = .25, ReleaseFall = 20, InterruptCooldown = 1.2;
        public string InterruptTell = "";
    }

    public sealed class BossText
    {
        public string Falling = "MẤT THĂNG BẰNG — ĐANG RƠI!", Stagger = "LÕI HỞ!", Defeated = "ĐÃ HẠ GỤC BOSS!", PlayerDown = "BẠN ĐÃ GỤC";
    }

    public sealed class BossLook
    {
        public int Tell = 0xffd27a, RipRing = 0xffffff, RipDust = 0xf0d3a8;

        public int Accent = 0x47b863, Alert = 0xffd27a, Hp = 0x47b863, HpAlert = 0xff9d57, Ok = 0x7ae891, HudTell = 0xb5f5c0,
            Pip = 0x47b863,
            PipFertile = 0x7ae891;
    }

    /// <summary>Lời khuyên và ghi chú cho bảng hướng dẫn.</summary>
    public sealed class BossNote { public string Title, Text; }

    /// <summary>Toàn bộ dữ liệu của một boss (Resources/Battle/Bosses/&lt;id&gt;.json). Cơ chế đòn nằm ở lớp con của BossScript.</summary>
    public sealed class BossDef
    {
        public string Id, Name, Short, HudName, Description;
        public CharacterDef Character;
        public double W, H;
        public int SlotColor;
        public DifficultyDef[] Difficulties;
        public PhaseDef[] Phases;
        public ArmorRule Armor = new ArmorRule();
        public LandRule Land;
        public BodyRule Body = new BodyRule();
        public LimbDef[] Limbs;
        public double FirstDelay = 1.1, CancelCooldown = .4, PilotReach = 150;
        public RuleDef[] Rules;
        public MoveDef[] Moves;
        public ControlDef[] Controls;
        public StatusDef[] Statuses;
        public BossText Text = new BossText();
        public BossLook Look = new BossLook();
        public Dictionary<Element, string> Tips = new Dictionary<Element, string>();
        public BossNote[] Notes;

        public MoveDef Move(string id)
        {
            foreach (MoveDef m in Moves)
                if (m.Id == id) return m;
            throw new ArgumentException("Boss '" + Id + "' không có đòn '" + id + "'");
        }

        public int DifficultyIndex(string id)
        {
            for (int k = 0; k < Difficulties.Length; k++)
                if (Difficulties[k].Id == id) return k;
            return 0;
        }
    }
}
