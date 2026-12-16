using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Elements;
using Battle.Fx;
using Battle.Matter;
using Battle.Model;

namespace Battle.View
{
    public struct Spark
    {
        public double X, Y, Vx, Vy, Life;
        public int Rgb;
    }

    public struct Ring
    {
        public double X, Y, R, RMax, Life;
        public int Rgb;
    }

    public struct Streak { public double X0, Y0, X1, Y1, Life, MaxLife; }

    public struct PunchMark
    {
        public double X, Y, Left;
        public int Dir, Rgb;
    }

    /// <summary>Con số sát thương bay lên.</summary>
    public struct Popup
    {
        public double X, Y, Age;
        public int Value, Rgb;
    }

    /// <summary>
    /// Trạng thái của phần HIỂN THỊ: tia lửa, vòng, vệt, số sát thương, rung, khựng hình. Sống bằng sự kiện mô phỏng phát ra và
    /// dòng ngẫu nhiên riêng; xoá sạch hay tua nhanh đều không đụng tới trận đấu.
    /// </summary>
    public sealed class FxState
    {
        const int MaxSparks = 500;
        const double RingSeconds = .22, PopupSeconds = .9, PunchSeconds = .14;

        sealed class Tally
        {
            public double Sum, Wait;
            public int Element;
        }

        public readonly List<Spark> Sparks = new List<Spark>();
        public readonly List<Ring> Rings = new List<Ring>();
        public readonly List<Streak> Streaks = new List<Streak>();
        public readonly List<PunchMark> Punches = new List<PunchMark>();
        public readonly List<Popup> Popups = new List<Popup>();
        public double Shake, SlowMotion;
        public int HitStop;

        readonly World _w;
        readonly GameModel _model;
        readonly Random _rnd = new Random(20250608);
        readonly Dictionary<Entity, Tally> _damage = new Dictionary<Entity, Tally>();
        readonly List<Entity> _gone = new List<Entity>();
        readonly ComponentPool<Body> _bodies;

        public FxState(World w, GameModel model)
        {
            _w = w;
            _model = model;
            _bodies = w.Pool<Body>();
        }

        public double Next() => _rnd.NextDouble();
        public static double RingShare(in Ring r) => r.Life / RingSeconds;
        public static double PunchShare(in PunchMark p) => p.Left / PunchSeconds;
        public static double PopupLeft(in Popup p) => PopupSeconds - p.Age;

        public void Clear()
        {
            Sparks.Clear();
            Rings.Clear();
            Streaks.Clear();
            Punches.Clear();
            Popups.Clear();
            _damage.Clear();
            Shake = SlowMotion = 0;
            HitStop = 0;
        }

        /// <summary>Sau mỗi khung mô phỏng: nhận sự kiện mới rồi cho hiệu ứng cũ trôi đi một bước.</summary>
        public void Step(double dt)
        {
            Read();
            Age(dt);
        }

        /// <summary>Khung bị khựng: thế giới đứng yên, tia lửa trôi chậm.</summary>
        public void Freeze(double dt)
        {
            HitStop--;
            Shake = Math.Max(0, Shake - 20 * dt);
            for (int k = 0; k < Sparks.Count; k++)
            {
                Spark s = Sparks[k];
                s.Life -= dt * .5;
                s.X += s.Vx * dt * .3;
                s.Y += s.Vy * dt * .3;
                Sparks[k] = s;
            }
        }

