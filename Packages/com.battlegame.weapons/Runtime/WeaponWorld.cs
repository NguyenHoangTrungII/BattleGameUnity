using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.State;

namespace Battle.Weapons
{
    /// <summary>Số đếm để kiểm thử và hiện lên HUD; không ảnh hưởng mô phỏng, không nằm trong bản chụp.</summary>
    public sealed class WeaponStats { public int Forged, Strikes, Hits, Lodges, Clashes, TerrainCut; }

    /// <summary>
    /// ENGINE VŨ KHÍ, cửa vào duy nhất: rèn, ném, cầm vung, và mỗi khung cho mọi vũ khí rời tay bước. Ngoài <see cref="IWeaponHost"/> ra
    /// không cần gì khác, nên chạy được một mình trong bộ kiểm thử.
    /// <para>Vật chất được bảo toàn: rèn từ thế giới thì lấy ô thật; mẻ, gãy, vỡ thì trả ô về; phần lẻ chưa đủ một ô nằm trong vụn của
    /// vũ khí hoặc trong <see cref="Dust"/>.</para>
    /// </summary>
    public sealed class WeaponWorld
    {
        public readonly WeaponCatalog Catalog;
        public readonly IWeaponHost Host;
        public readonly List<Weapon> All = new List<Weapon>();
        public readonly WeaponStats Stats = new WeaponStats();
        /// <summary>Phần lẻ của những vũ khí đã vỡ hết, đếm bằng ô vi, theo mã chất.</summary>
        public readonly int[] Dust;
        /// <summary>Số khung engine này đã bước.</summary>
        public int Frame;

        internal readonly ShapeOps Shapes;
        internal readonly ForgeOps Forging;
        internal readonly WearOps Wear;
        internal readonly StrikeOps Strikes;
        internal readonly HoldOps Holds;
        internal readonly FlightOps Flight;
        readonly List<Weapon> _stepping = new List<Weapon>();
        int _nextId = 1;

        public WeaponWorld(WeaponCatalog catalog, IWeaponHost host)
        {
            Catalog = catalog;
            Host = host;
            Dust = new int[catalog.Model.Materials.Count];
            Shapes = new ShapeOps(this);
            Forging = new ForgeOps(this);
            Wear = new WearOps(this);
            Strikes = new StrikeOps(this);
            Holds = new HoldOps(this);
            Flight = new FlightOps(this);
        }

        internal WeaponRules Rules => Catalog.Rules;
        internal int TakeId() => _nextId++;

        public void Clear()
        {
            All.Clear();
            Array.Clear(Dust, 0, Dust.Length);
            Frame = 0;
            _nextId = 1;
        }

        internal void Remove(Weapon w)
        {
            All.Remove(w);
            w.Dead = true;
        }

        // ---------------------------------------------------------------- rèn
        /// <summary>Rèn ra một vũ khí từ không khí, đặt chỗ cầm ở (x, y). Chất sai vai thì báo lỗi.</summary>
        public Weapon Forge(Blueprint plan, byte[] slots, double x, double y, double ang = 0)
        {
            string wrong = WeaponCatalog.Explain(plan, Catalog.Check(plan, slots));
            if (wrong != "") throw new ArgumentException("Không rèn được " + plan.Name + ". " + wrong);
            return Place(Forging.Build(TakeId(), plan, slots), x, y, ang);
        }

        public Weapon Forge(WeaponRecipe recipe, double x, double y, double ang = 0) => Forge(recipe.Plan, recipe.Slots, x, y, ang);

        /// <summary>Rèn từ ô thật quanh (x, y). Không đủ chất thì trả về null, nói rõ vì sao, và không lấy gì.</summary>
        public Weapon ForgeFromWorld(Blueprint plan, byte[] slots, double x, double y, int radius, out string why)
        {
            why = WeaponCatalog.Explain(plan, Catalog.Check(plan, slots));
            if (why != "") return null;
            List<ForgeNeed> needs = Forging.Needs(plan, slots);
            if (!Forging.Gather(needs, x, y, radius, out why)) return null;
            Weapon w = Place(Forging.Build(TakeId(), plan, slots), x, y - 6, 0);
            foreach (ForgeNeed n in needs)
                if (n.Cells * Rules.PerCell > n.Micro) w.Scrap[n.Mat] = n.Cells * Rules.PerCell - n.Micro;
            return w;
        }

