using Battle.Ecs;

namespace Battle.Fx
{
    // Sự kiện HIỂN THỊ. Mô phỏng chỉ ghi, không bao giờ đọc lại; phần vẽ tự rút số ngẫu nhiên bằng dòng riêng.
    // Nhờ vậy tắt hết hiệu ứng (server) hay vẽ thật nhiều thì trận đấu vẫn y hệt.

    /// <summary>Chùm tia lửa/bụi. Vị trí = (X, Y) + ngẫu nhiên trong (RangeX, RangeY); xuất hiện với xác suất Chance.</summary>
    public struct SparkFx
    {
        public double X, Y, RangeX, RangeY, Lift, Spread, Chance;
        public int Count, Rgb, Rgb2;
    }

    public struct ShakeFx { public double Amount; }

    /// <summary>Khựng hình vài khung khi trúng đòn nặng. Vòng lặp của client áp dụng, mô phỏng không biết.</summary>
    public struct HitStopFx { public int Frames; }
    public struct SlowMotionFx { public double Seconds; }

    public struct RingFx
    {
        public double X, Y, Radius;
        public int Rgb;
    }

    /// <summary>Vệt gió. Jitter = xê dịch ngẫu nhiên cả vệt trong ±Jitter px khi vẽ.</summary>
    public struct StreakFx { public double X0, Y0, X1, Y1, Life, Jitter; }

    /// <summary>Vệt gió bị hút về (X, Y): hiện ở một chỗ ngẫu nhiên trong hình quạt quanh hướng Angle, cách tâm từ Near tới Far.</summary>
    public struct InflowFx { public double X, Y, Angle, Arc, Near, Far, Length, Life; }

    /// <summary>Một phần sát thương vừa trừ máu. Flush = hiện số ngay (đòn), không thì phần vẽ cộng dồn rồi mới hiện.</summary>
    public struct DamageFx
    {
        public Entity Target;
        public double Amount;
        public int Element;
        public bool Flush;
    }

    public sealed class FxEmitter
    {
        readonly EventQueue<SparkFx> _sparks;
        readonly EventQueue<ShakeFx> _shakes;
        readonly EventQueue<HitStopFx> _stops;
        readonly EventQueue<SlowMotionFx> _slow;
        readonly EventQueue<RingFx> _rings;
        readonly EventQueue<StreakFx> _streaks;
        readonly EventQueue<InflowFx> _inflows;
        readonly EventQueue<DamageFx> _damage;
        bool _on = true;

        public FxEmitter(World w)
        {
            _sparks = w.Events<SparkFx>();
            _shakes = w.Events<ShakeFx>();
            _stops = w.Events<HitStopFx>();
            _slow = w.Events<SlowMotionFx>();
            _rings = w.Events<RingFx>();
            _streaks = w.Events<StreakFx>();
            _inflows = w.Events<InflowFx>();
            _damage = w.Events<DamageFx>();
        }

        /// <summary>Tắt khi không có ai xem (server, chạy kiểm thử).</summary>
        public bool Enabled
        {
            get => _on;
            set
            {
                _on = value;
                _sparks.Enabled = _shakes.Enabled = _stops.Enabled = _slow.Enabled = _rings.Enabled = _streaks.Enabled = _inflows.Enabled =
                    _damage.Enabled = value;
            }
        }

        public void Spark(double x, double y, int count, int rgb, double lift = 0, double spread = 1, double chance = 1)
        {
            if (_on)
                _sparks.Emit(new SparkFx
                {
                    X = x,
                    Y = y,
                    Count = count,
                    Rgb = rgb,
                    Rgb2 = -1,
                    Lift = lift,
                    Spread = spread,
                    Chance = chance
                });
        }

        public void SparkIn(double x, double y, double rangeX, double rangeY, int count, int rgb, double lift = 0, double spread = 1,
            double chance = 1, int rgb2 = -1)
        {
            if (_on)
                _sparks.Emit(new SparkFx
                {
                    X = x,
                    Y = y,
                    RangeX = rangeX,
                    RangeY = rangeY,
                    Count = count,
                    Rgb = rgb,
                    Rgb2 = rgb2,
                    Lift = lift,
                    Spread = spread,
                    Chance = chance
                });
        }

        public void Shake(double amount)
        {
            if (_on) _shakes.Emit(new ShakeFx { Amount = amount });
        }

        public void HitStop(int frames)
        {
            if (_on) _stops.Emit(new HitStopFx { Frames = frames });
        }

        public void SlowMotion(double seconds)
        {
            if (_on) _slow.Emit(new SlowMotionFx { Seconds = seconds });
        }

        public void Ring(double x, double y, double radius, int rgb)
        {
            if (_on) _rings.Emit(new RingFx { X = x, Y = y, Radius = radius, Rgb = rgb });
        }

        public void Streak(double x0, double y0, double x1, double y1, double life = .2, double jitter = 0)
        {
            if (_on) _streaks.Emit(new StreakFx { X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Life = life, Jitter = jitter });
        }

        public void Inflow(double x, double y, double angle, double arc, double near, double far, double length, double life)
        {
            if (_on)
                _inflows.Emit(new InflowFx
                {
                    X = x,
                    Y = y,
                    Angle = angle,
                    Arc = arc,
                    Near = near,
                    Far = far,
                    Length = length,
                    Life = life
                });
        }

        public void Damage(Entity target, double amount, int element, bool flush)
        {
            if (_on) _damage.Emit(new DamageFx { Target = target, Amount = amount, Element = element, Flush = flush });
        }
    }
}
