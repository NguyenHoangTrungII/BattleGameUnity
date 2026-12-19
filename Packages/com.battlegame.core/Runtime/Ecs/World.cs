using System;
using System.Collections.Generic;

namespace Battle.Ecs
{
    /// <summary>
    /// Một thế giới ECS: thực thể, kho component, tài nguyên dùng chung và hàng đợi sự kiện. Không có biến toàn cục: chạy được
    /// nhiều thế giới cạnh nhau (nhiều phòng trên server, test song song).
    /// </summary>
    public sealed class World
    {
        readonly Dictionary<Type, IComponentPool> _pools = new Dictionary<Type, IComponentPool>();
        readonly List<IComponentPool> _poolList = new List<IComponentPool>();
        readonly Dictionary<Type, object> _resources = new Dictionary<Type, object>();
        readonly Dictionary<Type, IEventQueue> _events = new Dictionary<Type, IEventQueue>();
        int[] _versions = new int[64];
        readonly Stack<int> _free = new Stack<int>();
        int _next = 1;                                                  // mã 0 để dành cho Entity.None

        public int AliveCount { get; private set; }

        /// <summary>Vừa dọn sạch để vào ván mới hoặc nạp bản chụp: module giữ trạng thái ngoài component thì xoá theo.</summary>
        public event Action Cleared;

        // ---------------------------------------------------------------- thực thể
        public Entity Create()
        {
            int id = _free.Count > 0 ? _free.Pop() : _next++;
            if (id >= _versions.Length) Array.Resize(ref _versions, _versions.Length * 2);
            _versions[id] = Math.Abs(_versions[id]) + 1;                // dương = đang sống, âm = đã huỷ
            AliveCount++;
            return new Entity(id, _versions[id]);
        }

        public bool IsAlive(Entity e) => e.Version > 0 && e.Id < _versions.Length && _versions[e.Id] == e.Version;

        /// <summary>Huỷ ngay thực thể và mọi component của nó. Đừng gọi khi đang duyệt một kho có thực thể này.</summary>
        public void Destroy(Entity e)
        {
            if (!IsAlive(e)) return;
            for (int k = 0; k < _poolList.Count; k++) _poolList[k].Remove(e);
            _versions[e.Id] = -e.Version;
            _free.Push(e.Id);
            AliveCount--;
        }

        /// <summary>Huỷ mọi thực thể (tài nguyên và system giữ nguyên).</summary>
        public void Clear()
        {
            for (int k = 0; k < _poolList.Count; k++) _poolList[k].Clear();
            for (int id = 1; id < _next; id++)
                if (_versions[id] > 0)
                {
                    _versions[id] = -_versions[id];
                    _free.Push(id);
                }
            AliveCount = 0;
            Cleared?.Invoke();
        }

        // ---------------------------------------------------------------- component
        public ComponentPool<T> Pool<T>() where T : struct
        {
            if (_pools.TryGetValue(typeof(T), out IComponentPool p)) return (ComponentPool<T>)p;
            var pool = new ComponentPool<T>();
            _pools.Add(typeof(T), pool);
            _poolList.Add(pool);
            return pool;
        }

        public ref T Add<T>(Entity e, in T value) where T : struct
        {
            if (!IsAlive(e)) throw new InvalidOperationException("Thực thể " + e + " không còn sống");
            return ref Pool<T>().Add(e, value);
        }

        public ref T Get<T>(Entity e) where T : struct => ref Pool<T>().Get(e);
        public bool Has<T>(Entity e) where T : struct => Pool<T>().Has(e);
        public bool Remove<T>(Entity e) where T : struct => Pool<T>().Remove(e);

        // ---------------------------------------------------------------- tài nguyên (một bản cho cả thế giới)
        public T Resource<T>() where T : class
        {
            if (_resources.TryGetValue(typeof(T), out object r)) return (T)r;
            throw new InvalidOperationException("Thế giới chưa có tài nguyên " + typeof(T).Name
                + " — module cung cấp nó đã được cài chưa?");
        }

        public bool HasResource<T>() where T : class => _resources.ContainsKey(typeof(T));

        public T SetResource<T>(T value) where T : class
        {
            _resources[typeof(T)] = value ?? throw new ArgumentNullException(nameof(value));
            return value;
        }

        // ---------------------------------------------------------------- sự kiện
        public EventQueue<T> Events<T>() where T : struct
        {
            if (_events.TryGetValue(typeof(T), out IEventQueue q)) return (EventQueue<T>)q;
            var n = new EventQueue<T>();
            _events.Add(typeof(T), n);
            return n;
        }

        public void ClearEvents()
        {
            foreach (IEventQueue q in _events.Values) q.Clear();
        }
    }
}
