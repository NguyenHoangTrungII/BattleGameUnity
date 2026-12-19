using System;
using System.Collections.Generic;
using System.IO;

namespace Battle.Model
{
    /// <summary>Nơi lấy văn bản nội dung: thư mục (server, test) hoặc Resources (Unity).</summary>
    public interface IContentSource { string Read(string name); }

    /// <summary>Đọc JSON từ ổ đĩa. Nhiều thư mục thì tìm lần lượt, giống các thư mục Resources của nhiều package trong Unity.</summary>
    public sealed class DirectoryContentSource : IContentSource
    {
        readonly string[] _dirs;
        public DirectoryContentSource(params string[] dirs) { _dirs = dirs; }

        public string Read(string name)
        {
            foreach (string d in _dirs)
            {
                string file = Path.Combine(d, name + ".json");
                if (File.Exists(file)) return File.ReadAllText(file);
            }
            throw new FileNotFoundException("Không thấy " + name + ".json trong " + string.Join(", ", _dirs));
        }
    }

    /// <summary>
    /// MODEL — toàn bộ dữ liệu gốc của game, bất biến sau khi nạp. Trạng thái trận đấu KHÔNG nằm ở đây mà ở component;
    /// nhiều trận đấu dùng chung một GameModel.
    /// </summary>
    public sealed class GameModel
    {
        public MaterialTable Materials { get; private set; }
        public ElementDef[] Elements { get; private set; }
        public StatusDef[] Statuses { get; private set; }
        public CharacterDef[] Characters { get; private set; }
        public KitDef[] Kits { get; private set; }
        public ArenaDef[] Arenas { get; private set; }
        public PhysicsRules Physics { get; private set; }
        public ModeRules Modes { get; private set; }

        /// <summary>Số trạng thái nhiều nhất, kể cả trạng thái riêng của boss.</summary>
        public const int MaxStatuses = 16;

        public ElementDef ElementOf(Element e) => Elements[(int)e];
        public StatusDef StatusOf(Status s) => Statuses[(int)s];

        public CharacterDef Character(string key)
        {
            foreach (CharacterDef c in Characters)
                if (c.Key == key) return c;
            throw new ArgumentException("Không có nhân vật '" + key + "'. Đang có: "
                + string.Join(", ", Array.ConvertAll(Characters, x => x.Key)));
        }

        public KitDef KitOf(Element e)
        {
            foreach (KitDef k in Kits)
                if (k.Element == e) return k;
            return null;
        }

        public ArenaDef Arena(string key)
        {
            foreach (ArenaDef a in Arenas)
                if (a.Key == key) return a;
            throw new ArgumentException("Không có sân '" + key + "'. Đang có: "
                + string.Join(", ", Array.ConvertAll(Arenas, x => x.Key)));
        }

        public static GameModel Load(IContentSource source)
        {
            var m = new GameModel();
            Json Open(string n) => Json.Parse(source.Read(n), n + ".json");
            m.Physics = PhysicsRules.From(Open("rules")["physics"]);
            m.LoadMaterials(Open("materials"));
            m.LoadElements(Open("elements"));
            m.LoadStatuses(Open("statuses"));
            m.LoadCharacters(Open("characters"));
            m.LoadKits(Open("kits"));
            m.LoadArenas(Open("arenas"));
            m.LoadModes(Open("modes"));
            return m;
        }

        // ---------------------------------------------------------------- tên → mã
        static T EnumOf<T>(Json j) where T : struct
        {
            string s = j.AsString();
            foreach (string n in Enum.GetNames(typeof(T)))
                if (string.Equals(n, s, StringComparison.OrdinalIgnoreCase)) return (T)Enum.Parse(typeof(T), n);
            throw j.Error("không có '" + s + "' (có: " + string.Join(", ", Enum.GetNames(typeof(T))).ToLowerInvariant() + ")");
        }

        /// <summary>Tên hệ trong JSON → mã hệ.</summary>
        public static Element ElementAt(Json j) => EnumOf<Element>(j);

        static Element ElementAt(Json j, string key, Element fallback)
        {
            Json v = j.Find(key);
            return v == null ? fallback : EnumOf<Element>(v);
        }

