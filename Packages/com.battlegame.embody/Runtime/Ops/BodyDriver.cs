using System;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;

namespace Battle.Embody
{
    /// <summary>
    /// CƠ THỂ LÁI VÕ SĨ. Võ sĩ vẫn là võ sĩ: máu, mana, trạng thái, bàn tay và kit giữ nguyên, nên mọi chiêu, hạt, khối rơi và
    /// gió tác dụng lên nó như với bất kỳ ai. Chỉ chuyển động và vết thương do cơ thể lo.
    /// </summary>
    sealed class BodyDriver : IActorDriver
    {
        readonly EmbodyWorld _w;
        readonly ActorWorld _a;

        public BodyDriver(EmbodyWorld w)
        {
            _w = w;
            _a = w.Actors;
        }

        public bool UpdateAll(Entity e, in Tick tick) => false;
        public void TakeHit(Entity e, in Blow blow, ref HitResult result) { }
        public void TakeChip(Entity e, Element element, ref double damage) { }
        public void Release(Entity e) => _w.Collapse(e);

        public bool Move(Entity e, in Tick tick, in MoveIntent intent, bool canAct)
        {
            _w.StepLoose(tick);
            ref Embodied m = ref _w.Embodied.Get(e);
            LivingBody b = m.Body;
            ref Vitals v = ref _a.Vitals.Get(e);
            if (!b.Alive)
            {
                v.Hp = DMath.Min(v.Hp, 0);
                return true;
            }
            ref Body box = ref _a.Bodies.Get(e);
            ref Motor motor = ref _a.Motors.Get(e);
            FeelWorld(b, ref m, box);

            bool own = _w.Control.Drives(e);
            BodyInput input = own ? _w.Control.InputOf(e, b, intent, canAct) : WalkOnly(b, intent, canAct);
            bool dashing = Dash(e, ref m, ref input, tick.Dt);
            if (input.MoveDir != 0 && !own) b.Face = motor.Face = input.MoveDir;    // người chơi thì cơ thể tự quay theo con trỏ
            double x0 = b.X;
            _w.Anatomy.Move(b, input, tick.Dt);
            if (own) motor.Face = b.Face;                               // kit quay cùng phía với thân
            if (dashing && Math.Abs(b.Vx) < Math.Abs(m.DashVx) * .5) m.DashVx = 0;    // đụng tường

            // bùn, bị trói, ướt… làm chậm cơ thể y như làm chậm võ sĩ thường
            double speed = motor.GroundMove * _a.StatusFactor(e, ActorWorld.Factor.Move);
            if (input.MoveDir != 0 && b.Ground && speed < .999 && !dashing) b.X += -(b.X - x0) * (1 - DMath.Clamp(speed, 0, 1));

            _w.Anatomy.Live(b, tick.Dt);
            if (!b.Alive)
            {
                v.Hp = 0;
                _a.Ports.Hand.KnockedLoose(e);
            }
            _w.Box.Wrap(ref m, ref box);
            return true;
        }

        /// <summary>
        /// Thế giới đã dời hay đẩy hộp thân từ khung trước: áp đúng ngần ấy lên cơ thể. Phần vận tốc do chính kit của mình sinh
        /// ra thì là tự lao đi: người theo đà mà không mất thăng bằng.
        /// </summary>
        void FeelWorld(LivingBody b, ref Embodied m, in Body box)
        {
            double dx = box.X - m.X, dy = box.Y - m.Y;
            if (Math.Abs(dx) > .01 || Math.Abs(dy) > .01) _w.Carry(b, dx, dy);
            double dvx = box.Vx - m.Vx, dvy = box.Vy - m.Vy;
            DashRules d = _w.Def.Dash;
            if (m.OwnVx != 0 || m.OwnVy != 0)
            {
                // cơ thể không bay nhanh hơn TopSpeed được: phần vượt quá không phải là bị ai đẩy
                double wish = DMath.Clamp(m.Vx + m.OwnVx, -TopSpeed, TopSpeed);
                double wishY = m.Vy + m.OwnVy;
                dvx = DMath.Clamp(box.Vx, -TopSpeed, TopSpeed) - wish;
                dvy = box.Vy - wishY;
                Launch(b, ref m, wish - m.Vx, m.OwnVy);
                m.OwnVx = m.OwnVy = 0;
            }
            if (!(Math.Abs(dvx) > 1) && !(Math.Abs(dvy) > 1)) return;
            double shove = DMath.Hypot(dvx, dvy);
            if (m.DashVx * dvx > 0 && shove < d.Tailwind) Launch(b, ref m, dvx, dvy);
            else
            {
                _w.Anatomy.Push(b, dvx, dvy, -DMath.Sign(dvx) * b.Face * DMath.Clamp(shove * .04, 0, 9));
                if (shove > d.MinSpeed * .5) m.DashVx = 0;              // trúng đòn thì hết lướt
            }
        }

