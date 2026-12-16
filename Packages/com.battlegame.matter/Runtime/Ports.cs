using System.Collections.Generic;
using Battle.Ecs;
using Battle.Model;

namespace Battle.Matter
{
    /// <summary>Một cú va. Kx/Ky = NaN nghĩa là giữ nguyên vận tốc theo trục đó.</summary>
    public readonly struct Blow
    {
        public readonly double Damage, Kx, Ky, Stun;
        public readonly Element Element;

        public Blow(double damage, Element element = Element.Neutral, double kx = double.NaN, double ky = double.NaN, double stun = .12)
        {
            Damage = damage;
            Element = element;
            Kx = kx;
            Ky = ky;
            Stun = stun;
        }
    }

    // ============================================================================================================
    // CỔNG: những gì module Vật chất CẦN HỎI tầng trên. Module này không biết võ sĩ, chiêu hay luật chơi; tầng trên cài
    // các interface dưới đây. Cổng nào không ai cài thì dùng mặc định, nên Vật chất chạy được một mình.
    // ============================================================================================================

    /// <summary>Cổng thân thể: khối rơi, hạt bay và gió hỏi/tác động lên thân qua đây.</summary>
    public interface IBodyPort
    {
        bool IsAlive(Entity body);
        /// <summary>Vật do <paramref name="owner"/> phóng ra có gây hại cho <paramref name="body"/> không.</summary>
        bool IsHostile(Entity owner, Entity body);
        /// <summary>Khối đập trúng. Trả về true nếu đòn có hiệu lực.</summary>
        bool Hit(Entity body, in Blow blow);
        /// <summary>Sát thương nhỏ, không hất.</summary>
        void Chip(Entity body, double damage, Element element);
        void Ignite(Entity body, double seconds);
        /// <summary>Hạt bay có chủ trúng thân địch.</summary>
        void GrainHit(in Grain grain, Entity body);
        double WindFactor(Entity body);
        /// <summary>Hạt/khối có chủ có gây sát thương lúc này không (chỉ khi đang đấu).</summary>
        bool CombatOn { get; }
    }

    /// <summary>Cổng khối rắn: tầng trên gắn component riêng lên khối và buông tay khi khối mất.</summary>
    public interface IChunkPort
    {
        void Created(Entity chunk);
        /// <summary>body là một trong những tay đang giữ khối (khối không đè lên người giữ).</summary>
        bool IsHolder(Entity chunk, Entity body);
        void Removed(Entity chunk);
    }

    /// <summary>Cổng hạt được lái.</summary>
    public interface IGrainPort
    {
        /// <summary>Điểm hạt phải bay tới. Trả về false = thả hạt ra.</summary>
        bool SteerTarget(ref Grain grain, out double x, out double y);
        /// <summary>Hạt được lái đi xuyên qua ô j đang chứa chất <paramref name="mat"/>.</summary>
        void SteerThrough(in Grain grain, int j, byte mat);
        /// <summary>Sau mỗi lần hạt di chuyển (kiểm va chạm với vật bay của tầng trên).</summary>
        void Moved(ref Grain grain);
    }

    /// <summary>Ô đang được GIỮ bằng lực ngoài (chi của boss): bộ giải kết cấu bỏ qua các ô này.</summary>
    public interface IHeldCells { void Collect(List<int> cells); }

    class DefaultBodyPort : IBodyPort
    {
        public bool IsAlive(Entity body) => true;
        public bool IsHostile(Entity owner, Entity body) => owner != body;
        public bool Hit(Entity body, in Blow blow) => false;
        public void Chip(Entity body, double damage, Element element) { }
        public void Ignite(Entity body, double seconds) { }
        public void GrainHit(in Grain grain, Entity body) { }
        public double WindFactor(Entity body) => 1;
        public bool CombatOn => true;
    }

    class DefaultChunkPort : IChunkPort
    {
        readonly ComponentPool<Chunk> _chunks;
        public DefaultChunkPort(World w) { _chunks = w.Pool<Chunk>(); }
        public void Created(Entity chunk) { }
        public bool IsHolder(Entity chunk, Entity body) => _chunks.Get(chunk).HeldBy == body;
        public void Removed(Entity chunk) { }
    }

    class DefaultGrainPort : IGrainPort
    {
        public bool SteerTarget(ref Grain grain, out double x, out double y)
        {
            x = y = 0;
            return false;
        }

        public void SteerThrough(in Grain grain, int j, byte mat) { }
        public void Moved(ref Grain grain) { }
    }

    public sealed class MatterPorts
    {
        public IBodyPort Body;
        public IChunkPort Chunk;
        public IGrainPort Grain;
        public readonly List<IHeldCells> Held = new List<IHeldCells>();

        internal MatterPorts(World w)
        {
            Body = new DefaultBodyPort();
            Chunk = new DefaultChunkPort(w);
            Grain = new DefaultGrainPort();
        }
    }
}
