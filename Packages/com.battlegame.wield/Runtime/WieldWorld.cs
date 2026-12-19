using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Embody;
using Battle.Matter;
using Battle.Model;
using Battle.State;
using Battle.Weapons;

namespace Battle.Wield
{
    /// <summary>
    /// CỬA VÀO của vũ khí trong trận: đặt vũ khí xuống sân, rèn từ đất đá quanh tay, và hỏi ai đang cầm gì. Mọi thứ về bản thân vũ khí thì
    /// hỏi <see cref="Weapons"/>.
    /// </summary>
    public sealed class WieldWorld
    {
        /// <summary>Vũ khí nằm sẵn thì tìm mặt đất từ hàng này (hang có trần: không rải lên nóc), và không sát hai mép sân.</summary>
        const int FieldTop = 120, Edge = 34, Apart = 18;
        public const int MostSupply = 6;
        public readonly WeaponWorld Weapons;
        public readonly EmbodyWorld Bodies;
        public readonly ActorWorld Actors;
        /// <summary>Đầu mỗi ván có sẵn chừng này vũ khí rải trên sân, 0..<see cref="MostSupply"/>. Thiết lập, nằm trong bản lưu.</summary>
        public int Supply;
        readonly MatterWorld _m;
        readonly PixelWeaponHost _host;
        readonly WeaponKind _kind;
        bool _restock;

        internal WieldWorld(World w, EmbodyWorld bodies, WeaponCatalog catalog)
        {
            Bodies = bodies;
            Actors = bodies.Actors;
            _m = Actors.Matter;
            _host = new PixelWeaponHost(w, bodies);
            Weapons = new WeaponWorld(catalog, _host);
            _kind = new WeaponKind(this);
            bodies.Anatomy.Holdables.Insert(1, _kind);                  // gần tay như nhau thì nắm đất trước, vũ khí sau, mảnh rời cuối
            w.Cleared += Reset;
        }

        void Reset()
        {
            Weapons.Clear();
            _restock = true;
        }

        /// <summary>So từng khung với bản JS: giữ nguyên cả những chỗ bản JS làm chưa tới.</summary>
        internal bool JsParity => _m.Rules.JsParity;

        /// <summary>Vũ khí dưới dạng một vật bàn tay cầm được.</summary>
        internal HeldWeapon Of(Weapon w) => (HeldWeapon)(w.Handle ?? (w.Handle = new HeldWeapon(w, _kind)));

        // ---------------------------------------------------------------- đưa vũ khí vào trận
        /// <summary>Đặt nằm ngang ngay trên mặt đất đầu tiên ở cột x, tìm từ hàng <paramref name="from"/> trở xuống.</summary>
        public Weapon LayAt(WeaponRecipe recipe, double x, int from = 4)
        {
            Weapon w = Weapons.Forge(recipe, x, 0);
            double low = 0;
            foreach (RimPoint p in w.Rim) low = Math.Max(low, (p.Ly - w.Plan.Front.Ly) / w.Dens);
            w.Y = _host.SurfaceY(x, from) - low - .6;
            Weapons.Restart(w);
            return w;
        }

        /// <summary>Rèn xong thì thả ra trước mặt võ sĩ, cao hơn đầu một chút. Chỗ đó vướng đá thì thả ngay trên người.</summary>
        public Weapon Give(Blueprint plan, byte[] slots, Entity to)
        {
            Body b = Actors.Bodies.Get(to);
            Weapon w = Weapons.Forge(plan, slots, b.Cx + Actors.Motors.Get(to).Face * 7, b.Y - 8);
            w.Thrower = to;                                             // rơi xuống thì không trúng chính người được cho
            if (Stuck(w)) w.X = b.Cx;
            for (int lower = 0; lower < 8 && Stuck(w); lower++) w.Y += 2;
            Weapons.Restart(w);
            return w;
        }

        bool Stuck(Weapon w)
        {
            foreach (RimPoint p in w.Rim)
            {
                w.ToWorld(p.Lx, p.Ly, out double x, out double y);
                if (_host.IsSolid(x, y)) return true;
            }
            return false;
        }

        /// <summary>Phá hết vũ khí không ai cầm; chất của chúng rơi trả về sân.</summary>
        public void ClearLoose()
        {
            for (int k = Weapons.All.Count - 1; k >= 0; k--)
                if (Weapons.All[k].Holder.IsNone) Weapons.Destroy(Weapons.All[k]);
        }

        /// <summary>
        /// Đầu khung đầu tiên của ván: rải vũ khí ra sân, mỗi món một kiểu, cách đều nhau. Chỗ nào không bằng phẳng (gò, hồ, dung nham) thì
        /// dời sang chỗ bằng gần nhất.
        /// </summary>
        internal void Restock()
        {
            if (!_restock) return;
            _restock = false;
            int n = Math.Min(Supply, MostSupply);
            if (n <= 0) return;
            WeaponRecipe[] all = Weapons.Catalog.Recipes;
            int first = _m.Random.Range(0, all.Length - 1);
            double span = (GridSpec.GW - 2.0 * Edge) / n;
            var taken = new List<int>();
            for (int k = 0; k < n; k++)
            {
                if (!(Open((int)(Edge + span * (k + .2 + .6 * _m.Random.Next())), taken) is int x)) return;
                taken.Add(x);
                LayAt(all[(first + k * 5) % all.Length], x, FieldTop);
            }
        }

        /// <summary>Cột gần x nhất đủ chỗ cho một món nằm yên, không chồng lên món trước; null nếu cả sân hết chỗ.</summary>
        int? Open(int x, List<int> taken)
        {
            for (int d = 0; d < GridSpec.GW; d += 3)
                foreach (int at in new[] { x + d, x - d })
                    if (at > 16 && at < GridSpec.GW - 20 && taken.TrueForAll(t => Math.Abs(t - at) >= Apart) && Flat(at)) return at;
            return null;
        }

        /// <summary>Dài hơn món dài nhất một chút: mặt đất khô, thoáng và bằng phẳng, để nó không trượt đi hay lăn xuống hồ.</summary>
        bool Flat(int x)
        {
            int floor = _host.SurfaceY(x, FieldTop);
            if (floor < FieldTop + 6) return false;
            for (int at = x - 14; at <= x + 16; at += 2)
            {
                int y = _host.SurfaceY(at, FieldTop);
                if (Math.Abs(y - floor) > 1) return false;
                for (int up = 1; up <= 5; up += 2)
                    if (_m.Cells.At(at, y - up) != Mat.Empty) return false;
            }
            return true;
        }

        /// <summary>Vũ khí đang nằm trong bàn tay này; null nếu tay không hoặc cầm thứ khác.</summary>
        public Weapon InHand(Entity e, Side side)
        {
            if (!Bodies.Embodied.Has(e)) return null;
            HandSlot s = Bodies.Embodied.Get(e).Body.Grasp[side];
            return s != null && s.Mode != SlotMode.Reach && s.Obj is HeldWeapon h ? h.Weapon : null;
        }

        internal void SyncSupply(StateSync s)
        {
            s.I32(ref Supply, "supply");
            s.Bool(ref _restock, "restock");
        }

        internal void SyncCarries(StateSync s)
        {
            foreach (Weapon w in Weapons.All) Bodies.Anatomy.SyncCarry(s, Of(w));
        }
    }
}
