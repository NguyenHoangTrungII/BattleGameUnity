using System;
using System.Collections.Generic;

namespace Battle.Ecs
{
    internal interface IEventQueue { void Clear(); }

    /// <summary>
    /// Hàng đợi sự kiện một chiều: system ghi trong tick, nơi khác (hiển thị, âm thanh, mạng, nhật ký) đọc sau tick.
    /// Mô phỏng không bao giờ đọc lại sự kiện hiển thị, nên vẽ nhiều hay ít không đổi kết quả trận đấu.
    /// </summary>
    public sealed class EventQueue<T> : IEventQueue where T : struct
    {
        readonly List<T> _items = new List<T>(64);

        public int Count => _items.Count;
        public T this[int index] => _items[index];
        public List<T>.Enumerator GetEnumerator() => _items.GetEnumerator();
        /// <summary>Tắt ghi khi không ai đọc (server, chạy kiểm thử): không tốn bộ nhớ.</summary>
        public bool Enabled { get; set; } = true;

        public void Emit(in T item)
        {
            if (Enabled) _items.Add(item);
        }

        public void Clear() => _items.Clear();
    }
}
