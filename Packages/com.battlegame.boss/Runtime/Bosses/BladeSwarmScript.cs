using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>
    /// ĐÀN ĐAO TRÙNG — bầy gặm địa hình, đúc kiếm thật. Chúng gặm từng pixel gỗ, đá, đất trên sân rồi khoá ngàm thành khối rắn:
    /// kiếm, thương,
    /// song đao, búa. Vật chất không mất đi, đâm hụt thì cắm xuống thành địa hình.
    /// <para>Gặm chất nào, vũ khí mang tính chất đó: gỗ nhanh nhưng dễ cháy ngược cả đàn, đá nặng nhưng dễ bị phản và bị giằng co.</para>
    /// <para>Con Mắt Chúa (thân boss) là chuôi vũ khí. Vũ khí đang cầm mà bị phá, cướp, phản ngược hay đốt thì cả bầy vỡ ngàm, hở
    /// Lõi.</para>
    /// </summary>
    public sealed partial class BladeSwarmScript : BossScript<BladeSwarmNumbers, BladeSwarmMemory, BladeSwarmMove>
    {
        const double FlyTop = 28, FlyBottom = 168;
        const int PouchMax = 160;

        public BladeSwarmScript() : base("dan-dao-trung") { }
        protected override BossNumbers ReadNumbers(NumberTable t, ArmorRule armor) => new BladeSwarmNumbers(t, armor);

        protected override void Define()
        {
            Move("greatSword", GreatSword, start: () => ForgeSword(), meter: () => M.Charge);
            Move("jaggedLance", JaggedLance, start: () => ForgeLance());
            Move("twinCleaver", TwinCleaver, start: () => ForgeCleavers());
            Move("warHammer", WarHammer, start: () => ForgeHammer());
            Move("gnawRush", GnawRush, start: PickFeast);
            When("pouchLow", () => S.Pouch.Count < 48);
            When("foeInLanceReach", () => B.FoeDistance < 240);
        }

        // ================================================================ rình và sự kiện
        /// <summary>Lượn nhanh bên cạnh, cao hơn đầu đối thủ.</summary>
        public override void Idle()
        {
            S.FollowY = false;
            double t = Frame * .045, ease = DMath.Min(1, Dt * 5);
            double wantX = Clamp(FoeX + (Cx >= FoeX ? 1 : -1) * (72 + DMath.Sin(t) * 26), 34, GW - 35);
            double wantY = Clamp(DMath.Min(FoeY - 52, 118) + DMath.Cos(t * 1.4) * 18, FlyTop, FlyBottom);
            B.GoalX += (wantX - B.GoalX) * ease;
            S.HoverY += (wantY - S.HoverY) * ease;
        }

        public override void PhaseStarted()
        {
            if (Stage == 3)
            {
                Say("BẦY ĐAO TRÙNG ĐIÊN CUỒNG!", 1.6);
                Fx.Shake(8);
                Fx.Ring(Cx, Cy, 28, 0xff5e6c);
            }
            else
            {
                Say("LIÊN HOÀN TRÙNG ĐAO!", 1.4);
                Fx.Shake(5);
                Fx.Ring(Cx, Cy, 22, 0xffd27a);
            }
        }

        public override void Hurt(double damage, bool open)
        {
            if (!open || !WindowSpent(damage, N.WinCap)) return;
            EndStagger();
            Say("THU ĐÀN KHÉP GIÁP!", .7);
        }

        /// <summary>Đang khoá chuôi vũ khí thì giáp mỏng hơn; đòn thật nặng vào chuôi làm vỡ ngàm luôn.</summary>
        public override void Guarded(double damage, bool heavy, in Blow blow)
        {
            S.GuardFlash = .14;
            Element by = heavy ? blow.Element : Element.Neutral;
            if (S.Weapons.Count > 0)
            {
                double extra = N.Guard < N.WeaponGuard ? damage / N.Guard * (N.WeaponGuard - N.Guard) : 0;
                if (extra > .3) HurtSelf(extra, by, pop: false);
                if (heavy && blow.Damage >= 13)
                {
                    Recoil("VỠ VŨ KHÍ — PHẢN CHẤN HỞ LÕI!", 5, by, 0xff6b6b);
                    return;
                }
            }
            Fx.Spark(Cx, Cy, 3, 0xff5e6c, -20, .4, .6);
        }

        public override void Recovered()
        {
            B.WindowDamage = 0;
            S.ImmuneTime = 5;
            S.Landed = false;
            Do.Force(Cx, Cy, 30, 380, 100, Effects.Flow.Outward);
            Do.Hit(Cx, Cy, 30, 7, 240, 155, new Cause(Me, Element.Earth), .34);
            Fx.Ring(Cx, Cy, 30, 0xff5e6c);
            Fx.Shake(6);
            Body.Vy = -210;
            S.HoverY = 74;
            Say("TẢN ĐÀN ĐỔI THẾ!", 1);
        }

        /// <summary>
        /// PHẢN CHẤN VỠ NGÀM: buông hết vũ khí, Con Mắt Chúa văng ra và hở Lõi. (vx, vy) là vận tốc văng; NaN = bật ngược lại
        /// hướng đang bay.
        /// </summary>
        bool Recoil(string tell, double damage, Element by, int rgb, double vx = double.NaN, double vy = -135)
        {
            if (B.Stagger > 0 || S.ImmuneTime > 0) return false;
            B.WindowDamage = 0;
            LetGoWeapons(true);
            if (B.Move != null)
            {
                B.Move = null;
                B.Cooldown = .9;
            }
            Stagger(N.StaggerTime);
            StunAtLeast(Me, .55);
            ref Body p = ref Body;
            p.Vx = double.IsNaN(vx) ? p.Vx * -.4 : vx;
            p.Vy = vy;
            S.Landed = false;
            Say(tell, 1.5);
            HurtSelf(damage, by);
            Fx.Ring(Cx, Cy, 26, rgb);
            Fx.Spark(Cx, Cy, 20, rgb, -40);
            Fx.Shake(9);
            Fx.HitStop(3);
            return true;
        }

        // ================================================================ mỗi khung
        public override void Passive()
        {
            WatchWeapons();
            S.ImmuneTime = DMath.Max(0, S.ImmuneTime - Dt);
            S.GuardFlash = DMath.Max(0, S.GuardFlash - Dt);
            if (B.Stagger <= 0)
            {
                Hover(S.FollowY ? Clamp((S.WantY - Cy) * 9.5, -310, 310)
                    : Piloted ? PilotClimb(165, FlyTop, GH - 40)
                    : Clamp((Clamp(S.HoverY, FlyTop, FlyBottom) - Cy) * 5.8, -165, 165), 10);
                return;
            }
            if (!Body.Ground || S.Landed) return;
            S.Landed = true;
            Fx.Shake(6);
            Fx.Ring(Cx, Body.Y + Body.H, 16, 0xff6b6b);
        }

        // ================================================================ canh chừng vũ khí
        void WatchWeapons()
        {
            if (S.Weapons.Count == 0) return;
            if (B.Stagger > 0)
            {
                LetGoWeapons(true);
                return;
            }
            if (B.Move == null)
            {
                LetGoWeapons(false);
                return;
            }
            for (int k = S.Weapons.Count - 1; k >= 0; k--)
            {
                SwarmWeapon w = S.Weapons[k];
                bool alive = W.Chunks.Alive(w.Chunk);
                if (alive && Stolen(w)) return;
                if (alive && !w.Thrown && Burnt(w)) return;
                if (!w.Thrown && (!alive || ChunkOf(w.Chunk).Live < DMath.Max(10, w.InitialLive * .48)))
                {
                    Recoil("VỠ VŨ KHÍ — PHẢN CHẤN HỞ LÕI!", 9, Element.Neutral, 0xffd27a);
                    return;
                }
                if (!alive) S.Weapons.RemoveAt(k);
            }
        }

        /// <summary>Vũ khí đã đổi chủ: bị phản ngược (đang bay) hoặc thua giằng co (đang trong tay người khác).</summary>
        bool Stolen(SwarmWeapon w)
        {
            ref Chunk c = ref ChunkOf(w.Chunk);
            if (c.Owner.IsNone || c.Owner == Me) return false;
            double away = (c.Cx > Cx ? -1 : 1) * 180;
            if (c.HeldBy.IsNone) Recoil("BỊ PHẢN NGƯỢC VŨ KHÍ — CHOÁNG LÕI!", 12, Element.Wind, 0x8fe3d0, away, -145);
            else Recoil("BỊ CƯỚP VŨ KHÍ — VỠ NGÀM!", 9, Element.Earth, 0xf0d3a8, away, -145);
            return true;
        }

        /// <summary>Lửa quanh vũ khí đang cầm nung nó nóng dần: gỗ thì bùng cháy ngược cả đàn, đá thì bỏng phải buông.</summary>
        bool Burnt(SwarmWeapon w)
        {
            double x = ChunkOf(w.Chunk).Cx, y = ChunkOf(w.Chunk).Cy;
            int fire = 0;
            Disc.Cursor it = new Disc(x, y, 12).Cells();
            while (it.Next())
            {
                byte m = G.Mat[it.I];
                if (m == Mat.Lava) fire += 3;
                else if (m == Mat.Fire || G.Heat[it.I] > 140) fire++;
            }
            if (fire >= 3) Warm(w.Chunk, (55 + fire * 12) * Dt);
            double hot = ChunkOf(w.Chunk).Hot;
            if (w.Material == Mat.Wood && hot >= N.WoodBurnAt)
            {
                Do.Heat(x, y, 22, 245);
                Do.Place(x, y, Mat.Fire, 28, 12, new LifeRange(45, 85));
                RetireChunk(w.Chunk);
                Recoil("VŨ KHÍ GỖ BỐC CHÁY NGƯỢC!", 11, Element.Fire, 0xff7a2f);
                return true;
            }
            if (w.Material != Mat.Stone || hot < N.StoneHotAt) return false;
            Fx.Spark(x, y, 14, 0xff7a2f, -30);
            Recoil("VŨ KHÍ QUÁ NÓNG — BỎNG ĐÀN!", 7, Element.Fire, 0xff9d57);
            return true;
        }

        /// <summary>Buông hết vũ khí. drop = đánh rơi (vô chủ), không thì chỉ thôi lái nó.</summary>
        void LetGoWeapons(bool drop)
        {
            foreach (SwarmWeapon w in S.Weapons)
            {
                if (!W.Chunks.Alive(w.Chunk)) continue;
                if (Tugging(w.Chunk))
                {
                    E.Grip.Win(w.Chunk, E.Grip.Of(w.Chunk).Challenger, Me, false);
                    continue;
                }
                ref Chunk c = ref ChunkOf(w.Chunk);
                if (c.HeldBy != Me) continue;
                c.HeldBy = Entity.None;
                if (drop)
                {
                    c.Owner = Entity.None;
                    c.Vx *= .25;
                    c.Vy = DMath.Max(20, c.Vy * .25);
                }
            }
            S.Weapons.Clear();
            S.FollowY = false;
        }

        // ================================================================ gặm
        static int Rank(byte m, byte first) => m == first ? 0 : m == Mat.Wood ? 1 : m == Mat.Stone ? 2 : m == Mat.Dirt ? 3 : 4;

        /// <summary>
        /// Gặm tới most ô quanh (x, y) bỏ vào túi: chất <paramref name="first"/> trước, rồi gỗ, đá, đất; cùng chất thì gần trước.
        /// </summary>
        void Gnaw(double x, double y, double r, int most, byte first = 0)
        {
            var near = new List<(int rank, double d, int i, int order)>();
            Disc.Cursor it = new Disc(x, y, r).Cells();
            while (it.Next())
            {
                if (it.X < 5 || it.X >= GW - 5 || it.Y < 5 || it.Y >= GH - 14 || G.Dyn[it.I] != 0 || G.Pocc[it.I] != 0) continue;
                byte m = G.Mat[it.I];
                if (m == Mat.Wood || m == Mat.Stone || m == Mat.Dirt || m == Mat.Mud || m == Mat.Gravel)
                    near.Add((Rank(m, first), DMath.Hypot(it.X - x, it.Y - y), it.I, near.Count));
            }
            near.Sort((a, b) => a.rank != b.rank ? a.rank - b.rank : a.d != b.d ? a.d.CompareTo(b.d) : a.order - b.order);
            int got = 0;
            for (; got < near.Count && got < most && S.Pouch.Count < PouchMax; got++)
            {
                int i = near[got].i;
                S.Pouch.Add(G.Mat[i] | G.Heat[i] << 8);
                G.Set(i, 0);
            }
            if (got == 0) return;
            StructureChanged(true);
            Fx.Spark(x, y, Math.Min(10, 3 + (got >> 3)), 0xff9d57, -30, .55);
        }

        /// <summary>Bãi vật chất ngon nhất quanh đây: lúc thì ưu tiên gỗ, lúc thì ưu tiên đá.</summary>
        Spot FindFeast(double nearX, double nearY, out byte mat)
        {
            double px = Body.Cx, py = Body.Cy;
            Spot? Look(byte m, int y0, int y1) => Scan(m, 14, GW - 15, 8, y0, y1, 8, (x, y) => {
                double d = DMath.Hypot(x - px, y - py);
                return d > 220 ? double.NaN : -d * .55 - DMath.Hypot(x - nearX, y - nearY) * .45 + (y < 200 ? 35 : 0);
            });
            bool woodFirst = Random.Next() < .52;
            mat = woodFirst ? Mat.Wood : Mat.Stone;
            Spot? at = woodFirst ? Look(Mat.Wood, 60, 212) : Look(Mat.Stone, 90, 224);
            if (at == null)
            {
                mat = woodFirst ? Mat.Stone : Mat.Wood;
                at = woodFirst ? Look(Mat.Stone, 90, 224) : Look(Mat.Wood, 60, 212);
            }
            if (at == null)
            {
                mat = Mat.Dirt;
                at = Look(Mat.Dirt, 180, 222);
            }
            return at ?? new Spot(Clamp(px, 24, GW - 25), DMath.Min(GH - 16, SurfaceBelow(DMath.Round(px), DMath.Round(py)) + 2));
        }

        // ================================================================ đúc
        bool Blocked(int x, int y)
        {
            int i = y * GW + x;
            return G.Dyn[i] != 0 || (G.Mat[i] != 0 && !Open(x, y)) || E.Vines.NearAnyone(x, y);
        }

        static readonly (int x, int y)[] Nudges = { (0, 0), (0, -10), (0, -20), (10, -8), (-10, -8), (0, 10), (18, -12), (-18, -12),
            (0, -32) };

        /// <summary>Chỗ trống gần (x, y) để đặt khuôn; không có thì đành đúc hơi cao lên.</summary>
        void FindRoom(double x, double y, (int x, int y)[] mold, out int px, out int py)
        {
            foreach ((int dx, int dy) in Nudges)
            {
                double tx = Clamp(x + dx, 18, GW - 19);
                double ty = Clamp(y + dy, 22, GH - 24);
                bool ok = true;
                for (int k = 0; k < mold.Length && ok; k += 2)
                {
                    int cx = DMath.Round(tx + mold[k].x);
                    int cy = DMath.Round(ty + mold[k].y);
                    ok = cx >= 6 && cx < GW - 6 && cy >= 14 && cy < GH - 15 && !Blocked(cx, cy);
                }
                if (!ok) continue;
                px = DMath.Round(tx);
                py = DMath.Round(ty);
                return;
            }
            px = DMath.Round(Clamp(x, 18, GW - 19));
            py = DMath.Round(Clamp(y - 18, 22, GH - 24));
        }

        /// <summary>Đúc một vũ khí thật từ vật chất trong túi, thiếu thì gặm thêm ngay gần đó. null nếu vẫn không đủ.</summary>
        SwarmWeapon Forge(double x, double y, (int x, int y)[] mold, byte prefer = 0)
        {
            int need = mold.Length;
            if (S.Pouch.Count < need)
            {
                Spot feast = FindFeast(x, y, out byte mat);
                Gnaw(feast.X, feast.Y, 18, need - S.Pouch.Count + 14, prefer != 0 ? prefer : mat);
            }
            if (S.Pouch.Count < Math.Min(22, need))
                Gnaw(Cx, SurfaceBelow(DMath.Round(Cx), DMath.Round(Cy)) + 4, 22, need - S.Pouch.Count + 12);
            if (S.Pouch.Count < 14) return null;

            FindRoom(x, y, mold, out int px, out int py);
            var cells = new List<LooseCell>();
            var raw = new List<int>();
            for (int k = 0; k < mold.Length && S.Pouch.Count > 0; k++)
            {
                int cx = px + mold[k].x, cy = py + mold[k].y;
                if (cx < 5 || cx >= GW - 5 || cy < 5 || cy >= GH - 14 || Blocked(cx, cy)) continue;
                int bit = S.Pouch[S.Pouch.Count - 1];
                S.Pouch.RemoveAt(S.Pouch.Count - 1);
                raw.Add(bit);
                byte m = (byte)bit;                                     // bột rời nén chặt lại thành chất rắn
                cells.Add(new LooseCell
                {
                    X = cx,
                    Y = cy,
                    Mat = m == Mat.Gravel ? Mat.Stone : m == Mat.Mud ? Mat.Dirt : m,
                    Heat = (byte)(bit >> 8)
                });
            }
            if (cells.Count < 12)
            {
                S.Pouch.AddRange(raw);
                return null;
            }
            byte most = Commonest(cells);
            var w = new SwarmWeapon
            {
                Chunk = W.Chunks.MakeFrom(cells, 0, 0, Me, Me),
                InitialLive = cells.Count,
                Material = most,
                Speed = most == Mat.Wood ? 1.28 : most == Mat.Stone ? .92 : 1.05
            };
            S.Weapons.Add(w);
            Fx.Ring(px, py, 18, most == Mat.Wood ? 0xe6c28b : 0xff6b6b);
            Fx.Spark(px, py, 12, 0xffd27a, -25, .6);
            Fx.Shake(4);
            return w;
        }

        /// <summary>Chất chiếm nhiều ô nhất; bằng nhau thì lấy chất gặp trước.</summary>
        static byte Commonest(List<LooseCell> cells)
        {
            var count = new int[256];
            foreach (LooseCell c in cells) count[c.Mat]++;
            byte best = cells[0].Mat;
            foreach (LooseCell c in cells)
                if (count[c.Mat] > count[best]) best = c.Mat;
            return best;
        }

        // ---------------------------------------------------------------- khuôn
        static (int, int)[] Mold(params (int x0, int x1, int y0, int y1, bool rows)[] boxes)
        {
            var p = new List<(int, int)>();
            foreach ((int x0, int x1, int y0, int y1, bool rows) in boxes)
                if (rows)
                    for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) p.Add((x, y));
                else
                    for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) p.Add((x, y));
            return p.ToArray();
        }

        static (int x, int y)[] Mirror((int x, int y)[] mold) => Array.ConvertAll(mold, p => (-p.x, p.y));

        /// <summary>Kiếm dựng đứng, mũi chĩa xuống: cán, chắn tay, lưỡi, mũi vát.</summary>
        static readonly (int x, int y)[] SwordMold = Mold((-1, 1, -18, -13, true), (-6, 6, -12, -10, true), (-2, 2, -9, 6, true),
            (-1, 1, 7, 9, true), (0, 0, 10, 12, true));

        /// <summary>Thương nằm ngang chĩa sang phải: chuôi, gờ khoá, thân thuôn dần.</summary>
        static readonly (int x, int y)[] LanceMold = Mold((-14, -9, -1, 1, false), (-8, -6, -3, 3, false), (-5, 4, -2, 2, false),
            (5, 9, -1, 1, false), (10, 14, 0, 0, false));

        static readonly (int x, int y)[] LanceMoldLeft = Mirror(LanceMold);

        /// <summary>Một phiến song đao, mũi nhọn quay sang phải (vào giữa).</summary>
        static readonly (int x, int y)[] CleaverMold = Mold((-1, 1, -7, -5, true), (-2, 2, -4, 4, true), (-1, 1, 5, 7, true),
            (3, 3, -2, 2, true), (4, 4, 0, 0, true));

        static readonly (int x, int y)[] CleaverMoldLeft = Mirror(CleaverMold);

        /// <summary>Búa chữ T: cán ngắn, đầu búa dày vát góc.</summary>
        static readonly (int x, int y)[] HammerMold = Mold((-1, 1, -11, -5, true), (-5, 5, -4, -4, true), (-6, 6, -3, 3, true),
            (-5, 5, 4, 4, true));
    }
}
