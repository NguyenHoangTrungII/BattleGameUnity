using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;

namespace Battle.Bosses
{
    /// <summary>Máy trạng thái của đòn: chọn đòn theo luật, ra đòn, chạy từng bước.</summary>
    sealed class MoveOps
    {
        readonly BossWorld _w;
        readonly List<(Func<Spot?> find, Spot? spot)> _found = new List<(Func<Spot?>, Spot?)>();
        internal MoveOps(BossWorld w) { _w = w; }

        internal void Run(BossState b, BossScript s, double dt)
        {
            b.Move.T += dt;
            s.Logic(b.Move.Def).Step();
        }

        /// <summary>Quay một số; luật đầu tiên đạt (điều kiện, số quay, tìm được mục tiêu) thì ra đòn đó.</summary>
        internal bool Choose(BossState b, BossScript s)
        {
            double roll = _w.Elements.Matter.Random.Next();
            _found.Clear();
            for (int k = 0; k < b.Def.Rules.Length; k++)
            {
                RuleDef r = b.Def.Rules[k];
                Func<bool> when = s.RuleWhen(k);
                if (when != null && !when()) continue;
                if (!double.IsNaN(r.Below) && !(roll < r.Below)) continue;
                Func<Spot?> find = s.Logic(r.Move).Find;
                Spot? at = find == null ? new Spot(b.FoeX, b.FoeY) : Once(find);
                if (at == null) continue;
                Start(b, s, r.Move, at.Value);
                return true;
            }
            return false;
        }

        /// <summary>Hai luật dùng chung một phép tìm thì chỉ tìm một lần.</summary>
        Spot? Once(Func<Spot?> find)
        {
            foreach ((Func<Spot?> find, Spot? spot) f in _found)
                if (f.find == find) return f.spot;
            Spot? at = find();
            _found.Add((find, at));
            return at;
        }

        internal void Start(BossState b, BossScript s, MoveDef d, in Spot at, int button = -1)
        {
            _w.Limbs.ReleaseArms(b, false);
            b.Move = new BossMove { Def = d, X = at.X, Y = at.Y, Ring = d.Ring, Memory = s.NewMoveMemory() };
            b.Tell = d.Tell;
            s.Logic(d).Start?.Invoke();
            if (b.Move != null) b.Move.Button = button;
        }

        /// <summary>Người lái dùng aim (nếu đòn có), AI dùng find; không có cả hai thì nhắm thẳng đối thủ hoặc tay.</summary>
        internal Spot? TargetFor(BossState b, BossScript s, MoveDef d)
        {
            bool piloted = _w.Pilots.Has(b.Self);
            if (piloted && b.FoeDistance > d.Range) return null;        // ngắm quá tầm đòn
            MoveLogic l = s.Logic(d);
            Func<Spot?> f = piloted && l.Aim != null ? l.Aim : l.Find;
            return f == null ? new Spot(b.FoeX, b.FoeY) : f();
        }

        internal bool TryStart(BossState b, BossScript s, MoveDef d, int button)
        {
            Spot? at = TargetFor(b, s, d);
            if (at == null)
            {
                b.Tell = d.Fail;
                return false;
            }
            Start(b, s, d, at.Value, button);
            return true;
        }

        /// <summary>Ra đòn ngay, bỏ qua thời gian nghỉ (nút Đạo diễn). Không tìm được mục tiêu thì giữ nguyên đòn đang đánh.</summary>
        internal bool Trigger(Entity e, MoveDef d)
        {
            BossState b = _w.Bosses.Get(e).State;
            if (!_w.Elements.Actors.IsAlive(e) || !b.CanAct) return false;
            BossScript s = _w.ScriptOf(b);
            using (s.On(b))
            {
                ref Body p = ref _w.Elements.Actors.Bodies.Get(e);
                b.Cx = p.Cx;
                b.Cy = p.Cy;
                if (_w.Pilots.Has(e))
                {
                    _w.Pilot.Aim(e, b);
                    _w.Pilot.See(b);
                }
                else
                {
                    Entity foe = _w.Elements.Actors.Brains.Get(e).Opponent;
                    if (foe.IsNone) return false;
                    b.Foe = foe;
                    _w.Driver.See(b, foe);
                }
                return TryStart(b, s, d, -1);
            }
        }
    }
}