        static StatusDose[] Doses(Json j)
        {
            if (j == null) return Array.Empty<StatusDose>();
            var a = new List<StatusDose>();
            foreach (KeyValuePair<string, Json> kv in j.Members) a.Add(new StatusDose(StatusKey(kv.Key, kv.Value), kv.Value.AsNumber()));
            return a.ToArray();
        }

        static Status StatusKey(string k, Json at)
        {
            foreach (Status s in Enum.GetValues(typeof(Status)))
                if (string.Equals(s.ToString(), k, StringComparison.OrdinalIgnoreCase)) return s;
            throw at.Error("không có trạng thái '" + k + "'");
        }

        static LifeRange Life(Json j, string key)
        {
            double[] a = j.Numbers(key);
            if (a == null) return default;
            if (a.Length != 2 || a[0] > a[1]) throw j.Error("'" + key + "' phải là [ít nhất, nhiều nhất]");
            return new LifeRange((int)a[0], (int)a[1]);
        }

        void LoadMaterials(Json root)
        {
            IReadOnlyList<Json> list = root["materials"].Items;
            var ids = new Dictionary<string, byte>();
            if (list.Count > 250) throw root.Error("quá 250 chất");
            for (int k = 0; k < list.Count; k++) ids[list[k].Str("key")] = (byte)k;
            for (int k = 0; k < Mat.Keys.Length; k++)
                if (k >= list.Count || list[k].Str("key") != Mat.Keys[k])
                    throw root.Error("chất thứ " + k + " phải là " + Mat.Keys[k]
                        + " (mã nguồn gọi đích danh). Chất mới thêm vào cuối danh sách");
            byte Id(Json j) => ids.TryGetValue(j.AsString(), out byte v) ? v : throw j.Error("không có chất '" + j.AsString() + "'");

            var defs = new MaterialDef[list.Count];
            for (int k = 0; k < defs.Length; k++)
            {
                Json j = list[k];
                var d = new MaterialDef
                {
                    Id = (byte)k,
                    Key = j.Str("key"),
                    Name = j.Str("name"),
                    Description = j.Str("desc", ""),
                    Color = j.Color("color", 0x8a8da4),
                    Kind = EnumOf<MaterialKind>(j["kind"]),
                    Hard = j.Num("hard", 0),
                    Weight = j.Num("weight", 0),
                    Cap = j.Num("cap", 0),
                    Span = j.Num("span", 0),
                    Tens = j.Num("tens", 0),
                    HeatWeak = j.Num("heatw", 0),
                    Brittle = j.Num("brittle", 0),
                    Conduct = j.Num("cond", 0),
                    Cool = j.Num("cool", 0),
                    Density = j.Num("dens", 0),
                    Disperse = j.Int("disp", 0),
                    MoveChance = j.Num("movep", 0),
                    HeatSource = j.Int("heatSource", 0),
                    Shove = j.Bool("shove"),
                    NoCrumble = j.Bool("noCrumble"),
                    Blow = j.Num("blow", 0)
                };
                d.Blocks = j.Bool("blocks", d.Kind >= MaterialKind.Bedrock && d.Kind <= MaterialKind.Powder);
                Json t = j.Find("touch");
                if (t != null)
                {
                    d.TouchCool = t.Num("cool", 0);
                    t.Num("heat", 0);
                    t.Done();
                }
                Json h = j.Find("hit");
                if (h != null) d.GrainHit = ReadGrainEffect(h);
                Json c = j.Find("contact");
                if (c != null)
                {
                    d.Contact = new ContactRule
                    {
                        MinCells = c.Int("minCells", 1),
                        Dps = c.Num("dps", 0),
                        Move = c.Num("move", 0),
                        Element = ElementAt(c, "element", Element.Neutral),
                        Statuses = Doses(c.Find("status"))
                    };
                    c.Done();
                }
                Json f = j.Find("feet");
                if (f != null)
                {
                    d.Feet = new FootingRule { Move = f.Num("move", 1), Jump = f.Num("jump", 1) };
                    f.Done();
                }
                Json y = j.Find("decay");
                if (y != null)
                {
                    d.Decay = new DecayRule
                    {
                        To = Id(y["to"]),
                        Chance = y.Num("chance"),
                        Below = y.Int("below"),
                        Heat = y.Int("heat", -1)
                    };
                    y.Done();
                }
                Json e = j.Find("emit");
                if (e != null)
                {
                    d.Emit = new EmitRule { To = Id(e["to"]), Chance = e.Num("chance"), Life = Life(e, "life") };
                    e.Done();
                }
                Json n = j.Find("condense");
                if (n != null)
                {
                    d.Condense = new CondenseRule { To = Id(n["to"]), Chance = n.Num("chance"), MaxY = n.Int("maxY") };
                    n.Done();
                }
                Json p = j.Find("paint");
                if (p != null)
                {
                    d.Paint = new PaintRule
                    {
                        Rgb = p.Numbers("rgb") ?? throw p.Error("thiếu 'rgb'"),
                        Gain = p.Numbers("gain") ?? new double[] { 1, 1, 1 },
                        Alt = p.Numbers("alt"),
                        Shift = p.Int("shift", -1),
                        Bias = p.Int("bias", 0),
                        Alpha = p.Int("alpha", 255),
                        AlphaShift = p.Int("alphaShift", -1),
                        Pattern = p.Str("pattern", "")
                    };
                    p.Done();
                }
                j.Done();
                defs[k] = d;
            }
            var reactions = new List<ReactionDef>();
            foreach (Json j in root["reactions"].Items)
            {
                var r = new ReactionDef
                {
                    Id = j.Str("id"),
                    Text = j.Str("text", ""),
                    A = Id(j["a"]),
                    B = Id(j["b"]),
                    Chance = j.Num("chance", 1),
                    AHeat = j.Int("aHeat", -1),
                    BHeat = j.Int("bHeat", -1),
                    ALife = Life(j, "aLife"),
                    BLife = Life(j, "bLife")
                };
                if (j.Has("aTo"))
                {
                    r.ChangesA = true;
                    r.ATo = Id(j["aTo"]);
                }
                if (j.Has("bTo"))
                {
                    r.ChangesB = true;
                    r.BTo = Id(j["bTo"]);
                }
                j.Done();
                reactions.Add(r);
            }
            var transitions = new List<TransitionDef>();
            foreach (Json j in root["transitions"].Items)
            {
                var t = new TransitionDef
                {
                    Id = j.Str("id"),
                    Text = j.Str("text", ""),
                    Material = Id(j["material"]),
                    To = Id(j["to"]),
                    Above = j.Int("above"),
                    Chance = j.Num("chance", 1),
                    Life = Life(j, "life")
                };
                if (j.Has("release"))
                {
                    t.Releases = true;
                    t.Release = Id(j["release"]);
                }
                j.Done();
                transitions.Add(t);
            }
            root.Done();
            Materials = new MaterialTable(defs, reactions.ToArray(), transitions.ToArray());
        }

