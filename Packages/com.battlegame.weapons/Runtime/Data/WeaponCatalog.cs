using System;
using System.Collections.Generic;
using Battle.Model;

namespace Battle.Weapons
{
    /// <summary>Vai của một ô trên vũ khí. Vai quyết định chất nào làm được ô đó, ô dày bao nhiêu và đánh trúng thì ra đòn gì.</summary>
    public enum Role : byte { None, Handle, Shaft, Pommel, Guard, Socket, Blade, Edge, Tip, Hook, Head, Face }

    /// <summary>Một điểm trên vũ khí, đo bằng ô vi; tâm của ô x là x + 0,5.</summary>
    public struct CellPoint
    {
        public double Lx, Ly;

        public CellPoint(double lx, double ly)
        {
            Lx = lx;
            Ly = ly;
        }
    }

    /// <summary>Số liệu chung của vũ khí (mục "rules").</summary>
    public sealed class WeaponRules
    {
        /// <summary>Số ô vi trên một cạnh của ô thế giới.</summary>
        public readonly int Dens;
        /// <summary>Một ô thế giới rộng bao nhiêu cm: để quy ra kg.</summary>
        public readonly double CellCm;
        /// <summary>Chạm đất mà đứng yên ngần này khung thì nằm hẳn.</summary>
        public readonly int RestFrames;
        public readonly double Bounce, Friction;
        /// <summary>Chỉ cắm được vào chất mềm hơn mức này · mũi phải cứng hơn chất bị cắm bao nhiêu lần · lao nhanh tới đâu.</summary>
        public readonly double LodgeMaxHard, LodgeRatio, LodgeTipSpeed, LodgeHookSpeed;
        /// <summary>Vừa trúng ai thì bao lâu sau mới trúng lại người đó · vừa ném thì bao lâu sau mới hết miễn cho người ném.</summary>
        public readonly double HitCooldown, ThrowIgnore;
        /// <summary>Mòn: lực chia cho số này · gãy: sức chịu của mặt cắt nhân số này · động lượng đủ để phá ô địa hình.</summary>
        public readonly double ForcePerChip, Fracture, CutMomentum;

        internal WeaponRules(Json j)
        {
            Dens = j.Int("dens");
            CellCm = j.Num("cellCm");
            RestFrames = j.Int("restFrames");
            Bounce = j.Num("bounce");
            Friction = j.Num("friction");
            LodgeMaxHard = j.Num("lodgeMaxHard");
            LodgeRatio = j.Num("lodgeRatio");
            LodgeTipSpeed = j.Num("lodgeTipSpeed");
            LodgeHookSpeed = j.Num("lodgeHookSpeed");
            HitCooldown = j.Num("hitCooldown");
            ThrowIgnore = j.Num("throwIgnore");
            ForcePerChip = j.Num("forcePerChip");
            Fracture = j.Num("fracture");
            CutMomentum = j.Num("cutMomentum");
            if (Dens < 1 || ForcePerChip <= 0) throw j.Error("dens và forcePerChip phải dương");
            j.Done();
        }

        /// <summary>Diện tích một ô vi, cm².</summary>
        public double CellArea => CellCm / Dens * (CellCm / Dens);
        /// <summary>Bao nhiêu ô vi thì bằng một ô thế giới.</summary>
        public int PerCell => Dens * Dens;
    }

    /// <summary>Kiểu bay sau khi ném: xoay mũi theo hướng bay mạnh tới đâu, và tự hãm xoay nhanh tới đâu.</summary>
    public sealed class FlightDef
    {
        public string Key, Name;
        public double Turn, Damp;
        /// <summary>Lao: lúc rời tay thân xoay theo hướng ném. Xoay: lúc rời tay tự quay tròn.</summary>
        public bool Points, Spins;
    }

    /// <summary>Những điều riêng của vũ khí về một chất: khối lượng riêng thật (g/cm³) và độ bám của lòng bàn tay.</summary>
    public sealed class WeaponMaterial { public double Density, Grip; }

    public sealed class RoleDef
    {
        public Role Role;
        public string Name;
        /// <summary>Dày ra khỏi mặt phẳng bao nhiêu, để quy ra khối lượng.</summary>
        public double Depth;
        /// <summary>Chất phải cứng, dai từng này, và đặc (không đi xuyên qua được) nếu Solid.</summary>
        public double MinHard, MinTens;
        public bool Solid;
        /// <summary>Ô này cắt, hoặc nện.</summary>
        public bool Cuts, Pounds;
        public bool Strikes => Cuts || Pounds;
    }

    /// <summary>Nhóm ô dùng chung một chất do người rèn chọn.</summary>
    public sealed class SlotDef
    {
        public string Key, Name;
        public byte Default;
        /// <summary>Những vai có trong khe này: chất được chọn phải làm được hết.</summary>
        public Role[] Roles;
    }

