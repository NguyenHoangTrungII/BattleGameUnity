using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Elements
{
    /// <summary>Cách bay của một loại đạn. Đăng ký ở ElementsModule.</summary>
    public abstract class ShotBehaviour
    {
        public readonly ShotKind Kind;
        /// <summary>Gió quạt ngược và cướp được · bị trường lực đẩy.</summary>
        public readonly bool Deflectable, RidesWind;

        protected ShotBehaviour(ShotKind kind, bool deflectable, bool ridesWind)
        {
            Kind = kind;
            Deflectable = deflectable;
            RidesWind = ridesWind;
        }

        public abstract void Step(ref Shot s, in Tick tick);
        /// <summary>Một hạt bay chạm vào đạn. True = hạt đã dùng hết.</summary>
        public virtual bool Touch(ref Shot s, ref Grain g) => false;
    }

    public sealed class ShotOps
    {
        public enum Contact { None, Solid, Fighter, Liquid }
        readonly ElementsWorld _e;
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly ShotBehaviour[] _kinds = new ShotBehaviour[8];

        internal ShotOps(ElementsWorld e)
        {
            _e = e;
            _a = e.Actors;
            _m = e.Matter;
        }

        public void Register(ShotBehaviour b) => _kinds[(int)b.Kind] = b;
        public ShotBehaviour KindOf(ShotKind k) => _kinds[(int)k];

        public void Fire(ShotKind kind, Entity owner, double x, double y, double vx, double vy, double r, double life, double charge = -1,
            double power = 0)
            => _e.ShotPool.Add(_e.World.Create(), new Shot
            {
                Kind = kind,
                Owner = owner,
                X = x,
                Y = y,
                Vx = vx,
                Vy = vy,
                R = r,
                Life = life,
                Dir = vx > 0 ? 1 : vx < 0 ? -1 : _a.Motors.Get(owner).Face,
                Charge = charge,
                Power = power
            });

        /// <summary>Tại (x, y) đạn chạm gì: biên sân hoặc vật cứng, địch, hay (nếu hỏi) chất lỏng.</summary>
        public Contact Hit(Entity owner, double x, double y, bool stopOnLiquid)
        {
            int ix = DMath.Floor(x), iy = DMath.Floor(y);
            if (ix < 3 || ix >= GW - 3 || iy >= GH - 1) return Contact.Solid;
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity f = _a.Characters[n];
                if (_a.IsEnemy(owner, f) && Near(_a.Bodies.Get(f), x, y)) return Contact.Fighter;
            }
            if (iy < 0) return Contact.None;
            int i = iy * GW + ix;
            byte m = _m.Cells.Mat[i];
            if (_m.Table.Blocks[m] || _m.Cells.Dyn[i] != 0) return Contact.Solid;
            return stopOnLiquid && _m.Table.Kind[m] == (byte)MaterialKind.Liquid ? Contact.Liquid : Contact.None;
        }

        public static bool Near(in Body b, double x, double y) => x > b.X - 1 && x < b.X + b.W + 1 && y > b.Y - 1 && y < b.Y + b.H + 1;

        /// <summary>Đạn của người khác mà Gió cướp được, trong vòng r quanh (x, y).</summary>
        public bool Stealable(in Shot s, Entity thief, double x, double y, double r) => !s.Dead && s.Owner != thief
            && KindOf(s.Kind).Deflectable && DMath.Hypot(s.X - x, s.Y - y) < r;

        internal void Step(in Tick tick)
        {
            ComponentPool<Shot> pool = _e.ShotPool;
            for (int n = 0; n < pool.Count; n++)
            {
                ref Shot s = ref pool.Get(pool[n]);
                if (s.Dead) continue;
                s.Age += tick.Dt;
                KindOf(s.Kind).Step(ref s, tick);
            }
            for (int n = pool.Count - 1; n >= 0; n--)
                if (pool.Get(pool[n]).Dead) _e.World.Destroy(pool[n]);
        }

        internal void Touch(ref Grain g)
        {
            ComponentPool<Shot> pool = _e.ShotPool;
            for (int n = 0; n < pool.Count; n++)
            {
                ref Shot s = ref pool.Get(pool[n]);
                if (s.Dead) continue;
                double dx = g.X - s.X, dy = g.Y - s.Y, r = s.R + 1;
                if (dx * dx + dy * dy <= r * r && KindOf(s.Kind).Touch(ref s, ref g)) return;
            }
        }

        public void Clear()
        {
            while (_e.ShotPool.Count > 0) _e.World.Destroy(_e.ShotPool[_e.ShotPool.Count - 1]);
        }
    }

    /// <summary>Đạn lõi lửa và hạt mầm cưỡi trường lực; lưỡi gió tự mang lực riêng.</summary>
    sealed class WindShotSystem : ISystem
    {
        readonly ElementsWorld _e;
        public WindShotSystem(ElementsWorld e) { _e = e; }

        public void Update(in Tick tick)
        {
            ForceField f = _e.Matter.Force;
            if (f.Active.Count == 0) return;
            for (int n = 0; n < _e.ShotPool.Count; n++)
            {
                ref Shot s = ref _e.ShotPool.Get(_e.ShotPool[n]);
                if (s.Dead || !_e.Shots.KindOf(s.Kind).RidesWind) continue;
                int k = f.At(s.X, s.Y);
                if (k < 0) continue;
                double g = tick.Dt * ForceField.OnRigid;
                s.Vx += f.X[k] * g;
                s.Vy += f.Y[k] * g;
            }
        }
    }

    sealed class ShotSystem : ISystem
    {
        readonly ElementsWorld _e;
        public ShotSystem(ElementsWorld e) { _e = e; }
        public void Update(in Tick tick) => _e.Shots.Step(tick);
    }
}
