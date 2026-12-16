using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Bosses;
using Battle.Ecs;
using Battle.Matter;
using Battle.View;

namespace Battle.BossView
{
    /// <summary>
    /// Hình của một boss — mỗi boss một lớp con. Chỉ đọc trạng thái, không bao giờ ghi; cần rung hình thì dùng <see cref="Jitter"/> (dòng
    /// ngẫu nhiên riêng của phần vẽ).
    /// </summary>
    abstract class BossPainter
    {
        public readonly string Id;
        protected BossPainter(string id) { Id = id; }

        // ---- gán trước mỗi lần vẽ
        protected Pen G;
        protected BossWorld World;
        protected ActorWorld A;
        protected BossState B;
        protected Entity Me;
        protected int Frame;
        /// <summary>Góc trên-trái của thân (tròn pixel), cỡ thân, và tâm thân đang vẽ.</summary>
        protected double X, Y, W, H, Cx, Cy;
        /// <summary>Lõi đang hở · vừa trúng đòn nên loé trắng.</summary>
        protected bool Open, Flash;
        readonly Random _rnd = new Random(7);

        internal void Aim(Pen g, BossWorld world, Entity e, int frame)
        {
            G = g;
            World = world;
            A = world.Elements.Actors;
            Me = e;
            B = world.Of(e);
            Frame = frame;
            ref Body b = ref A.Bodies.Get(e);
            X = Numerics.DMath.Round(b.X);
            Y = Numerics.DMath.Round(b.Y);
            W = b.W;
            H = b.H;
            Cx = X + W / 2;
            Cy = Y + H / 2;
            Open = B.Stagger > 0;
            double inv = A.Vitals.Get(e).Invulnerable;
            Flash = inv > 0 && (int)(inv * 40) % 2 == 0;
        }

        protected int Face => A.Motors.Get(Me).Face;
        /// <summary>1 = pha đầu, 3 = pha cuối.</summary>
        protected int Stage => B.Stage;
        protected double Jitter(double range) => (_rnd.NextDouble() - .5) * range;
        protected static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        protected static double Lerp(double a, double b, double t) => a + (b - a) * t;
        protected double Wave(double speed, double phase = 0) => Math.Sin(Frame * speed + phase);

        // ---- hình dùng chung
        /// <summary>Hình kín qua các điểm (x, y, x, y…).</summary>
        protected void Shape(int rgb, double alpha, params double[] p) => Trace(p).To(p[0], p[1]).Fill(rgb, alpha);
        /// <summary>Viền của hình kín.</summary>
        protected void Outline(double line, int rgb, double alpha, params double[] p) => Trace(p).To(p[0], p[1]).Stroke(line, rgb, alpha);

        /// <summary>Đường gãy khúc, không khép.</summary>
        protected Pen Trace(params double[] p)
        {
            G.Begin().Move(p[0], p[1]);
            for (int k = 2; k < p.Length; k += 2) G.To(p[k], p[k + 1]);
            return G;
        }

        /// <summary>Mũi tên ngang từ x0 tới x1; wing = nửa bề ngang của đầu mũi.</summary>
        protected void Arrow(double x0, double x1, double y, double wing, double line, int rgb, double alpha)
        {
            double back = x1 + Math.Sign(x0 - x1) * wing * 1.5;
            G.Begin().Dash(x0, y, x1, y).To(back, y - wing).Dash(x1, y, back, y + wing).Stroke(line, rgb, alpha);
        }

        /// <summary>Mảng trần sắp rụng: cột bụi dưới nó đậm dần.</summary>
        protected void RoofWarnings(List<RoofFall> falls, int rgb)
        {
            foreach (RoofFall f in falls)
            {
                double k = 1 - Math.Max(0, f.Left) / f.Total;
                G.Rect(f.X - 6, f.Y, 13, 210, rgb, .1 + k * .26);
                G.Rect(f.X - 6, f.Y, 13, 2, rgb, .55 + k * .45);
            }
        }

        /// <summary>Vòng sáng quanh người đang leo lên thân nó: đang đứng trên một mặt sàn, hay đang bám.</summary>
        protected void RiderRings(List<Rider> riders, int stands)
        {
            foreach (Rider r in riders) G.Circle(r.X, r.Y, 8, .9, r.Stands ? stands : 0xffd27a, .85);
        }

        /// <summary>Thanh đo nhỏ trên đầu. mark: vạch ngưỡng (âm = không có).</summary>
        protected void Gauge(double width, double y, double share, int rgb, double mark = -1)
        {
            double x = Math.Round(Cx - width / 2);
            G.Rect(x - 1, y - 1, width + 2, 3, Night, .82);
            G.Rect(x, y, Math.Round(width * Clamp(share, 0, 1)), 1.5, rgb);
            if (mark >= 0) G.Rect(x + Math.Round(width * Math.Min(1, mark)), y - .5, 1, 2.5, 0xffffff);
        }

        protected const int Night = 0x0a0c18;

        /// <summary>Lớp dưới thân: mạng tơ, vùng báo trước…</summary>
        public virtual void Below() { }
        public abstract void Body();
        /// <summary>Hình báo trước và hiệu ứng của đòn đang ra.</summary>
        public virtual void Move(BossMove m) { }
    }
}