        /// <summary>Tự lao đi. Cơ thể rơi chậm hơn võ sĩ hộp nên cú bật lên phải nhẹ đi một phần thì mới cao bằng nhau.</summary>
        void Launch(LivingBody b, ref Embodied m, double vx, double vy)
        {
            b.Vx += vx;
            b.Vy += vy < 0 ? vy * Math.Sqrt(BodyWorld.Gravity / _a.Matter.Rules.Gravity) : vy;
            b.Locomotion.ExpectedVx += vx;
            if (Math.Abs(b.Vx) > _w.Def.Dash.MinSpeed && DMath.Hypot(vx, vy) > 1) m.DashVx = DMath.Clamp(b.Vx, -TopSpeed, TopSpeed);
        }

        /// <summary>Nhanh nhất mà module Anatomy cho một cơ thể bay ngang.</summary>
        const double TopSpeed = 260;

        /// <summary>
        /// Đang lướt: giữ tốc độ của cú lướt rồi hãm dần, hai chân chạy theo cho kịp. Đang treo người trên tường thì tay giữ lại,
        /// không lướt.
        /// </summary>
        bool Dash(Entity e, ref Embodied m, ref BodyInput input, double dt)
        {
            LivingBody b = m.Body;
            if (m.DashVx == 0) return false;
            DashRules d = _w.Def.Dash;
            int dir = DMath.Sign(m.DashVx);
            bool ram = _a.Armors.Has(e) && _a.Armors.Get(e).RamTime > 0;
            m.DashVx -= dir * (ram ? d.Ram : b.Ground ? d.Ground : d.Air) * dt;
            if (m.DashVx * dir < (b.Ground ? d.MinSpeed : 0) || b.Limbs.Arms.Front.Grip != null || b.Limbs.Arms.Back.Grip != null)
                m.DashVx = 0;
            if (m.DashVx == 0) return false;
            b.Vx = b.Locomotion.ExpectedVx = m.DashVx;
            if (b.Down) return true;
            input.MoveDir = dir;
            input.Sprint = true;
            return true;
        }

        /// <summary>Bot và kịch bản chỉ đi, nhảy và tự đứng dậy; không dùng tay chân của cơ thể.</summary>
        BodyInput WalkOnly(LivingBody b, in MoveIntent intent, bool canAct)
        {
            BodyInput i = BodyInput.Idle;
            i.RiseAlone = !_w.JsParity;
            i.Balance.Manual = true;
            if (!canAct) return i;
            i.MoveDir = (intent.Right ? 1 : 0) - (intent.Left ? 1 : 0);
            i.Jump = !b.Down && (intent.Jump || intent.Up);
            i.Balance.RiseHold = b.Down;
            return i;
        }

        /// <summary>
        /// Một đòn của game để lại vết thương thật: lửa nung, nước ngấm, còn lại là va đập. Cú đẩy đã đi qua vận tốc của hộp.
        /// </summary>
        public void AfterHit(Entity e, in Blow blow, double damage, Element element)
        {
            LivingBody b = _w.Embodied.Get(e).Body;
            // bản JS tính theo đòn gốc, nên mặc giáp đá hay kháng lửa thì mất ít máu mà người vẫn nát như thường
            double hurt = _w.JsParity ? blow.Damage : damage;
            if (!b.Alive || !(hurt > 0) || _w.WoundsDone) return;
            double x = b.X, y = b.Y + 9;
            EmbodyDef d = _w.Def;
            if (element == Element.Fire) _w.Anatomy.Heat(b, x, y, d.Burn.Radius, d.Burn.Power(hurt));
            else if (element == Element.Water) _w.Anatomy.Wet(b, x, y, d.Soak.Radius, d.Soak.Power(hurt));
            else _w.Anatomy.Crush(b, x - DMath.Sign(blow.Kx) * 3, y, 0, 0, d.Crush.Radius, d.Crush.Power(hurt), _w.LabelOf(element));
        }
    }
}
