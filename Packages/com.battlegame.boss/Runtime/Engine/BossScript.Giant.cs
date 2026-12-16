using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using Battle.State;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>Người đang đứng hay đang bám trên thân một boss khổng lồ.</summary>
    public sealed class Rider
    {
        public Entity Who;
        /// <summary>Đứng trên một mặt sàn của nó (không thì là đang bám, đang leo) · mặt sàn đó nằm ngay dưới Lõi.</summary>
        public bool Stands, AtTop;
        /// <summary>Tâm người đó lúc xét (để vẽ vòng sáng).</summary>
        public double X, Y;

        internal void Sync(StateSync s, StateRefs r)
        {
            r.Body(s, ref Who, "who");
            s.Bool(ref Stands, "stands");
            s.Bool(ref AtTop, "atTop");
            s.F64(ref X, "x");
            s.F64(ref Y, "y");
        }
    }

    /// <summary>Người vừa trúng một đòn đánh nhiều nhịp: còn bao lâu thì trúng nhịp sau được.</summary>
    public sealed class HitDelay
    {
        public Entity Who;
        public double Left;

        internal void Sync(StateSync s, StateRefs r)
        {
            r.Body(s, ref Who, "who");
            s.F64(ref Left, "left");
        }
    }

    /// <summary>Mảng trần sắp rụng: đếm ngược rồi mới bứt ra, để người ở dưới kịp né.</summary>
    public sealed class RoofFall
    {
        public int X, Y;
        public byte Mat;
        public double Left, Total;

        internal void Sync(StateSync s)
        {
            s.I32(ref X, "x");
            s.I32(ref Y, "y");
            s.U8(ref Mat, "mat");
            s.F64(ref Left, "left");
            s.F64(ref Total, "total");
        }
    }

    /// <summary>Đồ nghề thêm: đòn đánh nhiều nhịp, người chơi leo lên thân boss khổng lồ, trần hang rụng xuống khi nó dậm chân.</summary>
    public abstract partial class BossScript
    {
        /// <summary>Khoảng cách từ điểm (px, py) tới đoạn thẳng.</summary>
        protected static double ToSegment(double px, double py, double x0, double y0, double x1, double y1)
        {
            double vx = x1 - x0, vy = y1 - y0, len = vx * vx + vy * vy;
            if (len < 1e-4) return DMath.Hypot(px - x0, py - y0);
            double t = DMath.Max(0, DMath.Min(1, ((px - x0) * vx + (py - y0) * vy) / len));
            return DMath.Hypot(px - (x0 + t * vx), py - (y0 + t * vy));
        }

        // ---------------------------------------------------------------- đòn nhiều nhịp
        /// <summary>Đếm ngược; hết giờ thì người đó lại trúng được.</summary>
        protected void CountDown(List<HitDelay> list)
        {
            for (int n = list.Count - 1; n >= 0; n--)
                if (list[n].Left <= Dt) list.RemoveAt(n); else list[n].Left -= Dt;
        }

        protected static bool IsSpared(List<HitDelay> list, Entity e)
        {
            foreach (HitDelay d in list)
                if (d.Who == e) return true;
            return false;
        }

        // ---------------------------------------------------------------- leo và bám
        protected static bool IsRiding(List<Rider> riders, Entity e)
        {
            foreach (Rider r in riders)
                if (r.Who == e) return true;
            return false;
        }

        /// <summary>Chở người sang x nếu chỗ đó trống.</summary>
        protected void CarryTo(ref Body b, double x)
        {
            x = Clamp(x, 5, GW - b.W - 5);
            if (Open(DMath.Round(x + b.W / 2), DMath.Round(b.Y + b.H / 2))) b.X = x;
        }

        /// <summary>Đặt người lên mặt sàn ở độ cao top, sàn này vừa dời (dx, dy) trong khung.</summary>
        protected void StandOn(Entity f, double top, double dx, double dy)
        {
            ref Body b = ref BodyOf(f);
            b.Y = top - b.H;
            b.Vy = DMath.Min(0, dy / DMath.Max(Dt, .016));
            b.Ground = true;
            MotorOf(f).Jumps = 0;
            CarryTo(ref b, b.X + dx);
        }

        /// <summary>Leo ngược lên với tốc độ speed và đi theo sang x.</summary>
        protected void Hoist(Entity f, double speed, double fastest, double slowest, double x)
        {
            ref Body b = ref BodyOf(f);
            b.Vy = Clamp(DMath.Min(b.Vy, -speed) - W.Rules.Gravity * Dt * .65, -fastest, slowest);
            MotorOf(f).Jumps = 0;
            CarryTo(ref b, x);
        }

        /// <summary>Bám hờ: trượt xuống chậm, không nhanh hơn speed.</summary>
        protected void Cling(Entity f, double speed)
        {
            ref Body b = ref BodyOf(f);
            ref Motor m = ref MotorOf(f);
            b.Vy = DMath.Min(b.Vy, speed);
            m.Jumps = Math.Min(m.Jumps, 1);
        }

        // ---------------------------------------------------------------- trần rụng
        static readonly RipShape Roof = new RipShape(6, 6, 7, 10);

        /// <summary>
        /// Làm lỏng <paramref name="count"/> chỗ trần quanh x0, cách nhau gap, xê dịch jitter; mỗi chỗ rụng sau chỗ trước step
        /// giây.
        /// </summary>
        protected void LoosenRoof(List<RoofFall> falls, double x0, int count, double gap, double jitter, int from, double wait, double step)
        {
            for (int k = 0; k < count; k++)
            {
                LoosenRoof(falls, x0 + (k - (count - 1) / 2.0) * gap + (Random.Next() - .5) * jitter, from, wait + k * step);
            }
        }

        /// <summary>Làm lỏng một chỗ trần ngay trên x (dò từ độ cao from lên), wait giây sau thì rụng.</summary>
        protected void LoosenRoof(List<RoofFall> falls, double at, int from, double wait)
        {
            int x = DMath.Round(Clamp(at, 18, GW - 19)), y = from;
            while (y > 3 && Open(x, y)) y--;
            byte m = G.At(x, y);
            if (m == Mat.Dirt || m == Mat.Stone) falls.Add(new RoofFall { X = x, Y = y, Mat = m, Left = wait, Total = wait });
        }

        /// <summary>Đếm ngược các chỗ trần đã lỏng; hết giờ thì bứt một mảng tối đa most ô cho rơi, nóng sẵn heat độ.</summary>
        protected void DropRoof(List<RoofFall> falls, double most, int rgb, double heat = 0)
        {
            for (int k = 0; k < falls.Count; k++)
            {
                RoofFall f = falls[k];
                f.Left -= Dt;
                Fx.SparkIn(f.X, f.Y + 3, 10, 0, 1, rgb, 45, .55, .58);
                if (f.Left > 0) continue;
                falls.RemoveAt(k--);
                Entity e = RipChunk(f.X, f.Y, f.Mat, most, Roof);
                if (e.IsNone) continue;
                if (heat > 0)
                {
                    ref Chunk c = ref ChunkOf(e);
                    c.Hot = heat;
                    for (int q = 0; q < c.N; q++) c.Heats[q] = (byte)heat;
                }
                ThrowChunk(e, 0, 35);
                Fx.Shake(4);
                Fx.Ring(f.X, f.Y + 6, 12, rgb);
            }
        }
    }
}
