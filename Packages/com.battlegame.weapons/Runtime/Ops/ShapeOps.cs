using System.Collections.Generic;
using Battle.Model;
using static Battle.Numerics.DMath;

namespace Battle.Weapons
{
    /// <summary>
    /// Từ các ô còn lại suy ra khối lượng, trọng tâm, quán tính, mũi, lưỡi, rìa; và tách vũ khí thành nhiều mảnh khi các ô không còn dính
    /// nhau.
    /// </summary>
    sealed class ShapeOps
    {
        const int MostRim = 48, SmallestPiece = 4;
        readonly WeaponWorld _w;
        readonly MaterialDef[] _mats;
        readonly List<RimPoint> _rim = new List<RimPoint>();
        readonly List<StrikePoint> _points = new List<StrikePoint>();

        public ShapeOps(WeaponWorld w)
        {
            _w = w;
            _mats = w.Catalog.Model.Materials.Defs;
        }

        double WeightOf(Weapon w, int i) => _w.Catalog.Materials[w.Mat[i]].Density * _w.Rules.CellArea
            * _w.Catalog.Roles[w.Parts[i]].Depth * w.Plan.Thickness / 1000;

        public void Derive(Weapon w)
        {
            CellPoint pivot = w.Plan.Front;
            double mass = 0, sx = 0, sy = 0, edgeHard = 0, hookX = 0, hookY = 0;
            int live = 0, edge = 0, hooks = 0;
            int tipX = -1, anyX = -1;
            double tipY = pivot.Ly;
            double tipOff = 1e9;
            double anyY = pivot.Ly;
            double anyOff = 1e9;
            double topY = 1e9, topX = 0, bottomY = -1, bottomX = 0;
            double headFrom = pivot.Lx + w.Dens;
            for (int y = 0; y < w.H; y++)
                for (int x = 0; x < w.W; x++)
                {
                    int i = w.Index(x, y);
                    if (w.Mat[i] == 0) continue;
                    var role = (Role)w.Parts[i];
                    double kg = WeightOf(w, i);
                    live++;
                    mass += kg;
                    sx += (x + .5) * kg;
                    sy += (y + .5) * kg;
                    double off = Abs(y + .5 - pivot.Ly);
                    if (x > anyX || x == anyX && off < anyOff)
                    {
                        anyX = x;
                        anyY = y;
                        anyOff = off;
                    }
                    if ((role == Role.Tip || role == Role.Edge) && (x > tipX || x == tipX && off < tipOff))
                    {
                        tipX = x;
                        tipY = y;
                        tipOff = off;
                    }
                    if (role == Role.Hook)
                    {
                        hookX += x;
                        hookY += y;
                        hooks++;
                    }
                    if (x + .5 >= headFrom)
                    {
                        if (y < topY)
                        {
                            topY = y;
                            topX = x;
                        }
                        if (y > bottomY)
                        {
                            bottomY = y;
                            bottomX = x;
                        }
                    }
                    if (!_w.Catalog.Roles[(int)role].Cuts || !w.Exposed(x, y)) continue;
                    edge++;
                    edgeHard += _mats[w.Mat[i]].Hard;
                }
            w.Live = live;
            w.MassKg = Max(.05, mass);
            w.Com = mass > 0 ? new CellPoint(sx / mass, sy / mass) : pivot;
            w.Tip = new CellPoint((tipX >= 0 ? tipX : anyX) + .5, (tipX >= 0 ? tipY : anyY) + .5);
            w.Inertia = Max(.01, InertiaOf(w));
            CellPoint? hook = hooks > 0 ? new CellPoint(hookX / hooks + .5, hookY / hooks + .5) : (CellPoint?)null;
            FindStrikePoints(w, topX, topY, bottomX, bottomY, hook);
            FindRim(w);
            w.EdgeLive = edge;
            double keen = edge > 0 ? Clamp(Sqrt(edgeHard / edge / 6), .3, 1) : 1;
            double whole = w.OriginalEdge > 0 ? Clamp((double)edge / w.OriginalEdge, 0, 1) : 1;
            w.Sharp = w.OriginalEdge > 0 ? w.Plan.Sharp * keen * (.35 + .65 * whole) : w.Plan.Sharp;
            w.MainMat = MostUsed(w);
            w.Version++;
            if (live < 2) w.Dead = true;
        }

