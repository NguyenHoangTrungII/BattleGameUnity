using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Fx;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>
    /// MỘT KHUNG CỦA BOSS: chỉ số → chi (kiểm đứt, hồi, bước) → treo hay rơi → pha máu, nhịp, đòn → chuyển động → rơi mạnh xuống đất thì
    /// hở Lõi → vẽ lại chi. Không gọi tên boss, chất, hệ hay trạng thái nào: tất cả nằm trong dữ liệu và lớp riêng của từng boss.
    /// </summary>
    sealed class BossDriver : IActorDriver, IHeldCells
    {
        readonly BossWorld _w;
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly FxEmitter _fx;
        readonly LimbOps _limbs;
        readonly MoveOps _moves;
        readonly PilotOps _pilot;

        internal BossDriver(BossWorld w)
        {
            _w = w;
            _a = w.Elements.Actors;
            _m = _a.Matter;
            _fx = _m.Fx;
            _limbs = w.Limbs;
            _moves = w.Moves;
            _pilot = w.Pilot;
        }

        public bool UpdateAll(Entity e, in Tick tick)
        {
            BossState b = _w.Bosses.Get(e).State;
            BossScript s = _w.ScriptOf(b);
            using (s.On(b)) Step(e, b, s, tick);
            return true;
        }

        void Step(Entity e, BossState b, BossScript s, in Tick tick)
        {
            double dt = tick.Dt;
            BossDef def = b.Def;
            BossNumbers n = b.Numbers;
            bool piloted = _w.Pilots.Has(e);
            if (!piloted && (!_a.IsEnemy(e, _a.Brains.Get(e).Opponent) || tick.Frame % 25 == 0)) _a.PickTarget(e);
            Entity foe = piloted ? Entity.None : _a.Brains.Get(e).Opponent;
            _a.Steps.Regen(e, tick);
            b.Threat = DMath.Max(0, b.Threat - def.Armor.ThreatDecay * dt);
            if (b.TellTime > 0) b.TellTime -= dt;
            _a.Steps.TickStatuses(e, tick);

            double cx = _a.Bodies.Get(e).Cx, cy = _a.Bodies.Get(e).Cy;
            if (piloted)
            {
                _pilot.Aim(e, b);
                _pilot.ReadButtons(e, b, dt, tick.Frame);
                _a.Motors.Get(e).Face = b.AimX >= cx ? 1 : -1;
            }
            else if (!foe.IsNone) _a.Motors.Get(e).Face = _a.Bodies.Get(foe).Cx >= cx ? 1 : -1;

            _limbs.Settle(b, cx, cy);
            _limbs.RegrowAndStep(b, cx, cy, dt);

            // ---- treo hay rơi
            int grip = 0;
            foreach (Leg l in b.Legs)
            {
                if (l.HoldTime > 0) l.HoldTime -= dt;
                if (l.Alive || l.HoldTime > 0) grip++;
            }
            b.Suspended = def.Body.Hangs && grip > n.DropAt && b.Stagger <= 0;
            bool recovered = false;
            if (b.Stagger > 0)
            {
                b.Stagger = DMath.Max(0, b.Stagger - dt);
                recovered = b.Stagger <= 0;
                if (recovered && (!def.Body.Hangs || grip > n.DropAt)) b.Tell = "";
            }

            // ---- pha máu, nhịp, mắt
            ref Vitals v = ref _a.Vitals.Get(e);
            double share = v.Hp / v.MaxHp;
            int phase = PhaseAt(def, share);
            double phaseTempo = phase >= 0 && !double.IsNaN(def.Phases[phase].Tempo) ? def.Phases[phase].Tempo : 1;
            double tempo = n.Tempo * (double.IsNaN(b.Difficulty.Tempo) ? phaseTempo : b.Difficulty.Tempo) * b.Difficulty.TempoMul;
            b.Dt = dt;
            b.Foe = foe;
            b.Cx = cx;
            b.Cy = cy;
            b.HpShare = share;
            b.Tempo = tempo;
            // "pha" mà đòn và điều kiện nhìn thấy đổi cùng lúc với sự kiện vào pha
            int before = b.Phase;
            b.Phase = phase;
            if (piloted)
            {
                _pilot.See(b);
                _pilot.Steer(e, b, cx, cy, dt);
            }
            else if (!foe.IsNone) See(b, foe);
            if (phase != before && phase >= 0) s.PhaseStarted();
            if (recovered)
            {
                if (def.Land != null) b.LandImmune = def.Land.Immune;    // vừa hồi: rơi tiếp chưa hở Lõi ngay
                s.Recovered();
            }
            bool fighting = _a.Bout.Fighting;
            if (fighting) s.Passive();

            // ---- đòn
            if (!b.CanAct)
            {
                if (b.Move != null)
                {
                    _limbs.ReleaseArms(b, true);
                    b.Move = null;
                }
                if (!(b.TellTime > 0)) b.Tell = b.Stagger > 0 ? def.Text.Stagger : def.Text.Falling;
                if (piloted) _pilot.Helpless(e, b, dt);
            }
            else if (piloted)
            {
                if (fighting) _pilot.Think(e, b, s, dt, tempo); else _pilot.ExpireWant(e, dt);
            }
            else if (fighting && !foe.IsNone && _a.IsAlive(foe))
            {
                if (b.Move != null) _moves.Run(b, s, dt * tempo);
                else
                {
                    s.Idle();
                    if (_w.AiEnabled)
                    {
                        b.Cooldown -= dt * tempo;
                        if (b.Cooldown <= 0) _moves.Choose(b, s);
                    }
                }
            }

            Move(e, b, s, grip, cx, cy, foe, piloted, tick);
            _a.Steps.TouchGround(e, tick);
            _limbs.PaintAll(b, _a.Bodies.Get(e).Cx, _a.Bodies.Get(e).Cy);
        }

        internal void See(BossState b, Entity foe)
        {
            ref Body f = ref _a.Bodies.Get(foe);
            b.HandX = b.FoeX = f.Cx;
            b.HandY = b.FoeY = f.Cy;
            b.FoeDistance = DMath.Hypot(b.FoeX - b.Cx, b.FoeY - b.Cy);
        }

        static int PhaseAt(BossDef def, double share)
        {
            for (int k = 0; k < def.Phases.Length; k++)
                if (share < def.Phases[k].Below) return k;
            return -1;
        }

        // ---------------------------------------------------------------- chuyển động
        void Move(Entity e, BossState b, BossScript s, int grip, double cx, double cy, Entity foe, bool piloted, in Tick tick)
        {
            double dt = tick.Dt;
            BodyRule r = b.Def.Body;
            PhysicsRules rules = _m.Rules;
            ref Body p = ref _a.Bodies.Get(e);
            ref Motor motor = ref _a.Motors.Get(e);
            if (b.Lift > 0) b.Lift -= dt;
            if (r.Hangs && (b.Suspended || b.Lift > 0))                 // lò xo kéo Lõi về điểm rình, càng nhiều chân càng cứng
            {
                double stiff = r.Stiffness + grip * r.PerLimb;
                double sm = b.Move != null ? DMath.Or(b.Move.Speed, 1) : 1;
                double tx = (b.GoalX - cx) * stiff;
                double ty = (b.GoalY - cy) * stiff;
                double blend = DMath.Min(1, dt * r.HangResponse * sm);
                p.Vx += (DMath.Clamp(tx, -r.MaxVx * sm, r.MaxVx * sm) - p.Vx) * blend;
                p.Vy += (DMath.Clamp(ty, -r.MaxVy * sm, r.MaxVy * sm) - p.Vy) * blend;
                if (motor.Stun > 0)
                {
                    p.Vx *= r.StunDamp;
                    p.Vy *= r.StunDamp;
                }
            }
            else if (r.Hangs)                                           // mất treo: rơi tự do
            {
                p.Vx *= 1 - DMath.Min(1, dt * (p.Ground ? r.GroundDrag : r.AirDrag));
                p.Vy = DMath.Min(p.Vy + rules.Gravity * dt, rules.MaxFall);
            }
            else                                                        // đi bộ về điểm rình; đòn có thể tự lái (lao húc)
            {
                double want = b.Stagger > 0 || motor.Stun > 0 || (foe.IsNone && !piloted) ? 0
                    : b.Move != null && !double.IsNaN(b.Move.Drive) ? b.Move.Drive
                    : DMath.Clamp((b.GoalX - cx) * r.Gain, -r.WalkSpeed, r.WalkSpeed);
                p.Vx += (want - p.Vx) * DMath.Min(1, dt * r.WalkResponse);
                p.Vy = DMath.Min(p.Vy + rules.Gravity * dt, rules.MaxFall);
            }
            bool wasGround = p.Ground;
            double fall = p.Vy;
            _a.Steps.MoveBody(e, tick);
            if (b.LandImmune > 0) b.LandImmune -= dt;
            LandRule L = b.Def.Land;
            if (L == null || wasGround || !_a.Bodies.Get(e).Ground || b.Suspended || !(fall > L.Speed) || (L.Once && b.Stagger > 0)
                || b.LandImmune > 0)
                return;

            // ---- rơi mạnh xuống đất: Lõi hở
            b.Stagger = DMath.Max(b.Stagger, b.Numbers.StaggerTime);
            motor.Stun = DMath.Max(motor.Stun, L.Stun);
            s.Fell();
            double hurt = DMath.Min(L.DamageMax, (fall - L.DamageFrom) * L.DamagePer);
            if (hurt > L.DamageMin)
            {
                b.SelfHit = true;
                _a.Chip(e, hurt, L.Element, true);
                b.SelfHit = false;
            }
            p = ref _a.Bodies.Get(e);
            _fx.Shake(L.Shake);
            _fx.Spark(p.Cx, p.Y + p.H, L.Sparks, L.SparkRgb, -40);
            _fx.Ring(p.Cx, p.Y + p.H, L.RingR, L.RingRgb);
        }

        // ---------------------------------------------------------------- ăn đòn
        static double GuardOf(BossState b) => b.Stagger > 0 ? 1
            : !b.Suspended && !double.IsNaN(b.Numbers.GuardDown) ? b.Numbers.GuardDown
            : b.Numbers.Guard;

        public void TakeHit(Entity e, in Blow blow, ref HitResult r)
        {
            BossState b = _w.Bosses.Get(e).State;
            BossScript s = _w.ScriptOf(b);
            using (s.On(b))
            {
                if (b.Stagger > 0)
                {
                    r.Damage *= b.Numbers.VulnMul;
                    r.Knock = DMath.Max(r.Knock, b.Def.Armor.KnockMin);
                }
                else
                {
                    double g = GuardOf(b);
                    if (g < 1)
                    {
                        r.Damage *= g;
                        if (r.Damage > 0) s.Guarded(r.Damage, true, blow);
                    }
                }
                if (r.Damage > 0) s.Hurt(r.Damage, b.Stagger > 0);
            }
            b.Threat += r.Damage;
            r.CanStun = !b.Def.Armor.Super || b.Stagger > 0;
        }

        public void TakeChip(Entity e, Element element, ref double damage)
        {
            BossState b = _w.Bosses.Get(e).State;
            if (b.SelfHit) return;
            BossScript s = _w.ScriptOf(b);
            bool open = b.Stagger > 0;
            using (s.On(b))
            {
                if (open)
                {
                    if (b.Def.Armor.ChipVulnerable) damage *= b.Numbers.VulnMul;
                }
                else
                {
                    double g = GuardOf(b);
                    if (g < 1)
                    {
                        damage *= g;
                        if (damage > 0) s.Guarded(damage, false, default);
                    }
                }
                if (damage > 0) s.Hurt(damage, open);
            }
        }

        public bool Move(Entity e, in Tick tick, in MoveIntent intent, bool canAct) => false;
        public void AfterHit(Entity e, in Blow blow, double damage, Element element) { }

        public void Release(Entity e)
        {
            BossState b = _w.Bosses.Get(e).State;
            BossScript s = _w.ScriptOf(b);
            _limbs.ReleaseAll(b);
            using (s.On(b)) s.Died();
        }

        // ---------------------------------------------------------------- ô boss giữ bằng cơ
        public void Collect(List<int> cells)
        {
            for (int n = 0; n < _w.Bosses.Count; n++)
            {
                Entity e = _w.Bosses[n];
                if (!(_a.Vitals.Get(e).Hp > 0)) continue;
                BossState b = _w.Bosses.Get(e).State;
                _limbs.Collect(b, cells);
                BossScript s = _w.ScriptOf(b);
                using (s.On(b)) s.HeldCells(cells);
            }
        }
    }
}
