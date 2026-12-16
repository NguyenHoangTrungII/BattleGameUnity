using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.State;

namespace Battle.Modules
{
    /// <summary>
    /// Một engine module (vật chất, võ sĩ, chiêu…). Module khai mình cần ai, rồi cài tài nguyên, system và phần trạng thái của mình.
    /// Module dưới không biết module trên: cần gọi ngược lên thì module dưới đặt ra một "cổng" (interface) và module trên cài vào.
    /// </summary>
    public interface IEngineModule
    {
        string Name { get; }
        /// <summary>Tên các module phải được cài trước. Thiếu hoặc vòng lặp → báo lỗi ngay lúc dựng, không đợi tới lúc chơi.</summary>
        IReadOnlyList<string> Requires { get; }
        void Install(ModuleContext ctx);
    }

    public sealed class ModuleContext
    {
        readonly Engine _engine;
        readonly string _owner;

        internal ModuleContext(Engine engine, string owner)
        {
            _engine = engine;
            _owner = owner;
        }

        public World World => _engine.World;
        public T Resource<T>() where T : class => _engine.World.Resource<T>();
        public T Provide<T>(T resource) where T : class => _engine.World.SetResource(resource);
        public void AddSystem(int phase, ISystem system, int order = 0) => _engine.Schedule.Add(phase, system, _owner, order);
        /// <summary>order nhỏ ghi/đọc trước: phần trỏ tới thực thể của phần khác phải đọc sau phần đó.</summary>
        public void AddState(int order, IStateSection section) => _engine.AddSection(order, section);
    }

    /// <summary>Đồng hồ mô phỏng. Lệnh của người chơi được ghi nhận ở khung N, sau đó đồng hồ mới sang N+1.</summary>
    public sealed class SimClock { public int Frame; }

    sealed class AdvanceClockSystem : ISystem
    {
        readonly SimClock _clock;
        public AdvanceClockSystem(SimClock c) { _clock = c; }
        public void Update(in Tick tick) => _clock.Frame++;
    }

    /// <summary>
    /// Một trận mô phỏng đã ráp xong từ các module. Hàm thuần: (trạng thái, lệnh) → trạng thái kế tiếp, nhịp cố định 60 Hz.
    /// Không phụ thuộc Unity: cùng mã này chạy trong Unity, trên server .NET và trong bộ test.
    /// </summary>
    public sealed class Engine
    {
        public const double TickSeconds = 1.0 / 60;

        public World World { get; } = new World();
        public Schedule Schedule { get; } = new Schedule();
        public SimClock Clock { get; } = new SimClock();
        public IReadOnlyList<string> Modules => _modules;

        readonly List<string> _modules = new List<string>();
        readonly List<(int order, IStateSection section)> _sections = new List<(int, IStateSection)>();
        readonly StateWriter _scratch = new StateWriter();

        internal Engine() { World.SetResource(Clock); }

        internal void Install(IEngineModule m)
        {
            m.Install(new ModuleContext(this, m.Name));
            _modules.Add(m.Name);
        }

        internal void AddSection(int order, IStateSection s)
        {
            int k = _sections.Count;
            while (k > 0 && _sections[k - 1].order > order) k--;
            _sections.Insert(k, (order, s));
        }

        public void Tick() => Schedule.Run(Clock, TickSeconds);

        // ---------------------------------------------------------------- trạng thái: băm, chụp, khôi phục
        public IEnumerable<IStateSection> Sections
        {
            get
            {
                foreach ((int order, IStateSection section) s in _sections) yield return s.section;
            }
        }

        /// <summary>Băm toàn bộ trạng thái — so hai máy, so bản phát lại, bắt lỗi mất tất định.</summary>
        public uint Hash()
        {
            uint h = 2166136261;
            foreach ((int order, IStateSection section) s in _sections)
            {
                _scratch.Clear();
                s.section.Write(_scratch);
                h = (h ^ _scratch.Hash()) * 16777619;
            }
            return h;
        }

        /// <summary>Chụp toàn bộ trận đấu: lưu ván, phát lại, gửi cho người vào giữa trận.</summary>
        public byte[] Save()
        {
            var w = new StateWriter();
            foreach ((int order, IStateSection section) s in _sections)
            {
                w.Str(s.section.Name);
                s.section.Write(w);
            }
            return w.ToArray();
        }

        public void Load(byte[] data)
        {
            var r = new StateReader(data);
            World.Clear();
            World.ClearEvents();
            foreach ((int order, IStateSection section) s in _sections)
            {
                string name = r.Str();
                if (name != s.section.Name)
                    throw new InvalidOperationException("Bản chụp lệch phần: cần '" + s.section.Name + "', gặp '" + name
                        + "' (khác danh sách module?)");
                s.section.Read(r);
            }
        }
    }

    /// <summary>Ráp engine: kiểm phụ thuộc, sắp thứ tự cài, rồi cài từng module.</summary>
    public sealed class EngineBuilder
    {
        readonly List<IEngineModule> _modules = new List<IEngineModule>();

        public EngineBuilder Add(IEngineModule module)
        {
            _modules.Add(module ?? throw new ArgumentNullException(nameof(module)));
            return this;
        }

        public Engine Build()
        {
            var byName = new Dictionary<string, IEngineModule>();
            foreach (IEngineModule m in _modules)
            {
                if (byName.ContainsKey(m.Name)) throw new InvalidOperationException("Module '" + m.Name + "' được thêm hai lần");
                byName.Add(m.Name, m);
            }
            var engine = new Engine();
            engine.Schedule.Add(Phase.Command, new AdvanceClockSystem(engine.Clock), "core", int.MaxValue);
            var state = new Dictionary<string, int>();                  // 1 = đang cài, 2 = đã cài
            foreach (IEngineModule m in _modules) Visit(m, byName, state, engine, "");
            return engine;
        }

        static void Visit(IEngineModule m, Dictionary<string, IEngineModule> byName, Dictionary<string, int> state, Engine engine,
            string trail)
        {
            state.TryGetValue(m.Name, out int s);
            if (s == 2) return;
            if (s == 1) throw new InvalidOperationException("Phụ thuộc vòng giữa các module: " + trail + m.Name);
            state[m.Name] = 1;
            foreach (string need in m.Requires)
            {
                if (!byName.TryGetValue(need, out IEngineModule dep))
                    throw new InvalidOperationException("Module '" + m.Name + "' cần module '" + need + "' nhưng chưa được thêm");
                Visit(dep, byName, state, engine, trail + m.Name + " → ");
            }
            engine.Install(m);
            state[m.Name] = 2;
        }
    }
}
