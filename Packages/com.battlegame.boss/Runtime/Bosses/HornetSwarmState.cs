using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.State;

namespace Battle.Bosses
{
    /// <summary>
    /// Một con Giác Phong. Khác đao trùng, đàn này nằm trong mô phỏng: lửa, nước, gió, dây leo và khối đá đều tác động lên từng
    /// con.
    /// </summary>
    public sealed class Hornet
    {
        public double X, Y, Vx, Vy, Health = 100;
        /// <summary>
        /// Đang cháy (lan sang con bên cạnh) · cánh ướt nặng, rơi xuống đất · đã ngâm nước bao lâu · vướng dây leo · bị gió thổi
        /// văng.
        /// </summary>
        public double Fire, Wet, Drowning, Vine, Scatter;
        /// <summary>Quỹ đạo riêng quanh Hạch Chúa: góc, bán kính, tốc độ quay.</summary>
        public double Angle, Radius, Spin;
        /// <summary>Đang góp mặt trong một đội hình, và chỗ của nó trong hình.</summary>
        public bool Assigned;
        public double SlotX, SlotY;

        /// <summary>Còn giữ được vị trí trong đội hình không.</summary>
        public bool InForm => Health > 0 && Assigned && Wet <= 0 && Vine <= 0 && Scatter <= 0;

        void Sync(StateSync s)
        {
            s.F64(ref X, "x");
            s.F64(ref Y, "y");
            s.F64(ref Vx, "vx");
            s.F64(ref Vy, "vy");
            s.F64(ref Health, "hp");
            s.F64(ref Fire, "fire");
            s.F64(ref Wet, "wet");
            s.F64(ref Drowning, "drown");
            s.F64(ref Vine, "vine");
            s.F64(ref Scatter, "scatter");
            s.F64(ref Angle, "angle");
            s.F64(ref Radius, "radius");
            s.F64(ref Spin, "spin");
            s.Bool(ref Assigned, "assigned");
            s.F64(ref SlotX, "slotX");
            s.F64(ref SlotY, "slotY");
        }

        /// <summary>Một con có thể nằm trong nhiều danh sách (cả đàn, đội hình của đòn): đọc lại vẫn là cùng một con.</summary>
        internal static void Sync(StateSync s, List<Hornet> list, string label)
        {
            int n = s.Count(list.Count, label);
            if (s.Reading) list.Clear();
            for (int k = 0; k < n; k++)
            {
                Hornet h = s.Reading ? null : list[k];
                s.Shared(ref h, q => q.Sync(s));
                if (s.Reading) list.Add(h);
            }
        }
    }

    /// <summary>Trí nhớ của Đàn Giác Phong.</summary>
    public sealed class HornetSwarmMemory : BossMemory
    {
        public readonly List<Hornet> Hornets = new List<Hornet>();
        public bool Built, Landed;
        /// <summary>Đang tụ thành một hình.</summary>
        public bool Forming;
        /// <summary>Vừa đẻ đàn: chưa vỡ đàn lại được · vừa có con chết: ngừng đẻ · đã tích bao lâu cho con kế tiếp.</summary>
        public double ImmuneTime, RegenPause, RegenTime;
        /// <summary>Số con đang hộ vệ sát Hạch Chúa · số con còn chiến đấu được.</summary>
        public int Escort, Fit;
        public double HoverY = 78;
        public double GuardFlash, FlankFlash;

        public override void Sync(StateSync s, StateRefs r)
        {
            Hornet.Sync(s, Hornets, "hornets");
            s.Bool(ref Built, "built");
            s.Bool(ref Landed, "landed");
            s.Bool(ref Forming, "forming");
            s.F64(ref ImmuneTime, "immune");
            s.F64(ref RegenPause, "regenPause");
            s.F64(ref RegenTime, "regenT");
            s.I32(ref Escort, "escort");
            s.I32(ref Fit, "fit");
            s.F64(ref HoverY, "hoverY");
            s.F64(ref GuardFlash, "guardFlash");
            s.F64(ref FlankFlash, "flankFlash");
        }
    }