    public struct PlanCell
    {
        public int X, Y, Slot;
        public Role Role;
    }

    /// <summary>Bản vẽ một loại vũ khí.</summary>
    public sealed class Blueprint
    {
        public string Key, Name;
        public FlightDef Flight;
        /// <summary>Hệ số sắc của dáng lưỡi, và số kg khi rèn bằng chất mặc định.</summary>
        public double Sharp, MassKg;
        public int W, H;
        public PlanCell[] Cells;
        public SlotDef[] Slots;
        /// <summary>Khe đặt tên cho vũ khí (lưỡi, đầu).</summary>
        public int Main;
        /// <summary>Chỗ tay trước nắm, cũng là gốc toạ độ của vũ khí · chỗ tay sau.</summary>
        public CellPoint Front;
        public CellPoint? Back;
        public bool TwoHands;
        /// <summary>Nắm đâu trên cán cũng được (thương), không nhất thiết đúng chỗ tay trước.</summary>
        public bool GripAnywhere;
        /// <summary>Nhân thêm vào độ dày để chất mặc định ra đúng <see cref="MassKg"/>.</summary>
        internal double Thickness;
        /// <summary>Bán kính bao, ô thế giới.</summary>
        public double Radius;

        public int SlotOf(string key) => Array.FindIndex(Slots, s => s.Key == key);

        /// <summary>Chất mặc định của mọi khe.</summary>
        public byte[] Defaults() => Array.ConvertAll(Slots, s => s.Default);
    }

    /// <summary>Công thức đặt tên sẵn: bản vẽ và chất của từng khe.</summary>
    public sealed class WeaponRecipe
    {
        public string Key, Name;
        public Blueprint Plan;
        public byte[] Slots;
    }

    /// <summary>Một khe không dùng được chất đã chọn, và vì sao.</summary>
    public struct ForgeFault
    {
        public int Slot;
        public byte Mat;
        public string Why;
    }

    /// <summary>Toàn bộ dữ liệu vũ khí (Weapons/weapons.json), đã kiểm tra.</summary>
    public sealed class WeaponCatalog
    {
        static readonly string[] RoleKeys = { "", "HANDLE", "SHAFT", "POMMEL", "GUARD", "SOCKET", "BLADE", "EDGE", "TIP", "HOOK", "HEAD",
            "FACE" };

        public readonly GameModel Model;
        public readonly WeaponRules Rules;
        public readonly RoleDef[] Roles = new RoleDef[RoleKeys.Length];
        /// <summary>Theo mã chất; null = chất không rèn được.</summary>
        public readonly WeaponMaterial[] Materials;
        public readonly Blueprint[] Blueprints;
        public readonly WeaponRecipe[] Recipes;
        readonly Dictionary<string, FlightDef> _flights = new Dictionary<string, FlightDef>();

        MaterialDef Of(byte mat) => Model.Materials.Defs[mat];

        public Blueprint Plan(string key) => Array.Find(Blueprints, b => b.Key == key) ?? throw new ArgumentException("Không có bản vẽ '"
            + key + "'");

        public WeaponRecipe Recipe(string key) => Array.Find(Recipes, r => r.Key == key) ?? throw new ArgumentException(
            "Không có công thức '" + key + "'");

        public static WeaponCatalog Load(IContentSource source, GameModel model)
        {
            Json j = Json.Parse(source.Read("Weapons/weapons"), "Weapons/weapons.json");
            return new WeaponCatalog(j, model);
        }

        WeaponCatalog(Json j, GameModel model)
        {
            Model = model;
            Rules = new WeaponRules(j["rules"]);
            foreach (KeyValuePair<string, Json> f in j["flights"].Members) _flights.Add(f.Key, ReadFlight(f.Key, f.Value));
            Materials = new WeaponMaterial[model.Materials.Count];
            foreach (KeyValuePair<string, Json> m in j["materials"].Members) Materials[MaterialOf(m.Value, m.Key)] = ReadMaterial(m.Value);
            Roles[0] = new RoleDef { Name = "trống" };
            foreach (KeyValuePair<string, Json> r in j["roles"].Members) ReadRole(r.Key, r.Value);
            for (int k = 1; k < Roles.Length; k++)
                if (Roles[k] == null) throw j["roles"].Error("thiếu vai '" + RoleKeys[k] + "'");
            Blueprints = Array.ConvertAll(ToArray(j["blueprints"]), ReadBlueprint);
            Recipes = Array.ConvertAll(ToArray(j["recipes"]), ReadRecipe);
            j.Done();
        }