        public byte MaterialAt(Json j) => Materials.Has(j.AsString())
            ? Materials.IdOf(j.AsString())
            : throw j.Error("không có chất '" + j.AsString() + "'");

        void LoadElements(Json root)
        {
            Elements = new ElementDef[7];
            foreach (Json j in root["elements"].Items)
            {
                var e = new ElementDef
                {
                    Id = EnumOf<Element>(j["key"]),
                    Key = j.Str("key"),
                    Name = j.Str("name"),
                    Color = j.Color("color"),
                    Glow = j.Color("glow"),
                    Role = j.Str("role", ""),
                    Rules = j.Strings("rules"),
                    Planned = j.Bool("planned"),
                    Holds = new bool[Materials.Count]
                };
                IReadOnlyList<Json> a = j["affinity"].Items;
                e.Affinity = new byte[a.Count];
                for (int k = 0; k < a.Count; k++)
                {
                    e.Affinity[k] = MaterialAt(a[k]);
                    e.Holds[e.Affinity[k]] = true;
                }
                j.Done();
                Elements[(int)e.Id] = e;
            }
            for (int k = 0; k < Elements.Length; k++)
                if (Elements[k] == null) throw root.Error("thiếu hệ " + (Element)k);
        }

        void LoadStatuses(Json root)
        {
            Statuses = new StatusDef[Enum.GetValues(typeof(Status)).Length];
            foreach (Json j in root["statuses"].Items)
            {
                Status id = EnumOf<Status>(j["key"]);
                Statuses[(int)id] = ReadStatus(j, id);
            }
            for (int k = 0; k < Statuses.Length; k++)
                if (Statuses[k] == null) throw root.Error("thiếu trạng thái " + (Status)k);
            root.Done();
        }

