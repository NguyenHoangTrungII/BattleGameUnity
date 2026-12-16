using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>Dựng sân đấu từ danh sách nét trong arenas.json.</summary>
    public static class ArenaBuilder
    {
        public static void Build(MatterWorld m, GameModel model, string key)
        {
            m.ClearDynamic();
            m.Cells.Clear();
            ArenaDef a = model.Arena(key);
            Run(m, model, a);
            m.Cells.Finish(a.Settled);
        }

        static void Run(MatterWorld m, GameModel model, ArenaDef a)
        {
            if (a.From != "") Run(m, model, model.Arena(a.From));
            CellGrid g = m.Cells;
            foreach (ArenaOp o in a.Ops)
                switch (o.Kind)
                {
                    case ArenaOpKind.Box: g.Fill(o.X0, o.Y0, o.X1, o.Y1, o.Material); break;
                    case ArenaOpKind.Heat: g.FillHeat(o.X0, o.Y0, o.X1, o.Y1, o.Heat); break;
                    default:
                        for (int x = o.Center - o.Half; x <= o.Center + o.Half; x++)
                        {
                            double t = (double)(x - o.Center) / o.Half;
                            int h = DMath.Round(o.Height * (o.Kind == ArenaOpKind.Mound ? 1 - t * t : 1 - DMath.Abs(t)));
                            for (int y = o.Kind == ArenaOpKind.Mound ? o.Base + 1 - h : o.Base - h; y <= o.Base; y++)
                                if (Inside(x, y) && (!o.OnlyEmpty || g.Mat[y * GW + x] == Mat.Empty)) g.Mat[y * GW + x] = o.Material;
                        }
                        break;
                }
        }
    }
}
