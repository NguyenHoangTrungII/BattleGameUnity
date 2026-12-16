using System;
using System.Collections.Generic;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>
    /// Trường lực (gió, áp lực) phủ lên lưới, mỗi ô 4×4 px. Giá trị = vận tốc gió ô đó đẩy tới (px/s). Mỗi khung còn 60 %,
    /// nên chiêu muốn gió kéo dài thì ghi lại mỗi khung.
    /// </summary>
    public sealed class ForceField
    {
        /// <summary>Hệ số gió tác động lên từng loại vật.</summary>
        public const double OnFighter = 3.2, OnRigid = 9, OnGrain = 6, LiftCap = -170, TearAt = 90, Keep = .6;

        public readonly float[] X = new float[FW * FH], Y = new float[FW * FH];
        internal readonly bool[] On = new bool[FW * FH];
        /// <summary>Các ô đang có gió, theo thứ tự được ghi.</summary>
        public readonly List<int> Active = new List<int>();

        /// <summary>Ô lực tại điểm (x, y); −1 nếu ngoài biên hoặc đang lặng.</summary>
        public int At(double x, double y)
        {
            int gx = DMath.Floor(x / FS), gy = DMath.Floor(y / FS);
            if (gx < 0 || gx >= FW || gy < 0 || gy >= FH) return -1;
            int k = gy * FW + gx;
            return On[k] ? k : -1;
        }

        /// <summary>Cú đẩy mạnh hơn thắng: ghi chồng trong cùng khung không cộng dồn vô hạn.</summary>
        public void Write(double x, double y, double vx, double vy)
        {
            int gx = DMath.Floor(x / FS), gy = DMath.Floor(y / FS);
            if (gx < 1 || gx >= FW - 1 || gy < 0 || gy >= FH) return;
            int k = gy * FW + gx;
            double ox = X[k], oy = Y[k];
            if (vx * vx + vy * vy > ox * ox + oy * oy)
            {
                X[k] = (float)vx;
                Y[k] = (float)vy;
            }
            if (!On[k])
            {
                On[k] = true;
                Active.Add(k);
            }
        }

        public void Clear()
        {
            Array.Clear(X, 0, X.Length);
            Array.Clear(Y, 0, Y.Length);
            Array.Clear(On, 0, On.Length);
            Active.Clear();
        }
    }
}
