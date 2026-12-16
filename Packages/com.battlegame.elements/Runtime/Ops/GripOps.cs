using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;
using Battle.Numerics;

namespace Battle.Elements
{
    /// <summary>
    /// AI ĐIỀU KHIỂN VẬT ĐANG BAY, và cuộc giành giật nó. Chỉ vật đang chuyển động mới có chủ; vật nằm yên không thuộc về ai.
    /// <para>• Chụp: tay khép lại trên khối người khác ném. Tốn mana theo khối lượng và theo grip còn lại trên khối.</para>
    /// <para>• Trả đòn: chụp rồi ném lại ngay thì giữ được phần lớn tốc độ lúc nó bay tới.</para>
    /// <para>• Giằng co: khép tay lên khối người khác đang cầm. Ai kéo mạnh hơn thì thắng; kéo ngang sức quá lâu thì khối nổ tung.</para>
    /// </summary>
    public sealed class GripOps
    {
        const double FadePerSecond = 1.6, CatchBase = 3, CatchPerPixel = .03, CatchPerGrip = 18, RedirectWithin = .4, RedirectKeep = .8,
            YankAt = 400, TugBase = 5, TugPerStrength = 10, TiltRate = .9, DragSpeed = 60, BurstAfter = 2.4, BurstBalance = .35,
            LoserCooldown = .8;

        /// <summary>Kéo con trỏ ra xa khối chừng này px thì lực kéo đều đạt mức tối đa.</summary>
        public const double PullDistance = 60;

        readonly ElementsWorld _e;
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly ChunkOps _chunks;
        readonly Fx.FxEmitter _fx;
        readonly SimRandom _rnd;

        internal GripOps(ElementsWorld e)
        {
            _e = e;
            _a = e.Actors;
            _m = e.Matter;
            _chunks = _m.Chunks;
            _fx = _m.Fx;
            _rnd = _m.Random;
        }

        public ref ChunkGrip Of(Entity chunk) => ref _e.Grips.Get(chunk);
        static double Heaviness(int live, double at) => 1 / (1 + live / at);

        void Claim(ref Chunk c, ref ChunkGrip g, Entity by)
        {
            c.HeldBy = by;
            c.Owner = by;
            g.Grip = 1;
        }

        static void Forget(ref Chunk c)
        {
            c.Hit.Clear();
            c.Crush.Clear();
        }

        // ---------------------------------------------------------------- cầm lên
        /// <summary>Tay khép lại gần khối: lấy khối rảnh, chụp khối đang bay, hoặc giành khối đang bị cầm. True nếu ở đó có khối.</summary>
        public bool TryCatch(Entity p, ref Hand h)
        {
            Entity best = Entity.None;
            double bestD = h.R + 16;
            for (int n = 0; n < _chunks.Pool.Count; n++)
            {
                Entity e = _chunks.Pool[n];
                ref Chunk k = ref _chunks.Get(e);
                if (k.Dead || k.HeldBy == p || Of(e).Tug) continue;
                double d = DMath.Hypot(k.Cx - h.Cx, k.Cy - h.Cy);
                if (d < bestD)
                {
                    bestD = d;
                    best = e;
                }
            }
            if (best.IsNone) return false;
            ref Chunk c = ref _chunks.Get(best);
            ref ChunkGrip g = ref Of(best);
            double cx = c.Cx, cy = c.Cy;
            if (!c.HeldBy.IsNone)                                       // có người đang cầm: giành
            {
                if (h.TugCooldown > 0 || !_a.IsEnemy(p, c.HeldBy)) return true;
                g.Tug = true;
                g.Holder = c.HeldBy;
                g.Challenger = p;
                g.HolderPull = new Pull { Strength = 1 };
                g.ChallengerPull = new Pull { Strength = 1 };
                g.Balance = 0;
                g.TugTime = 0;
                h.Chunk = best;
                _fx.Ring(cx, cy, 18, 0xffffff);
                _fx.Spark(cx, cy, 12, 0xffffff);
                return true;
            }
            if (!c.Owner.IsNone && c.Owner != p && g.Grip > 0)          // người khác vừa ném: trả giá để chụp
            {
                double cost = CatchBase + c.Live * CatchPerPixel + g.Grip * CatchPerGrip;
                ref Energy en = ref _a.Energies.Get(p);
                if (en.Mana < cost)
                {
                    _fx.Spark(cx, cy, 6, 0x9ca1c0);
                    return true;
                }
                en.Mana -= cost;
                g.Caught = true;
                g.CaughtBy = p;
                g.CaughtFrame = _e.Clock.Frame;
                g.CaughtSpeed = DMath.Hypot(c.Vx, c.Vy);
                _fx.Ring(cx, cy, 16, _e.Model.ElementOf(_a.ElementOf(p)).Glow);
            }
            Claim(ref c, ref g, p);
            Forget(ref c);
            h.Chunk = best;
            _fx.Spark(cx, cy, 10, 0xf0d3a8);
            return true;
        }

