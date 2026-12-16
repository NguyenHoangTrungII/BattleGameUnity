using System;
using System.Collections.Generic;

namespace Battle.Model
{
    public readonly struct StatusDose
    {
        public readonly Status Status;
        public readonly double Seconds;

        public StatusDose(Status s, double t)
        {
            Status = s;
            Seconds = t;
        }
    }

    public readonly struct LifeRange
    {
        public readonly int Min, Max;
        public readonly bool Set;

        public LifeRange(int a, int b)
        {
            Min = a;
            Max = b;
            Set = true;
        }
    }

    /// <summary>Hậu quả khi một hạt bay trúng võ sĩ: hạt của chất (materials.json) hoặc hạt do chiêu phóng ra.</summary>
    public sealed class GrainEffect
    {
        public double Damage, ThrownMul = 1, Push, Stun;
        public bool Cool;
        public Element Element = Element.None;
        public StatusDose[] Statuses = Array.Empty<StatusDose>();
    }

    public sealed class ContactRule
    {
        public int MinCells = 1;
        public double Dps;
        public double Move;
        public Element Element = Element.None;
        public StatusDose[] Statuses = Array.Empty<StatusDose>();
    }

    public sealed class FootingRule { public double Move = 1, Jump = 1; }

    public sealed class DecayRule
    {
        public byte To;
        public double Chance;
        public int Below;
        public int Heat = -1;
    }

    public sealed class EmitRule
    {
        public byte To;
        public double Chance;
        public LifeRange Life;
    }

    public sealed class CondenseRule
    {
        public byte To;
        public double Chance;
        public int MaxY;
    }

    /// <summary>Cách tô màu một ô. n = nhiễu 0..255 của ô đó; pattern = hoa văn riêng (vân gỗ, đinh tán…).</summary>
    public sealed class PaintRule
    {
        public double[] Rgb = { 128, 128, 128 }, Gain = { 1, 1, 1 }, Alt;
        public int Shift = -1, Bias, Alpha = 255, AlphaShift = -1;
        public string Pattern = "";
    }

    /// <summary>Một chất trong thế giới. Toàn bộ là dữ liệu; hành vi nằm ở module Matter và dựa vào các số này.</summary>
    public sealed class MaterialDef
    {
        public byte Id;
        public string Key, Name, Description;
        public int Color;
        public MaterialKind Kind;
        public double Hard, Weight, Cap, Span, Tens, HeatWeak, Brittle, Conduct, Cool, Density, MoveChance, Blow;
        public int Disperse, HeatSource;
        public bool Blocks, Shove, NoCrumble;
        public double TouchCool;                                        // > 0: dập được lõi lửa của đạn khi hạt chạm vào
        public GrainEffect GrainHit;
        public ContactRule Contact;
        public FootingRule Feet;
        public DecayRule Decay;
        public EmitRule Emit;
        public CondenseRule Condense;
        public PaintRule Paint;
    }

    /// <summary>Hai chất chạm nhau: A → ATo, B → BTo. A là bên đi kiểm hàng xóm.</summary>
    public sealed class ReactionDef
    {
        public string Id, Text;
        public byte A, B, ATo, BTo;
        public bool ChangesA, ChangesB;
        public int AHeat = -1, BHeat = -1;
        public LifeRange ALife, BLife;
        public double Chance = 1;
    }

    /// <summary>Một chất đổi trạng thái khi nóng quá ngưỡng.</summary>
    public sealed class TransitionDef
    {
        public string Id, Text;
        public byte Material, To;
        public int Above;
        public double Chance = 1;
        public LifeRange Life;
        public bool Releases;
        public byte Release;
    }

    /// <summary>
    /// Bảng tra vật chất dạng mảng phẳng theo mã chất, để vòng lặp hàng trăm nghìn ô đọc nhanh.
    /// Số cơ học làm tròn về float đúng như Float32Array của bản JS, nên kết quả so khớp được.
    /// </summary>
    public sealed class MaterialTable
    {
        public readonly MaterialDef[] Defs;
        public readonly int Count;
        public readonly byte[] Kind;
        public readonly double[] Hard, Weight, Cap, Span, Tens, HeatWeak, Brittle, Conduct, Cool, Density, MoveChance, Blow;
        public readonly int[] Disperse, HeatSource;
        public readonly bool[] Blocks, Shove, NoCrumble;
        public readonly ReactionDef[] Reactions;
        public readonly TransitionDef[] Transitions;
        /// <summary>[a * Count + b] → chỉ số phản ứng, −1 = không phản ứng.</summary>
        public readonly int[] ReactionOf;
        public readonly bool[] Reacts;
        public readonly int[] TransitionOf;
        readonly Dictionary<string, byte> _byKey = new Dictionary<string, byte>();

        public MaterialTable(MaterialDef[] defs, ReactionDef[] reactions, TransitionDef[] transitions)
        {
            Defs = defs;
            Count = defs.Length;
            Reactions = reactions;
            Transitions = transitions;
            double[] F(Func<MaterialDef, double> get)
            {
                var a = new double[Count];
                for (int k = 0; k < Count; k++) a[k] = (float)get(defs[k]);
                return a;
            }
            Hard = F(d => d.Hard);
            Weight = F(d => d.Weight);
            Cap = F(d => d.Cap);
            Span = F(d => d.Span);
            Tens = F(d => d.Tens);
            HeatWeak = F(d => d.HeatWeak);
            Brittle = F(d => d.Brittle);
            Conduct = F(d => d.Conduct);
            Cool = F(d => d.Cool);
            Density = F(d => d.Density);
            MoveChance = F(d => d.MoveChance);
            Blow = F(d => d.Blow);
            Kind = new byte[Count];
            Disperse = new int[Count];
            HeatSource = new int[Count];
            Blocks = new bool[Count];
            Shove = new bool[Count];
            NoCrumble = new bool[Count];
            for (int k = 0; k < Count; k++)
            {
                MaterialDef d = defs[k];
                Kind[k] = (byte)d.Kind;
                Disperse[k] = d.Disperse;
                HeatSource[k] = d.HeatSource;
                Blocks[k] = d.Blocks;
                Shove[k] = d.Shove;
                NoCrumble[k] = d.NoCrumble;
                _byKey.Add(d.Key, d.Id);
            }
            ReactionOf = new int[Count * Count];
            for (int k = 0; k < ReactionOf.Length; k++) ReactionOf[k] = -1;
            Reacts = new bool[Count];
            TransitionOf = new int[Count];
            for (int k = 0; k < Count; k++) TransitionOf[k] = -1;
            for (int k = 0; k < reactions.Length; k++)
            {
                ReactionOf[reactions[k].A * Count + reactions[k].B] = k;
                Reacts[reactions[k].A] = true;
            }
            for (int k = 0; k < transitions.Length; k++) TransitionOf[transitions[k].Material] = k;
        }

        public bool Has(string key) => _byKey.ContainsKey(key);

        public byte IdOf(string key) => _byKey.TryGetValue(key, out byte id)
            ? id
            : throw new ArgumentException("Chất '" + key + "' không có trong thế giới. Có: " + string.Join(", ", _byKey.Keys));
    }
}
