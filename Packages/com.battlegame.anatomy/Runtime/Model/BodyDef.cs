using System;
using System.Collections.Generic;
using Battle.Model;
using Battle.Numerics;

namespace Battle.Anatomy
{
    /// <summary>Số liệu bất biến của một khớp (skeleton.json).</summary>
    public sealed class JointDef
    {
        public JointId Id;
        public PartId Parent, Child;
        public Chain Chain;
        /// <summary>Chỗ gắn trên đoạn cha, đơn vị ô thế giới.</summary>
        public double AnchorX, AnchorY;
        public double Len, MinAngle, MaxAngle, Stiffness, Damping, BaseInertia;
        /// <summary>1 = đoạn treo xuống, −1 = đoạn dựng lên (đầu).</summary>
        public int GravitySign;
        /// <summary>Không có cơ: áo choàng bay theo quán tính và gió.</summary>
        public bool Passive;
        /// <summary>Góc khớp cha truyền sang bao nhiêu phần. null = không truyền.</summary>
        public double? DriveParent;
    }

    public sealed class PartDef
    {
        public PartId Id;
        public string Name;
        /// <summary>Khung lưới và điểm chốt, đơn vị ô thế giới.</summary>
        public double Width, Height, PivotX, PivotY;
        public PartId? Parent;
        /// <summary>Bán kính quanh khớp mà hai đoạn dính nhau, và khối lượng chuẩn để tính quán tính.</summary>
        public double SeamRadius, RefMass;
    }

    public enum Vital : byte { None, Brain, Heart, Lung, Spine }

    /// <summary>Một loại mô.</summary>
    public sealed class TissueDef
    {
        public string Name;
        /// <summary>Chịu nén, chịu kéo, độ cứng cản lưỡi.</summary>
        public double Weight, Cap, Tension, Hard;
        /// <summary>Nóng hết cỡ thì mất bao nhiêu phần sức bền; nóng tới đâu thì cháy.</summary>
        public double HeatWeakness, IgniteAt = 999;
        public double Flex, Cushion, Buoyancy;
        public bool Organic, Structural, Bleeds, Melts;
        public Vital Vital;
        /// <summary>Lòng bàn tay bám mô này chắc tới đâu, 0..1.</summary>
        public double Grip;
        /// <summary>Ngấm nước tối đa bao nhiêu trọng lượng.</summary>
        public double Soak;
    }

    /// <summary>Thể hình và màu áo của một nhân vật.</summary>
    public sealed class BuildDef
    {
        public string Key, Name;
        /// <summary>
        /// Hệ số cơ, tỉ lệ mỡ, hệ số xương, hệ số phổi. Thân được VẼ theo các số này nên khối lượng và sức khoẻ đổi theo.
        /// </summary>
        public double Muscle, Fat, Bone, Lung;
        public int Skin, Hair, HairLight, Tunic, Cloak, Trim, Boot, Eye;
    }

    /// <summary>Tay lấy được chất này khỏi địa hình thế nào.</summary>
    public enum TakeWay : byte { None, Scoop, Pry }

    /// <summary>Một loại vật chất của địa hình dưới mắt của cơ thể: đi có trơn không, có lún không, bốc được không.</summary>
    public sealed class GroundDef
    {
        public string Name;
        public double Friction, Sink;
        public bool Liquid, Gas, Hot;
        public TakeWay Take;
        /// <summary>Sức một tay tối thiểu để cạy (kg), trọng lượng một ô so với đá.</summary>
        public double PryKg, Weight;
        /// <summary>Bám chắc tới đâu khi bốc, 0..1.</summary>
        public double Grip;
        /// <summary>Khi đã nằm trong lòng bàn tay: tên và độ bám.</summary>
        public string ClumpName;
        public double ClumpGrip;
    }

    /// <summary>Mọi số liệu của cơ thể. Đọc một lần từ Resources/Battle/Body, dùng chung cho mọi trận.</summary>
    public sealed class BodyDef
    {
        public const int PartCount = 15, JointCount = 14;
        /// <summary>Mình thấp hơn đỉnh thân bao nhiêu khi đứng thẳng.</summary>
        public const double RootRestY = 8.6;