        // ---------------------------------------------------------------- đang cầm
        /// <summary>
        /// Mỗi khung tay còn cầm khối: trả mana rồi lái nó theo con trỏ; đang giằng co thì góp lực kéo. False = hết mana, tuột
        /// tay.
        /// </summary>
        public bool Hold(Entity p, ref Hand h, double dt)
        {
            Entity e = h.Chunk;
            ref Chunk c = ref _chunks.Get(e);
            ref ChunkGrip g = ref Of(e);
            ref Energy en = ref _a.Energies.Get(p);
            double cx = c.Cx;
            double cy = c.Cy;
            double upkeep = (4 + c.Live * .075) * dt;
            if (en.Mana < upkeep)
            {
                _e.Hands.LetGo(p, true);
                return false;
            }
            en.Mana -= upkeep;
            if (g.Tug && (g.Holder == p || g.Challenger == p))
            {
                double dx = h.Cx - cx;
                double dy = h.Cy - cy;
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                _e.Hands.Flick(h, out double fx, out double fy);
                double yank = DMath.Max(0, (fx * dx + fy * dy) / d);
                double str = DMath.Min(1, d / PullDistance) + DMath.Min(1, yank / YankAt);
                var pull = new Pull { X = dx / d * str, Y = dy / d * str, Strength = str };
                if (g.Holder == p) g.HolderPull = pull; else g.ChallengerPull = pull;
                en.Mana = DMath.Max(0, en.Mana - (TugBase + TugPerStrength * str) * dt);
                if (en.Mana <= 0)
                {
                    _e.Hands.LetGo(p, true);
                    return false;
                }
                return true;
            }
            double ease = Heaviness(c.Live, 130);
            double tvx = DMath.Clamp((h.Cx - cx) * 15 * ease, -350, 350);
            double tvy = DMath.Clamp((h.Cy - cy) * 15 * ease, -350, 350);
            double blend = DMath.Min(1, dt * (18 * ease + 5));
            c.Vx += (tvx - c.Vx) * blend;
            c.Vy += (tvy - c.Vy) * blend;
            if (_e.Clock.Frame % 24 == 0) Forget(ref c);                // quật khối qua người liên tục thì trúng lại được
            _fx.SparkIn(cx - (c.X1 - c.X0) / 2.0, cy - (c.Y1 - c.Y0) / 2.0, c.X1 - c.X0, c.Y1 - c.Y0, 1, 0xf0d3a8, -15, .3, .35);
            return true;
        }

