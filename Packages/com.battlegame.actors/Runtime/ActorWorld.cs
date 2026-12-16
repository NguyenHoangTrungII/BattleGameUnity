using System;
using Battle.Ecs;
using Battle.Fx;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Actors
{
    /// <summary>
    /// CỬA VÀO của module Nhân vật: tạo nhân vật, hỏi phe/sống chết, gây sát thương, gắn trạng thái, đổi hệ.
    /// </summary>
    public sealed class ActorWorld
    {
        public readonly MatterWorld Matter;
        public readonly GameModel Model;
        public readonly Bout Bout = new Bout();
        public readonly ActorPorts Ports = new ActorPorts();
        public readonly FxEmitter Fx;
        public readonly SimRandom Random;
        public readonly ComponentPool<Body> Bodies;
        public readonly ComponentPool<Character> Characters;
        public readonly ComponentPool<Allegiance> Sides;
        public readonly ComponentPool<Vitals> Vitals;
        public readonly ComponentPool<Energy> Energies;
        public readonly ComponentPool<Motor> Motors;
        public readonly ComponentPool<MoveIntent> Intents;
        public readonly ComponentPool<Brain> Brains;
        public readonly ComponentPool<StatusSet> Statuses;
        public readonly ComponentPool<StoneArmor> Armors;
        public readonly ComponentPool<Driver> Drivers;
        public readonly StoneArmorOps Stone;
        public readonly Effects Effects;
        public readonly ActorSteps Steps = new ActorSteps();
        readonly World _w;

        internal ActorWorld(World w, MatterWorld m, GameModel model)
        {
            _w = w;
            Matter = m;
            Model = model;
            Fx = m.Fx;
            Random = m.Random;
            Bodies = m.Bodies;
            Characters = w.Pool<Character>();
            Sides = w.Pool<Allegiance>();
            Vitals = w.Pool<Vitals>();
            Energies = w.Pool<Energy>();
            Motors = w.Pool<Motor>();
            Intents = w.Pool<MoveIntent>();
            Brains = w.Pool<Brain>();
            Statuses = w.Pool<StatusSet>();
            Armors = w.Pool<StoneArmor>();
            Drivers = w.Pool<Driver>();
            Stone = new StoneArmorOps(this);
            Effects = new Effects(this);
        }

        // ---------------------------------------------------------------- tạo
        public Entity Spawn(CharacterDef def, double x, int face, int team = -1, int slot = 0, bool bot = false, bool immortal = false)
        {
            Entity e = _w.Create();
            Bodies.Add(e, new Body { X = x, Y = 214 - 18, W = 9, H = 18 });
            Characters.Add(e, new Character { Def = def });
            Sides.Add(e, new Allegiance { Team = team, Slot = slot });
            Vitals.Add(e, new Vitals { Hp = def.Hp, MaxHp = def.Hp, Immortal = immortal });
            Energies.Add(e, new Energy { Mana = def.Mana, MaxMana = def.Mana, Reserve = def.HasReserve ? def.ReserveMax : 0 });
            Motors.Add(e, new Motor { Face = face, GroundMove = 1, GroundJump = 1 });
            Intents.Add(e, default);
            Brains.Add(e, new Brain { IsBot = bot });
            Statuses.Add(e, default);
            if (def.Element == Element.Earth) Armors.Add(e, new StoneArmor { Heats = new byte[StoneArmor.Max] });
            return e;
        }

        /// <summary>Đổi sang nhân vật khác tại chỗ: giữ tỉ lệ máu, mana ít nhất một nửa.</summary>
        public void ChangeCharacter(Entity e, CharacterDef def)
        {
            ref Body b = ref Bodies.Get(e);
            if (Armors.Has(e))
            {
                Stone.Shatter(e, Armors.Get(e).Count, b.Cx, b.Cy, 90, harmless: true);
                Armors.Remove(e);
            }
            ref Vitals v = ref Vitals.Get(e);
            double share = v.MaxHp != 0 ? v.Hp / v.MaxHp : 1;
            v.MaxHp = def.Hp;
            v.Hp = DMath.Clamp(share * def.Hp, 1, def.Hp);
            ref Energy n = ref Energies.Get(e);
            n.MaxMana = def.Mana;
            n.Mana = DMath.Min(def.Mana, DMath.Max(n.Mana, def.Mana * .5));
            n.Reserve = def.HasReserve ? def.ReserveMax : 0;
            Characters.Get(e).Def = def;
            if (def.Element == Element.Earth) Armors.Add(e, new StoneArmor { Heats = new byte[StoneArmor.Max] });
        }

        // ---------------------------------------------------------------- hỏi
        public bool IsAlive(Entity e)
        {
            if (!Vitals.Has(e)) return false;
            ref Vitals v = ref Vitals.Get(e);
            return v.Hp > 0 || v.Immortal;
        }

        public bool IsHostile(Entity a, Entity b)
        {
            if (a.IsNone || b.IsNone || a == b) return false;
            int ta = Sides.Has(a) ? Sides.Get(a).Team : -1;
            int tb = Sides.Has(b) ? Sides.Get(b).Team : -1;
            return ta < 0 || tb < 0 || ta != tb;
        }

        /// <summary>b là địch còn sống của a.</summary>
        public bool IsEnemy(Entity a, Entity b) => IsHostile(a, b) && IsAlive(b);
        public Element ElementOf(Entity e) => Characters.Get(e).Def.Element;

        /// <summary>Địch gần nhất, ưu tiên kẻ yếu máu và mục tiêu đang nhắm.</summary>
        public Entity PickTarget(Entity p)
        {
            Entity best = Entity.None;
            double bestScore = 1e9;
            ref Body b = ref Bodies.Get(p);
            ref Brain brain = ref Brains.Get(p);
            for (int n = 0; n < Characters.Count; n++)
            {
                Entity o = Characters[n];
                if (!IsEnemy(p, o)) continue;
                ref Body ob = ref Bodies.Get(o);
                ref Vitals ov = ref Vitals.Get(o);
                double score = DMath.Hypot(ob.X - b.X, (ob.Y - b.Y) * 1.4);
                if (ov.Hp < ov.MaxHp * .4) score *= .75;
                if (o == brain.Opponent) score *= .85;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = o;
                }
            }
            brain.Opponent = best;
            return best;
        }

        // ---------------------------------------------------------------- sát thương
        double DamageFactor(Entity e, Element el) =>
            Characters.Get(e).Def.Resist[(int)el] * (el == Element.Fire ? StatusFactor(e, Factor.FireTaken) : 1);

        void Subtract(Entity e, double d, Element el, bool flush)
        {
            ref Vitals v = ref Vitals.Get(e);
            v.Hp = DMath.Max(0, v.Hp - d);
            v.Taken += d;
            if (v.Immortal && v.Hp < v.MaxHp * .25) v.Hp = v.MaxHp;
            Fx.Damage(e, d, (int)el, flush);
        }

        /// <summary>Một đòn: sát thương + hất + choáng + văng khỏi thế. False nếu mục tiêu đang miễn nhiễm ngắn hoặc đã gục.</summary>
        public bool Hit(Entity e, in Blow o)
        {
            ref Vitals v = ref Vitals.Get(e);
            if (!Bout.Fighting || (v.Hp <= 0 && !v.Immortal) || v.Invulnerable > 0) return false;
            Element el = o.Element;
            CharacterDef def = Characters.Get(e).Def;
            ref Body b = ref Bodies.Get(e);
            var r = new HitResult
            {
                Damage = o.Damage * DamageFactor(e, el),
                Knock = def.Knock * StatusFactor(e, Factor.Knock),
                CanStun = true
            };
            IActorDriver driver = Drivers.Has(e) ? Drivers.Get(e).By : null;
            driver?.TakeHit(e, o, ref r);
            if (Armors.Has(e) && Armors.Get(e).Count > 0)
            {
                double ratio = DMath.Clamp((double)Armors.Get(e).Count / StoneArmor.Max, 0, 1);
                r.Damage *= 1 - (.16 + ratio * .28);
                r.Knock *= 1 - ratio * .45;
                if (o.Damage >= 5) Stone.Shatter(e, DMath.Clamp(DMath.Round(3 + o.Damage * .55), 3, 14), b.Cx, b.Cy, 145, harmless: true);
            }
            if (r.Damage > 0) Subtract(e, r.Damage, el, true);
            if (!double.IsNaN(o.Kx)) b.Vx = o.Kx * r.Knock;
            if (!double.IsNaN(o.Ky)) b.Vy = o.Ky * r.Knock;
            driver?.AfterHit(e, o, r.Damage, el);
            v.Invulnerable = .12;
            if (!Statuses.Get(e).Has(Status.Armored))
            {
                if (r.CanStun)
                {
                    ref Motor m = ref Motors.Get(e);
                    m.Stun = DMath.Max(m.Stun, o.Stun);
                }
                Ports.Hand.KnockedLoose(e);
            }
            Fx.Spark(b.Cx, b.Cy, 8, Model.ElementOf(el).Glow);
            Fx.Shake(4);
            return true;
        }

        /// <summary>Sát thương rỉ rả (cháy, ngâm, hạt bay): không hất, không miễn nhiễm. flush = hiện số ngay.</summary>
        public void Chip(Entity e, double d, Element el = Element.Neutral, bool flush = false)
        {
            ref Vitals v = ref Vitals.Get(e);
            if (!Bout.Fighting || (v.Hp <= 0 && !v.Immortal) || d <= 0) return;
            double dd = d * DamageFactor(e, el);
            if (Drivers.Has(e)) Drivers.Get(e).By.TakeChip(e, el, ref dd);
            Subtract(e, dd, el, flush);
        }

        // ---------------------------------------------------------------- trạng thái
        public enum Factor { Move, Gravity, Jump, FireTaken, Knock }

        /// <summary>Tích các hệ số của mọi trạng thái đang có.</summary>
        public double StatusFactor(Entity e, Factor f)
        {
            ref StatusSet s = ref Statuses.Get(e);
            double v = 1;
            for (int k = 0; k < s.Count; k++)
            {
                StatusDef d = Model.StatusOf(s.IdAt(k));
                v *= f == Factor.Move ? d.Move
                    : f == Factor.Gravity ? d.Gravity
                    : f == Factor.Jump ? d.Jump
                    : f == Factor.FireTaken ? d.FireTaken
                    : d.Knock;
            }
            return v;
        }

        public void Apply(Entity e, Status id, double seconds)
        {
            if (seconds <= 0 || !Bout.Fighting) return;
            seconds *= Characters.Get(e).Def.StatusResist[(int)id];
            if (seconds <= 0) return;
            StatusDef def = Model.StatusOf(id);
            ref StatusSet s = ref Statuses.Get(e);
            foreach (Status b in def.BlockedBy)
                if (s[b] > 0)
                {
                    Blocked(e, ref s, id, seconds);
                    return;
                }
            foreach (Status c in def.Cures)
                if (s.Has(c))
                {
                    s.Remove(c);
                    if (c == Status.Burning) SteamPuff(e, 5);
                }
            s.Set(id, DMath.Min(def.MaxSeconds, DMath.Max(s[id], seconds)));
            foreach (StatusDose d in def.Implies) Apply(e, d.Status, d.Seconds);
        }

        public void Apply(Entity e, StatusDose[] doses)
        {
            for (int k = 0; k < doses.Length; k++) Apply(e, doses[k].Status, doses[k].Seconds);
        }

        /// <summary>Người đang ướt không bắt lửa được: bốc hơi và khô bớt.</summary>
        void Blocked(Entity e, ref StatusSet s, Status id, double seconds)
        {
            if (id != Status.Burning) return;
            SteamPuff(e, 6);
            if (s.Has(Status.Wet)) s.Set(Status.Wet, DMath.Max(.05, s[Status.Wet] - seconds * .5));
        }

        /// <summary>Phả hơi nước thật quanh người.</summary>
        public void SteamPuff(Entity e, int n)
        {
            ref Body b = ref Bodies.Get(e);
            CellGrid g = Matter.Cells;
            for (int k = 0; k < n * 8 && n > 0; k++)                    // n giảm dần nên số lần thử cũng co lại theo số cụm còn thiếu
            {
                int x = DMath.Floor(b.X - 4 + Random.Next() * (b.W + 8));
                int y = DMath.Floor(b.Y - 3 + Random.Next() * (b.H + 3));
                if (x < 4 || x >= GW - 4 || y < 1 || y >= GH - 1 || b.Contains(x, y)) continue;
                int i = y * GW + x;
                if ((g.Mat[i] != Mat.Empty && g.Mat[i] != Mat.Fire) || g.Dyn[i] != 0) continue;
                g.Set(i, Mat.Steam, Random.Range(40, 70));
                n--;
            }
        }

        /// <summary>Hạt bay (do chiêu phóng hoặc bị hất) trúng người.</summary>
        internal void GrainHit(in Grain g, Entity e)
        {
            GrainEffect fx = g.Effect ?? Matter.Table.Defs[g.Mat].GrainHit;
            if (fx == null) return;
            Element el = g.Element != Element.None ? g.Element : fx.Element != Element.None ? fx.Element : Element.Neutral;
            if (fx.Damage != 0) Chip(e, fx.Damage * (g.Thrown ? fx.ThrownMul : 1), el);
            if (fx.Push != 0)
            {
                ref Body b = ref Bodies.Get(e);
                b.Vx = DMath.Clamp(b.Vx + (g.Vx < 0 ? -1 : 1) * fx.Push * StatusFactor(e, Factor.Knock), -190, 190);
            }
            ref StatusSet s = ref Statuses.Get(e);
            if (fx.Stun != 0 && !s.Has(Status.Armored))
            {
                ref Motor m = ref Motors.Get(e);
                m.Stun = DMath.Max(m.Stun, fx.Stun);
            }
            Apply(e, fx.Statuses);
            if (fx.Cool && s.Has(Status.Burning))
            {
                s.Remove(Status.Burning);
                SteamPuff(e, 3);
            }
            Fx.Spark(g.X, g.Y, 1, Matter.Table.Defs[g.Mat].Color, chance: .25);
        }
    }
}
