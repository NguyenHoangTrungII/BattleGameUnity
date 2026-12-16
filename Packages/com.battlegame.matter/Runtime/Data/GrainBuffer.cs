using System;
using Battle.Ecs;
using Battle.Model;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>Một hạt vật chất đang bay. Tối đa 1800 hạt, sinh/huỷ liên tục nên nằm trong mảng phẳng thay vì là thực thể.</summary>
    public struct Grain
    {
        public double X, Y, Vx, Vy;
        public byte Mat;
        public int Heat;
        public bool Dead;
        /// <summary>Ai ném: không tự trúng mình; hạt có chủ bay nhanh thì gây sát thương.</summary>
        public Entity Owner;
        public bool Thrown;
        /// <summary>Hậu quả riêng do chiêu đặt; null = dùng hậu quả của chất.</summary>
        public GrainEffect Effect;
        public Element Element;
        /// <summary>Số ô mềm còn cắt xuyên được (lưỡi nước).</summary>
        public int Lance;
        public int HitCooldown;
        /// <summary>Bàn tay đang lái hạt (None = bay tự do) và chỗ của hạt trong dải: góc, vị trí dọc dải 0..1, bán kính.</summary>
        public Entity SteeredBy;
        public double Angle, Segment, Radius;
        /// <summary>Số khung còn lại khi đang bị lái (lửa gọi ra thì tàn); −1 = không giới hạn.</summary>
        public int SteerLife;
    }

    /// <summary>Mọi hạt đang bay. Mảng cấp sẵn nên <c>ref Grain</c> giữ được tới hết khung; hạt chết dọn ở cuối pha Grain.</summary>
    public sealed class GrainBuffer
    {
        public readonly Grain[] Items = new Grain[MaxGrains];
        public int Count;
        public ref Grain this[int k] => ref Items[k];
        public bool Full => Count >= MaxGrains;

        internal int Add(in Grain g)
        {
            Items[Count] = g;
            return Count++;
        }

        public void Clear() => Count = 0;

        /// <summary>Lấy hẳn một hạt ra khỏi không trung (đổi chất tại chỗ). Các hạt sau dồn lên: ref đang giữ tới chúng hết đúng.</summary>
        public void RemoveAt(int k)
        {
            Count--;
            Array.Copy(Items, k + 1, Items, k, Count - k);
            Items[Count] = default;
        }

        internal void Sweep()
        {
            int n = 0;
            for (int k = 0; k < Count; k++)
                if (!Items[k].Dead)
                {
                    if (n != k) Items[n] = Items[k];
                    n++;
                }
            for (int k = n; k < Count; k++) Items[k] = default;
            Count = n;
        }

        /// <summary>Số hạt một bàn tay đang lái (chỉ tính chất <paramref name="mat"/> nếu ≥ 0).</summary>
        public int HeldBy(Entity hand, int mat = -1)
        {
            int n = 0;
            for (int k = 0; k < Count; k++)
                if (Items[k].SteeredBy == hand && (mat < 0 || Items[k].Mat == mat)) n++;
            return n;
        }
    }
}
