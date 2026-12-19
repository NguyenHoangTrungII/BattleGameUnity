using System.Collections.Generic;

namespace Battle.Model
{
    /// <summary>
    /// Một số trong túi hiệu ứng. Trong JSON viết số thường, hoặc <c>{ "charge": [a, b] }</c> để đi từ a đến b khi lực tích đi từ
    /// 0 đến 1.
    /// </summary>
    public readonly struct Scaled
    {
        public readonly double From, To;

        public Scaled(double a, double b)
        {
            From = a;
            To = b;
        }

        public double At(double charge) => From + (To - From) * charge;
        public bool Constant => From == To;

        internal static Scaled Read(Json j, string key, double fallback)
        {
            Json v = j.Find(key);
            if (v == null) return new Scaled(fallback, fallback);
            return Read(v);
        }

        internal static Scaled Read(Json v)
        {
            if (!v.IsObject)
            {
                double n = v.AsNumber();
                return new Scaled(n, n);
            }
            double[] c = v.Numbers("charge");
            if (c == null || c.Length != 2) throw v.Error("cần một số hoặc { \"charge\": [a, b] }");
            v.Done();
            return new Scaled(c[0], c[1]);
        }
    }

    public sealed class CoolSpec { public Scaled R, Amount; }
    public sealed class HeatSpec { public Scaled R, Amount; }

    public sealed class CarveSpec
    {
        public Scaled R, Power, Speed;
        public double Eject;
    }

    public sealed class ForceSpec
    {
        public Scaled R, Push, Lift;
        public bool Forward, Inward;
    }

    public sealed class SpawnSpec
    {
        public byte Material;
        public Scaled Count, R;
        public LifeRange Life; /// <summary>true = phun tới trước thành hạt bay, false = đặt tại chỗ.</summary>
        public bool Spray;
        public double Speed;
    }

    public sealed class HitSpec
    {
        public Scaled R, Damage, Push, Lift;
        public double Stun;
        public bool Radial;
        internal List<(Status id, Scaled seconds)> Doses = new List<(Status, Scaled)>();
        StatusDose[] _fixed;

        public StatusDose[] StatusesAt(double charge)
        {
            if (_fixed != null) return _fixed;
            var a = new StatusDose[Doses.Count];
            bool constant = true;
            for (int k = 0; k < a.Length; k++)
            {
                a[k] = new StatusDose(Doses[k].id, Doses[k].seconds.At(charge));
                constant &= Doses[k].seconds.Constant;
            }
            if (constant) _fixed = a;
            return a;
        }
    }

    /// <summary>Túi hiệu ứng: mọi phần đều tuỳ chọn. Viết trong kits.json, chạy bằng Effects.Run.</summary>
    public sealed class EffectBag
    {
        public CoolSpec Cool;
        public HeatSpec Heat;
        public CarveSpec Carve;
        public ForceSpec Force;
        public SpawnSpec Spawn;
        public HitSpec Hit;
    }
}