        // ---------------------------------------------------------------- buông
        internal void LetGo(Entity p, ref Hand h, in Release r)
        {
            Entity e = h.Chunk;
            h.Chunk = Entity.None;
            if (!_chunks.Pool.Has(e)) return;
            ref Chunk c = ref _chunks.Get(e);
            ref ChunkGrip g = ref Of(e);
            if (g.Tug)
            {
                Entity other = g.Holder == p ? g.Challenger : g.Holder;
                if (!c.Dead) Win(e, other, p, r.Interrupted);
                return;
            }                                                           // đang giằng co: khối về tay bên kia
            c.HeldBy = Entity.None;
            if (c.Dead) return;
            if (r.Interrupted)
            {
                c.Vx *= .25;
                c.Vy = DMath.Max(0, c.Vy * .25);
                return;
            }
            double drag = Heaviness(c.Live, 160);
            c.Vx = DMath.Clamp(c.Vx * .5 + r.Vx * r.ThrowMul * drag, -440, 440);
            c.Vy = DMath.Clamp(c.Vy * .5 + r.Vy * r.ThrowMul * drag - 30, -390, 390);
            if (g.Caught && g.CaughtBy == p && (_e.Clock.Frame - g.CaughtFrame) * Engine.TickSeconds < RedirectWithin)    // trả đòn
            {
                double sp = DMath.Or(DMath.Hypot(c.Vx, c.Vy), 1);
                double add = g.CaughtSpeed * RedirectKeep;
                c.Vx = DMath.Clamp(c.Vx + c.Vx / sp * add, -520, 520);
                c.Vy = DMath.Clamp(c.Vy + c.Vy / sp * add, -460, 460);
                _fx.Ring(c.Cx, c.Cy, 20, 0xffffff);
            }
            g.Caught = false;
            g.Grip = 1;
            c.Owner = p;
            Forget(ref c);
            if (DMath.Hypot(c.Vx, c.Vy) > 120) _fx.Spark(c.Cx, c.Cy, 6, 0xf0d3a8);
        }

        /// <summary>Mọi tay rời khỏi khối (khối vỡ, đáp đất, hoặc bị bắn đi).</summary>
        public void ReleaseHands(Entity e)
        {
            if (!_e.Grips.Has(e)) return;
            ref Chunk c = ref _chunks.Get(e);
            ref ChunkGrip g = ref Of(e);
            for (int k = 0; k < _e.Kits.Count; k++) _e.Kits[k].ChunkGone(e);
            g.OrbitBy = Entity.None;
            Drop(c.HeldBy, e);
            if (g.Tug) Drop(g.Challenger, e);
            c.HeldBy = Entity.None;
            g.Tug = false;
        }

        void Drop(Entity p, Entity chunk)
        {
            if (_e.HandPool.Has(p))
            {
                ref Hand h = ref _e.HandPool.Get(p);
                if (h.Chunk == chunk) h.Chunk = Entity.None;
            }
        }

        // ---------------------------------------------------------------- giằng co
        /// <summary>jerk = kẻ thua bị giật văng tay (thua sức hoặc hết mana), không phải tự nhả.</summary>
        public void Win(Entity e, Entity winner, Entity loser, bool jerk)
        {
            ref Chunk c = ref _chunks.Get(e);
            ref ChunkGrip g = ref Of(e);
            g.Tug = false;
            Claim(ref c, ref g, winner);
            Forget(ref c);
            double cx = c.Cx, cy = c.Cy;
            if (_e.HandPool.Has(winner)) _e.HandPool.Get(winner).Chunk = e;
            if (_e.HandPool.Has(loser))
            {
                ref Hand h = ref _e.HandPool.Get(loser);
                if (h.Chunk == e) h.Chunk = Entity.None;
                h.TugCooldown = LoserCooldown;
                if (jerk && _a.IsAlive(loser))
                {
                    ref Body b = ref _a.Bodies.Get(loser);
                    double dx = cx - b.Cx, d = DMath.Or(Math.Abs(dx), 1);
                    b.Vx += dx / d * 150;
                    ref Motor m = ref _a.Motors.Get(loser);
                    m.Stun = DMath.Max(m.Stun, .2);
                }
            }
            _fx.Ring(cx, cy, 22, _e.Model.ElementOf(_a.ElementOf(winner)).Glow);
            _fx.Spark(cx, cy, 14, 0xffffff);
            _fx.Shake(5);
        }

