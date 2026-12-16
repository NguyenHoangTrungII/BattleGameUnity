using System;
using Battle.Bosses;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.BossView
{
    /// <summary>
    /// Đàn Đao Trùng: Con Mắt Chúa và 48 con trùng. Đàn trùng không tham gia mô phỏng (va chạm đều tính trên khối vũ khí), nên nó sống
    /// ngay trong phần vẽ: mỗi khung mới thì bước một nhịp, dùng dòng ngẫu nhiên riêng.
    /// </summary>
    sealed class BladeSwarmPainter : BossPainter
    {
        const int Crimson = 0xff5e6c, Amber = 0xffd27a, Count = 48;

        struct Bug
        {
            public double X, Y, Vx, Vy, Angle, Radius, Spin, Face;
            /// <summary>Đang cắp một hạt vật chất vừa gặm.</summary>
            public bool Carries;
        }

        readonly Bug[] _bugs = new Bug[Count];
        Entity _owner;
        int _seen = -1, _pouch, _weapons;
        bool _broken;

        public BladeSwarmPainter() : base("dan-dao-trung") { }
        BladeSwarmMemory S => (BladeSwarmMemory)B.Own;
        ChunkOps Chunks => World.Elements.Matter.Chunks;

        // ---------------------------------------------------------------- đàn trùng
        void Follow()
        {
            if (_owner != Me || Frame < _seen || Frame - _seen > 30) Gather();
            for (; _seen < Frame; _seen++) Step();
        }

        void Gather()
        {
            _owner = Me;
            _seen = Frame;
            _pouch = S.Pouch.Count;
            _weapons = S.Weapons.Count;
            _broken = Open;
            for (int k = 0; k < Count; k++)
            {
                double a = k * Math.PI * 2 / Count;
                _bugs[k] = new Bug
                {
                    X = Cx + Math.Cos(a) * 14,
                    Y = Cy + Math.Sin(a) * 12,
                    Angle = a,
                    Face = a,
                    Radius = 9 + k % 5 * 3.5,
                    Spin = (k % 2 == 0 ? 1 : -1) * (4.2 + k % 7 * .55)
                };
            }
            if (Open) Scatter();
        }

        void Step()
        {
            if (S.Pouch.Count > _pouch && B.Move != null) Carry(S.Pouch.Count - _pouch, B.Move);
            if (S.Weapons.Count > _weapons)
                for (int k = 0; k < Count; k++) _bugs[k].Carries = false;    // vừa khoá ngàm thành vũ khí
            if (Open && !_broken) Scatter();
            _pouch = S.Pouch.Count;
            _weapons = S.Weapons.Count;
            _broken = Open;
            for (int k = 0; k < Count; k++)
                if (Open) Fall(ref _bugs[k]); else Fly(ref _bugs[k], k);
        }

        /// <summary>Vừa gặm: một phần đàn hiện ra ở chỗ gặm, mỗi con cắp một hạt bay về.</summary>
        void Carry(int cells, BossMove m)
        {
            var mem = (BladeSwarmMove)m.Memory;
            for (int k = 0; k < Math.Min(cells, Count); k++)
            {
                _bugs[k].X = DMath.Or(mem.X, Cx) + Jitter(26);
                _bugs[k].Y = DMath.Or(mem.Y, Cy) + Jitter(16);
                _bugs[k].Carries = true;
            }
        }

        void Scatter()
        {
            for (int k = 0; k < Count; k++)
            {
                double a = Jitter(Math.PI * 2), speed = 210 + Jitter(140);
                _bugs[k].Vx = Math.Cos(a) * speed;
                _bugs[k].Vy = Math.Sin(a) * speed - 50;
            }
        }

        /// <summary>Lõi hở: cả đàn rơi lả tả xuống đất.</summary>
        void Fall(ref Bug b)
        {
            const double dt = 1 / 60.0;
            b.Vy = Math.Min(b.Vy + 220 * dt, 160);
            b.Vx *= .94;
            b.X = Clamp(b.X + b.Vx * dt, 6, GW - 7);
            b.Y = Clamp(b.Y + b.Vy * dt, 8, GH - 15);
            if (!World.Elements.Vines.Open(DMath.Round(b.X), DMath.Round(b.Y))) b.Vy *= -.2;
        }

        void Fly(ref Bug b, int k)
        {
            const double dt = 1 / 60.0;
            Target(ref b, k, out double x, out double y, out double gain, out double top);
            double ease = 16 * dt;
            b.Vx += (Clamp((x - b.X) * gain, -top, top) - b.Vx) * ease;
            b.Vy += (Clamp((y - b.Y) * gain, -top, top) - b.Vy) * ease;
            b.X = Clamp(b.X + b.Vx * dt, 5, GW - 6);
            b.Y = Clamp(b.Y + b.Vy * dt, 6, GH - 14);
            if (b.Vx * b.Vx + b.Vy * b.Vy > 100) b.Face = Math.Atan2(b.Vy, b.Vx);
        }

        /// <summary>Có vũ khí thì 10 con làm gân nối chuôi, 28 con chạy dọc các ô của nó, còn lại xoáy quanh Con Mắt Chúa.</summary>
        void Target(ref Bug b, int k, out double x, out double y, out double gain, out double top)
        {
            int held = 0;
            foreach (SwarmWeapon w in S.Weapons)
                if (Chunks.Alive(w.Chunk)) held++;
            if (held == 0 || k >= 38)
            {
                b.Angle += b.Spin / 60;
                double r = b.Radius + Math.Sin(_seen * .12 + k) * 2.5;
                x = Cx + Math.Cos(b.Angle) * r;
                y = Cy + Math.Sin(b.Angle) * r * .78;
                gain = 14;
                top = 360;
                return;
            }
            int pick = k % held;
            Chunk c = default;
            foreach (SwarmWeapon w in S.Weapons)
                if (Chunks.Alive(w.Chunk) && pick-- == 0) c = Chunks.Get(w.Chunk);
            if (k < 10)
            {
                x = Lerp(Cx, c.Cx, k / 9.0) + Math.Sin(_seen * .3 + k) * 2.2;
                y = Lerp(Cy, c.Cy, k / 9.0) + Math.Cos(_seen * .3 + k) * 2.2;
                gain = 22;
                top = 480;
                return;
            }
            int cell = (k * 7 + (_seen >> 2)) % Math.Max(1, c.N);
            bool whole = c.Mats[cell] != 0;
            x = whole ? c.Xs[cell] + c.Ox + .5 + Math.Cos(_seen * .25 + k) * 1.6 : c.Cx + Math.Cos(b.Angle) * 8;
            y = whole ? c.Ys[cell] + c.Oy + .5 + Math.Sin(_seen * .25 + k) * 1.6 : c.Cy + Math.Sin(b.Angle) * 8;
            gain = 24;
            top = 520;
        }

        // ---------------------------------------------------------------- vẽ
        public override void Below()
        {
            Follow();
            foreach (SwarmWeapon w in S.Weapons)
            {
                if (!Chunks.Alive(w.Chunk)) continue;
                Chunk c = Chunks.Get(w.Chunk);
                int rgb = w.Material == Mat.Wood && c.Hot > 70 ? 0xff7a2f : w.Thrown ? 0xfff0a8 : Crimson;
                G.Frame(c.Left - .5, c.Top - .5, c.Right - c.Left + 2, c.Bottom - c.Top + 2, w.Thrown ? 1.2 : .85, rgb, .72);
                G.Line(Cx, Cy, c.Cx, c.Cy, .9, Crimson, .45);
            }
            foreach (Bug b in _bugs)
            {
                double ux = Math.Cos(b.Face);
                double uy = Math.Sin(b.Face);
                double x = b.X + ux * 2.6;
                double y = b.Y + uy * 2.6;
                Shape(Open ? 0x5c424c : 0x1b1422, 1, x, y, b.X - ux * 1.9 - uy * 1.3, b.Y - uy * 1.9 + ux * 1.3, b.X - ux * 1.9 + uy * 1.3,
                    b.Y - uy * 1.9 - ux * 1.3);
                G.Rect(Math.Round(x - ux * .8), Math.Round(y - uy * .8), 1, 1, b.Carries ? Amber : Open ? 0x9ca1c0 : Crimson);
            }
        }

        public override void Body()
        {
            bool armed = S.Weapons.Count > 0;
            double[] shell = { Cx, Cy - 6, Cx + 6, Cy - 1, Cx + 4, Cy + 5, Cx - 4, Cy + 5, Cx - 6, Cy - 1 };
            Shape(Flash ? 0xffffff : Open ? 0x6e2330 : 0x261c2e, 1, shell);
            Outline(armed ? 1.3 : 1, Flash ? 0xffffff : S.GuardFlash > 0 ? 0xffe2a8 : Open ? Amber : armed ? Crimson : 0x7b6894, 1, shell);
            int d = Face;
            G.Begin().Dash(Cx + d * 4, Cy - 2, Cx + d * 7.5, Cy - 3.5).Dash(Cx + d * 4, Cy + 2, Cx + d * 7.5, Cy + 3.5).Stroke(1, Crimson);
            G.Disc(Cx + d * 1.2, Cy, Open ? 3.2 : 2.1, Open ? 0xfff0a8 : 0xff4757, .84 + .16 * Wave(Open ? .55 : .22));
            Gauge(18, Y - 6, S.Pouch.Count / 72.0, armed ? Crimson : Amber);    // đã gặm đủ để đúc chưa
        }

        public override void Move(BossMove m)
        {
            var mem = (BladeSwarmMove)m.Memory;
            if (m.Sub != 0) return;
            bool held = mem.A != null && Chunks.Alive(mem.A.Chunk);
            switch (m.Def.Id)
            {
                case "greatSword":                                      // cột sắp bổ xuống
                    if (!held) break;
                    Chunk c = Chunks.Get(mem.A.Chunk);
                    G.Line(c.Cx, c.Bottom, c.Cx, GH - 14, 1, mem.A.Material == Mat.Wood ? 0xe6c28b : Crimson, .35 + mem.Charge * .45, 3, 3);
                    break;
                case "jaggedLance":
                    if (held) G.Line(Chunks.Get(mem.A.Chunk).Cx, Chunks.Get(mem.A.Chunk).Cy, B.FoeX, B.FoeY, 1.2, Crimson, .7, 4, 2);
                    break;
                case "twinCleaver":
                    if (!held) break;
                    Arrow(mem.X - 26, mem.X - 14, mem.Y, 4, 1.1, Amber, .65);
                    Arrow(mem.X + 26, mem.X + 14, mem.Y, 4, 1.1, Amber, .65);
                    break;
            }
        }
    }
}
