using System;
using System.Collections.Generic;

namespace Battle.Model
{
    public sealed class ElementDef
    {
        public Element Id;
        public string Key, Name, Role;
        public string[] Rules;
        public bool Planned;
        /// <summary>Màu 0xRRGGBB: màu chính và màu sáng (tia lửa, vòng).</summary>
        public int Color, Glow;
        /// <summary>Các chất hệ này nắm được, và cùng thông tin đó dạng bảng tra [mã chất].</summary>
        public byte[] Affinity;
        public bool[] Holds;
    }

    /// <summary>Trạng thái trên võ sĩ. Phần "mỗi khung làm gì thêm" là mã (StatusStage); phần còn lại là số ở đây.</summary>
    public sealed class StatusDef
    {
        public Status Id;
        public string Key, Name;
        public int Color;
        public double Dps, MaxSeconds = 99;
        public Element Element = Element.Neutral;
        public double Move = 1, Gravity = 1, Jump = 1, FireTaken = 1, Knock = 1;
        public Status[] Cures = Array.Empty<Status>(), BlockedBy = Array.Empty<Status>();
        public StatusDose[] Implies = Array.Empty<StatusDose>();
    }

    /// <summary>Nhân vật = chỉ số + hệ + kháng. Làm được gì là do kit của hệ đó.</summary>
    public sealed class CharacterDef
    {
        public int Index, Color, Accent;
        public string Key, Name, Title;
        public Element Element;
        public bool Hidden;
        public double Hp, Mana, ManaRegen, Move, Jump, AirJump, Knock = 1;
        public bool HasReserve;
        public byte ReserveMaterial;
        public double ReserveMax, ReserveRegen;
        /// <summary>Hệ số sát thương nhận vào theo hệ (1 = bình thường).</summary>
        public double[] Resist = { 1, 1, 1, 1, 1, 1, 1 };
        public double[] StatusResist = Ones(GameModel.MaxStatuses);

        static double[] Ones(int n)
        {
            var a = new double[n];
            for (int k = 0; k < n; k++) a[k] = 1;
            return a;
        }
    }

    /// <summary>Dữ liệu của một bộ kỹ năng (kits.json). Cơ chế nằm ở lớp kit trong module Elements, mọi con số đọc từ đây.</summary>
    public sealed class KitDef
    {
        public Element Element;
        public string Name;
        public double Reach, ThrowMul, MobilityCost, MobilityCooldown, BotRange;
        public string PrimaryText, SecondaryText, MeleeText, MobilityText;

        readonly Dictionary<string, double> _tuning = new Dictionary<string, double>();
        readonly Dictionary<string, EffectBag> _effects = new Dictionary<string, EffectBag>();
        readonly Dictionary<string, GrainEffect> _grains = new Dictionary<string, GrainEffect>();
        readonly HashSet<string> _read = new HashSet<string>();
        internal void Tune(string key, double v) => _tuning.Add(key, v);
        internal void AddEffect(string key, EffectBag b) => _effects.Add(key, b);
        internal void AddGrain(string key, GrainEffect g) => _grains.Add(key, g);

        T Need<T>(Dictionary<string, T> from, string group, string key)
        {
            _read.Add(group + " ▸ " + key);
            return from.TryGetValue(key, out T v)
                ? v
                : throw new ContentException("kits.json ▸ " + Element, "thiếu " + group + " '" + key + "'");
        }

        /// <summary>
        /// Số chỉnh được. Kit đọc hết trong hàm dựng: thiếu số nào thì báo ngay lúc khởi động, không đợi tới lúc tung chiêu.
        /// </summary>
        public double Number(string key) => Need(_tuning, "tuning", key);
        /// <summary>Túi hiệu ứng có tên.</summary>
        public EffectBag Effect(string key) => Need(_effects, "effects", key);
        /// <summary>Hậu quả của loại hạt mà kit này phóng ra.</summary>
        public GrainEffect Grain(string key) => Need(_grains, "grains", key);

        /// <summary>Mục nào trong JSON không kit nào đọc tới (thường là gõ nhầm tên).</summary>
        public IEnumerable<string> Unread()
        {
            foreach (string k in _tuning.Keys)
                if (!_read.Contains("tuning ▸ " + k)) yield return "tuning ▸ " + k;
            foreach (string k in _effects.Keys)
                if (!_read.Contains("effects ▸ " + k)) yield return "effects ▸ " + k;
            foreach (string k in _grains.Keys)
                if (!_read.Contains("grains ▸ " + k)) yield return "grains ▸ " + k;
        }
    }
}
