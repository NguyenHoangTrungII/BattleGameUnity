using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>
    /// NGƯỜI LÁI BOSS — điều khiển như một người chơi: con trỏ là tay (trong tầm với quanh Lõi), bốn nút là bốn đòn. Tay chạm thân địch
    /// thì khoá vào nó.
    /// </summary>
    sealed class PilotOps
    {
        const double PressBuffer = .25;
        readonly BossWorld _w;
        readonly ActorWorld _a;

        internal PilotOps(BossWorld w)
        {
            _w = w;
            _a = w.Elements.Actors;
        }

        internal void Take(Entity e)
        {
            BossState b = _w.Bosses.Get(e).State;
            ref Body p = ref _a.Bodies.Get(e);
            b.Lock = Entity.None;
            b.Hand = new PilotHand { X = p.Cx, Y = p.Cy };
            if (!_w.Pilots.Has(e)) return;
            ref BossPilot q = ref _w.Pilots.Get(e);
            q.Want = null;
            q.Cancel = false;
            for (int k = 0; k < 4; k++) b.Hand.Down[k] = q.Down((BossButton)k);    // nút đang giữ sẵn lúc nhận lái không tính là bấm
            Aim(e, b);
        }

        internal void Aim(Entity e, BossState b)
        {
            PilotHand h = b.Hand;
            BossPilot q = _w.Pilots.Get(e);
            ref Body p = ref _a.Bodies.Get(e);
            double px = p.Cx;
            double py = p.Cy;
            double dx = DMath.Or(q.AimX, 0) - px;
            double dy = DMath.Or(q.AimY, 0) - py;
            double d = DMath.Hypot(dx, dy);
            double reach = b.Def.PilotReach;
            double k = d > reach ? reach / d : 1;
            h.X = DMath.Clamp(px + dx * k, 4, GW - 5);
            h.Y = DMath.Clamp(py + dy * k, 4, GH - 6);
            h.R = DMath.Clamp(DMath.Round(DMath.Or(q.Radius, 11)), 4, 24);
            Entity target = Entity.None;
            double near = h.R + 1e-6;
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity f = _a.Characters[n];
                if (!_a.IsEnemy(e, f)) continue;
                double dist = Effects.Distance(_a.Bodies.Get(f), h.X, h.Y);
                if (dist < near)
                {
                    near = dist;
                    target = f;
                }
            }
            b.Lock = target;
            b.AimX = target.IsNone ? h.X : _a.Bodies.Get(target).Cx;
            b.AimY = target.IsNone ? h.Y : _a.Bodies.Get(target).Cy;
        }

        /// <summary>Tách lúc bấm từ trạng thái giữ, và ghi vết tay.</summary>
        internal void ReadButtons(Entity e, BossState b, double dt, int frame)
        {
            PilotHand h = b.Hand;
            BossPilot q = _w.Pilots.Get(e);
            for (int k = 0; k < 4; k++)
            {
                bool now = q.Down((BossButton)k);
                if (now && !h.Down[k]) h.Press[k] = PressBuffer;
                else if (h.Press[k] > 0) h.Press[k] = DMath.Max(0, h.Press[k] - dt);
                h.Down[k] = now;
            }
            h.Push(h.X, h.Y, frame);
        }

        internal void See(BossState b)
        {
            b.Foe = b.Lock;
            b.FoeX = b.AimX;
            b.FoeY = b.AimY;
            b.HandX = b.Hand.X;
            b.HandY = b.Hand.Y;
            b.HandR = b.Hand.R;
            b.FoeDistance = DMath.Hypot(b.FoeX - b.Cx, b.FoeY - b.Cy);
        }

        /// <summary>Boss treo: dời điểm rình, không xa Lõi quá một quãng. Boss đi bộ: đi trái/phải.</summary>
        internal void Steer(Entity e, BossState b, double cx, double cy, double dt)
        {
            BossPilot q = _w.Pilots.Get(e);
            double dx = DMath.Clamp(DMath.Or(q.DirX, 0), -1, 1);
            double dy = DMath.Clamp(DMath.Or(q.DirY, 0), -1, 1);
            BodyRule r = b.Def.Body;
            if (!r.Hangs)
            {
                b.GoalX = cx + dx * 80;
                b.GoalY = cy;
                return;
            }
            if (dx != 0 || dy != 0)
            {
                b.GoalX += dx * r.PilotSpeed * dt;
                b.GoalY += dy * r.PilotSpeed * dt;
            }
            double ox = b.GoalX - cx;
            double oy = b.GoalY - cy;
            double d = DMath.Hypot(ox, oy);
            if (d > r.PilotLead)
            {
                b.GoalX = cx + ox / d * r.PilotLead;
                b.GoalY = cy + oy / d * r.PilotLead;
            }
            b.GoalX = DMath.Clamp(b.GoalX, r.AreaX0, r.AreaX1);
            b.GoalY = DMath.Clamp(b.GoalY, r.AreaY0, r.AreaY1);
        }

        internal void ExpireWant(Entity e, double dt)
        {
            ref BossPilot q = ref _w.Pilots.Get(e);
            if (q.Want == null) return;
            q.WantTime -= dt;
            if (q.WantTime <= 0) q.Want = null;
        }

        /// <summary>Đang rơi hay choáng: bấm nút không có tác dụng.</summary>
        internal void Helpless(Entity e, BossState b, double dt)
        {
            _w.Pilots.Get(e).Cancel = false;
            ExpireWant(e, dt);
            b.Hand.ClearPress();
        }

        /// <summary>Lượt của người lái: huỷ đòn, chạy đòn đang ra, hoặc ra đòn theo nút vừa bấm khi đã nghỉ xong.</summary>
        internal void Think(Entity e, BossState b, BossScript s, double dt, double tempo)
        {
            if (_w.Pilots.Get(e).Cancel)
            {
                _w.Pilots.Get(e).Cancel = false;
                if (b.Move != null)
                {
                    _w.Limbs.ReleaseArms(b, false);
                    b.Move = null;
                    b.Cooldown = b.CooldownMax = b.Def.CancelCooldown;
                    if (!(b.TellTime > 0)) b.Tell = "";
                }
            }
            if (b.Move != null) _w.Moves.Run(b, s, dt * tempo);
            else
            {
                b.Cooldown -= dt * tempo;
                if (b.Cooldown <= 0 || _w.Pilots.Get(e).IgnoreCooldown) Press(e, b, s);
            }
            ExpireWant(e, dt);
        }

        void Press(Entity e, BossState b, BossScript s)
        {
            for (int k = 0; k < 4; k++)
            {
                if (!(b.Hand.Press[k] > 0)) continue;
                b.Hand.Press[k] = 0;
                ControlDef c = Array.Find(b.Def.Controls, x => (int)x.Button == k);
                if (c == null) continue;
                MoveDef d = s.MoveFor(c);
                if (d == null)
                {
                    b.Tell = c.Fail;
                    continue;
                }
                if (_w.Moves.TryStart(b, s, d, k)) return;
            }
            MoveDef want = _w.Pilots.Get(e).Want;
            if (want == null) return;
            _w.Pilots.Get(e).Want = null;
            _w.Moves.TryStart(b, s, want, -1);
        }
    }
}
