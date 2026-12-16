using System;
using System.Collections.Generic;
using Battle.Numerics;

namespace Battle.Bosses
{
    /// <summary>Các khối hình mà đàn xếp thành: Slots = chỗ đứng của từng con, Edges = nét khung để vẽ.</summary>
    public sealed class HornetShape
    {
        public readonly List<(double x, double y)> Slots = new List<(double, double)>();
        public readonly List<(double x0, double y0, double x1, double y1)> Edges = new List<(double, double, double, double)>();

        /// <summary>n chỗ đứng cách đều trên một đoạn; next = đoạn này nối tiếp đoạn trước nên bỏ điểm đầu.</summary>
        void Side(double x0, double y0, double x1, double y1, int n, bool next = false)
        {
            for (int k = next ? 1 : 0; k < n; k++)
            {
                double t = k / (double)(n - 1);
                Slots.Add((x0 + (x1 - x0) * t, y0 + (y1 - y0) * t));
            }
        }

        /// <summary>Cự kiếm chĩa thẳng xuống, mũi ở (x, y).</summary>
        public static HornetShape Sword(double x, double y)
        {
            var s = new HornetShape();
            s.Side(x, y - 54, x, y - 42, 4);
            s.Side(x - 15, y - 40, x + 15, y - 40, 9);
            s.Side(x, y - 38, x, y - 3, 9);
            s.Side(x - 6.5, y - 38, x - 5, y - 14, 6);
            s.Side(x - 5, y - 14, x, y, 6, true);
            s.Side(x + 6.5, y - 38, x + 5, y - 14, 6);
            s.Side(x + 5, y - 14, x, y, 6, true);
            s.Edges.Add((x, y - 54, x, y - 40));
            s.Edges.Add((x - 15, y - 40, x + 15, y - 40));
            s.Edges.Add((x - 6.5, y - 38, x - 5, y - 14));
            s.Edges.Add((x - 5, y - 14, x, y));
            s.Edges.Add((x + 6.5, y - 38, x + 5, y - 14));
            s.Edges.Add((x + 5, y - 14, x, y));
            s.Edges.Add((x, y - 38, x, y - 2));
            return s;
        }

        /// <summary>Mũi khoan tam giác quanh (cx, cy), đỉnh nhọn về hướng angle; count con thì cạnh dày thưa theo đó.</summary>
        public static HornetShape Drill(double cx, double cy, double angle, int count)
        {
            var s = new HornetShape();
            double ux = DMath.Cos(angle);
            double uy = DMath.Sin(angle);
            double nx = -uy;
            double ny = ux;
            (double x, double y) At(double f, double side) => (cx + ux * f + nx * side, cy + uy * f + ny * side);
            (double x, double y) tip = At(22, 0);
            (double x, double y) left = At(-14, -12);
            (double x, double y) right = At(-14, 12);
            (double x, double y) inTip = At(12, 0);
            (double x, double y) inLeft = At(-6, -6);
            (double x, double y) inRight = At(-6, 6);
            int edge = Math.Max(4, DMath.Floor(count / 3.4));
            s.Side(tip.x, tip.y, left.x, left.y, edge);
            s.Side(tip.x, tip.y, right.x, right.y, edge, true);
            s.Side(left.x, left.y, right.x, right.y, Math.Max(4, edge - 1), true);
            s.Side(inTip.x, inTip.y, inLeft.x, inLeft.y, 4);
            s.Side(inTip.x, inTip.y, inRight.x, inRight.y, 4, true);
            s.Slots.Add(At(-9, 0));
            s.Edges.Add((tip.x, tip.y, left.x, left.y));
            s.Edges.Add((tip.x, tip.y, right.x, right.y));
            s.Edges.Add((left.x, left.y, right.x, right.y));
            s.Edges.Add((inTip.x, inTip.y, inLeft.x, inLeft.y));
            s.Edges.Add((inTip.x, inTip.y, inRight.x, inRight.y));
            return s;
        }

        /// <summary>Hai vòng lục giác lồng nhau, vòng ngoài có răng.</summary>
        public static HornetShape Saw(double cx, double cy, double outer, double inner)
        {
            var s = new HornetShape();
            const double R1 = 20, R2 = 10.5;
            (double x, double y) At(double start, int k, double r) =>
                (cx + DMath.Cos(start + k * Math.PI / 3) * r, cy + DMath.Sin(start + k * Math.PI / 3) * r);
            for (int k = 0; k < 6; k++)
            {
                (double x, double y) a = At(outer, k, R1);
                (double x, double y) b = At(outer, (k + 1) % 6, R1);
                s.Side(a.x, a.y, b.x, b.y, 4, true);
                s.Edges.Add((a.x, a.y, b.x, b.y));
                double tooth = outer + k * Math.PI / 3 + .18;
                s.Slots.Add((cx + DMath.Cos(tooth) * (R1 + 4), cy + DMath.Sin(tooth) * (R1 + 4)));
            }
            for (int k = 0; k < 6; k++)
            {
                (double x, double y) a = At(inner, k, R2);
                (double x, double y) b = At(inner, (k + 1) % 6, R2);
                s.Side(a.x, a.y, b.x, b.y, 3, true);
                s.Edges.Add((a.x, a.y, b.x, b.y));
            }
            return s;
        }

        /// <summary>Ba đỉnh của một mũi nhọn nhỏ (Tản Đàn) quanh (x, y), chĩa về hướng angle.</summary>
        public static void Dart(double x, double y, double angle, out (double x, double y) tip, out (double x, double y) left,
            out (double x, double y) right)
        {
            double ux = DMath.Cos(angle);
            double uy = DMath.Sin(angle);
            double nx = -uy;
            double ny = ux;
            tip = (x + ux * 8, y + uy * 8);
            left = (x - ux * 6 - nx * 5, y - uy * 6 - ny * 5);
            right = (x - ux * 6 + nx * 5, y - uy * 6 + ny * 5);
        }

        /// <summary>Một tấm hình thoi của lồng kẹp.</summary>
        public static HornetShape Plate(double cx, double cy)
        {
            const double W = 7, H = 22;
            var s = new HornetShape();
            s.Side(cx, cy - H, cx + W, cy, 5);
            s.Side(cx + W, cy, cx, cy + H, 5, true);
            s.Side(cx, cy + H, cx - W, cy, 5, true);
            s.Side(cx - W, cy, cx, cy - H, 5, true);
            s.Slots.Add((cx, cy));
            s.Edges.Add((cx, cy - H, cx + W, cy));
            s.Edges.Add((cx + W, cy, cx, cy + H));
            s.Edges.Add((cx, cy + H, cx - W, cy));
            s.Edges.Add((cx - W, cy, cx, cy - H));
            s.Edges.Add((cx, cy - H, cx, cy + H));
            return s;
        }
    }
}
