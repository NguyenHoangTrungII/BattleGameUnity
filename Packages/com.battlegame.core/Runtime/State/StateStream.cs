using System;
using System.Collections.Generic;
using System.Text;

namespace Battle.State
{
    /// <summary>Phần trạng thái do một module sở hữu. Module tự ghi và tự đọc lại phần của mình.</summary>
    public interface IStateSection
    {
        string Name { get; }
        void Write(StateWriter w);
        void Read(StateReader r);
    }

    /// <summary>
    /// Ghi trạng thái thành dãy byte chuẩn hoá (little-endian, −0 thành 0, một dạng NaN duy nhất), nên hai máy hoặc hai
    /// ngôn ngữ ghi cùng một trạng thái thì ra cùng dãy byte. Nhãn chỉ dùng khi soi lỗi (Log khác null).
    /// </summary>
    public sealed class StateWriter
    {
        byte[] _buf = new byte[1 << 16];
        int _n;

        /// <summary>Khác null: ghi thêm từng dòng "đường.dẫn=giá trị" để so khác biệt bằng mắt.</summary>
        public List<string> Log;
        readonly List<string> _path = new List<string>();

        public int Length => _n;
        public void Clear() => _n = 0;

        public byte[] ToArray()
        {
            var a = new byte[_n];
            Array.Copy(_buf, a, _n);
            return a;
        }

        public ReadOnlySpan<byte> Span => new ReadOnlySpan<byte>(_buf, 0, _n);

        void Need(int k)
        {
            if (_n + k > _buf.Length) Array.Resize(ref _buf, Math.Max(_buf.Length * 2, _n + k));
        }

        void Note(string label, object v)
        {
            if (v is float f) v = (double)f;
            string text = v is double d ? d.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : v.ToString();
            Log.Add(string.Join(".", _path) + "." + label + "=" + text);
        }

        public void Enter(string name)
        {
            if (Log != null) _path.Add(name);
        }

        public void Leave()
        {
            if (Log != null) _path.RemoveAt(_path.Count - 1);
        }

        public void U8(int v, string label = "")
        {
            Need(1);
            _buf[_n++] = (byte)v;
            if (Log != null) Note(label, v);
        }

        public void Bool(bool v, string label = "") => U8(v ? 1 : 0, label);

        public void I32(int v, string label = "")
        {
            Put32(v);
            if (Log != null) Note(label, v);
        }

        public void F64(double v, string label = "")
        {
            if (v == 0) v = 0;
            long b = double.IsNaN(v) ? 0x7FF8000000000000L : BitConverter.DoubleToInt64Bits(v);
            Need(8);
            for (int k = 0; k < 8; k++) _buf[_n + k] = (byte)(b >> (8 * k));
            _n += 8;
            if (Log != null) Note(label, v);
        }

        public void F32(float v, string label = "")
        {
            if (v == 0) v = 0;
            Put32(BitConverter.SingleToInt32Bits(v));
            if (Log != null) Note(label, v);
        }

        void Put32(int v)
        {
            Need(4);
            unchecked
            {
                _buf[_n] = (byte)v;
                _buf[_n + 1] = (byte)(v >> 8);
                _buf[_n + 2] = (byte)(v >> 16);
                _buf[_n + 3] = (byte)(v >> 24);
            }
            _n += 4;
        }

        public void Str(string s)
        {
            byte[] a = Encoding.UTF8.GetBytes(s);
            I32(a.Length);
            Bytes(a);
        }

        public void Bytes(ReadOnlySpan<byte> a)
        {
            Need(a.Length);
            a.CopyTo(new Span<byte>(_buf, _n, a.Length));
            _n += a.Length;
        }

        /// <summary>Ghi nguyên mảng (ô lưới) — nhanh, không qua từng phần tử. Khi soi lỗi thì liệt kê từng ô khác 0.</summary>
        public void Array1<T>(T[] a, string label = "") where T : struct
        {
            Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<T>(a)));
            if (Log == null || label.Length == 0) return;
            for (int k = 0; k < a.Length; k++)
                if (!a[k].Equals(default(T))) Note(label + "[" + k + "]", a[k]);
        }

        public uint Hash() => HashBytes(Span);

        /// <summary>FNV-1a theo từ 32 bit.</summary>
        public static uint HashBytes(ReadOnlySpan<byte> a)
        {
            unchecked
            {
                uint h = 2166136261;
                ReadOnlySpan<uint> w = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(a);
                for (int k = 0; k < w.Length; k++) h = (h ^ w[k]) * 16777619;
                for (int k = w.Length * 4; k < a.Length; k++) h = (h ^ a[k]) * 16777619;
                return h ^ (uint)a.Length;
            }
        }

        public static uint HashArray<T>(T[] a) where T : struct =>
            HashBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<T>(a)));
    }

    public sealed class StateReader
    {
        readonly byte[] _buf;
        int _n;
        readonly int _end;
        public StateReader(byte[] data) : this(data, 0, data.Length) { }

        public StateReader(byte[] data, int start, int length)
        {
            _buf = data;
            _n = start;
            _end = start + length;
        }

        public int Position => _n;
        public bool AtEnd => _n >= _end;

        int Take(int k)
        {
            if (_n + k > _end) throw new InvalidOperationException("Đọc quá cuối bản chụp");
            int p = _n;
            _n += k;
            return p;
        }

        public byte U8() => _buf[Take(1)];
        public bool Bool() => U8() != 0;

        public int I32()
        {
            int p = Take(4);
            return _buf[p] | _buf[p + 1] << 8 | _buf[p + 2] << 16 | _buf[p + 3] << 24;
        }

        public double F64()
        {
            int p = Take(8);
            long b = 0;
            for (int k = 7; k >= 0; k--) b = b << 8 | _buf[p + k];
            return BitConverter.Int64BitsToDouble(b);
        }

        public float F32() => BitConverter.ToSingle(_buf, Take(4));

        public string Str()
        {
            int n = I32();
            return Encoding.UTF8.GetString(_buf, Take(n), n);
        }

        public StateReader Sub(int length) => new StateReader(_buf, Take(length), length);

        public void Array1<T>(T[] a) where T : struct
        {
            Span<byte> d = System.Runtime.InteropServices.MemoryMarshal.AsBytes(new Span<T>(a));
            new ReadOnlySpan<byte>(_buf, Take(d.Length), d.Length).CopyTo(d);
        }
    }
}
