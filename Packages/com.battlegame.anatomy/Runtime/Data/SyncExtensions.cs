using System;
using System.Collections.Generic;
using Battle.State;

namespace Battle.Anatomy
{
    /// <summary>Cách ghi và đọc những kiểu nhỏ của cơ thể: điểm, cặp trước/sau, và giá trị có thể không có.</summary>
    public static class SyncExtensions
    {
        public static void Enum<T>(this StateSync s, ref T v, string label) where T : struct, Enum
        {
            int n = s.Reading ? 0 : Convert.ToInt32(v);
            s.I32(ref n, label);
            if (s.Reading) v = (T)System.Enum.ToObject(typeof(T), n);
        }

        public static void Maybe(this StateSync s, ref Side? v, string label)
        {
            int n = s.Reading || v == null ? -1 : (int)v.Value;
            s.I32(ref n, label);
            if (s.Reading) v = n < 0 ? null : (Side?)n;
        }

        public static void Maybe(this StateSync s, ref double? v, string label)
        {
            double n = s.Reading || v == null ? double.NaN : v.Value;
            s.F64(ref n, label);
            if (s.Reading) v = double.IsNaN(n) ? null : (double?)n;
        }

        static bool Has(StateSync s, bool has, string label)
        {
            s.Bool(ref has, label);
            return has;
        }

        public static void Maybe(this StateSync s, ref Point? v, string label)
        {
            if (!Has(s, v != null, label))
            {
                v = null;
                return;
            }
            Point p = v ?? default;
            s.Point(ref p, label);
            v = p;
        }

        public static void Maybe(this StateSync s, ref Surface? v, string label)
        {
            if (!Has(s, v != null, label))
            {
                v = null;
                return;
            }
            Surface p = v ?? default;
            s.I32(ref p.Sx, label + ".sx");
            s.I32(ref p.Sy, label + ".sy");
            s.F64(ref p.Nx, label + ".nx");
            s.F64(ref p.Ny, label + ".ny");
            s.F64(ref p.X, label + ".x");
            s.F64(ref p.Y, label + ".y");
            s.F64(ref p.Mu, label + ".mu");
            v = p;
        }

        public static void Maybe(this StateSync s, ref Launch? v, string label)
        {
            if (!Has(s, v != null, label))
            {
                v = null;
                return;
            }
            Launch p = v ?? default;
            s.F64(ref p.Vx, label + ".vx");
            s.F64(ref p.Vy, label + ".vy");
            s.F64(ref p.HandFn, label + ".handFn");
            v = p;
        }

        public static void Point(this StateSync s, ref Point p, string label)
        {
            s.F64(ref p.X, label + ".x");
            s.F64(ref p.Y, label + ".y");
        }

        public static void Pair(this StateSync s, ref Pair<double> p, string label)
        {
            s.F64(ref p.Front, label + ".front");
            s.F64(ref p.Back, label + ".back");
        }

        public static void Pair(this StateSync s, ref Pair<bool> p, string label)
        {
            s.Bool(ref p.Front, label + ".front");
            s.Bool(ref p.Back, label + ".back");
        }

        public static void Hull(this StateSync s, List<HullPoint> list, string label)
        {
            int n = s.Count(list.Count, label);
            if (s.Reading) list.Clear();
            for (int k = 0; k < n; k++)
            {
                HullPoint p = s.Reading ? default : list[k];
                s.I32(ref p.X, label + ".x");
                s.I32(ref p.Y, label + ".y");
                if (s.Reading) list.Add(p);
            }
        }

        public static void Kin(this StateSync s, List<KinSample> list)
        {
            int n = s.Count(list.Count, "kin");
            if (s.Reading) list.Clear();
            for (int k = 0; k < n; k++)
            {
                KinSample p = s.Reading ? default : list[k];
                p.Sync(s);
                if (s.Reading) list.Add(p);
            }
        }
    }
}
