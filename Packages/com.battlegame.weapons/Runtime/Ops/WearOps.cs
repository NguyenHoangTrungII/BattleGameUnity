using System.Collections.Generic;
using Battle.Model;
using static Battle.Numerics.DMath;

namespace Battle.Weapons
{
    /// <summary>
    /// Mòn, mẻ, gãy, vỡ. Ô nào rơi ra cũng thành vụn trên vũ khí, đủ một ô thế giới thì nhả ra thành mảnh vật chất thật: không chất nào
    /// tự sinh ra hay biến mất.
    /// </summary>
    sealed class WearOps
    {
        /// <summary>Độ cứng của thứ mềm như da thịt, gỗ: mức mặc định khi không biết chạm phải gì.</summary>
        public const double Soft = 1.3;

        readonly WeaponWorld _w;
        readonly IWeaponHost _host;
        readonly MaterialDef[] _mats;

        public WearOps(WeaponWorld w)
        {
            _w = w;
            _host = w.Host;
            _mats = w.Catalog.Model.Materials.Defs;
        }

        // ---------------------------------------------------------------- vụn
        public void Drop(Weapon w, int i)
        {
            byte mat = w.Mat[i];
            if (mat == 0) return;
            w.Mat[i] = w.Parts[i] = 0;
            w.Hp[i] = 0;
            w.Scrap[mat]++;
            w.ToWorld(i % w.W + .5, i / w.W + .5, out double x, out double y);
            Flush(w, mat, x, y);
        }

        void Flush(Weapon w, byte mat, double x, double y)
        {
            int whole = _w.Rules.PerCell;
            while (w.Scrap[mat] >= whole)
            {
                double vx = (_host.Random() - .5) * 40 + w.Vx * .3;
                double vy = -20 - _host.Random() * 25 + w.Vy * .3;
                if (!_host.Emit(x, y, mat, vx, vy)) return;
                w.Scrap[mat] -= whole;
            }
        }

        /// <summary>Vỡ vụn hết: mọi ô trở về thế giới, phần lẻ chưa đủ một ô vào sổ bụi.</summary>
        public void Destroy(Weapon w)
        {
            w.Centre(out double x, out double y);
            for (int i = 0; i < w.Mat.Length; i++)
            {
                if (w.Mat[i] == 0) continue;
                w.Scrap[w.Mat[i]]++;
                w.Mat[i] = 0;
            }
            for (int k = 0; k < w.Scrap.Kinds; k++)
            {
                byte mat = w.Scrap.MatAt(k);
                Flush(w, mat, x, y);
                _w.Dust[mat] += w.Scrap[mat];
                w.Scrap[mat] = 0;
            }
            _w.Remove(w);
        }

        // ---------------------------------------------------------------- mòn
        /// <summary>Mòn quanh chỗ chạm: thứ bị chạm càng cứng so với lưỡi thì càng mẻ. Trả về số ô rơi ra.</summary>
        public int Wear(Weapon w, double x, double y, double force, double targetHard)
        {
            CellPoint at = w.ToLocal(x, y);
            double r = 2.2 * w.Dens / 2, rr = r * r;
            int dropped = 0;
            for (int cy = System.Math.Max(0, Floor(at.Ly - r)); cy <= System.Math.Min(w.H - 1, Floor(at.Ly + r)); cy++)
                for (int cx = System.Math.Max(0, Floor(at.Lx - r)); cx <= System.Math.Min(w.W - 1, Floor(at.Lx + r)); cx++)
                {
                    int i = w.Index(cx, cy);
                    if (w.Mat[i] == 0 || !_w.Catalog.Roles[w.Parts[i]].Strikes && w.Parts[i] != (byte)Role.Blade) continue;
                    double dx = cx + .5 - at.Lx, dy = cy + .5 - at.Ly;
                    if (dx * dx + dy * dy > rr || !w.Exposed(cx, cy)) continue;
                    MaterialDef m = _mats[w.Mat[i]];
                    double ratio = Pow((targetHard + .3) / (m.Hard + .3), 1.3);
                    double hurt = force * (1 / _w.Rules.ForcePerChip) * ratio * (.5 + m.Brittle) * Sqrt(260 / Max(40, m.Cap))
                        * (.7 + .6 * _host.Random());
                    w.Hp[i] = (float)(w.Hp[i] - hurt);
                    w.Version++;
                    if (w.Hp[i] > 0) continue;
                    Drop(w, i);
                    dropped++;
                }
            if (dropped == 0) return 0;
            _w.Shapes.Derive(w);
            _w.Shapes.SplitIfBroken(w);
            if (w.Live < 2) Destroy(w);
            return dropped;
        }