    /// <summary>Trí nhớ của đòn đang ra.</summary>
    public sealed class HornetSwarmMove : MoveMemory
    {
        /// <summary>Một mũi nhọn của Tản Đàn.</summary>
        public sealed class Squad
        {
            public readonly List<Hornet> Hornets = new List<Hornet>();
            /// <summary>Chỗ rình so với đối thủ, và phóng đi ở giây thứ mấy.</summary>
            public double OffsetX, OffsetY, LaunchAt;
            public double X, Y, Vx, Vy;
            public bool Launched;
            public EntitySet Hit;
        }

        public bool Ready;
        /// <summary>Đội hình (Lồng Kẹp: tấm trái) · tấm phải của Lồng Kẹp.</summary>
        public readonly List<Hornet> Form = new List<Hornet>(), Right = new List<Hornet>();
        public readonly List<Squad> Squads = new List<Squad>();
        /// <summary>Nối từ đòn trước: nhắm lại đối thủ thay vì dùng chỗ nhắm cũ.</summary>
        public bool Chained;
        /// <summary>Cự Kiếm: cột x, mũi kiếm, và hai dải quét đã đi bao xa. Vòng Cưa, Lồng Kẹp: tâm hình.</summary>
        public double X, Y, Reach;
        public double Vx, Vy;
        /// <summary>Mũi Khoan: hướng phóng. Vòng Cưa: góc vòng ngoài, Angle2 = vòng trong.</summary>
        public double Angle, Angle2, Ux, Uy;
        /// <summary>Lồng Kẹp: khoảng từ tâm tới mỗi tấm, và đã đập chưa.</summary>
        public double Gap = 44;
        public bool Clapped;
        /// <summary>Mũi Khoan: còn đổi hướng mấy lần (−1 = chưa tính), và đang ngắm lại.</summary>
        public int Bounces = -1;
        public bool Again;
        /// <summary>Độ chốt hình 0..1 (để vẽ thước đo).</summary>
        public double Lock;
        public EntitySet Hit, Swept;
        public readonly List<HitDelay> Sawn = new List<HitDelay>();

        public override void Sync(StateSync s, StateRefs r)
        {
            s.Bool(ref Ready, "ready");
            Hornet.Sync(s, Form, "form");
            Hornet.Sync(s, Right, "right");
            s.List(Squads, q => {
                Hornet.Sync(s, q.Hornets, "squad");
                s.F64(ref q.OffsetX, "ox");
                s.F64(ref q.OffsetY, "oy");
                s.F64(ref q.LaunchAt, "at");
                s.F64(ref q.X, "x");
                s.F64(ref q.Y, "y");
                s.F64(ref q.Vx, "vx");
                s.F64(ref q.Vy, "vy");
                s.Bool(ref q.Launched, "launched");
                r.Bodies(s, ref q.Hit, "hit");
            }, "squads");
            s.Bool(ref Chained, "chained");
            s.F64(ref X, "x");
            s.F64(ref Y, "y");
            s.F64(ref Reach, "reach");
            s.F64(ref Vx, "vx");
            s.F64(ref Vy, "vy");
            s.F64(ref Angle, "angle");
            s.F64(ref Angle2, "angle2");
            s.F64(ref Ux, "ux");
            s.F64(ref Uy, "uy");
            s.F64(ref Gap, "gap");
            s.Bool(ref Clapped, "clapped");
            s.I32(ref Bounces, "bounces");
            s.Bool(ref Again, "again");
            s.F64(ref Lock, "lock");
            r.Bodies(s, ref Hit, "hit");
            r.Bodies(s, ref Swept, "swept");
            s.List(Sawn, d => d.Sync(s, r), "sawn");
        }
    }
}
