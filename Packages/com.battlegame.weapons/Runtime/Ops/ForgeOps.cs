using System;
using System.Collections.Generic;
using Battle.Ecs;
using static Battle.Numerics.DMath;

namespace Battle.Weapons
{
    /// <summary>Cần bao nhiêu chất để rèn: ô vi trên vũ khí, và số ô thế giới phải lấy (làm tròn lên, phần lẻ thành vụn).</summary>
    public struct ForgeNeed
    {
        public byte Mat;
        public int Micro, Cells;
    }

    /// <summary>
    /// Rèn: bản vẽ và chất của từng khe thành một vũ khí, từ không khí (Sandbox, phần thưởng) hay từ chính đất đá quanh đó.
    /// </summary>
    sealed class ForgeOps
    {
        readonly WeaponWorld _w;
        public ForgeOps(WeaponWorld w) { _w = w; }

        /// <summary>Chất nào xuất hiện trước trên bản vẽ thì đứng trước.</summary>
        public List<ForgeNeed> Needs(Blueprint plan, byte[] slots)
        {
            var needs = new List<ForgeNeed>();
            foreach (PlanCell c in plan.Cells)
            {
                byte mat = slots[c.Slot];
                int at = needs.FindIndex(n => n.Mat == mat);
                if (at < 0) needs.Add(new ForgeNeed { Mat = mat, Micro = 1 });
                else needs[at] = new ForgeNeed { Mat = mat, Micro = needs[at].Micro + 1 };
            }
            int per = _w.Rules.PerCell;
            return needs.ConvertAll(n => new ForgeNeed { Mat = n.Mat, Micro = n.Micro, Cells = (n.Micro + per - 1) / per });
        }

        public Weapon Build(int id, Blueprint plan, byte[] slots)
        {
            var w = new Weapon(id, plan, _w.Rules.Dens) { Name = _w.Catalog.NameOf(plan, slots), Back = plan.Back };
            foreach (PlanCell c in plan.Cells)
            {
                int i = w.Index(c.X, c.Y);
                w.Mat[i] = slots[c.Slot];
                w.Parts[i] = (byte)c.Role;
                w.Hp[i] = 1;
            }
            _w.Shapes.DeriveFresh(w);
            return w;
        }

        struct Cell
        {
            public int X, Y, D;
        }

        /// <summary>
        /// Lấy đủ ô thật quanh (x, y) ra khỏi lưới, ô gần trước. Thiếu hay có ô đang bị chiếm thì trả lại hết và nói rõ thiếu gì.
        /// </summary>
        public bool Gather(List<ForgeNeed> needs, double x, double y, int radius, out string why)
        {
            var found = needs.ConvertAll(n => Find(n.Mat, Floor(x), Floor(y), radius));
            var lack = new List<string>();
            for (int k = 0; k < needs.Count; k++)
                if (found[k].Count < needs[k].Cells)
                    lack.Add(NameOf(needs[k].Mat) + " cần " + needs[k].Cells + " ô, có " + found[k].Count);
            why = lack.Count > 0 ? "không đủ vật liệu quanh đây: " + string.Join(" · ", lack) : null;
            if (why != null) return false;
            var taken = new List<(Cell at, byte mat)>();
            for (int k = 0; k < needs.Count && why == null; k++)
            {
                int got = 0;
                for (int n = 0; n < found[k].Count && got < needs[k].Cells; n++)
                {
                    if (!_w.Host.Take(found[k][n].X, found[k][n].Y, out byte mat)) continue;
                    taken.Add((found[k][n], mat));
                    got++;
                }
                if (got < needs[k].Cells)
                    why = "không lấy đủ " + NameOf(needs[k].Mat) + " (" + got + "/" + needs[k].Cells
                                        + " ô), có ô đang bị chiếm";
            }
            if (why == null) return true;
            foreach ((Cell at, byte mat) t in taken) _w.Host.Put(t.at.X, t.at.Y, t.mat);
            return false;
        }

        string NameOf(byte mat) => _w.Catalog.Model.Materials.Defs[mat].Name;

        List<Cell> Find(byte mat, int cx, int cy, int radius)
        {
            var cells = new List<Cell>();
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int d = dx * dx + dy * dy;
                    if (d <= radius * radius && _w.Host.MatAt(cx + dx, cy + dy) == mat)
                        cells.Add(new Cell { X = cx + dx, Y = cy + dy, D = d });
                }
            cells.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
            return cells;
        }
    }
}