        public readonly JointDef[] Joints = new JointDef[JointCount];
        public readonly PartDef[] Parts = new PartDef[PartCount];
        public readonly TissueDef[] Tissues = new TissueDef[Tissue.Count];
        /// <summary>Theo mã chất của <see cref="GameModel"/>.</summary>
        public readonly GroundDef[] Ground;
        readonly Dictionary<string, BuildDef> _builds = new Dictionary<string, BuildDef>();
        readonly Dictionary<string, BodyPlan> _plans = new Dictionary<string, BodyPlan>();
        public readonly GraspRules Grasp;
        /// <summary>Hết sạch hơi thì còn bao nhiêu phần sức. Dưới khoảng 0,31 là chân không đỡ nổi người.</summary>
        public readonly double Breathless;
        /// <summary>
        /// Người đứng thẳng chỉ bước lên được bậc thấp. Tắt (bản JS): vai, đầu, đùi quệt vào mấu tường cũng nhấc cả người lên đó.
        /// </summary>
        public readonly bool OnlyLowSteps;
        /// <summary>Còn bao nhiêu phần sức với ngần này hơi (0..100), không bao giờ dưới <paramref name="atLeast"/>.</summary>
        internal double Stamina(double oxygen, double atLeast) => DMath.Clamp(oxygen / 100, DMath.Max(atLeast, Breathless), 1);

        public IEnumerable<BuildDef> Builds => _builds.Values;
        public bool HasBuild(string key) => _builds.ContainsKey(key);

        /// <summary>Bản vẽ thân của một thể hình, vẽ một lần rồi dùng lại.</summary>
        public BodyPlan Plan(string build, int dens = 2)
        {
            string key = build + "/" + dens;
            if (_plans.TryGetValue(key, out BodyPlan plan)) return plan;
            if (!_builds.TryGetValue(build, out BuildDef b))
                throw new ArgumentException("Không có thể hình '" + build + "'", nameof(build));
            return _plans[key] = new BodyPlan(this, b, dens);
        }

        public static BodyDef Load(IContentSource source, GameModel model)
        {
            Json At(string name) => Json.Parse(source.Read("Body/" + name), "Body/" + name + ".json");
            return new BodyDef(At("skeleton"), At("tissues"), At("builds"), At("grasp"), model);
        }

        BodyDef(Json skeleton, Json tissues, Json builds, Json grasp, GameModel model)
        {
            foreach (Json j in skeleton["joints"].Items)
            {
                JointDef d = ReadJoint(j);
                if (Joints[(int)d.Id] != null) throw j.Error("khớp '" + d.Id + "' khai báo hai lần");
                Joints[(int)d.Id] = d;
            }
            foreach (Json j in skeleton["parts"].Items)
            {
                PartDef d = ReadPart(j);
                if (Parts[(int)d.Id] != null) throw j.Error("đoạn thân '" + d.Id + "' khai báo hai lần");
                Parts[(int)d.Id] = d;
            }
            Breathless = Within(skeleton, "breathless", 0, 1);
            OnlyLowSteps = skeleton.Bool("onlyLowSteps");
            skeleton.Done();
            if (Array.IndexOf(Joints, null) >= 0) throw skeleton["joints"].Error("thiếu khớp " + (JointId)Array.IndexOf(Joints, null));
            if (Array.IndexOf(Parts, null) >= 0) throw skeleton["parts"].Error("thiếu đoạn thân " + (PartId)Array.IndexOf(Parts, null));

            foreach (Json j in tissues["tissues"].Items)
            {
                int id = Array.IndexOf(Tissue.Keys, j.Str("key"));
                if (id < 0) throw j["key"].Error("không có loại mô '" + j.Str("key") + "'");
                Tissues[id] = ReadTissue(j);
            }
            tissues.Done();
            if (Array.IndexOf(Tissues, null) >= 0)
                throw tissues["tissues"].Error("thiếu mô '" + Tissue.Keys[Array.IndexOf(Tissues, null)] + "'");

            foreach (Json j in builds["builds"].Items)
            {
                BuildDef b = ReadBuild(j);
                if (_builds.ContainsKey(b.Key)) throw j.Error("thể hình '" + b.Key + "' khai báo hai lần");
                _builds.Add(b.Key, b);
            }
            builds.Done();

            Ground = new GroundDef[model.Materials.Count];
            foreach (Json j in grasp["ground"].Items)
            {
                byte mat = model.MaterialAt(j["mat"]);
                Ground[mat] = ReadGround(j);
            }
            for (int m = 0; m < Ground.Length; m++)
                if (Ground[m] == null) Ground[m] = new GroundDef { Name = model.Materials.Defs[m].Name, Friction = .85, Weight = .6 };
            Grasp = new GraspRules(grasp["hands"]);
            grasp.Done();
        }