        static Json[] ToArray(Json list)
        {
            var a = new Json[list.Items.Count];
            for (int k = 0; k < a.Length; k++) a[k] = list.Items[k];
            return a;
        }

        byte MaterialOf(Json at, string key) => Model.Materials.Has(key)
            ? Model.Materials.IdOf(key)
            : throw at.Error("chất '" + key + "' không có trong thế giới chung");

        static FlightDef ReadFlight(string key, Json j)
        {
            var f = new FlightDef
            {
                Key = key,
                Name = j.Str("name"),
                Turn = j.Num("turn"),
                Damp = j.Num("damp"),
                Points = key == "javelin",
                Spins = key == "spin"
            };
            j.Done();
            return f;
        }

        static WeaponMaterial ReadMaterial(Json j)
        {
            var m = new WeaponMaterial { Density = j.Num("density"), Grip = j.Num("grip") };
            if (m.Density <= 0) throw j.Error("density phải dương");
            j.Done();
            return m;
        }

        void ReadRole(string key, Json j)
        {
            int at = Array.IndexOf(RoleKeys, key);
            if (at < 1) throw j.Error("không có vai '" + key + "'");
            Roles[at] = new RoleDef
            {
                Role = (Role)at,
                Name = j.Str("name"),
                Depth = j.Num("depth"),
                MinHard = j.Num("hard", 0),
                MinTens = j.Num("tens", 0),
                Solid = j.Bool("solid"),
                Cuts = j.Bool("cuts"),
                Pounds = j.Bool("pounds")
            };
            j.Done();
        }

        // ---------------------------------------------------------------- bản vẽ
        Blueprint ReadBlueprint(Json j)
        {
            string[] art = j.Strings("art");
            if (art.Length == 0) throw j.Error("thiếu 'art'");
            var b = new Blueprint
            {
                Key = j.Str("key"),
                Name = j.Str("name"),
                Sharp = j.Num("sharp"),
                MassKg = j.Num("mass"),
                H = art.Length,
                TwoHands = j.Bool("twoHands"),
                GripAnywhere = j.Bool("gripAnywhere")
            };
            string flight = j.Str("flight");
            if (!_flights.TryGetValue(flight, out b.Flight)) throw j["flight"].Error("không có kiểu bay '" + flight + "'");
            foreach (string row in art) b.W = Math.Max(b.W, row.Length);
            b.Radius = Math.Max(1.5, Numerics.DMath.Hypot(b.W, b.H) / (2 * Rules.Dens));
            var slots = new List<SlotDef>();
            foreach (KeyValuePair<string, Json> s in j["slots"].Members)
            {
                if (s.Value.Items.Count != 2) throw s.Value.Error("cần [tên khe, chất mặc định]");
                slots.Add(new SlotDef
                {
                    Key = s.Key,
                    Name = s.Value.Items[0].AsString(),
                    Default = MaterialOf(s.Value, s.Value.Items[1].AsString())
                });
            }
            b.Slots = slots.ToArray();
            b.Main = b.SlotOf(j.Str("main"));
            if (b.Main < 0) throw j["main"].Error("khe này không có trong 'slots'");
            ReadArt(j, art, b);
            Json grip = j["grip"];
            b.Front = GripAt(grip["front"], b);
            if (grip.Find("back") is Json back) b.Back = GripAt(back, b);
            grip.Done();
            j.Done();
            double raw = 0;
            foreach (PlanCell c in b.Cells)
                raw += (Materials[b.Slots[c.Slot].Default]?.Density ?? 0) * Rules.CellArea * Roles[(int)c.Role].Depth / 1000;
            string wrong = Explain(b, Check(b, b.Defaults()));
            if (wrong != "") throw j["slots"].Error(wrong);             // bản vẽ cũng phải dùng được chất của chính nó
            b.Thickness = b.MassKg / raw;
            return b;
        }

        static CellPoint GripAt(Json at, Blueprint b)
        {
            if (at.Items.Count != 2) throw at.Error("cần [cột, hàng]");
            int x = at.Items[0].AsInt(), y = at.Items[1].AsInt();
            if (Array.FindIndex(b.Cells, c => c.X == x && c.Y == y) < 0) throw at.Error("chỗ nắm phải nằm trên một ô của bản vẽ");
            return new CellPoint(x + .5, y + .5);
        }