        /// <summary>Xem trước: nặng bao nhiêu, sắc tới đâu. Không vào trận.</summary>
        public Weapon Preview(Blueprint plan, byte[] slots) => Forging.Build(0, plan, slots);

        public List<ForgeNeed> Needs(Blueprint plan, byte[] slots) => Forging.Needs(plan, slots);

        Weapon Place(Weapon w, double x, double y, double ang)
        {
            w.X = x;
            w.Y = y;
            w.Ang = ang;
            w.Prev = w.Pose;
            All.Add(w);
            Stats.Forged++;
            return w;
        }

        // ---------------------------------------------------------------- mỗi khung
        /// <summary>Mọi vũ khí rời tay: bay, rơi, trúng người, cắm, nằm yên. Vũ khí trên tay thì tay lo.</summary>
        public void Step(double dt)
        {
            Frame++;
            _stepping.Clear();
            _stepping.AddRange(All);
            foreach (Weapon w in _stepping)
            {
                if (w.Dead)
                {
                    Wear.Destroy(w);                                    // mảnh chỉ còn một ô vi: chất của nó về sổ bụi
                    continue;
                }
                w.TickCools(dt);
                if (w.Holder.IsNone) Flight.Step(w, dt);
            }
        }

        // ---------------------------------------------------------------- trên tay
        /// <summary>Có người bắt đầu cầm. Chưa có đường quét nên khung này chưa đánh trúng ai.</summary>
        public void Take(Weapon w)
        {
            w.Vx = w.Vy = w.Vang = 0;
            w.Thrower = Entity.None;
            w.ThrowIgnore = 0;
            Restart(w);
        }

        /// <summary>Bàn tay vừa đặt lên: vũ khí thuộc về người này và lật theo phía người đó quay mặt.</summary>
        public void Touch(Weapon w, Entity by, int face)
        {
            w.Holder = by;
            w.Flip = face < 0 ? -1 : 1;
            w.State = WeaponState.Held;
            w.RestCount = 0;
            w.Flying = false;
        }

        /// <summary>Vừa bị đặt sang chỗ khác không phải do vung: bỏ đường quét cũ.</summary>
        public void Restart(Weapon w)
        {
            w.Prev = w.Pose;
            w.HeldFrame = -9;
        }

        /// <summary>Tay đã đặt vũ khí vào chỗ mới: chạm địa hình thì cắm, chặt, mòn hay bị chặn lại.</summary>
        public void HeldPin(Weapon w, in Wielder by, double dt) => Holds.Pin(w, by, dt);

        /// <summary>Sau đó, khi đã biết vận tốc: đỡ vũ khí khác và đánh trúng người.</summary>
        public void HeldStep(Weapon w, in Wielder by, double dt) => Strikes.Hold(w, by, dt);

        /// <summary>Buông ra với vận tốc đang có. Thrown = ném hẳn, không phải đánh rơi.</summary>
        public void Release(Weapon w, Entity by, bool thrown)
        {
            Flight.Release(w, by, thrown);
            if (w.Lodged != null) w.State = WeaponState.Lodged;
        }

        /// <summary>Ném thẳng, không qua bàn tay.</summary>
        public void Throw(Weapon w, double vx, double vy, double vang, Entity by = default)
        {
            w.Vx = vx;
            w.Vy = vy;
            w.Vang = vang;
            Flight.Release(w, by, true);
        }

