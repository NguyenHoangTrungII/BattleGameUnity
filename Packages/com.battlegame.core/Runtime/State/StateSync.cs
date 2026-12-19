using System;
using System.Collections.Generic;

namespace Battle.State
{
    /// <summary>
    /// Ghi và đọc bằng CÙNG một hàm: mỗi trường một dòng, nên không có chuyện ghi một đằng đọc một nẻo. Dùng cho trạng thái có
    /// nhiều trường lẻ (boss). Đang đọc thì gán vào biến, đang ghi thì chép biến ra.
    /// </summary>
    public sealed class StateSync
    {
        readonly StateWriter _w;
        readonly StateReader _r;
        public StateSync(StateWriter w) { _w = w; }
        public StateSync(StateReader r) { _r = r; }
        public bool Reading => _r != null;

        public void F64(ref double v, string label = "")
        {
            if (Reading) v = _r.F64(); else _w.F64(v, label);
        }

        public void I32(ref int v, string label = "")
        {
            if (Reading) v = _r.I32(); else _w.I32(v, label);
        }

        public void U8(ref byte v, string label = "")
        {
            if (Reading) v = _r.U8(); else _w.U8(v, label);
        }

        public void Bool(ref bool v, string label = "")
        {
            if (Reading) v = _r.Bool(); else _w.Bool(v, label);
        }

        public void Str(ref string v)
        {
            if (Reading) v = _r.Str(); else _w.Str(v ?? "");
        }

        /// <summary>Mảng có độ dài cố định, chép nguyên khối.</summary>
        public void Array<T>(T[] a, string label = "") where T : struct
        {
            if (Reading) _r.Array1(a); else _w.Array1(a, label);
        }

        /// <summary>
        /// Đối tượng có thể không có: ghi một cờ, có thì <paramref name="each"/> lo phần còn lại. Trả về đối tượng đang dùng.
        /// </summary>
        public T Maybe<T>(T item, Action<T> each, string label = "") where T : class, new()
        {
            bool has = item != null;
            Bool(ref has, label);
            if (!has) return null;
            if (Reading) item = new T();
            Enter(label);
            each(item);
            Leave();
            return item;
        }

        public void Maybe<T>(ref T item, Action<T> each, string label = "") where T : class, new() => item = Maybe(item, each, label);

        /// <summary>Độ dài của một danh sách: trả về số phần tử phải đọc hoặc ghi.</summary>
        public int Count(int n, string label = "")
        {
            I32(ref n, label + "#");
            return n;
        }

        public void Cells(List<int> cells, string label = "")
        {
            int n = Count(cells.Count, label);
            if (Reading) cells.Clear();
            for (int k = 0; k < n; k++)
            {
                int i = Reading ? 0 : cells[k];
                I32(ref i, label);
                if (Reading) cells.Add(i);
            }
        }

        /// <summary>Danh sách đối tượng: khi đọc thì tự tạo từng phần tử rồi gọi <paramref name="each"/> để điền.</summary>
        public void List<T>(List<T> list, Action<T> each, string label = "") where T : class, new()
        {
            int n = Count(list.Count, label);
            if (Reading) list.Clear();
            for (int k = 0; k < n; k++)
            {
                if (Reading) list.Add(new T());
                each(list[k]);
            }
        }

        readonly List<object> _shared = new List<object>();

        /// <summary>
        /// Đối tượng được trỏ tới từ nhiều chỗ: lần đầu gặp thì ghi cả nội dung, những lần sau chỉ ghi số thứ tự, nên đọc lại vẫn là cùng
        /// một đối tượng. null được giữ nguyên.
        /// </summary>
        public void Shared<T>(ref T item, Action<T> each) where T : class, new()
        {
            int at = item == null ? -1 : _shared.IndexOf(item);
            if (item != null && at < 0) at = _shared.Count;
            I32(ref at, "ref");
            if (at < 0)
            {
                item = null;
                return;
            }
            if (at < _shared.Count)
            {
                item = (T)_shared[at];
                return;
            }
            if (Reading) item = new T();
            _shared.Add(item);
            each(item);
        }

        public void Enter(string name) => _w?.Enter(name);
        public void Leave() => _w?.Leave();
    }
}
