using System;
using System.Collections.Generic;

namespace Battle.Ecs
{
    /// <summary>Đồng hồ của một tick: số khung và độ dài bước (luôn cố định, xem <see cref="Modules.Engine.TickSeconds"/>).</summary>
    public readonly struct Tick
    {
        public readonly int Frame;
        public readonly double Dt;

        public Tick(int frame, double dt)
        {
            Frame = frame;
            Dt = dt;
        }
    }

    /// <summary>Hệ thống = cơ chế. Đọc/ghi component và tài nguyên; không giữ trạng thái trận đấu trong chính nó.</summary>
    public interface ISystem { void Update(in Tick tick); }

    /// <summary>Một công đoạn chạy cho TỪNG thực thể. Trả về false = dừng các công đoạn sau cho thực thể này trong tick này.</summary>
    public interface IEntityStage { bool Run(Entity e, in Tick tick); }

    /// <summary>
    /// Dây chuyền theo thực thể: chạy hết mọi công đoạn cho thực thể 1, rồi tới thực thể 2…
    /// Dùng khi các công đoạn của một thân phải liền mạch (đi → va chạm → húc trúng người khác), như bản JS.
    /// Mỗi công đoạn vẫn là một lớp nhỏ, thêm/bớt được từ module khác.
    /// </summary>
    public sealed class EntityPipeline<TKey> : ISystem where TKey : struct
    {
        readonly ComponentPool<TKey> _pool;
        readonly List<(int order, IEntityStage stage)> _stages = new List<(int, IEntityStage)>();

        public EntityPipeline(World world) { _pool = world.Pool<TKey>(); }

        /// <summary>order nhỏ chạy trước; bằng nhau thì theo thứ tự thêm.</summary>
        public EntityPipeline<TKey> Add(int order, IEntityStage stage)
        {
            int k = _stages.Count;
            while (k > 0 && _stages[k - 1].order > order) k--;
            _stages.Insert(k, (order, stage));
            return this;
        }

        public void Update(in Tick tick)
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                Entity e = _pool[i];
                for (int k = 0; k < _stages.Count; k++)
                    if (!_stages[k].stage.Run(e, tick)) break;
            }
        }

        public IEnumerable<string> Describe()
        {
            foreach ((int order, IEntityStage stage) s in _stages) yield return s.stage.GetType().Name;
        }
    }

    /// <summary>
    /// Thứ tự cố định của một tick. Module chỉ chọn pha và vị trí trong pha, không gọi module khác.
    /// Chừa khoảng cách giữa các pha để module sau này (vũ khí, thân giải phẫu, boss) chen vào được.
    /// </summary>
    public static class Phase
    {
        public const int Command = 100;                                 // lệnh của người chơi / mạng
        public const int Actor = 200;                                   // nhân vật: chỉ số, trạng thái, di chuyển, chạm môi trường
        public const int Ability = 300;                                 // tay, chiêu, bot, giành quyền điều khiển
        public const int Projectile = 400;                              // đạn bay
        public const int Field = 500;                                   // trường lực (gió)
        public const int Rigid = 600;                                   // khối rắn
        public const int Grain = 700;                                   // hạt rời đang bay
        public const int Cell = 800;                                    // ô: rơi, chảy, cháy, nhiệt, phản ứng
        public const int Structure = 900;                               // kết cấu: tải, mỏi, sập
        public const int Rules = 1000;                                  // luật ván đấu
        public const int Commit = 1100;                                 // chốt tick: ô ngủ, thống kê
    }

    public sealed class Schedule
    {
        readonly List<(int phase, int order, string owner, ISystem system)> _items = new List<(int, int, string, ISystem)>();

        public void Add(int phase, ISystem system, string owner, int order = 0)
        {
            int k = _items.Count;
            while (k > 0 && (_items[k - 1].phase > phase || (_items[k - 1].phase == phase && _items[k - 1].order > order))) k--;
            _items.Insert(k, (phase, order, owner, system));
        }

        /// <summary>Đọc lại đồng hồ trước mỗi system: system ở pha Command thấy khung N, các pha sau thấy khung N+1.</summary>
        public void Run(Modules.SimClock clock, double dt)
        {
            for (int k = 0; k < _items.Count; k++)
            {
                _items[k].system.Update(new Tick(clock.Frame, dt));
                Probe?.Invoke(_items[k].phase, _items[k].system);
            }
        }

        /// <summary>Gọi sau mỗi system: để đo thời gian từng phần hoặc tìm system làm lệch kết quả. Bình thường để null.</summary>
        public Action<int, ISystem> Probe;

        /// <summary>Danh sách system đúng thứ tự chạy — dùng cho tài liệu và công cụ soi.</summary>
        public IEnumerable<(int phase, string owner, ISystem system)> Items()
        {
            foreach (var i in _items) yield return (i.phase, i.owner, i.system);
        }
    }
}