        /// <summary>Đọc một trạng thái. Module khác dùng để thêm trạng thái riêng (xem <see cref="With"/>).</summary>
        public static StatusDef ReadStatus(Json j, Status id)
        {
            var s = new StatusDef
            {
                Id = id,
                Key = j.Str("key"),
                Name = j.Str("name"),
                Color = j.Color("color"),
                Dps = j.Num("dps", 0),
                MaxSeconds = j.Num("maxDur", 99),
                Element = ElementAt(j, "element", Element.Neutral),
                Implies = Doses(j.Find("implies"))
            };
            Json m = j.Find("mods");
            if (m != null)
            {
                s.Move = m.Num("move", 1);
                s.Gravity = m.Num("gravity", 1);
                s.Jump = m.Num("jump", 1);
                s.FireTaken = m.Num("fireTaken", 1);
                s.Knock = m.Num("knock", 1);
                m.Done();
            }
            Status[] List(string key)
            {
                Json a = j.Find(key);
                if (a == null) return Array.Empty<Status>();
                var r = new Status[a.Items.Count];
                for (int k = 0; k < r.Length; k++) r[k] = EnumOf<Status>(a.Items[k]);
                return r;
            }
            s.Cures = List("cures");
            s.BlockedBy = List("blockedBy");
            j.Done();
            return s;
        }

        void LoadCharacters(Json root)
        {
            var list = new List<CharacterDef>();
            foreach (Json j in root["characters"].Items)
            {
                CharacterDef c = ReadCharacter(j, list.Count);
                foreach (CharacterDef o in list)
                    if (o.Key == c.Key) throw j.Error("nhân vật '" + c.Key + "' bị lặp");
                list.Add(c);
            }
            root.Done();
            Characters = list.ToArray();
        }

        /// <summary>Đọc một nhân vật. Module khác dùng để thêm nhân vật riêng, ví dụ boss (xem <see cref="With"/>).</summary>
        public CharacterDef ReadCharacter(Json j, int index)
        {
            Json s = j["stats"];
            var c = new CharacterDef
            {
                Index = index,
                Key = j.Str("key"),
                Name = j.Str("name"),
                Title = j.Str("title", ""),
                Element = EnumOf<Element>(j["element"]),
                Color = j.Color("color"),
                Accent = j.Color("accent"),
                Hidden = j.Bool("hidden"),
                Knock = j.Num("knockMul", 1),
                Hp = s.Num("hp"),
                Mana = s.Num("mana"),
                ManaRegen = s.Num("manaRegen"),
                Move = s.Num("move"),
                Jump = s.Num("jump"),
                AirJump = s.Num("airJump")
            };
            Json r = s.Find("reserve");
            if (r != null)
            {
                c.HasReserve = true;
                c.ReserveMaterial = MaterialAt(r["mat"]);
                c.ReserveMax = r.Num("max");
                c.ReserveRegen = r.Num("regen");
                r.Done();
            }
            s.Done();
            Json res = j.Find("resist");
            if (res != null)
                foreach (KeyValuePair<string, Json> kv in res.Members)
                {
                    if (!Enum.TryParse(kv.Key, true, out Element e) || e == Element.None)
                        throw kv.Value.Error("không có hệ '" + kv.Key + "'");
                    c.Resist[(int)e] = kv.Value.AsNumber();
                }
            Json sr = j.Find("statusResist");
            if (sr != null)
                foreach (KeyValuePair<string, Json> kv in sr.Members)
                    c.StatusResist[(int)StatusKey(kv.Key, kv.Value)] = kv.Value.AsNumber();
            j.Done();
            return c;
        }

        /// <summary>Bản dữ liệu mới có thêm nhân vật và trạng thái của module khác. Bản đang có không đổi.</summary>
        public GameModel With(IReadOnlyCollection<CharacterDef> characters, IReadOnlyCollection<StatusDef> statuses)
        {
            var m = (GameModel)MemberwiseClone();
            var who = new List<CharacterDef>(Characters);
            who.AddRange(characters);
            var states = new List<StatusDef>(Statuses);
            states.AddRange(statuses);
            if (states.Count > MaxStatuses) throw new ArgumentException("quá " + MaxStatuses + " trạng thái");
            m.Characters = who.ToArray();
            m.Statuses = states.ToArray();
            return m;
        }

