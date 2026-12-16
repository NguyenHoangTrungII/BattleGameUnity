using System.Collections.Generic;
using Battle.Model;

namespace Battle.Bosses
{
    /// <summary>
    /// Bảng số của một boss ở một độ khó: lấy <c>numbers</c> chung, số nào độ khó có ghi thì thay. Đọc một số không có, hoặc để thừa
    /// một số không ai đọc, đều báo lỗi lúc khởi động.
    /// </summary>
    public sealed class NumberTable
    {
        readonly Dictionary<string, double> _all = new Dictionary<string, double>();
        readonly HashSet<string> _read = new HashSet<string>();
        readonly string _where;
        public NumberTable(string where) { _where = where; }
        public void Set(string key, double v) => _all[key] = v;

        public double this[string key]
        {
            get
            {
                _read.Add(key);
                return _all.TryGetValue(key, out double v) ? v : throw new ContentException(_where, "thiếu số '" + key + "'");
            }
        }

        public double Or(string key, double otherwise)
        {
            _read.Add(key);
            return _all.TryGetValue(key, out double v) ? v : otherwise;
        }

        public void Done()
        {
            foreach (string k in _all.Keys)
                if (!_read.Contains(k)) throw new ContentException(_where, "không ai đọc tới số '" + k + "' (gõ nhầm tên?)");
        }
    }

    /// <summary>Những số mà engine boss đọc. Mỗi boss có lớp con chứa số riêng của đòn.</summary>
    public class BossNumbers
    {
        /// <summary>Nhịp ra đòn.</summary>
        public readonly double Tempo;
        /// <summary>Sát thương nhân lên khi Lõi hở, và hở bao lâu sau khi rơi đập đất.</summary>
        public readonly double VulnMul, StaggerTime;
        /// <summary>Còn từng này chân trở xuống thì mất treo.</summary>
        public readonly double DropAt;
        /// <summary>Giây mọc lại một chân, và chân với xa quá mức này thì bước.</summary>
        public readonly double Regrow, StepReach;
        /// <summary>Phần sát thương lọt qua giáp khi Lõi chưa hở; GuardDown dùng khi nằm đất (NaN = như Guard).</summary>
        public readonly double Guard, GuardDown;

        public BossNumbers(NumberTable t, ArmorRule armor)
        {
            Tempo = t.Or("tempo", 1);
            VulnMul = t.Or("vulnMul", 1.4);
            StaggerTime = t.Or("staggerTime", 2.8);
            DropAt = t.Or("dropAt", 2);
            Regrow = t.Or("regrow", 4.2);
            StepReach = t.Or("stepReach", 138);
            Guard = t.Or("guard", armor.Guard);
            GuardDown = t.Or("guardDown", double.NaN);
        }
    }
}
