using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Battle.Model
{
    /// <summary>Lỗi dữ liệu: luôn kèm tên file và đường dẫn tới trường sai.</summary>
    public sealed class ContentException : Exception { public ContentException(string where, string why) : base(where + ": " + why) { } }

    /// <summary>
    /// Bộ đọc JSON nhỏ cho file nội dung. Tự viết để Model không phụ thuộc gói ngoài (chạy cả ngoài Unity) và để báo lỗi
    /// đúng chỗ: thiếu trường, sai kiểu, hay gõ nhầm tên trường (trường thừa) đều báo kèm đường dẫn.
    /// </summary>
    public sealed class Json
    {
        enum Kind { Null, Bool, Number, String, Array, Object }

        Kind _kind;
        double _num;
        bool _bool;
        string _str;
        List<Json> _items;
        Dictionary<string, Json> _members;
        List<string> _keys;
        HashSet<string> _used;
        public string Path { get; private set; }

        // ---------------------------------------------------------------- đọc giá trị
        public bool IsArray => _kind == Kind.Array;
        public bool IsObject => _kind == Kind.Object;
        public ContentException Error(string why) => new ContentException(Path, why);

        public double AsNumber() => _kind == Kind.Number ? _num : throw Error("cần một số");

        public int AsInt()
        {
            double v = AsNumber();
            int i = (int)v;
            return i == v ? i : throw Error("cần số nguyên");
        }

        public string AsString() => _kind == Kind.String ? _str : throw Error("cần một chuỗi");
        public bool AsBool() => _kind == Kind.Bool ? _bool : throw Error("cần true hoặc false");
        public IReadOnlyList<Json> Items => _kind == Kind.Array ? _items : throw Error("cần một danh sách");

        /// <summary>Các trường theo đúng thứ tự viết trong file.</summary>
        public IEnumerable<KeyValuePair<string, Json>> Members
        {
            get
            {
                if (_kind != Kind.Object) throw Error("cần một đối tượng");
                foreach (string k in _keys)
                {
                    _used.Add(k);
                    yield return new KeyValuePair<string, Json>(k, _members[k]);
                }
            }
        }

        public bool Has(string key) => _kind == Kind.Object && _members.ContainsKey(key);

        public Json Find(string key)
        {
            if (_kind != Kind.Object) throw Error("cần một đối tượng");
            if (!_members.TryGetValue(key, out Json v)) return null;
            _used.Add(key);
            return v;
        }

        public Json this[string key] => Find(key) ?? throw Error("thiếu trường '" + key + "'");

        public double Num(string key) => this[key].AsNumber();
        public double Num(string key, double fallback) => Find(key)?.AsNumber() ?? fallback;
        public int Int(string key) => this[key].AsInt();
        public int Int(string key, int fallback) => Find(key)?.AsInt() ?? fallback;
        public string Str(string key) => this[key].AsString();
        public string Str(string key, string fallback) => Find(key)?.AsString() ?? fallback;

        /// <summary>"#rrggbb" → 0xRRGGBB.</summary>
        public int AsColor()
        {
            string s = AsString();
            return s.Length == 7 && s[0] == '#'
                && int.TryParse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)
                ? v
                : throw Error("màu phải có dạng \"#rrggbb\"");
        }

        public int Color(string key) => this[key].AsColor();
        public int Color(string key, int fallback) => Find(key)?.AsColor() ?? fallback;
        public bool Bool(string key, bool fallback = false) => Find(key)?.AsBool() ?? fallback;

        public string[] Strings(string key)
        {
            Json a = Find(key);
            if (a == null) return Array.Empty<string>();
            var r = new string[a.Items.Count];
            for (int k = 0; k < r.Length; k++) r[k] = a.Items[k].AsString();
            return r;
        }

        public double[] Numbers(string key)
        {
            Json a = Find(key);
            if (a == null) return null;
            var r = new double[a.Items.Count];
            for (int k = 0; k < r.Length; k++) r[k] = a.Items[k].AsNumber();
            return r;
        }

        /// <summary>Gọi sau khi đọc xong một đối tượng: còn trường nào chưa ai đọc tới nghĩa là gõ nhầm tên.</summary>
        public void Done()
        {
            if (_kind != Kind.Object) return;
            foreach (string k in _keys)
                if (!_used.Contains(k) && k[0] != '_') throw Error("không hiểu trường '" + k + "' (gõ nhầm tên?)");
        }

        // ---------------------------------------------------------------- phân tích văn bản
        public static Json Parse(string text, string file)
        {
            var p = new Parser(text, file);
            return p.Run();
        }

        sealed class Parser
        {
            readonly string _t;
            readonly string _file;
            int _i;

            public Parser(string t, string file)
            {
                _t = t;
                _file = file;
                if (_t.Length > 0 && _t[0] == '﻿') _i = 1;
            }

            ContentException Fail(string why)
            {
                int line = 1;
                for (int k = 0; k < _i && k < _t.Length; k++)
                    if (_t[k] == '\n') line++;
                return new ContentException(_file + " dòng " + line, why);
            }

            void Space()
            {
                while (_i < _t.Length && char.IsWhiteSpace(_t[_i])) _i++;
            }

            char Peek()
            {
                Space();
                return _i < _t.Length ? _t[_i] : throw Fail("file kết thúc đột ngột");
            }

            void Expect(char c)
            {
                if (Peek() != c) throw Fail("cần '" + c + "' nhưng gặp '" + _t[_i] + "'");
                _i++;
            }

            public Json Run()
            {
                Json v = Value(_file);
                Space();
                if (_i < _t.Length) throw Fail("thừa nội dung sau JSON");
                return v;
            }

            Json Value(string path)
            {
                char c = Peek();
                var v = new Json { Path = path };
                if (c == '{')
                {
                    _i++;
                    v._kind = Kind.Object;
                    v._members = new Dictionary<string, Json>();
                    v._keys = new List<string>();
                    v._used = new HashSet<string>();
                    if (Peek() == '}')
                    {
                        _i++;
                        return v;
                    }
                    while (true)
                    {
                        if (Peek() != '"') throw Fail("tên trường phải nằm trong dấu ngoặc kép");
                        string k = Text();
                        Expect(':');
                        if (v._members.ContainsKey(k)) throw Fail("trường '" + k + "' bị lặp");
                        v._members.Add(k, Value(path + " ▸ " + k));
                        v._keys.Add(k);
                        if (Peek() == ',')
                        {
                            _i++;
                            continue;
                        }
                        Expect('}');
                        return v;
                    }
                }
                if (c == '[')
                {
                    _i++;
                    v._kind = Kind.Array;
                    v._items = new List<Json>();
                    if (Peek() == ']')
                    {
                        _i++;
                        return v;
                    }
                    while (true)
                    {
                        v._items.Add(Value(path + "[" + v._items.Count + "]"));
                        if (Peek() == ',')
                        {
                            _i++;
                            continue;
                        }
                        Expect(']');
                        return v;
                    }
                }
                if (c == '"')
                {
                    v._kind = Kind.String;
                    v._str = Text();
                    return v;
                }
                if (c == 't' && Word("true"))
                {
                    v._kind = Kind.Bool;
                    v._bool = true;
                    return v;
                }
                if (c == 'f' && Word("false"))
                {
                    v._kind = Kind.Bool;
                    return v;
                }
                if (c == 'n' && Word("null")) return v;
                v._kind = Kind.Number;
                v._num = Number();
                return v;
            }

            bool Word(string w)
            {
                if (string.CompareOrdinal(_t, _i, w, 0, w.Length) != 0) throw Fail("giá trị lạ");
                _i += w.Length;
                return true;
            }

            string Text()
            {
                var b = new StringBuilder();
                _i++;
                while (true)
                {
                    if (_i >= _t.Length) throw Fail("chuỗi chưa đóng ngoặc kép");
                    char c = _t[_i++];
                    if (c == '"') return b.ToString();
                    if (c != '\\')
                    {
                        b.Append(c);
                        continue;
                    }
                    c = _i < _t.Length ? _t[_i++] : throw Fail("chuỗi chưa đóng ngoặc kép");
                    switch (c)
                    {
                        case 'n': b.Append('\n'); break;
                        case 't': b.Append('\t'); break;
                        case 'r': b.Append('\r'); break;
                        case 'b': b.Append('\b'); break;
                        case 'f': b.Append('\f'); break;
                        case 'u':
                            b.Append((char)int.Parse(_t.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            _i += 4;
                            break;
                        default: b.Append(c); break;
                    }
                }
            }

            // Số ≤ 15 chữ số và luỹ thừa 10 ≤ 22 tính bằng đúng một phép chia/nhân, nên ra cùng một double trên mọi nền tảng.
            double Number()
            {
                int s = _i;
                bool neg = false;
                if (_t[_i] == '-')
                {
                    neg = true;
                    _i++;
                }
                long m = 0;
                int digits = 0, exp = 0;
                bool dot = false, any = false;
                for (; _i < _t.Length; _i++)
                {
                    char c = _t[_i];
                    if (c >= '0' && c <= '9')
                    {
                        any = true;
                        if (m != 0 || c != '0') digits++;
                        if (digits <= 18) m = m * 10 + (c - '0');
                        if (dot) exp--;
                    }
                    else if (c == '.' && !dot) dot = true;
                    else break;
                }
                if (!any) throw Fail("giá trị lạ '" + _t[s] + "'");
                if (_i < _t.Length && (_t[_i] == 'e' || _t[_i] == 'E'))
                {
                    int e = _i + 1;
                    _i = e;
                    if (_i < _t.Length && (_t[_i] == '-' || _t[_i] == '+')) _i++;
                    while (_i < _t.Length && char.IsDigit(_t[_i])) _i++;
                    exp += int.Parse(_t.Substring(e, _i - e), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                }
                double v;
                if (digits <= 15 && exp >= -22 && exp <= 22) v = exp < 0 ? m / Pow10[-exp] : m * Pow10[exp];
                else v = double.Parse(_t.Substring(s, _i - s).TrimStart('-'), NumberStyles.Float, CultureInfo.InvariantCulture);
                return neg ? -v : v;
            }

            static readonly double[] Pow10 = { 1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16,
                1e17, 1e18, 1e19, 1e20, 1e21, 1e22 };
        }
    }
}
