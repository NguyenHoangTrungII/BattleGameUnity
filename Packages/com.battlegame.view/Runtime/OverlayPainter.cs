using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using static Battle.Matter.GridSpec;

namespace Battle.View
{
    /// <summary>Mọi thứ vẽ đè lên thế giới: đạn, bàn tay, quyền giữ khối, vòng và vệt hiệu ứng, lớp xem gió và vùng thức.</summary>
    sealed class OverlayPainter
    {
        readonly ElementsWorld _e;
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly Match _match;
        readonly FxState _fx;
        readonly KitOverlay[] _kits;

        public OverlayPainter(ElementsWorld e, Match match, FxState fx, KitOverlay[] kits)
        {
            _e = e;
            _a = e.Actors;
            _m = e.Matter;
            _match = match;
            _fx = fx;
            _kits = kits;
        }

        // ---------------------------------------------------------------- lớp xem
        public void Tiles(Canvas c)
        {
            for (int t = 0; t < TW * TH; t++)
                if (_m.Cells.Awake[t] != 0) c.Frame(t % TW * TS + .25, t / TW * TS + .25, TS - .5, TS - .5, .5, 0x3fd6c3, .75);
        }

        public void Wind(Canvas c)
        {
            ForceField f = _m.Force;
            for (int n = 0; n < f.Active.Count; n++)
            {
                int k = f.Active[n];
                double x = k % FW * FS + 2;
                double y = k / FW * FS + 2;
                double vx = f.X[k];
                double vy = f.Y[k];
                double v = Math.Sqrt(vx * vx + vy * vy);
                if (v < 10) continue;
                double l = Math.Min(6, v / 60);
                c.Line(x, y, x + vx / v * l, y + vy / v * l, .6, 0x8fe3d0, .9);
            }
        }

        // ---------------------------------------------------------------- đạn
        public void Shots(Canvas c)
        {
            for (int n = 0; n < _e.ShotPool.Count; n++)
            {
                ref Shot s = ref _e.ShotPool.Get(_e.ShotPool[n]);
                if (s.Dead) continue;
                switch (s.Kind)
                {
                    case ShotKind.Fireball:
                        ElementDef fire = _e.Model.ElementOf(Element.Fire);
                        c.Disc(s.X, s.Y, s.R + 2.2, s.Amplified ? 0x8fe3d0 : fire.Color, .34);
                        c.Disc(s.X, s.Y, s.R, fire.Color);
                        c.Disc(s.X - s.R * .2, s.Y - s.R * .2, s.R * .45, fire.Glow);
                        break;
                    case ShotKind.WindBlade:
                        double a = Math.Atan2(s.Vy, s.Vx);
                        double ux = Math.Cos(a);
                        double uy = Math.Sin(a);
                        double dim = Math.Min(1, s.Life * 3);
                        c.Arc(s.X - ux * s.R * .4, s.Y - uy * s.R * .4, s.R, a - 1.05, a + 1.05, 1.6, 0xe4fff8, dim);
                        c.Arc(s.X - ux * s.R * .65, s.Y - uy * s.R * .65, s.R * .85, a - .85, a + .85, .8, 0x8fe3d0, dim);
                        break;
                    case ShotKind.SeedPod:
                        c.Disc(s.X, s.Y, s.R + 1.6, s.Amplified ? 0x8fe3d0 : 0x47b863, .35);
                        c.Disc(s.X, s.Y, s.R, 0x3ea859);
                        c.Disc(s.X - .6, s.Y - .6, s.R * .42, 0xd7ffe0);
                        break;
                }
            }
        }

        // ---------------------------------------------------------------- hiệu ứng
        public void Sparks(Canvas c)
        {
            foreach (Spark s in _fx.Sparks) c.Rect(s.X, s.Y, 1, 1, s.Rgb, Math.Min(1, s.Life * 3));
        }

        public void Rings(Canvas c)
        {
            foreach (Ring r in _fx.Rings) c.Circle(r.X, r.Y, r.R, 1.4, r.Rgb, FxState.RingShare(r) * .85);
            foreach (Streak s in _fx.Streaks) c.Line(s.X0, s.Y0, s.X1, s.Y1, .9, 0xc8fff3, s.Life / s.MaxLife * .75);
        }

        public void Punches(Canvas c)
        {
            foreach (PunchMark p in _fx.Punches)
            {
                double k = FxState.PunchShare(p);
                c.Slice(p.X, p.Y, 7 + (1 - k) * 6, p.Dir, .4536, p.Rgb, k * .75);
            }
        }

