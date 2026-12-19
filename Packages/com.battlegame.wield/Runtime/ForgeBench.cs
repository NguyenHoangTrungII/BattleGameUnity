using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Weapons;

namespace Battle.Wield
{
    /// <summary>
    /// BÀN RÈN: đang chọn bản vẽ nào, mỗi phần làm bằng chất gì, rồi rèn ra. Không dính giao diện nào: client Unity bày nó thành
    /// một bảng, bộ kiểm thử gọi thẳng. Gọi giữa hai khung mô phỏng.
    /// </summary>
    public sealed class ForgeBench
    {
        /// <summary>Rèn từ đất đá thì gom chất trong vòng chừng này ô quanh chân.</summary>
        public const int Radius = 14;
        readonly WieldWorld _w;
        readonly WeaponCatalog _catalog;
        Weapon _preview;

        public ForgeBench(WieldWorld w)
        {
            _w = w;
            _catalog = w.Weapons.Catalog;
            var offered = new List<byte>();
            foreach (MaterialDef m in _catalog.Model.Materials.Defs)
                if (m.Kind == MaterialKind.Solid || m.Kind == MaterialKind.Powder) offered.Add(m.Id);
            Offered = offered.ToArray();
            Choose(_catalog.Blueprints[0]);
        }

        public Blueprint[] Plans => _catalog.Blueprints;
        public WeaponRecipe[] Recipes => _catalog.Recipes;
        /// <summary>Những chất bày ra để chọn. Có chất không rèn được: bấm vào thì bàn rèn nói vì sao.</summary>
        public readonly byte[] Offered;
        public Blueprint Plan { get; private set; }
        /// <summary>Chất của từng phần, theo thứ tự <see cref="Blueprint.Slots"/>. Lúc nào cũng rèn được.</summary>
        public byte[] Slots { get; private set; }
        /// <summary>Kết quả của việc vừa làm.</summary>
        public string Message { get; private set; } = "";
        public bool Good { get; private set; } = true;
        /// <summary>Món sẽ rèn ra: nặng bao nhiêu, sắc tới đâu, trông thế nào. Không nằm trong trận.</summary>
        public Weapon Preview => _preview = _preview ?? _w.Weapons.Preview(Plan, Slots);

        public MaterialDef MaterialOf(byte mat) => _catalog.Model.Materials.Defs[mat];

        bool Say(bool good, string text)
        {
            Good = good;
            Message = text;
            return good;
        }

        // ---------------------------------------------------------------- chọn
        /// <summary>Lấy một bản vẽ, mọi phần về chất gốc của nó.</summary>
        public void Choose(Blueprint plan) => Use(plan, plan.Defaults());

        void Use(Blueprint plan, byte[] slots)
        {
            Plan = plan;
            Slots = (byte[])slots.Clone();
            _preview = null;
            Say(true, "");
        }

        /// <summary>Vì sao phần này không làm bằng chất kia được; null = được.</summary>
        public string WhyNot(int slot, byte mat)
        {
            foreach (Role r in Plan.Slots[slot].Roles)
                if (_catalog.WhyNot(mat, r) is string why) return why;
            return null;
        }

        /// <summary>Đổi chất của một phần. Chất không hợp thì giữ chất cũ và nói vì sao.</summary>
        public bool Set(int slot, byte mat)
        {
            string why = WhyNot(slot, mat);
            if (why != null) return Say(false, Plan.Slots[slot].Name + ": " + why + ".");
            Slots[slot] = mat;
            _preview = null;
            return Say(true, "");
        }

        /// <summary>Muốn lấy chất từ sân thì cần bao nhiêu ô: "sắt 9 ô, gỗ 3 ô".</summary>
        public string Needs()
        {
            var parts = new List<string>();
            foreach (ForgeNeed n in _w.Weapons.Needs(Plan, Slots))
                parts.Add(MaterialOf(n.Mat).Name.ToLowerInvariant() + " " + n.Cells + " ô");
            return string.Join(", ", parts);
        }

        // ---------------------------------------------------------------- rèn
        /// <summary>Rèn từ không khí rồi thả ra trước mặt người này; không có ai thì thả ở (x, y).</summary>
        public Weapon Make(Entity me, double x, double y)
        {
            Weapon w = Someone(me) ? _w.Give(Plan, Slots, me) : _w.Weapons.Forge(Plan, Slots, x, y);
            Say(true, "Đã rèn " + w.Name + "." + Reminder(me));
            return w;
        }

        /// <summary>Rèn ngay một công thức có sẵn, và bày nó lên bàn.</summary>
        public Weapon Make(WeaponRecipe recipe, Entity me, double x, double y)
        {
            Use(recipe.Plan, recipe.Slots);
            return Make(me, x, y);
        }

        /// <summary>
        /// Rèn từ chính đất đá quanh chân người này (không có ai thì quanh (x, y)): lấy ô thật ra khỏi sân. Thiếu chất thì không
        /// lấy gì, trả về null và nói thiếu bao nhiêu.
        /// </summary>
        public Weapon MakeFromGround(Entity me, double x, double y)
        {
            bool mine = Someone(me);
            if (mine)
            {
                Body b = _w.Actors.Bodies.Get(me);
                x = b.Cx + _w.Actors.Motors.Get(me).Face * 8;
                y = b.Y + b.H - 2;
            }
            Weapon w = _w.Weapons.ForgeFromWorld(Plan, Slots, x, y, Radius, out string why);
            if (w == null)
            {
                Say(false, char.ToUpperInvariant(why[0]) + why.Substring(1) + ".");
                return null;
            }
            if (mine) w.Thrower = me;
            Say(true, "Đã rèn " + w.Name + " từ " + Needs() + (mine ? " quanh chân." : " trên sân.") + Reminder(me));
            return w;
        }

        /// <summary>Phá hết vũ khí không ai cầm.</summary>
        public void Clear()
        {
            int before = _w.Weapons.All.Count;
            _w.ClearLoose();
            int gone = before - _w.Weapons.All.Count;
            Say(true, gone == 0 ? "Không có món nào nằm rời." : "Đã dọn " + gone + " món, chất của chúng trả về sân.");
        }

        /// <summary>Đầu ván có sẵn bao nhiêu vũ khí trên sân: không, 2, 4, 6. Áp dụng từ ván sau.</summary>
        public void TurnSupply(int step)
        {
            const int Choices = WieldWorld.MostSupply / 2 + 1;
            _w.Supply = (_w.Supply / 2 + step + Choices) % Choices * 2;
            Say(true, _w.Supply == 0 ? "Từ ván sau, sân không có vũ khí." : "Từ ván sau có " + _w.Supply + " vũ khí nằm sẵn trên sân.");
        }

        public int Supply => _w.Supply;

        bool Someone(Entity me) => !me.IsNone && _w.Actors.Bodies.Has(me) && _w.Actors.IsAlive(me);

        string Reminder(Entity me) => Someone(me) && !_w.Bodies.Embodied.Has(me) ? " Bật \"Thân thật\" thì mới cầm được." : "";
    }
}