        /// <summary>Vừa rèn hay vừa gãy ra: số ô lưỡi lúc này là mốc để biết sau này đã mẻ bao nhiêu.</summary>
        public void DeriveFresh(Weapon w)
        {
            Derive(w);
            w.OriginalEdge = w.EdgeLive;
            Derive(w);
        }

        double InertiaOf(Weapon w)
        {
            double sum = 0;
            for (int y = 0; y < w.H; y++)
                for (int x = 0; x < w.W; x++)
                {
                    int i = w.Index(x, y);
                    if (w.Mat[i] == 0) continue;
                    double dx = (x + .5 - w.Com.Lx) / w.Dens;
                    double dy = (y + .5 - w.Com.Ly) / w.Dens;
                    sum += WeightOf(w, i) * (dx * dx + dy * dy);
                }
            return sum;
        }

        /// <summary>Mũi, giữa lưỡi, mép trên cùng và dưới cùng của phần đầu, và móc nếu có.</summary>
        void FindStrikePoints(Weapon w, double topX, double topY, double bottomX, double bottomY, CellPoint? hook)
        {
            CellPoint pivot = w.Plan.Front;
            _points.Clear();
            Add(w, w.Tip.Lx, w.Tip.Ly, tip: true);
            Add(w, (pivot.Lx + w.Tip.Lx) * .5 + (w.Tip.Lx - pivot.Lx) * .08, pivot.Ly);
            if (topY + .5 < pivot.Ly - w.Dens * .7) Add(w, topX + .5, topY + .5);
            if (bottomY + .5 > pivot.Ly + w.Dens * .7) Add(w, bottomX + .5, bottomY + .5);
            if (hook is CellPoint h) Add(w, h.Lx, h.Ly, hook: true);
            w.StrikePoints = _points.ToArray();
        }

        void Add(Weapon w, double lx, double ly, bool tip = false, bool hook = false)
        {
            int role = w.Parts[w.Index(Clamp(Floor(lx), 0, w.W - 1), Clamp(Floor(ly), 0, w.H - 1))];
            _points.Add(new StrikePoint { Lx = lx, Ly = ly, Role = role == 0 ? Role.Blade : (Role)role, Tip = tip, Hook = hook });
        }

        /// <summary>Các ô ngoài rìa; nhiều quá thì lấy cách một ô, trừ mũi và móc luôn được giữ.</summary>
        void FindRim(Weapon w)
        {
            _rim.Clear();
            for (int y = 0; y < w.H; y++)
                for (int x = 0; x < w.W; x++)
                {
                    int i = w.Index(x, y);
                    if (w.Mat[i] != 0 && w.Exposed(x, y))
                        _rim.Add(new RimPoint { Lx = x + .5, Ly = y + .5, Role = (Role)w.Parts[i], Cell = i });
                }
            if (_rim.Count > MostRim)
            {
                int at = 0;
                _rim.RemoveAll(p => at++ % 2 != 0 && p.Role != Role.Tip && p.Role != Role.Hook);
            }
            w.Rim = _rim.ToArray();
        }

        /// <summary>Chất chiếm nhiều ô nhất trong những phần dùng để đánh.</summary>
        byte MostUsed(Weapon w)
        {
            var n = new int[_mats.Length];
            byte first = 0;
            for (int i = 0; i < w.Mat.Length; i++)
            {
                if (w.Mat[i] == 0) continue;
                if (first == 0) first = w.Mat[i];
                var r = (Role)w.Parts[i];
                if (r == Role.Edge || r == Role.Tip || r == Role.Head || r == Role.Face || r == Role.Blade) n[w.Mat[i]]++;
            }
            int best = 0;
            for (int m = 1; m < n.Length; m++)
                if (n[m] > n[best]) best = m;
            return best != 0 ? (byte)best : first;
        }