        // ---------------------------------------------------------------- ai đang giữ khối nào
        public void Grips(Canvas c, int frame)
        {
            ComponentPool<Chunk> all = _m.Chunks.Pool;
            for (int n = 0; n < all.Count; n++)
            {
                ref Chunk k = ref all.Get(all[n]);
                if (k.Dead) continue;
                ref ChunkGrip g = ref _e.Grip.Of(all[n]);
                double x = k.Left - 1;
                double y = k.Top - 1;
                double w = k.Right - k.Left + 3;
                double h = k.Bottom - k.Top + 3;
                if (g.Tug)
                {
                    double bx = x + w / 2 - 18;
                    double by = y - 6;
                    double t = (g.Balance + 1) / 2;
                    c.Rect(bx - 1, by - 1, 38, 4, 0x0a0c18, .72);
                    c.Rect(bx, by, 36 * t, 2, _match.ColorOf(g.Holder), .9);
                    c.Rect(bx + 36 * t, by, 36 * (1 - t), 2, _match.ColorOf(g.Challenger), .9);
                    c.Rect(bx + 36 * t - .5, by - 1, 1, 4, 0xffffff, .9);
                }
                else if (k.HeldBy.IsNone && !k.Owner.IsNone && g.Grip > 0)
                    // nhấp nháy = đã yếu, chụp được rẻ
                    c.Frame(x + .5, y + .5, w - 1, h - 1, .7, _match.ColorOf(k.Owner),
                        g.Grip < .5 ? (frame & 4) != 0 ? .25 : .7 : .5 + g.Grip * .4);
            }
        }

        // ---------------------------------------------------------------- bàn tay
        public void Hands(Canvas c, bool pointerInside)
        {
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity p = _a.Characters[n];
                if (_e.HandPool.Has(p) && _a.IsAlive(p)) HandOf(c, p, p == _match.Player, pointerInside);
            }
        }

        void HandOf(Canvas c, Entity p, bool human, bool pointerInside)
        {
            ref Hand h = ref _e.HandPool.Get(p);
            ref Body b = ref _a.Bodies.Get(p);
            ElementKit kit = _e.KitOf(p);
            ElementDef el = _e.Model.ElementOf(_a.ElementOf(p));
            KitOverlay extra = _kits[(int)el.Id];
            bool active = h.Primary || h.Secondary;
            extra?.Always(c, p, h, human, pointerInside);
            if (human) c.DashedCircle(b.Cx, b.Cy, kit != null ? kit.Def.Reach : 125, 3, 3, .6, el.Color, .16);
            if (!active && !(human && pointerInside)) return;
            c.Circle(h.Cx, h.Cy, h.R, active ? 1.05 : .7, el.Color, active ? human ? .85 : .65 : .48);
            if (!active) return;
            bool held = _m.Chunks.Alive(h.Chunk);
            double tx = h.Cx, ty = h.Cy;
            if (held)
            {
                ref Chunk k = ref _m.Chunks.Get(h.Chunk);
                tx = k.Cx;
                ty = k.Cy;
            }
            else if (extra != null && extra.Tether(p, out double ox, out double oy))
            {
                tx = ox;
                ty = oy;
            }
            c.Line(b.Cx + _a.Motors.Get(p).Face * 4, b.Cy, tx, ty, .9, el.Color, human ? .5 : .38);
            if (held)
            {
                ref Chunk k = ref _m.Chunks.Get(h.Chunk);
                c.Frame(k.Left - .5, k.Top - .5, k.Right - k.Left + 2, k.Bottom - k.Top + 2, .7, human ? el.Glow : _match.ColorOf(p), .8);
            }
            extra?.Active(c, p, h);
        }

        // ---------------------------------------------------------------- cọ Sandbox
        public void Brush(Canvas c, SandboxTool tool, int brush, double x, double y, bool erasing)
        {
            int rgb = erasing ? 0xff7878 : 0xffffff;
            if (tool.Kind == SandboxToolKind.Weight)
            {
                Sandbox.WeightSize(brush, out int w, out int h);
                c.Frame(x - w / 2 + .3, y - h / 2 + .3, w - .6, h - .6, .6, rgb, .85);
            }
            else if (tool.Kind == SandboxToolKind.Dummy) c.Frame(x - 4.5, y - 18, 9, 18, .6, rgb, .85);
            else c.Circle(x + .5, y + .5, brush + .5, .6, rgb, .85);
        }
    }
}