        /// <summary>Kéo ngang sức quá lâu: khối nổ thành sỏi ra mọi hướng, cả hai bị hất lùi.</summary>
        void Burst(Entity e)
        {
            ref Chunk c = ref _chunks.Get(e);
            ref ChunkGrip g = ref Of(e);
            double cx = c.Cx, cy = c.Cy;
            Entity a = g.Holder, b = g.Challenger;
            for (int k = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                double x = c.Xs[k] + c.Ox + .5, y = c.Ys[k] + c.Oy + .5;
                int heat = c.Heats[k];
                double ang = DMath.Atan2(y - cy, x - cx) + (_rnd.Next() - .5) * .6;
                double sp = 150 + _rnd.Next() * 170;
                _chunks.RemoveCell(ref c, k);
                _m.Spawn(x, y, Mat.Gravel, DMath.Cos(ang) * sp, DMath.Sin(ang) * sp - 40, thrown: true, heat: heat);
            }
            _chunks.Kill(e);
            Recoil(a, cx);
            Recoil(b, cx);
            _a.Effects.Force(cx, cy, 34, 520, 120, Effects.Flow.Outward);
            _fx.Ring(cx, cy, 34, 0xffffff);
            _fx.Spark(cx, cy, 24, 0xf0d3a8);
            _fx.Shake(12);
            _fx.SlowMotion(.45);
        }

        void Recoil(Entity p, double cx)
        {
            if (!_a.IsAlive(p)) return;
            ref Body b = ref _a.Bodies.Get(p);
            double dx = b.X + b.W / 2 - cx;
            double d = DMath.Or(Math.Abs(dx), 1);
            b.Vx = dx / d * 230;
            b.Vy = DMath.Min(b.Vy, -140);
            ref Motor m = ref _a.Motors.Get(p);
            m.Stun = DMath.Max(m.Stun, .25);
            if (_e.HandPool.Has(p)) _e.HandPool.Get(p).TugCooldown = LoserCooldown;
        }

        /// <summary>Sau khi mọi tay đã góp lực: grip phai dần khi bay, các cuộc giằng co nghiêng cán cân và phân thắng bại.</summary>
        internal void Step(double dt)
        {
            for (int n = 0; n < _e.HandPool.Count; n++)
            {
                ref Hand h = ref _e.HandPool.Get(_e.HandPool[n]);
                if (h.TugCooldown > 0) h.TugCooldown = DMath.Max(0, h.TugCooldown - dt);
            }
            for (int n = 0; n < _chunks.Pool.Count; n++)
            {
                Entity e = _chunks.Pool[n];
                ref Chunk c = ref _chunks.Get(e);
                if (c.Dead) continue;
                ref ChunkGrip g = ref Of(e);
                if (c.HeldBy.IsNone)
                {
                    if (g.Grip > 0) g.Grip = DMath.Max(0, g.Grip - FadePerSecond * dt);
                    continue;
                }
                if (!g.Tug) continue;
                if (!_e.HandPool.Has(g.Challenger) || _e.HandPool.Get(g.Challenger).Chunk != e)
                {
                    g.Tug = false;
                    continue;
                }
                double cx = c.Cx, cy = c.Cy, ease = Heaviness(c.Live, 130);
                Pull a = g.HolderPull, b = g.ChallengerPull;
                double tvx = DMath.Clamp((a.X + b.X) * DragSpeed * ease, -260, 260);
                double tvy = DMath.Clamp((a.Y + b.Y) * DragSpeed * ease, -260, 260);
                double blend = DMath.Min(1, dt * 8);
                c.Vx += (tvx - c.Vx) * blend + (_rnd.Next() - .5) * 40;
                c.Vy += (tvy - c.Vy) * blend + (_rnd.Next() - .5) * 40;    // khối rung lên
                g.Balance += (a.Strength - b.Strength) / (a.Strength + b.Strength + .2) * dt * TiltRate;
                g.TugTime += dt;
                _fx.SparkIn(cx - (c.X1 - c.X0) / 2.0, cy - (c.Y1 - c.Y0) / 2.0, c.X1 - c.X0, c.Y1 - c.Y0, 1, 0xffffff, -20, .25, .5);
                if (g.Balance >= 1) Win(e, g.Holder, g.Challenger, true);
                else if (g.Balance <= -1) Win(e, g.Challenger, g.Holder, true);
                else if (g.TugTime > BurstAfter && Math.Abs(g.Balance) < BurstBalance) Burst(e);
                else if (g.TugTime > .5 && Math.Abs(g.Balance) < .2) _fx.SlowMotion(.05);
            }
        }
    }
}