        // ---------------------------------------------------------------- tách mảnh
        /// <summary>Các nhóm ô còn dính nhau (theo bốn cạnh).</summary>
        static List<List<int>> Islands(Weapon w)
        {
            var seen = new bool[w.Mat.Length];
            var all = new List<List<int>>();
            var stack = new Stack<int>();
            void Visit(int x, int y)
            {
                if (x < 0 || y < 0 || x >= w.W || y >= w.H) return;
                int j = y * w.W + x;
                if (w.Mat[j] == 0 || seen[j]) return;
                seen[j] = true;
                stack.Push(j);
            }
            for (int s = 0; s < w.Mat.Length; s++)
            {
                if (w.Mat[s] == 0 || seen[s]) continue;
                var cells = new List<int>();
                Visit(s % w.W, s / w.W);
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    cells.Add(i);
                    int x = i % w.W, y = i / w.W;
                    Visit(x - 1, y);
                    Visit(x + 1, y);
                    Visit(x, y - 1);
                    Visit(x, y + 1);
                }
                all.Add(cells);
            }
            return all;
        }

        /// <summary>
        /// Các ô không còn liền nhau thì tách: phần có chỗ cầm giữ nguyên là vũ khí cũ, mỗi phần khác thành một mảnh rời, phần quá nhỏ thì
        /// vụn ra và trả về thế giới. Không ô nào mất.
        /// </summary>
        public void SplitIfBroken(Weapon w, List<Weapon> pieces = null)
        {
            List<List<int>> parts = Islands(w);
            if (parts.Count <= 1) return;
            int grip = w.Index(Clamp(Floor(w.Front.Lx), 0, w.W - 1), Clamp(Floor(w.Front.Ly), 0, w.H - 1));
            int main = 0;
            for (int k = 1; k < parts.Count; k++)
                if (Outranks(parts[k], parts[main], grip)) main = k;
            List<int> kept = parts[main];
            parts.RemoveAt(main);
            for (int k = 1; k < parts.Count; k++)                       // phần còn lại: to trước, bằng nhau thì theo thứ tự tìm thấy
                for (int q = k; q > 0 && parts[q].Count > parts[q - 1].Count; q--)
                    (parts[q], parts[q - 1]) = (parts[q - 1], parts[q]);
            foreach (List<int> cells in parts)
            {
                if (cells.Count < SmallestPiece)
                {
                    foreach (int i in cells) _w.Wear.Drop(w, i);
                    continue;
                }
                Weapon f = Shard(w);
                foreach (int i in cells) Move(w, f, i);
                int hold = cells.FindIndex(i => f.Parts[i] == (byte)Role.Handle || f.Parts[i] == (byte)Role.Shaft);
                HoldAt(f, cells[hold < 0 ? 0 : hold]);
                DeriveFresh(f);
                _w.All.Add(f);
                pieces?.Add(f);
            }
            Derive(w);
        }

        static bool Outranks(List<int> a, List<int> b, int grip)
        {
            bool ga = a.Contains(grip), gb = b.Contains(grip);
            return ga != gb ? ga : a.Count > b.Count;
        }

        public static void Move(Weapon from, Weapon to, int i)
        {
            to.Mat[i] = from.Mat[i];
            to.Parts[i] = from.Parts[i];
            to.Hp[i] = from.Hp[i];
            from.Mat[i] = from.Parts[i] = 0;
            from.Hp[i] = 0;
        }

        public static void HoldAt(Weapon w, int cell)
        {
            w.Front = new CellPoint(cell % w.W + .5, cell / w.W + .5);
            w.Back = null;
        }

        /// <summary>Một mảnh mới chưa có ô nào, đang bay y như vũ khí mẹ.</summary>
        public Weapon Shard(Weapon w)
        {
            string name = w.Fragment ? w.Name : w.Name + " (mảnh)";
            return new Weapon(_w.TakeId(), w.Plan, w.Dens)
            {
                Name = name,
                Fragment = true,
                X = w.X,
                Y = w.Y,
                Ang = w.Ang,
                Vx = w.Vx,
                Vy = w.Vy,
                Vang = w.Vang,
                Flip = w.Flip,
                Prev = w.Pose,
                Flying = w.Flying,
                Coherence = w.Coherence,
                SwingArc = w.SwingArc,
                ThrustAcc = w.ThrustAcc,
                HeldFrame = w.HeldFrame,
                SinceContact = w.SinceContact,
                Contact = w.Contact,
                RestAt = w.RestAt
            };
        }
    }
}