        void LoadKits(Json root)
        {
            var list = new List<KitDef>();
            foreach (Json j in root["kits"].Items)
            {
                Json c = j["controls"], m = j["mobility"];
                var k = new KitDef
                {
                    Element = EnumOf<Element>(j["element"]),
                    Name = j.Str("name"),
                    Reach = j.Num("reach"),
                    ThrowMul = j.Num("throwMul"),
                    BotRange = j.Num("botRange"),
                    MobilityCost = m.Num("cost"),
                    MobilityCooldown = m.Num("cooldown"),
                    PrimaryText = c.Str("primary"),
                    SecondaryText = c.Str("secondary"),
                    MeleeText = c.Str("melee"),
                    MobilityText = c.Str("mobility")
                };
                m.Done();
                c.Done();
                Json t = j.Find("tuning");
                if (t != null)
                    foreach (KeyValuePair<string, Json> kv in t.Members) k.Tune(kv.Key, kv.Value.AsNumber());
                Json e = j.Find("effects");
                if (e != null)
                    foreach (KeyValuePair<string, Json> kv in e.Members) k.AddEffect(kv.Key, ReadBag(kv.Value));
                Json g = j.Find("grains");
                if (g != null)
                    foreach (KeyValuePair<string, Json> kv in g.Members) k.AddGrain(kv.Key, ReadGrainEffect(kv.Value));
                j.Done();
                list.Add(k);
            }
            root.Done();
            Kits = list.ToArray();
        }

        static GrainEffect ReadGrainEffect(Json h)
        {
            var fx = new GrainEffect
            {
                Damage = h.Num("damage", 0),
                ThrownMul = h.Num("thrownMul", 1),
                Push = h.Num("push", 0),
                Stun = h.Num("stun", 0),
                Cool = h.Bool("cool"),
                Element = ElementAt(h, "element", Element.None),
                Statuses = Doses(h.Find("status"))
            };
            h.Done();
            return fx;
        }

        /// <summary>Đọc một túi hiệu ứng; module khác cũng viết hiệu ứng của mình theo đúng mẫu trong kits.json.</summary>
        public EffectBag ReadBag(Json j)
        {
            var b = new EffectBag();
            Json v;
            if ((v = j.Find("cool")) != null)
            {
                b.Cool = new CoolSpec { R = Scaled.Read(v["r"]), Amount = Scaled.Read(v["amount"]) };
                v.Done();
            }
            if ((v = j.Find("heat")) != null)
            {
                b.Heat = new HeatSpec { R = Scaled.Read(v["r"]), Amount = Scaled.Read(v["amount"]) };
                v.Done();
            }
            if ((v = j.Find("carve")) != null)
            {
                b.Carve = new CarveSpec
                {
                    R = Scaled.Read(v["r"]),
                    Power = Scaled.Read(v["power"]),
                    Eject = v.Num("eject", 0),
                    Speed = Scaled.Read(v, "speed", 100)
                };
                v.Done();
            }
            if ((v = j.Find("force")) != null)
            {
                string d = v.Str("dir", "outward");
                if (d != "outward" && d != "inward" && d != "forward") throw v.Error("dir phải là outward, inward hoặc forward");
                b.Force = new ForceSpec
                {
                    R = Scaled.Read(v["r"]),
                    Push = Scaled.Read(v["push"]),
                    Lift = Scaled.Read(v, "lift", 0),
                    Forward = d == "forward",
                    Inward = d == "inward"
                };
                v.Done();
            }
            if ((v = j.Find("spawn")) != null)
            {
                b.Spawn = new SpawnSpec
                {
                    Material = MaterialAt(v["material"]),
                    Count = Scaled.Read(v["count"]),
                    R = Scaled.Read(v["r"]),
                    Life = Life(v, "life"),
                    Spray = v.Bool("spray"),
                    Speed = v.Num("speed", 80)
                };
                v.Done();
            }
            if ((v = j.Find("hit")) != null)
            {
                b.Hit = new HitSpec
                {
                    R = Scaled.Read(v["r"]),
                    Damage = Scaled.Read(v["damage"]),
                    Push = Scaled.Read(v, "push", 0),
                    Lift = Scaled.Read(v, "lift", 0),
                    Stun = v.Num("stun", .3),
                    Radial = v.Bool("radial", true)
                };
                Json st = v.Find("status");
                if (st != null)
                    foreach (KeyValuePair<string, Json> kv in st.Members)
                        b.Hit.Doses.Add((StatusKey(kv.Key, kv.Value), Scaled.Read(kv.Value)));
                v.Done();
            }
            j.Done();
            return b;
        }