        static T Id<T>(Json j) where T : struct, Enum
        {
            string s = j.AsString();
            return s.Length > 0 && Enum.TryParse(char.ToUpperInvariant(s[0]) + s.Substring(1), out T v)
                ? v
                : throw j.Error("không hiểu '" + s + "'");
        }

        static JointDef ReadJoint(Json j)
        {
            double[] anchor = j.Numbers("anchor");
            var d = new JointDef
            {
                Id = Id<JointId>(j["id"]),
                Parent = Id<PartId>(j["parent"]),
                Child = Id<PartId>(j["child"]),
                Chain = Id<Chain>(j["chain"]),
                AnchorX = anchor[0],
                AnchorY = anchor[1],
                Len = j.Num("len"),
                MinAngle = j.Num("min"),
                MaxAngle = j.Num("max"),
                Stiffness = j.Num("stiffness"),
                Damping = j.Num("damping"),
                BaseInertia = j.Num("inertia"),
                GravitySign = j.Int("gravity"),
                Passive = j.Bool("passive"),
                DriveParent = j.Find("driveParent")?.AsNumber()
            };
            if (d.Len <= 0 || d.BaseInertia <= 0) throw j.Error("len và inertia phải dương");
            j.Done();
            return d;
        }

        static PartDef ReadPart(Json j)
        {
            double[] size = j.Numbers("size");
            double[] pivot = j.Numbers("pivot");
            var d = new PartDef
            {
                Id = Id<PartId>(j["id"]),
                Name = j.Str("name"),
                Width = size[0],
                Height = size[1],
                PivotX = pivot[0],
                PivotY = pivot[1],
                Parent = j.Has("parent") ? Id<PartId>(j["parent"]) : (PartId?)null,
                SeamRadius = j.Num("seam", 0),
                RefMass = j.Num("mass")
            };
            j.Done();
            return d;
        }

        static TissueDef ReadTissue(Json j)
        {
            var d = new TissueDef
            {
                Name = j.Str("name"),
                Weight = j.Num("weight", 0),
                Cap = j.Num("cap", 0),
                Tension = j.Num("tension", 0),
                Hard = j.Num("hard", 0),
                HeatWeakness = j.Num("heatWeakness", 0),
                IgniteAt = j.Num("igniteAt", 999),
                Flex = j.Num("flex", 0),
                Cushion = j.Num("cushion", 0),
                Buoyancy = j.Num("buoyancy", 0),
                Organic = j.Bool("organic"),
                Structural = j.Bool("structural"),
                Bleeds = j.Bool("bleeds"),
                Melts = j.Bool("melts"),
                Vital = j.Has("vital") ? Id<Vital>(j["vital"]) : Vital.None,
                Grip = j.Num("grip", .65),
                Soak = j.Num("soak", 0)
            };
            j.Str("key");
            j.Done();
            return d;
        }

        static double Within(Json j, string key, double min, double max)
        {
            double v = j.Num(key);
            return v >= min && v <= max ? v : throw j[key].Error("phải từ " + min + " tới " + max);
        }

        static BuildDef ReadBuild(Json j)
        {
            var b = new BuildDef
            {
                Key = j.Str("key"),
                Name = j.Str("name"),
                Muscle = Within(j, "muscle", .55, 1.8),
                Fat = Within(j, "fat", 0, 1.25),
                Bone = Within(j, "bone", .65, 1.75),
                Lung = Within(j, "lung", .55, 1.65),
                Skin = j.Color("skin"),
                Hair = j.Color("hair"),
                HairLight = j.Color("hairLight"),
                Tunic = j.Color("tunic"),
                Cloak = j.Color("cloak"),
                Trim = j.Color("trim"),
                Boot = j.Color("boot"),
                Eye = j.Color("eye")
            };
            j.Done();
            return b;
        }

        static GroundDef ReadGround(Json j)
        {
            string name = j.Str("name");
            var g = new GroundDef
            {
                Name = name,
                Friction = (float)j.Num("friction", .85),               // bảng của bản JS là số thực 32 bit
                Sink = (float)j.Num("sink", 0),
                Liquid = j.Bool("liquid"),
                Gas = j.Bool("gas"),
                Hot = j.Bool("hot"),
                Take = j.Has("take") ? Id<TakeWay>(j["take"]) : TakeWay.None,
                PryKg = j.Num("pryKg", 0),
                Weight = j.Num("weight", .6),
                Grip = j.Num("grip", .5),
                ClumpName = j.Str("clumpName", name),
                ClumpGrip = j.Num("clumpGrip", j.Num("grip", .5))
            };
            j.Done();
            return g;
        }
    }
}