        /// <summary>
        /// Kéo vũ khí đang cắm bằng lực (fx, fy): chỉ phần kéo ngược dọc thân là có ích; kéo mãi thì lỏng dần. True = vừa rút ra được.
        /// </summary>
        public bool Pull(Weapon w, double fx, double fy, double dt)
        {
            Lodging l = w.Lodged;
            if (l == null) return false;
            double ux = Numerics.DMath.Cos(w.Ang);
            double uy = Numerics.DMath.Sin(w.Ang);
            double back = Numerics.DMath.Max(0, -(fx * ux + fy * uy));
            double holds = l.Resist * (1 - Numerics.DMath.Clamp(l.Loosen, 0, .45));
            if (back > l.Resist * .45) l.Loosen = Numerics.DMath.Min(.45, l.Loosen + .18 * dt);
            if (!(back > holds)) return false;
            double step = (back - holds) / Numerics.DMath.Max(12, 18 * Catalog.Model.Materials.Defs[l.Mat].Hard) * dt;
            l.Depth -= step;
            w.X -= ux * step;
            w.Y -= uy * step;
            if (l.Depth > .35) return false;
            HoldOps.Unlodge(w, -ux * 20, -uy * 20);
            Restart(w);
            Host.Note("RÚT " + w.Name.ToUpperInvariant() + " RA!", w.X, w.Y - 3, 0x9ff0e4);
            return true;
        }

        // ---------------------------------------------------------------- hỏng
        /// <summary>Mòn quanh (x, y) vì chạm mạnh vào thứ cứng chừng này. Trả về số ô vi mẻ ra.</summary>
        public int Grind(Weapon w, double x, double y, double force, double targetHard) => Wear.Wear(w, x, y, force, targetHard);

        /// <summary>Bẻ ngang ở (x, y); quá sức chịu thì gãy, các mảnh mới cho vào <paramref name="pieces"/>.</summary>
        public bool Bend(Weapon w, double x, double y, double force, double targetHard, List<Weapon> pieces = null)
            => Wear.Fracture(w, x, y, force, targetHard, pieces);

        /// <summary>Phá hẳn: mọi ô trở về thế giới.</summary>
        public void Destroy(Weapon w) => Wear.Destroy(w);

        /// <summary>Số ô vi của một chất đang nằm ngoài lưới vì vũ khí: trên vũ khí, trong vụn và trong sổ bụi.</summary>
        public int MicroCells(byte mat)
        {
            int n = Dust[mat];
            foreach (Weapon w in All) n += w.CellsOf(mat);
            return n;
        }

        /// <summary>Khoảng cách từ (x, y) tới ô gần nhất của vũ khí, ô thế giới.</summary>
        public static double Distance(Weapon w, double x, double y)
        {
            CellPoint at = w.ToLocal(x, y);
            return Nearest(w, at, 0) is CellPoint c ? Numerics.DMath.Hypot(c.Lx - at.Lx, c.Ly - at.Ly) / w.Dens : 1e9;
        }

        /// <summary>Ô còn lại gần điểm này nhất. <paramref name="roles"/>: mặt nạ bit của những vai được tính, 0 = mọi vai.</summary>
        public static CellPoint? Nearest(Weapon w, CellPoint at, int roles)
        {
            CellPoint? best = null;
            double least = 1e9;
            for (int i = 0; i < w.Mat.Length; i++)
            {
                if (w.Mat[i] == 0 || roles != 0 && (roles >> w.Parts[i] & 1) == 0) continue;
                double x = i % w.W + .5, y = i / w.W + .5;
                double d = (x - at.Lx) * (x - at.Lx) + (y - at.Ly) * (y - at.Ly);
                if (d >= least) continue;
                least = d;
                best = new CellPoint(x, y);
            }
            return best;
        }

        // ---------------------------------------------------------------- lưu và nạp
        /// <param name="entity">Cách ghi một tham chiếu tới nhân vật.</param>
        public void Sync(StateSync s, EntitySync entity)
        {
            s.I32(ref Frame, "frame");
            s.I32(ref _nextId, "nextId");
            s.Array(Dust, "dust");
            int n = s.Count(All.Count, "weapons");
            if (s.Reading) All.Clear();
            for (int k = 0; k < n; k++)
            {
                int id = s.Reading ? 0 : All[k].Id;
                string plan = s.Reading ? null : All[k].Plan.Key;
                s.I32(ref id, "id");
                s.Str(ref plan);
                if (s.Reading) All.Add(new Weapon(id, Catalog.Plan(plan), Rules.Dens));
                Weapon w = All[k];
                s.Enter("weapon" + k);
                w.Sync(s, entity);
                s.Leave();
                if (s.Reading) Shapes.Derive(w);
            }
        }
    }
}
