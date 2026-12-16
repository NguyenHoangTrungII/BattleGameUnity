using System;

namespace Battle.Ecs
{
    internal interface IComponentPool
    {
        Type Type { get; }
        bool Has(Entity e);
        bool Remove(Entity e);
        void Clear();
    }

    /// <summary>
    /// Kho của một loại component.
    /// <para>• Ô nhớ chia trang cố định, đánh theo Entity.Id: <c>ref T</c> lấy ra không bao giờ bị dời chỗ khi thêm thực thể mới.</para>
    /// <para>• Danh sách <see cref="Entities"/> giữ đúng thứ tự thêm vào, xoá cũng không xáo thứ tự: duyệt luôn tất định.</para>
    /// </summary>
    public sealed class ComponentPool<T> : IComponentPool where T : struct
    {
        const int PageBits = 6, PageSize = 1 << PageBits, PageMask = PageSize - 1;

        T[][] _pages = new T[4][];
        int[][] _versions = new int[4][];
        Entity[] _order = new Entity[16];
        int _count;

        public Type Type => typeof(T);
        public int Count => _count;

        /// <summary>Mọi thực thể có component này, theo thứ tự thêm vào. Không thêm/xoá component loại này trong lúc duyệt.</summary>
        public ReadOnlySpan<Entity> Entities => new ReadOnlySpan<Entity>(_order, 0, _count);
        public Entity this[int index] => _order[index];

        public bool Has(Entity e)
        {
            int p = e.Id >> PageBits;
            return e.Version != 0 && p < _versions.Length && _versions[p] != null && _versions[p][e.Id & PageMask] == e.Version;
        }

        public ref T Get(Entity e)
        {
            if (!Has(e)) throw new InvalidOperationException("Thực thể " + e + " không có component " + typeof(T).Name);
            return ref _pages[e.Id >> PageBits][e.Id & PageMask];
        }

        public ref T Add(Entity e, in T value)
        {
            if (e.IsNone) throw new ArgumentException("Không gắn component vào Entity.None");
            if (Has(e)) throw new InvalidOperationException("Thực thể " + e + " đã có component " + typeof(T).Name);
            int p = e.Id >> PageBits;
            if (p >= _pages.Length)
            {
                int n = Math.Max(_pages.Length * 2, p + 1);
                Array.Resize(ref _pages, n);
                Array.Resize(ref _versions, n);
            }
            if (_pages[p] == null)
            {
                _pages[p] = new T[PageSize];
                _versions[p] = new int[PageSize];
            }
            _pages[p][e.Id & PageMask] = value;
            _versions[p][e.Id & PageMask] = e.Version;
            if (_count == _order.Length) Array.Resize(ref _order, _count * 2);
            _order[_count++] = e;
            return ref _pages[p][e.Id & PageMask];
        }

        public bool Remove(Entity e)
        {
            if (!Has(e)) return false;
            _pages[e.Id >> PageBits][e.Id & PageMask] = default;
            _versions[e.Id >> PageBits][e.Id & PageMask] = 0;
            int k = Array.IndexOf(_order, e, 0, _count);
            _count--;
            Array.Copy(_order, k + 1, _order, k, _count - k);
            return true;
        }

        public void Clear()
        {
            for (int k = 0; k < _count; k++)
            {
                Entity e = _order[k];
                _pages[e.Id >> PageBits][e.Id & PageMask] = default;
                _versions[e.Id >> PageBits][e.Id & PageMask] = 0;
            }
            _count = 0;
        }

        /// <summary>Sắp lại thứ tự duyệt bằng sắp xếp ỔN ĐỊNH (phần tử bằng nhau giữ nguyên thứ tự) — cần cho tất định.</summary>
        public void StableSort(Func<Entity, Entity, int> compare)
        {
            for (int i = 1; i < _count; i++)                            // chèn: danh sách gần như luôn đã đúng thứ tự từ khung trước
            {
                Entity e = _order[i];
                int j = i - 1;
                while (j >= 0 && compare(_order[j], e) > 0)
                {
                    _order[j + 1] = _order[j];
                    j--;
                }
                _order[j + 1] = e;
            }
        }
    }
}
