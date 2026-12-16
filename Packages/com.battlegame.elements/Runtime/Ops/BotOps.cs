using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Elements
{
    /// <summary>
    /// BOT chơi bằng đúng bàn tay của người chơi: đưa con trỏ ảo và bấm các nút như chuột, nên không bao giờ làm được điều
    /// người chơi không làm được. Phần chung ở đây: đi đứng, thấy vật lao tới, nghỉ giữa hai chiêu. Chiến thuật nằm ở từng kit.
    /// </summary>
    public sealed class BotOps
    {
        readonly ElementsWorld _e;
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly SimRandom _rnd;

        internal BotOps(ElementsWorld e)
        {
            _e = e;
            _a = e.Actors;
            _m = e.Matter;
            _rnd = _m.Random;
        }

        internal BotMind NewMind(double cx, double cy) => new BotMind { Tx = cx, Ty = cy, Wait = .35 + _rnd.Next() * .35 };

        // ---------------------------------------------------------------- điều khiển tay
        public void Primary(Entity p, bool on)
        {
            ref Hand h = ref _e.HandPool.Get(p);
            if (on && !h.Primary) _e.Hands.Press(p, HandButton.Primary);
            else if (!on && h.Primary) _e.Hands.Release(p, HandButton.Primary);
        }

        public void Secondary(Entity p, bool on)
        {
            ref Hand h = ref _e.HandPool.Get(p);
            if (on && !h.Secondary) _e.Hands.Press(p, HandButton.Secondary);
            else if (!on && h.Secondary) _e.Hands.Release(p, HandButton.Secondary);
        }

        /// <summary>Nhấp chuột phải một cái.</summary>
        public void TapSecondary(Entity p)
        {
            _e.Hands.Press(p, HandButton.Secondary);
            _e.Hands.Release(p, HandButton.Secondary);
        }

        /// <summary>Rê con trỏ tới (tx, ty) với tốc độ px/s. True khi đã tới.</summary>
        public bool MoveTo(ref Hand h, double tx, double ty, double speed, double dt)
        {
            double dx = tx - h.Mx;
            double dy = ty - h.My;
            double d = DMath.Hypot(dx, dy);
            if (d <= speed * dt || d < .5)
            {
                h.Mx = tx;
                h.My = ty;
                return true;
            }
            h.Mx += dx / d * speed * dt;
            h.My += dy / d * speed * dt;
            return false;
        }

        /// <summary>Trỏ ngay vào một điểm.</summary>
        public void PointAt(Entity p, ref Hand h, double x, double y)
        {
            h.Mx = x;
            h.My = y;
            _e.Hands.Aim(p, true);
        }

        /// <summary>Thôi động tác, buông nút, nghỉ một lúc.</summary>
        public void Stop(Entity p, double waitLo = .22, double waitHi = .5)
        {
            Primary(p, false);
            Secondary(p, false);
            ref BotMind a = ref _e.Minds.Get(p);
            a.Act = BotAct.Idle;
            a.T = 0;
            a.Sub = 0;
            a.Wait = waitLo + _rnd.Next() * (waitHi - waitLo);
        }

        public static void Begin(ref BotMind a, BotAct act)
        {
            a.Act = act;
            a.T = 0;
        }

        /// <summary>Ô gần nhất thuộc một trong các chất cần tìm (quét thưa 7 px).</summary>
        public bool FindMaterial(Entity p, byte[] mats, double reach, out int fx, out int fy)
        {
            ref Body b = ref _a.Bodies.Get(p);
            double px = b.Cx, py = b.Cy, best = reach;
            fx = fy = 0;
            bool found = false;
            for (int y = Math.Max(8, DMath.Floor(py - reach)); y <= Math.Min(GH - 15, DMath.Floor(py + reach)); y += 7)
                for (int x = Math.Max(8, DMath.Floor(px - reach)); x <= Math.Min(GW - 9, DMath.Floor(px + reach)); x += 7)
                {
                    if (Array.IndexOf(mats, _m.Cells.Mat[y * GW + x]) < 0) continue;
                    double d = DMath.Hypot(x - px, y - py);
                    if (d < best && d > 12)
                    {
                        best = d;
                        fx = x;
                        fy = y;
                        found = true;
                    }
                }
            return found;
        }

        Threat Incoming(Entity p, double px, double py, double reach)
        {
            ComponentPool<Chunk> chunks = _m.Chunks.Pool;
            for (int n = 0; n < chunks.Count; n++)
            {
                ref Chunk c = ref chunks.Get(chunks[n]);
                if (c.Dead || !c.HeldBy.IsNone || c.Owner == p) continue;
                double cx = c.Cx;
                double cy = c.Cy;
                double d = DMath.Hypot(cx - px, cy - py);
                if (d < reach && DMath.Hypot(c.Vx, c.Vy) > 75 && (px - cx) * c.Vx + (py - cy) * c.Vy > 0)
                    return new Threat { Any = true, IsChunk = true, X = cx, Y = cy, Distance = d };
            }
            for (int n = 0; n < _e.ShotPool.Count; n++)
            {
                ref Shot s = ref _e.ShotPool.Get(_e.ShotPool[n]);
                if (s.Dead || s.Owner == p) continue;
                double d = DMath.Hypot(s.X - px, s.Y - py);
                if (d < reach && (px - s.X) * s.Vx + (py - s.Y) * s.Vy > 0)
                    return new Threat { Any = true, X = s.X, Y = s.Y, Distance = d };
            }
            return default;
        }

        // ---------------------------------------------------------------- đi đứng
        /// <summary>Giữ khoảng cách kit ưa thích, quay mặt về địch, nhảy khỏi lửa và dung nham, nhảy qua khối lăn tới.</summary>
        public MoveIntent Walk(Entity p, Entity o)
        {
            var w = new MoveIntent();
            if (!_a.IsAlive(o)) return w;
            ref Body b = ref _a.Bodies.Get(p);
            ElementKit kit = _e.KitOf(p);
            double dx = _a.Bodies.Get(o).X - b.X;
            double adx = Math.Abs(dx);
            double range = kit != null ? kit.Def.BotRange : 75;
            int toward = dx > 0 ? 1 : -1;
            if (adx > range + 18)
            {
                w.Left = dx < 0;
                w.Right = dx > 0;
            }
            else if (adx < range - 24)
            {
                if (b.X <= 28)
                {
                    w.Right = true;
                    w.Jump = b.Ground && _rnd.Next() < .18;
                }
                else if (b.X >= GW - 38)
                {
                    w.Left = true;
                    w.Jump = b.Ground && _rnd.Next() < .18;
                }
                else
                {
                    w.Left = dx > 0;
                    w.Right = dx < 0;
                }
            }
            else if (_a.Motors.Get(p).Face != toward)
            {
                w.Left = dx < 0;
                w.Right = dx > 0;
            }
            CellGrid g = _m.Cells;
            int cx = DMath.Clamp(DMath.Floor(b.X + b.W / 2), 0, GW - 1);
            int fy = Math.Min(GH - 1, DMath.Floor(b.Y + b.H));
            byte feet = g.At(cx, fy);
            byte body = g.At(cx, Math.Max(0, fy - 2));
            if (body == Mat.Lava || body == Mat.Fire || feet == Mat.Lava
                || (b.Ground && fy >= 0 && g.Heat[fy * GW + cx] > _m.Rules.HotGroundAt))
                w.Jump = true;
            ComponentPool<Chunk> chunks = _m.Chunks.Pool;
            for (int n = 0; n < chunks.Count; n++)
            {
                ref Chunk c = ref chunks.Get(chunks[n]);
                if (c.Dead || !c.HeldBy.IsNone || c.Owner == p) continue;
                if (DMath.Hypot(c.Cx - b.X, c.Cy - b.Y) < 42 && DMath.Hypot(c.Vx, c.Vy) > 100 && DMath.Sign(c.Vx) == DMath.Sign(b.X - c.Cx))
                {
                    w.Jump = true;
                    break;
                }
            }
            // kẹt vào tường
            if (_rnd.Next() < .012 || ((w.Left || w.Right) && Math.Abs(b.Vx) < 5 && b.Ground && _rnd.Next() < .32)) w.Jump = true;
            return w;
        }

        // ---------------------------------------------------------------- suy nghĩ
        public void Think(Entity p, in Tick tick)
        {
            ElementKit kit = _e.KitOf(p);
            ref Hand h = ref _e.HandPool.Get(p);
            Entity o = _a.Brains.Get(p).Opponent;
            if (!_e.Minds.Has(p) || kit == null || !_a.IsAlive(p) || _a.Motors.Get(p).Stun > 0 || !_a.IsAlive(o))
            {
                if ((h.Primary || h.Secondary) && _e.Minds.Has(p)) Stop(p, .2, .4);
                return;
            }
            ref BotMind a = ref _e.Minds.Get(p);
            ref Body b = ref _a.Bodies.Get(p), ob = ref _a.Bodies.Get(o);
            double px = b.Cx, py = b.Cy;
            var c = new BotView { Px = px, Py = py, Ox = ob.Cx, Oy = ob.Cy, Reach = kit.Def.Reach, Foe = o };
            c.Distance = DMath.Hypot(c.Ox - px, c.Oy - py);
            c.Dir = c.Ox >= px ? 1 : -1;
            c.Threat = Incoming(p, px, py, kit.Def.Reach);
            a.T += tick.Dt;
            if (!h.Chunk.IsNone && h.Primary && _m.Chunks.Pool.Has(h.Chunk) && _e.Grip.Of(h.Chunk).Tug)
            {
                Tug(p, ref h, tick);
                return;
            }
            if (a.Act == BotAct.Idle && kit.BotReact(p, ref h, ref a, c, tick)) return;
            if (c.Distance < 24 && h.MeleeCooldown <= 0 && a.Act == BotAct.Idle)
            {
                h.Mx = c.Ox;
                h.My = c.Oy;
                _e.Hands.Aim(p);
                if (kit.BotEager(p, o) || _rnd.Next() < .25)
                {
                    _e.Hands.Melee(p);
                    a.Wait = .25;
                    return;
                }
            }
            if (a.Act == BotAct.Idle)                                   // rê tay về phía địch, nghỉ, rồi chọn chiêu kế
            {
                MoveTo(ref h, px + c.Dir * DMath.Min(48, c.Distance * .6), py - 6, 220, tick.Dt);
                a.Wait -= tick.Dt;
                if (a.Wait > 0 || _a.Energies.Get(p).Mana < 14) return;
                kit.BotChoose(p, ref h, ref a, c, _rnd.Next(), tick);
                return;
            }
            kit.BotRun(p, ref h, ref a, c, tick);
        }

        /// <summary>Giằng co: kéo con trỏ ra xa khối về phía mình, thỉnh thoảng giật mạnh.</summary>
        void Tug(Entity p, ref Hand h, in Tick tick)
        {
            ref Chunk c = ref _m.Chunks.Get(h.Chunk);
            ref ChunkGrip g = ref _e.Grip.Of(h.Chunk);
            ref Body b = ref _a.Bodies.Get(p);
            double cx = c.Cx;
            double cy = c.Cy;
            double dx = b.Cx - cx;
            double dy = b.Cy - cy;
            double d = DMath.Or(DMath.Hypot(dx, dy), 1);
            bool yank = (tick.Frame + _a.Sides.Get(p).Slot * 11) % 40 < 5;
            MoveTo(ref h, cx + dx / d * (yank ? 95 : 62), cy + dy / d * (yank ? 95 : 62) - 8, yank ? 900 : 260, tick.Dt);
            double mine = g.Holder == p ? g.Balance : -g.Balance;
            ElementKit kit = _e.KitOf(p);
            if (mine < -.6 && kit.BotBreaksTug && _rnd.Next() < .03) kit.BotLosingTug(p);
        }
    }
}
