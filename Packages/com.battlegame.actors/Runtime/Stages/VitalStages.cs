using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;

namespace Battle.Actors
{
    /// <summary>
    /// Thứ tự các công đoạn của một nhân vật trong một khung. Chạy hết dây chuyền cho người thứ nhất rồi mới tới người thứ hai.
    /// Module khác chèn công đoạn của mình vào giữa bằng số thứ tự.
    /// </summary>
    public static class ActorOrder
    {
        public const int Alive = 0, Driver = 10, Target = 20, Regen = 30, Status = 40, Intent = 50, DrivenMove = 60, Walk = 70,
            Collide = 80, Ground = 90;
    }

    /// <summary>Người đã gục: buông hết, giáp vỡ, không làm gì nữa.</summary>
    sealed class AliveStage : IEntityStage
    {
        readonly ActorWorld _a;
        public AliveStage(ActorWorld a) { _a = a; }

        public bool Run(Entity e, in Tick tick)
        {
            if (_a.IsAlive(e)) return true;
            _a.Statuses.Get(e).Clear();
            if (_a.Drivers.Has(e)) _a.Drivers.Get(e).By.Release(e);
            if (_a.Armors.Has(e))
            {
                ref Body b = ref _a.Bodies.Get(e);
                _a.Stone.Shatter(e, _a.Armors.Get(e).Count, b.Cx, b.Cy, 110, harmless: true);
            }
            return false;
        }
    }

    sealed class DriverStage : IEntityStage
    {
        readonly ActorWorld _a;
        public DriverStage(ActorWorld a) { _a = a; }
        public bool Run(Entity e, in Tick tick) => !_a.Drivers.Has(e) || !_a.Drivers.Get(e).By.UpdateAll(e, tick);
    }

    /// <summary>Bot chọn lại mục tiêu vài lần mỗi giây, lệch pha nhau theo chỗ ngồi.</summary>
    sealed class TargetStage : IEntityStage
    {
        readonly ActorWorld _a;
        public TargetStage(ActorWorld a) { _a = a; }

        public bool Run(Entity e, in Tick tick)
        {
            ref Brain b = ref _a.Brains.Get(e);
            if (b.IsBot && (!_a.IsEnemy(e, b.Opponent) || (tick.Frame + _a.Sides.Get(e).Slot * 7) % 25 == 0)) _a.PickTarget(e);
            return true;
        }
    }

    sealed class RegenStage : IEntityStage
    {
        readonly ActorWorld _a;
        public RegenStage(ActorWorld a) { _a = a; }

        public bool Run(Entity e, in Tick tick)
        {
            CharacterDef def = _a.Characters.Get(e).Def;
            ref Energy n = ref _a.Energies.Get(e);
            ref Motor m = ref _a.Motors.Get(e);
            ref Vitals v = ref _a.Vitals.Get(e);
            n.Mana = DMath.Min(n.MaxMana, n.Mana + def.ManaRegen * tick.Dt);
            if (def.HasReserve) n.Reserve = DMath.Min(def.ReserveMax, n.Reserve + def.ReserveRegen * tick.Dt);
            m.Stun = DMath.Max(0, m.Stun - tick.Dt);
            v.Invulnerable = DMath.Max(0, v.Invulnerable - tick.Dt);
            m.WallCooldown = DMath.Max(0, m.WallCooldown - tick.Dt);
            return true;
        }
    }

    /// <summary>Trạng thái trừ máu dần và làm những việc riêng của nó; hết giờ thì gỡ.</summary>
    sealed class StatusStage : IEntityStage
    {
        readonly ActorWorld _a;
        readonly Status[] _now = new Status[GameModel.MaxStatuses];
        public StatusStage(ActorWorld a) { _a = a; }

        public bool Run(Entity e, in Tick tick)
        {
            ref StatusSet s = ref _a.Statuses.Get(e);
            int n = s.Count;
            for (int k = 0; k < n; k++) _now[k] = s.IdAt(k);
            for (int k = 0; k < n; k++)
            {
                Status id = _now[k];
                if (!s.Contains(id)) continue;
                StatusDef def = _a.Model.StatusOf(id);
                if (def.Dps != 0) _a.Chip(e, def.Dps * tick.Dt, def.Element);
                Behave(e, id, ref s, tick);
                double left = s[id] - tick.Dt;
                if (left <= 0) s.Remove(id); else s.Set(id, left);
            }
            return true;
        }

        void Behave(Entity e, Status id, ref StatusSet s, in Tick tick)
        {
            ref Body b = ref _a.Bodies.Get(e);
            switch (id)
            {
                case Status.Burning:                                    // người đang cháy là nguồn nhiệt di động: chạm cột gỗ thì cột cháy
                    if (tick.Frame % 8 == 0) _a.Effects.Heat(b.Cx, b.Cy, 6, 150);
                    _a.Fx.SparkIn(b.X, b.Y + 4, b.W, 10, 1, 0xff6a1e, -40, 1, .45, 0xffb347);
                    break;
                case Status.Wet: _a.Fx.SparkIn(b.X, b.Y + 6, b.W, 10, 1, 0x9fd0ff, 30, 1, .12); break;
                case Status.Armored: _a.Fx.SparkIn(b.X, b.Y + 4, b.W, 10, 1, 0xf0d3a8, -15, .4, .25); break;
                case Status.Entangled:                                  // đang cháy thì dây trói cháy theo
                    if (s.Has(Status.Burning)) s.Set(Status.Entangled, DMath.Max(0, s[Status.Entangled] - tick.Dt * 2));
                    _a.Fx.SparkIn(b.X, b.Y + 6, b.W, 10, 1, 0x7ae891, -12, .35, .22);
                    break;
                default: _a.Ports.StatusTicks[(int)id]?.Tick(e, ref s, tick); break;
            }
        }
    }

    /// <summary>Xoá ý định khi đang nghỉ giữa hiệp. Người chơi và bot ghi ý định ở các công đoạn/hệ thống của họ.</summary>
    sealed class RestStage : IEntityStage
    {
        readonly ActorWorld _a;
        public RestStage(ActorWorld a) { _a = a; }

        public bool Run(Entity e, in Tick tick)
        {
            if (!_a.Bout.Fighting) _a.Intents.Get(e) = default;
            return true;
        }
    }
}