        static void ReadArt(Json j, string[] art, Blueprint b)
        {
            var legend = new Dictionary<char, (Role role, int slot)>();
            foreach (KeyValuePair<string, Json> m in j["legend"].Members)
            {
                string[] p = m.Value.AsString().Split(':');
                int role = Array.IndexOf(RoleKeys, p[0]);
                int slot = p.Length == 2 ? b.SlotOf(p[1]) : -1;
                if (m.Key.Length != 1 || role < 1 || slot < 0) throw m.Value.Error("cần một ký tự → \"VAI:khe\", vai và khe phải có thật");
                legend.Add(m.Key[0], ((Role)role, slot));
            }
            var cells = new List<PlanCell>();
            var roles = new List<Role>[b.Slots.Length];
            for (int s = 0; s < roles.Length; s++) roles[s] = new List<Role>();
            for (int y = 0; y < art.Length; y++)
                for (int x = 0; x < art[y].Length; x++)
                {
                    if (art[y][x] == ' ') continue;
                    if (!legend.TryGetValue(art[y][x], out (Role role, int slot) m))
                        throw j["art"].Error("ký tự '" + art[y][x] + "' không có trong legend");
                    cells.Add(new PlanCell { X = x, Y = y, Role = m.role, Slot = m.slot });
                    if (!roles[m.slot].Contains(m.role)) roles[m.slot].Add(m.role);
                }
            if (cells.Count < 2) throw j["art"].Error("bản vẽ phải có ít nhất hai ô");
            b.Cells = cells.ToArray();
            for (int s = 0; s < roles.Length; s++) b.Slots[s].Roles = roles[s].ToArray();
        }

        WeaponRecipe ReadRecipe(Json j)
        {
            string plan = j.Str("blueprint");
            var r = new WeaponRecipe { Key = j.Str("key"), Plan = Array.Find(Blueprints, b => b.Key == plan) };
            if (r.Plan == null) throw j["blueprint"].Error("không có bản vẽ '" + plan + "'");
            r.Slots = r.Plan.Defaults();
            if (j.Find("slots") is Json slots)
                foreach (KeyValuePair<string, Json> s in slots.Members)
                {
                    int at = r.Plan.SlotOf(s.Key);
                    if (at < 0) throw s.Value.Error("khe '" + s.Key + "' không có trong bản vẽ " + r.Plan.Name);
                    r.Slots[at] = MaterialOf(s.Value, s.Value.AsString());
                }
            j.Done();
            string wrong = Explain(r.Plan, Check(r.Plan, r.Slots));
            if (wrong != "") throw j.Error(wrong);
            r.Name = NameOf(r.Plan, r.Slots);
            return r;
        }

        // ---------------------------------------------------------------- luật vật liệu
        public string NameOf(Blueprint plan, byte[] slots) => plan.Name + " " + Of(slots[plan.Main]).Name;

        /// <summary>Vì sao chất này không làm được vai này; null = làm được.</summary>
        public string WhyNot(byte mat, Role role)
        {
            MaterialDef m = Of(mat);
            RoleDef r = Roles[(int)role];
            if (Materials[mat] == null || m.Kind != MaterialKind.Solid) return m.Name + " " + Unforgeable(m.Kind);
            if (r.Solid && !m.Blocks) return m.Name + " quá mềm (đi xuyên qua được), không làm " + r.Name + " được";
            if (m.Hard < r.MinHard) return m.Name + " quá mềm cho " + r.Name + " (độ cứng " + Say(m.Hard) + " < " + Say(r.MinHard) + ")";
            if (m.Tens < r.MinTens) return m.Name + " quá yếu cho " + r.Name + " (sức kéo " + Say(m.Tens) + " < " + Say(r.MinTens) + ")";
            return null;
        }

        static string Say(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

        static string Unforgeable(MaterialKind kind)
        {
            switch (kind)
            {
                case MaterialKind.Empty: return "là ô trống";
                case MaterialKind.Bedrock: return "là đá nền, không khai thác được";
                case MaterialKind.Powder: return "là chất bột rời, không giữ được hình";
                case MaterialKind.Liquid: return "là chất lỏng";
                case MaterialKind.Gas: return "là chất khí";
                case MaterialKind.Fire: return "là lửa";
                default: return "không rèn được";
            }
        }

        /// <summary>Mọi chỗ sai của một công thức; rỗng = rèn được.</summary>
        public List<ForgeFault> Check(Blueprint plan, byte[] slots)
        {
            var bad = new List<ForgeFault>();
            for (int s = 0; s < plan.Slots.Length; s++)
                foreach (Role r in plan.Slots[s].Roles)
                {
                    string why = WhyNot(slots[s], r);
                    if (why != null && !bad.Exists(f => f.Slot == s && f.Why == why))
                        bad.Add(new ForgeFault { Slot = s, Mat = slots[s], Why = why });
                }
            return bad;
        }

        public static string Explain(Blueprint plan, List<ForgeFault> bad) =>
            string.Join(" · ", bad.ConvertAll(f => plan.Slots[f.Slot].Name + ": " + f.Why));
    }
}