        // ---------------------------------------------------------------- gãy
        /// <summary>
        /// Đòn bẻ ngang: giữa tay cầm và chỗ chạm, cột ô nào chịu mô-men uốn quá sức kéo của nó thì gãy ở đó. Phần phía chỗ chạm
        /// rời ra thành mảnh riêng.
        /// </summary>
        public bool Fracture(Weapon w, double x, double y, double across, double targetHard, List<Weapon> pieces = null)
        {
            if (w.Live < 4 || !(across > 0)) return false;
            CellPoint at = w.ToLocal(x, y);
            int dir = at.Lx >= w.Front.Lx ? 1 : -1;
            int column = WeakColumn(w, at.Lx, dir, across, Clamp(targetHard / 2, .3, 1.5));
            if (column < 0) return false;
            Weapon f = _w.Shapes.Shard(w);
            for (int cy = 0; cy < w.H; cy++)
                for (int cx = 0; cx < w.W; cx++)
                    if (w.Mat[w.Index(cx, cy)] != 0 && (dir > 0 ? cx > column : cx < column)) ShapeOps.Move(w, f, w.Index(cx, cy));
            int hold = System.Array.FindIndex(f.Parts, r => r == (byte)Role.Handle || r == (byte)Role.Shaft);
            ShapeOps.HoldAt(f, hold >= 0 ? hold : System.Array.FindIndex(f.Mat, m => m != 0));
            _w.Shapes.DeriveFresh(f);
            _w.Shapes.Derive(w);
            if (w.Back is CellPoint back && w.Mat[w.Index(Floor(back.Lx), Floor(back.Ly))] == 0) w.Back = null;
            f.Vx = w.Vx + (_host.Random() - .5) * 30;
            f.Vy = w.Vy - 20;
            f.Vang = (_host.Random() - .5) * 8;
            _w.All.Add(f);
            pieces?.Add(f);
            _host.Note("GÃY " + w.Name.ToUpperInvariant() + "!", x, y - 3, 0xff9a6a);
            _w.Shapes.SplitIfBroken(w, pieces);
            _w.Shapes.SplitIfBroken(f, pieces);
            if (w.Live < 2) Destroy(w);
            return true;
        }

        /// <summary>Cột quá tải nhất giữa chỗ nắm và chỗ chạm; −1 nếu còn chịu được.</summary>
        int WeakColumn(Weapon w, double hitLx, int dir, double force, double hardness)
        {
            int worst = -1, last = Floor(hitLx);
            double most = 0;
            for (int c = Floor(w.Front.Lx) + dir; dir > 0 ? c < last : c > last; c += dir)
            {
                if (c < 0 || c >= w.W) continue;
                int n = 0;
                double tens = 0;
                for (int y = 0; y < w.H; y++)
                {
                    byte m = w.Mat[w.Index(c, y)];
                    if (m == 0) continue;
                    n++;
                    tens += _mats[m].Tens;
                }
                if (n == 0) continue;
                double holds = tens * n / w.Dens * _w.Rules.Fracture;
                double bends = force * Abs(hitLx - (c + .5)) / w.Dens * hardness;
                if (!(bends > holds) || worst >= 0 && !(bends / holds > most)) continue;
                worst = c;
                most = bends / holds;
            }
            return worst;
        }
    }
}
