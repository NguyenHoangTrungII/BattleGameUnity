using System;
using Battle.Ecs;
using Battle.Model;
using Battle.Numerics;

namespace Battle.Actors
{
    /// <summary>Bọc thêm và làm vỡ giáp đá. Đá bọc là vật chất thật: vào giáp bao nhiêu pixel thì vỡ ra bấy nhiêu hạt.</summary>
    public sealed class StoneArmorOps
    {
        static readonly GrainEffect Shard = new GrainEffect { Damage = .42, Push = 9, Stun = .08 };
        readonly ActorWorld _a;
        internal StoneArmorOps(ActorWorld a) { _a = a; }

        static void Retier(ref StoneArmor a) => a.Tier = a.Count >= 80 ? 3 : a.Count >= 40 ? 2 : a.Count >= 12 ? 1 : 0;

        public bool Add(Entity e, int heat)
        {
            if (!_a.Armors.Has(e)) return false;
            ref StoneArmor a = ref _a.Armors.Get(e);
            if (a.Count >= StoneArmor.Max) return false;
            a.Heats[a.Count++] = (byte)heat;
            Retier(ref a);
            Matter.Body b = _a.Bodies.Get(e);
            _a.Fx.SparkIn(b.Cx - 3, b.Y + 4, 6, 10, 1, heat > 140 ? 0xff9d57 : 0xd9b589, -18, .4, .35);
            return true;
        }

        /// <summary>
        /// Làm vỡ <paramref name="count"/> pixel giáp tại (x, y). Có hướng (coneX, coneY) thì mảnh bắn theo hình nón, không thì
        /// toé lên trên. harmless = mảnh không làm ai bị thương.
        /// </summary>
        public int Shatter(Entity e, int count, double x, double y, double speed = 195, bool harmless = false, double coneX = 0,
            double coneY = 0, double spread = 0)
        {
            if (!_a.Armors.Has(e)) return 0;
            ref StoneArmor a = ref _a.Armors.Get(e);
            if (a.Count == 0 || count <= 0) return 0;
            SimRandom rnd = _a.Random;
            int n = Math.Min(count, a.Count);
            bool cone = spread > 0;
            for (int k = 0; k < n; k++)
            {
                int heat = a.Heats[--a.Count];
                double sp = speed * (.6 + rnd.Next() * .6), vx, vy;
                if (cone)
                {
                    double ang = DMath.Atan2(coneY, coneX) + (rnd.Next() - .5) * spread;
                    vx = DMath.Cos(ang) * sp;
                    vy = DMath.Sin(ang) * sp - 20;
                }
                else
                {
                    double ang = -Math.PI * rnd.Next();
                    vx = DMath.Cos(ang) * sp * (rnd.Next() < .5 ? 1 : -1);
                    vy = DMath.Sin(ang) * sp - 35;
                }
                _a.Matter.Spawn(x + (rnd.Next() - .5) * 6, y + (rnd.Next() - .5) * 6, Mat.Gravel, vx, vy, harmless ? Entity.None : e, true,
                    harmless ? null : Shard, Element.Earth, heat);
            }
            Retier(ref a);
            _a.Fx.Spark(x, y, Math.Min(12, 4 + (n >> 1)), 0xf0d3a8);
            return n;
        }
    }
}