        void LoadModes(Json root)
        {
            int[] Colors(Json j, string key)
            {
                IReadOnlyList<Json> a = j[key].Items;
                var r = new int[a.Count];
                for (int k = 0; k < r.Length; k++) r[k] = a[k].AsColor();
                return r;
            }
            double[] Four(Json j, string key)
            {
                double[] a = j.Numbers(key);
                if (a == null || a.Length != 4) throw j.Error("'" + key + "' phải có đúng 4 số");
                return a;
            }
            var m = new ModeRules { SlotColors = Colors(root, "slotColors"), TeamColors = Colors(root, "teamColors") };
            if (m.SlotColors.Length < 4 || m.TeamColors.Length < 4) throw root.Error("cần ít nhất 4 màu chỗ ngồi");
            Json d = root["duel"];
            m.DuelPlayerX = d.Num("playerX");
            m.DuelFoeX = d.Num("foeX");
            m.DuelDummyX = d.Num("dummyX");
            m.DuelThreeX = d.Numbers("threeX") ?? throw d.Error("thiếu 'threeX'");
            m.DuelRestartSeconds = d.Num("restartSeconds");
            d.Done();
            Json b = root["botArena"];
            m.ArenaX = Four(b, "x");
            m.ArenaFace = Four(b, "face");
            m.ArenaMaxSeconds = b.Num("maxSeconds");
            m.ArenaRestartSeconds = b.Num("restartSeconds");
            b.Done();
            var tools = new List<SandboxTool>();
            foreach (Json j in root["tools"].Items)
            {
                var t = new SandboxTool { Key = j.Str("key"), Name = j.Str("name"), Kind = EnumOf<SandboxToolKind>(j["kind"]) };
                if (t.Kind == SandboxToolKind.Pour || t.Kind == SandboxToolKind.Weight) t.Material = MaterialAt(j["material"]);
                t.Color = j.Color("color", t.Material != 0 ? Materials.Defs[t.Material].Color : 0xe9eaf4);
                j.Done();
                tools.Add(t);
            }
            m.Tools = tools.ToArray();
            root.Done();
            Modes = m;
        }

        void LoadArenas(Json root)
        {
            var list = new List<ArenaDef>();
            foreach (Json j in root["arenas"].Items)
            {
                var a = new ArenaDef
                {
                    Key = j.Str("key"),
                    Name = j.Str("name"),
                    From = j.Str("from", ""),
                    Settled = j.Bool("settled"),
                    Practice = j.Bool("practice")
                };
                var ops = new List<ArenaOp>();
                foreach (Json o in j["build"].Items)
                {
                    var p = new ArenaOp { Kind = EnumOf<ArenaOpKind>(o["op"]) };
                    if (p.Kind == ArenaOpKind.Box || p.Kind == ArenaOpKind.Heat)
                    {
                        double[] r = o.Numbers("rect");
                        if (r == null || r.Length != 4) throw o.Error("'rect' phải là [x0, y0, x1, y1]");
                        p.X0 = (int)r[0];
                        p.Y0 = (int)r[1];
                        p.X1 = (int)r[2];
                        p.Y1 = (int)r[3];
                    }
                    if (p.Kind == ArenaOpKind.Heat) p.Heat = o.Int("heat");
                    else p.Material = MaterialAt(o["material"]);
                    if (p.Kind == ArenaOpKind.Mound || p.Kind == ArenaOpKind.Cone)
                    {
                        p.Center = o.Int("center");
                        p.Half = o.Int("half");
                        p.Height = o.Int("height");
                        p.Base = o.Int("base");
                        p.OnlyEmpty = o.Bool("onlyEmpty");
                    }
                    o.Done();
                    ops.Add(p);
                }
                a.Ops = ops.ToArray();
                j.Done();
                list.Add(a);
            }
            foreach (ArenaDef a in list)
                if (a.From != "" && !list.Exists(x => x.Key == a.From))
                    throw root.Error("sân '" + a.Key + "' dựng từ '" + a.From + "' nhưng không có sân đó");
            root.Done();
            Arenas = list.ToArray();
        }
    }
}