        void Read()
        {
            foreach (SparkFx e in _w.Events<SparkFx>())
            {
                if (e.Chance < 1 && Next() >= e.Chance) continue;
                for (int k = 0; k < e.Count && Sparks.Count < MaxSparks; k++)
                    Sparks.Add(new Spark
                    {
                        X = e.X + e.RangeX * Next(),
                        Y = e.Y + e.RangeY * Next(),
                        Vx = (Next() - .5) * 120 * e.Spread,
                        Vy = (Next() - .8) * 100 * e.Spread + e.Lift,
                        Life = .3 + Next() * .2,
                        Rgb = e.Rgb2 >= 0 && Next() < .5 ? e.Rgb2 : e.Rgb
                    });
            }
            foreach (ShakeFx e in _w.Events<ShakeFx>()) Shake = Math.Max(Shake, e.Amount);
            foreach (HitStopFx e in _w.Events<HitStopFx>()) HitStop = Math.Max(HitStop, e.Frames);
            foreach (SlowMotionFx e in _w.Events<SlowMotionFx>()) SlowMotion = Math.Max(SlowMotion, e.Seconds);
            foreach (RingFx e in _w.Events<RingFx>())
                Rings.Add(new Ring { X = e.X, Y = e.Y, R = 4, RMax = e.Radius, Life = RingSeconds, Rgb = e.Rgb });
            foreach (StreakFx e in _w.Events<StreakFx>())
            {
                double jx = (Next() - .5) * 2 * e.Jitter;
                double jy = (Next() - .5) * 2 * e.Jitter;
                Streaks.Add(new Streak { X0 = e.X0 + jx, Y0 = e.Y0 + jy, X1 = e.X1 + jx, Y1 = e.Y1 + jy, Life = e.Life, MaxLife = e.Life });
            }
            foreach (InflowFx e in _w.Events<InflowFx>())
            {
                double a = e.Angle + (Next() - .5) * e.Arc;
                double r = e.Near + Next() * (e.Far - e.Near);
                double cx = Math.Cos(a);
                double cy = Math.Sin(a);
                double x0 = e.X + cx * r, y0 = e.Y + cy * r;
                Streaks.Add(new Streak
                {
                    X0 = x0,
                    Y0 = y0,
                    X1 = x0 - cx * e.Length,
                    Y1 = y0 - cy * e.Length,
                    Life = e.Life,
                    MaxLife = e.Life
                });
            }
            foreach (PunchFx e in _w.Events<PunchFx>())
                Punches.Add(new PunchMark { X = e.X, Y = e.Y, Dir = e.Dir, Rgb = e.Rgb, Left = PunchSeconds });
            foreach (DamageFx e in _w.Events<DamageFx>())
            {
                if (!_damage.TryGetValue(e.Target, out Tally t)) _damage.Add(e.Target, t = new Tally());
                t.Sum += e.Amount;
                t.Element = e.Element;
                if (e.Flush) Flush(e.Target, t);
            }
        }

        /// <summary>Sát thương rỉ rả (cháy, ngâm) cộng dồn rồi mới hiện thành một con số, kẻo màn hình đầy số 0.</summary>
        void Flush(Entity e, Tally t)
        {
            if (t.Sum < .5 || !_bodies.Has(e)) return;
            ref Body b = ref _bodies.Get(e);
            Popups.Add(new Popup { X = b.Cx, Y = b.Y - 3, Value = (int)Math.Floor(t.Sum + .5), Rgb = _model.Elements[t.Element].Color });
            t.Sum = 0;
            t.Wait = 0;
        }

        void Age(double dt)
        {
            _gone.Clear();
            foreach (KeyValuePair<Entity, Tally> kv in _damage)
            {
                if (!_w.IsAlive(kv.Key))
                {
                    _gone.Add(kv.Key);
                    continue;
                }
                kv.Value.Wait += dt;
                if (kv.Value.Sum >= 1 && kv.Value.Wait > .35) Flush(kv.Key, kv.Value);
            }
            foreach (Entity e in _gone) _damage.Remove(e);
            Shake = Math.Max(0, Shake - 40 * dt);
            SlowMotion = Math.Max(0, SlowMotion - dt);
            for (int k = Sparks.Count - 1; k >= 0; k--)
            {
                Spark s = Sparks[k];
                s.Life -= dt;
                if (s.Life <= 0)
                {
                    Drop(Sparks, k);
                    continue;
                }
                s.Vy += 400 * dt;
                s.X += s.Vx * dt;
                s.Y += s.Vy * dt;
                Sparks[k] = s;
            }
            for (int k = Rings.Count - 1; k >= 0; k--)
            {
                Ring r = Rings[k];
                r.Life -= dt;
                if (r.Life <= 0)
                {
                    Drop(Rings, k);
                    continue;
                }
                r.R = r.RMax * (1 - r.Life / RingSeconds);
                Rings[k] = r;
            }
            for (int k = Streaks.Count - 1; k >= 0; k--)
            {
                Streak s = Streaks[k];
                s.Life -= dt;
                if (s.Life <= 0) Drop(Streaks, k); else Streaks[k] = s;
            }
            for (int k = Punches.Count - 1; k >= 0; k--)
            {
                PunchMark p = Punches[k];
                p.Left -= dt;
                if (p.Left <= 0) Drop(Punches, k); else Punches[k] = p;
            }
            for (int k = Popups.Count - 1; k >= 0; k--)
            {
                Popup p = Popups[k];
                p.Age += dt;
                p.Y -= 22 * dt;
                if (p.Age >= PopupSeconds) Popups.RemoveAt(k); else Popups[k] = p;
            }
        }

        static void Drop<T>(List<T> l, int k)
        {
            l[k] = l[l.Count - 1];
            l.RemoveAt(l.Count - 1);
        }
    }
}
