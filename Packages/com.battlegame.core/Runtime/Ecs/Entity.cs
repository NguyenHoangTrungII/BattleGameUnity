using System;

namespace Battle.Ecs
{
    /// <summary>
    /// Thực thể = một mã số. Không chứa dữ liệu, không chứa hành vi: dữ liệu nằm ở component, hành vi nằm ở system.
    /// Version giúp phát hiện tham chiếu cũ: khối đá đã vỡ thì mọi Entity trỏ tới nó tự động hết hiệu lực.
    /// </summary>
    public readonly struct Entity : IEquatable<Entity>
    {
        public readonly int Id;
        public readonly int Version;

        public Entity(int id, int version)
        {
            Id = id;
            Version = version;
        }

        /// <summary>Không trỏ tới ai (version 0 không bao giờ được cấp).</summary>
        public static readonly Entity None = default;
        public bool IsNone => Version == 0;

        public bool Equals(Entity other) => Id == other.Id && Version == other.Version;
        public override bool Equals(object obj) => obj is Entity e && Equals(e);
        public override int GetHashCode() => Id * 397 ^ Version;
        public static bool operator ==(Entity a, Entity b) => a.Id == b.Id && a.Version == b.Version;
        public static bool operator !=(Entity a, Entity b) => !(a == b);
        public override string ToString() => IsNone ? "E-" : "E" + Id + "v" + Version;
    }
}
