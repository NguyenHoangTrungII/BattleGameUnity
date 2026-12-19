using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Actors
{
    /// <summary>Ai gây ra hiệu ứng, thuộc hệ nào, đang quay mặt về đâu, và đã tích lực bao nhiêu (0..1+).</summary>
    public readonly struct Cause
    {
        public readonly Entity Owner;
        public readonly Element Element;
        public readonly int Dir;
        public readonly double Charge;
        public readonly bool Silent;

        public Cause(Entity owner, Element element, int dir = 1, double charge = 0, bool silent = false)
        {
            Owner = owner;
            Element = element;
            Dir = dir;
            Charge = charge;
            Silent = silent;
        }
    }

    /// <summary>
    /// THƯ VIỆN HIỆU ỨNG dùng chung cho mọi chiêu: làm nguội, nung, đục, ghi gió, sinh vật chất, đánh người. Chiêu chỉ phát
    /// hiệu ứng; thế giới phản ứng ra sao là do bảng vật chất. Gọi lẻ từng hàm, hoặc chạy cả túi <see cref="EffectBag"/> từ JSON.
    /// </summary>
    public sealed class Effects
    {
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly CellGrid _g;
        readonly SimRandom _rnd;
        // đánh người có thể kéo theo hiệu ứng khác, nên mỗi lượt dùng danh sách riêng
        readonly Stack<List<Entity>> _lists = new Stack<List<Entity>>();
        public List<Entity> Rent() => _lists.Count > 0 ? _lists.Pop() : new List<Entity>();

        public void Return(List<Entity> l)
        {
            l.Clear();
            _lists.Push(l);
        }

        /// <summary>Những người vừa trúng đòn của lần Hit/Run gần nhất.</summary>
        public readonly List<Entity> Landed = new List<Entity>();

        internal Effects(ActorWorld a)
        {
            _a = a;
            _m = a.Matter;
            _g = _m.Cells;
            _rnd = _m.Random;
        }

        // ---------------------------------------------------------------- nhiệt
        /// <summary>Rút nhiệt, dập lửa thành hơi, gỡ trạng thái Cháy.</summary>
        public void Cool(double x, double y, double r, double amount)
        {
            var disc = new Disc(x, y, r);
            Disc.Cursor it = disc.Cells();
            while (it.Next())
            {
                int i = it.I;
                byte m = _g.Mat[i];
                if (m == Mat.Fire)
                {
                    if (_rnd.Next() < .3) _g.Set(i, Mat.Steam, _rnd.Range(40, 70)); else _g.Set(i, 0);
                    continue;
                }
                int h = _g.Heat[i];
                if (h != 0 && m != Mat.Lava) _g.SetHeat(i, (int)DMath.Max(0, h - amount * (.5 + .5 * it.F)));
            }
            List<Entity> wet = Rent();
            TargetsIn(disc, Entity.None, false, wet);
            for (int k = 0; k < wet.Count; k++)
            {
                ref StatusSet s = ref _a.Statuses.Get(wet[k]);
                if (s.Has(Status.Burning))
                {
                    s.Remove(Status.Burning);
                    _a.SteamPuff(wet[k], 4);
                }
            }
            Return(wet);
        }

        /// <summary>Dồn nhiệt vào vật chất. stack = cộng thêm vào nhiệt đang có, không thì chỉ nâng lên mức mới.</summary>
        public void Heat(double x, double y, double r, double amount, bool stack = false)
        {
            Disc.Cursor it = new Disc(x, y, r).Cells();
            while (it.Next())
            {
                int i = it.I;
                byte m = _g.Mat[i];
                if (m == 0 || m == Mat.Bed || _g.Dyn[i] != 0) continue;
                double a = amount * it.F;
                int h = _g.Heat[i];
                double nh = stack ? DMath.Min(255, h + a) : DMath.Max(h, a);
                if (nh > h)
                {
                    _g.SetHeat(i, (int)nh);
                    _g.Repaint[TileOf(i)] = 1;
                }
            }
        }

        // ---------------------------------------------------------------- lực
        public enum Flow { Outward, Inward, Forward }

        /// <summary>Ghi gió vào trường lực trong vùng tròn: toả ra, hút vào, hoặc thổi tới trước; lift = thêm phần nâng lên.</summary>
        public void Force(double x, double y, double r, double push, double lift, Flow flow, int dir = 1)
        {
            var disc = new Disc(x, y, r);
            for (int gy = Math.Max(0, DMath.Floor((y - r) / FS)); gy <= Math.Min(FH - 1, DMath.Floor((y + r) / FS)); gy++)
                for (int gx = Math.Max(1, DMath.Floor((x - r) / FS)); gx <= Math.Min(FW - 2, DMath.Floor((x + r) / FS)); gx++)
                {
                    int px = gx * FS + 2, py = gy * FS + 2;
                    if (!disc.Contains(px, py)) continue;
                    double vx, vy;
                    if (flow == Flow.Forward)
                    {
                        vx = dir * push;
                        vy = -lift;
                    }
                    else
                    {
                        double dx = px - x;
                        double dy = py - y;
                        double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                        int g = flow == Flow.Inward ? -1 : 1;
                        vx = g * dx / d * push;
                        vy = g * dy / d * push - lift;
                    }
                    _m.Force.Write(px, py, vx, vy);
                }
        }

        /// <summary>Áp lực tức thì: thổi vật chất rời và chất lỏng trong vùng bay tới trước, tối đa <paramref name="most"/> ô.</summary>
        public void Kick(double x, double y, double r, double push, double lift, int most, int dir)
        {
            int n = 0;
            Disc.Cursor it = new Disc(x, y, r).Cells();
            while (n < most && it.Next())
            {
                int i = it.I;
                byte m = _g.Mat[i];
                var kind = (MaterialKind)_m.Table.Kind[m];
                if ((kind != MaterialKind.Powder && kind != MaterialKind.Liquid) || _g.Dyn[i] != 0) continue;
                int h = _g.Heat[i];
                _g.Set(i, 0);
                n++;
                double vx = dir * push * (.6 + _rnd.Next() * .6);
                _m.Spawn(it.X + .5, it.Y - .5, m, vx, -lift * (.5 + _rnd.Next()), heat: h);
            }
        }

        // ---------------------------------------------------------------- sinh vật chất
        /// <summary>Đặt vật chất mới ngay trong vùng (lửa, khói, hơi…): chỉ vào ô trống.</summary>
        public void Place(double x, double y, byte mat, int count, double r, LifeRange life)
        {
            for (int n = 0; n < count; n++)
            {
                double a = _rnd.Next() * Math.PI * 2;
                double rr = Math.Sqrt(_rnd.Next()) * r;
                int ix = DMath.Floor(x + DMath.Cos(a) * rr);
                int iy = DMath.Floor(y + DMath.Sin(a) * rr);
                if (ix < 4 || ix >= GW - 4 || iy < 1 || iy >= GH - 1) continue;
                int i = iy * GW + ix;
                if (!_g.CanRise(i)) continue;
                _g.Set(i, mat, _m.RollLife(life.Set ? life : new LifeRange(50, 90)));
                int src = _m.Table.HeatSource[mat];
                if (src != 0) _g.Heat[i] = (byte)src;
            }
        }

        /// <summary>Phun vật chất mới tới trước thành hạt bay.</summary>
        public void Spray(double x, double y, byte mat, int count, double r, double speed, int dir)
        {
            for (int n = 0; n < count; n++)
            {
                double a = _rnd.Next() * Math.PI * 2;
                double rr = Math.Sqrt(_rnd.Next()) * r;
                double px = x + DMath.Cos(a) * rr;
                double py = y + DMath.Sin(a) * rr;
                int ix = DMath.Floor(px), iy = DMath.Floor(py);
                if (!Inside(ix, iy) || _g.BlocksGrain(iy * GW + ix))
                {
                    px = x;
                    py = y;
                }
                double sp = speed * (.4 + _rnd.Next() * .6);
                _m.Spawn(px, py, mat, dir * sp, -40 * _rnd.Next());
            }
        }

        // ---------------------------------------------------------------- đánh người
        /// <summary>Đòn vùng tròn. radial = hất ra xa tâm, không thì hất theo hướng mặt. Yếu dần tới 60 % ở rìa.</summary>
        public void Hit(double x, double y, double r, double damage, double push, double lift, in Cause by, double stun = .3,
            bool radial = true, StatusDose[] statuses = null)
        {
            Landed.Clear();
            List<Entity> targets = Rent();
            TargetsIn(new Disc(x, y, r), by.Owner, true, targets);
            for (int n = 0; n < targets.Count; n++)
            {
                Entity v = targets[n];
                ref Body b = ref _a.Bodies.Get(v);
                double k = .6 + .4 * DMath.Clamp(1 - DMath.Hypot(b.Cx - x, b.Cy - y) / r, 0, 1);
                int away = DMath.Sign(b.Cx - x);
                int dir = radial ? (away != 0 ? away : by.Dir != 0 ? by.Dir : 1) : (by.Dir != 0 ? by.Dir : away != 0 ? away : 1);
                if (!_a.Hit(v, new Blow(damage * k, by.Element, dir * push * k, -lift * k, stun))) continue;
                if (statuses != null) _a.Apply(v, statuses);
                Landed.Add(v);
            }
            Return(targets);
        }

        // ---------------------------------------------------------------- tìm người trong vùng
        public static double Distance(in Body b, double x, double y)
        {
            double cx = DMath.Clamp(x, b.X, b.X + b.W);
            double cy = DMath.Clamp(y, b.Y, b.Y + b.H);
            return DMath.Hypot(x - cx, y - cy);
        }

        /// <summary>Đất đá giữa hai điểm chặn sóng nổ.</summary>
        bool Sees(double x0, double y0, double x1, double y1)
        {
            int n = DMath.Ceil(DMath.Hypot(x1 - x0, y1 - y0));
            for (int k = 2; k < n - 3; k++)
            {
                MaterialKind kind = _g.KindAt(DMath.Floor(x0 + (x1 - x0) * k / n), DMath.Floor(y0 + (y1 - y0) * k / n));
                if (kind == MaterialKind.Bedrock || kind == MaterialKind.Solid) return false;
            }
            return true;
        }

        /// <summary>
        /// Địch của <paramref name="enemyOf"/> (None = mọi người còn sống) chạm vào vùng; lineOfSight = không tính người nấp sau
        /// tường.
        /// </summary>
        public void TargetsIn(in Disc d, Entity enemyOf, bool lineOfSight, List<Entity> into)
        {
            into.Clear();
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity e = _a.Characters[n];
                if (enemyOf.IsNone ? !_a.IsAlive(e) : !_a.IsEnemy(enemyOf, e)) continue;
                ref Body b = ref _a.Bodies.Get(e);
                if (Distance(b, d.X, d.Y) > d.R) continue;
                if (lineOfSight && !Sees(d.X, d.Y, b.Cx, b.Cy)) continue;
                into.Add(e);
            }
        }

        // ---------------------------------------------------------------- túi hiệu ứng từ dữ liệu
        /// <summary>
        /// Chạy cả túi theo thứ tự cố định: nguội → nung → đục → gió → sinh → đánh. Số nào có dạng {charge:[a,b]} thì co theo lực
        /// tích.
        /// </summary>
        public void Run(EffectBag bag, double x, double y, in Cause by)
        {
            double c = by.Charge;
            Landed.Clear();
            if (bag.Cool != null) Cool(x, y, bag.Cool.R.At(c), bag.Cool.Amount.At(c));
            if (bag.Heat != null) Heat(x, y, bag.Heat.R.At(c), bag.Heat.Amount.At(c));
            if (bag.Carve != null)
                _m.Carve(DMath.Round(x), DMath.Round(y), bag.Carve.R.At(c), bag.Carve.Power.At(c), bag.Carve.Eject,
                    bag.Carve.Speed.At(c));
            if (bag.Force != null)
                Force(x, y, bag.Force.R.At(c), bag.Force.Push.At(c), bag.Force.Lift.At(c),
                    bag.Force.Forward ? Flow.Forward : bag.Force.Inward ? Flow.Inward : Flow.Outward, by.Dir);
            if (bag.Spawn != null)
            {
                if (bag.Spawn.Spray)
                    Spray(x, y, bag.Spawn.Material, DMath.Ceil(bag.Spawn.Count.At(c)), bag.Spawn.R.At(c), bag.Spawn.Speed, by.Dir);
                else Place(x, y, bag.Spawn.Material, DMath.Ceil(bag.Spawn.Count.At(c)), bag.Spawn.R.At(c), bag.Spawn.Life);
            }
            if (bag.Hit != null)
            {
                StatusDose[] doses = bag.Hit.StatusesAt(c);
                Hit(x, y, bag.Hit.R.At(c), bag.Hit.Damage.At(c), bag.Hit.Push.At(c), bag.Hit.Lift.At(c), by, bag.Hit.Stun, bag.Hit.Radial,
                    doses);
            }
            if (!by.Silent && (bag.Heat != null || bag.Spawn != null || bag.Carve != null)) Flash(x, y, by.Element);
        }

        /// <summary>Chùm sáng báo hiệu ứng vừa nổ, theo màu của hệ.</summary>
        public void Flash(double x, double y, Element el) => _m.Fx.Spark(x, y, 10, _a.Model.ElementOf(el).Glow);
    }
}
