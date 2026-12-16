using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;
using Segment = Battle.Bosses.CentipedeMemory.Segment;

namespace Battle.Bosses
{
    /// <summary>
    /// BÁCH TÚC CỔ XƯƠNG — con rết xương bay: Hộp Sọ kéo theo sáu đốt, MỖI ĐỐT LÀ MỘT KHỐI RẮN THẬT nối bằng lò xo.
    /// <para>Vì là khối thật nên cả năm hệ đánh thẳng vào từng đốt: chụp giằng co, trói ghim, bẻ đôi, chém vỡ, đốt cháy đốt gỗ, nung chảy
    /// đốt đá, dội nước gây sốc nhiệt. Đốt bị giật hay phản ngược mà bay trúng Hộp Sọ thì nó choáng ngay.</para>
    /// <para>Còn đủ đốt thì Hộp Sọ có giáp. Mất gần nửa số đốt thì đứt cột sống, chúi đất, hở Lõi. Hết hở thì gặm sàn đúc đốt mới: gặm
    /// chất nào, đốt mới mang chất đó.</para>
    /// </summary>
    public sealed partial class CentipedeScript : BossScript<CentipedeNumbers, CentipedeMemory, CentipedeMove>
    {
        /// <summary>Khoảng cách giữa hai khớp · trần và sàn của vùng bay.</summary>
        const double Spacing = 16, FlyTop = 32, FlyBottom = 198;
        static readonly (int x, int y)[] Vertebra = MakeVertebra();

        public CentipedeScript() : base("bach-tuc-co-xuong") { }
        protected override BossNumbers ReadNumbers(NumberTable t, ArmorRule armor) => new CentipedeNumbers(t, armor);

        protected override void Define()
        {
            Move("tailWhip", TailWhip, start: AimWhip);
            Move("coilWheel", CoilWheel, start: AimWheel);
            Move("fangLunge", FangLunge, start: AimLunge);
            Move("ribCageTrap", RibCageTrap, start: AimCage);
            Move("spineVolley", SpineVolley, () => S.Spine.Count >= 4 ? new Spot(FoeX, FoeY) : (Spot?)null,
                () => S.Spine.Count >= 4 ? new Spot(HandX, HandY) : (Spot?)null);
            When("foeInCoilReach", () => Stage > 1 && B.FoeDistance < 128 && S.Spine.Count >= 4);
            When("foeFarAway", () => Stage > 1 && B.FoeDistance > 120 && S.Spine.Count >= 5);
            When("spineLongEnough", () => S.Spine.Count >= 4);
            When("foeInWhipReach", () => B.FoeDistance < 165 && S.Spine.Count >= 3);
            Pick("cageOrVolley", () => B.FoeDistance < 135 ? "ribCageTrap" : "spineVolley");
        }

        // ================================================================ rình và sự kiện
        /// <summary>Uốn lượn cạnh đối thủ, hơi cao hơn đầu nó.</summary>
        public override void Idle()
        {
            S.FollowY = false;
            double t = Frame * .036, ease = DMath.Min(1, Dt * 4.2);
            double wantX = Clamp(FoeX + (Cx >= FoeX ? 1 : -1) * (86 + DMath.Sin(t) * 28), 38, GW - 39);
            double wantY = Clamp(DMath.Min(FoeY - 36, 138) + DMath.Cos(t * 1.4) * 24, FlyTop, FlyBottom - 24);
            B.GoalX += (wantX - B.GoalX) * ease;
            S.HoverY += (wantY - S.HoverY) * ease;
        }

        public override void PhaseStarted()
        {
            if (Stage == 3)
            {
                Say("CUỒNG CỐT ĐỨT KHỚP!", 1.6);
                Fx.Shake(8);
                Fx.Ring(Cx, Cy, 28, 0xff9d57);
            }
            else
            {
                Say("BÁCH TÚC CUỘN LỒNG!", 1.4);
                Fx.Shake(5);
                Fx.Ring(Cx, Cy, 22, 0xffd27a);
            }
        }

        public override void Hurt(double damage, bool open)
        {
            if (Life.Hp <= 0)
            {
                Died();
                return;
            }                                                           // đã gục mà còn trúng thêm đòn trong cùng khung
            if (!open || !WindowSpent(damage, N.WinCap)) return;
            EndStagger();
            Say("CỘT SỐNG KHÉP LÕI!", .7);
        }

        public override void Guarded(double damage, bool heavy, in Blow blow)
        {
            S.GuardFlash = .14;
            Fx.Spark(Cx, Cy, 3, 0xe8dfc8, -20, .45, .6);
        }

        /// <summary>Gặm sàn đúc lại vài đốt đã mất, hất văng ai đứng sát, rồi vọt lên.</summary>
        public override void Recovered()
        {
            B.WindowDamage = 0;
            S.ImmuneTime = 5.5;
            S.Landed = false;
            double need = DMath.Min(4, N.SegCount - S.Spine.Count);
            for (int k = 0; k < need; k++)
            {
                double x = Cx, y = Cy;
                if (S.Spine.Count > 0)
                {
                    Segment last = S.Spine[S.Spine.Count - 1];
                    Look(last);
                    x = last.X;
                    y = last.Y;
                }
                AddSegment(x - Face * Spacing, y - 6, Mat.Stone, true);
            }
            Do.Force(Cx, Cy, 36, 400, 120, Effects.Flow.Outward);
            Do.Hit(Cx, Cy, 36, 8, 245, 170, new Cause(Me, Element.Earth, silent: true), .35);
            Fx.Ring(Cx, Cy, 34, 0xe8dfc8);
            Fx.Shake(7);
            Body.Vy = -190;
            S.HoverY = 86;
            Say("GẶM SÀN NỐI ĐỐT XƯƠNG!", 1.3);
        }

        /// <summary>Gục: cả bộ xương đổ xuống sàn.</summary>
        public override void Died()
        {
            foreach (Segment g in S.Spine)
            {
                if (!W.Chunks.Alive(g.Chunk)) continue;
                if (Tugging(g.Chunk))
                {
                    E.Grip.Win(g.Chunk, E.Grip.Of(g.Chunk).Challenger, Me, false);
                    continue;
                }
                ref Chunk c = ref ChunkOf(g.Chunk);
                if (c.HeldBy != Me) continue;
                c.HeldBy = c.Owner = Entity.None;
                c.Vx *= .3;
                c.Vy = DMath.Max(20, c.Vy * .3);
            }
            S.Spine.Clear();
        }

        // ================================================================ đúc đốt xương
        /// <summary>Khuôn một đốt 9×7: sống lưng dày ở giữa, hai cặp xương sườn nhô ra hai bên.</summary>
        static (int, int)[] MakeVertebra()
        {
            var p = new List<(int, int)>();
            for (int y = -3; y <= 3; y++)
                for (int x = -4; x <= 4; x++)
                    if (!(Math.Abs(x) >= 3 && Math.Abs(y) == 3) && !(Math.Abs(x) == 4 && y == 0)) p.Add((x, y));
            return p.ToArray();
        }

        /// <summary>Lần đầu ra trận: mọc đủ đốt sau lưng, xen hai đốt gỗ khô vào giữa các đốt đá.</summary>
        void Build()
        {
            S.Built = true;
            S.HoverY = S.WantY = Cy;
            for (int k = 0; k < N.SegCount; k++)
                AddSegment(Clamp(Cx + (k + 1) * Spacing, 16, GW - 17), Clamp(Cy + DMath.Sin(k * .9) * 8, 28, GH - 24),
                    k == 1 || k == 3 ? Mat.Wood : Mat.Stone, false);
        }

        bool Blocked(int x, int y)
        {
            int i = y * GW + x;
            return G.Dyn[i] != 0 || (G.Mat[i] != 0 && !Open(x, y)) || E.Vines.NearAnyone(x, y);
        }

        static readonly (int x, int y)[] Nudges = { (0, 0), (0, -10), (10, -6), (-10, -6), (0, 10), (16, -12), (-16, -12), (0, -22),
            (22, 0), (-22, 0) };

        bool FindRoom(double cx, double cy, out int x, out int y)
        {
            foreach ((int dx, int dy) in Nudges)
            {
                double tx = Clamp(cx + dx, 14, GW - 15);
                double ty = Clamp(cy + dy, 22, GH - 20);
                bool ok = true;
                for (int k = 0; k < Vertebra.Length && ok; k += 2)
                {
                    int px = DMath.Round(tx + Vertebra[k].x);
                    int py = DMath.Round(ty + Vertebra[k].y);
                    ok = px >= 6 && px < GW - 6 && py >= 16 && py < GH - 15 && !Blocked(px, py);
                }
                x = DMath.Round(tx);
                y = DMath.Round(ty);
                if (ok) return true;
            }
            x = y = 0;
            return false;
        }

        /// <summary>Đúc một đốt gần (cx, cy). gnaw: gặm thật vật chất dưới sàn làm nguyên liệu, vật chất chỉ chuyển chỗ.</summary>
        void AddSegment(double cx, double cy, byte material, bool gnaw)
        {
            if (!FindRoom(cx, cy, out int sx, out int sy)) return;
            List<LooseCell> raw = gnaw ? GnawFloor(ref material) : null;
            var cells = new List<LooseCell>();
            for (int k = 0; k < Vertebra.Length; k++)
            {
                int x = sx + Vertebra[k].x, y = sy + Vertebra[k].y;
                if (x < 5 || x >= GW - 5 || y < 5 || y >= GH - 14 || Blocked(x, y)) continue;
                bool own = raw != null && k < raw.Count;
                cells.Add(new LooseCell { X = x, Y = y, Mat = own ? raw[k].Mat : material, Heat = own ? raw[k].Heat : (byte)0 });
            }
            if (cells.Count < 14) return;
            Entity e = W.Chunks.MakeFrom(cells, 0, 0, Me, Me);
            S.Spine.Add(new Segment { Chunk = e, InitialLive = cells.Count, Material = material, X = sx, Y = sy });
            if (!gnaw) return;
            Fx.Ring(sx, sy, 14, material == Mat.Wood ? 0xe6c28b : 0xd8e0f5);
            Fx.Spark(sx, sy, 8, 0xffd27a, -30, .5);
        }

        /// <summary>Gặm các ô sàn gần nhất. Sỏi nén lại thành đá, bùn thành đất; chất chiếm nhiều nhất quyết định tính của đốt.</summary>
        List<LooseCell> GnawFloor(ref byte material)
        {
            int gx = DMath.Round(Cx);
            int gy = Math.Min(GH - 14, SurfaceBelow(gx, DMath.Round(Cy)) + 4);
            var near = new List<(double d, int i)>();
            Disc.Cursor it = new Disc(gx, gy, 24).Cells();
            while (it.Next())
            {
                if (it.X < 5 || it.X >= GW - 5 || it.Y < 14 || it.Y >= GH - 14 || G.Dyn[it.I] != 0 || G.Pocc[it.I] != 0) continue;
                byte m = G.Mat[it.I];
                if (m == Mat.Stone || m == Mat.Wood || m == Mat.Dirt || m == Mat.Mud || m == Mat.Gravel)
                    near.Add((DMath.Hypot(it.X - gx, it.Y - gy), it.I));
            }
            if (near.Count < 16) return null;
            near.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.i.CompareTo(b.i));
            var raw = new List<LooseCell>();
            int wood = 0, stone = 0;
            for (int k = 0; k < Math.Min(near.Count, Vertebra.Length); k++)
            {
                int i = near[k].i;
                byte m = G.Mat[i], heat = G.Heat[i];
                G.Set(i, 0);
                m = m == Mat.Gravel ? Mat.Stone : m == Mat.Mud ? Mat.Dirt : m;
                if (m == Mat.Wood) wood++;
                else if (m == Mat.Stone) stone++;
                raw.Add(new LooseCell { Mat = m, Heat = heat });
            }
            material = wood >= raw.Count * .45 ? Mat.Wood : stone >= raw.Count * .4 ? Mat.Stone : Mat.Dirt;
            StructureChanged(true);
            return raw;
        }

        // ================================================================ mỗi khung
        public override void Passive()
        {
            if (!S.Built) Build();
            WatchSpine();
            Slither();
        }

        /// <summary>Ghi lại tâm khối của đốt. False nếu khối đã vỡ.</summary>
        bool Look(Segment g)
        {
            if (!W.Chunks.Alive(g.Chunk)) return false;
            g.X = ChunkOf(g.Chunk).Cx;
            g.Y = ChunkOf(g.Chunk).Cy;
            return true;
        }

        /// <summary>Xem từng đốt: vỡ, bị cướp, bị giằng co, mất quá nửa, cháy, sốc nhiệt. Mất quá nhiều đốt thì đứt cột sống.</summary>
        void WatchSpine()
        {
            S.ImmuneTime = DMath.Max(0, S.ImmuneTime - Dt);
            S.GuardFlash = DMath.Max(0, S.GuardFlash - Dt);
            S.JawOpen = DMath.Max(0, S.JawOpen - Dt * 2.5);
            S.PullX = S.PullY = 0;
            string lost = null;
            for (int k = S.Spine.Count - 1; k >= 0; k--)
            {
                Segment g = S.Spine[k];
                g.HotFlash = DMath.Max(0, g.HotFlash - Dt);
                g.Tugged = false;
                string why = Look(g) ? Examine(g, k) : "VỠ ĐỐT XƯƠNG — RẾT MẤT KHỚP!";
                if (why == null) continue;
                S.Spine.RemoveAt(k);
                lost = why;
            }
            if (BonkedByOwnBone()) return;
            if (lost == null || B.Stagger > 0) return;
            if (S.Spine.Count <= N.DropSegs && S.ImmuneTime <= 0)
                Collapse("ĐỨT CỘT SỐNG — HỘP SỌ CHÚI ĐẤT HỞ LÕI!", 8, Element.Neutral, 0xffd27a, 110);
            else Say(lost, 1);
        }

        /// <summary>Một đốt còn khối: trả về lý do mất đốt, null nếu vẫn còn nối.</summary>
        string Examine(Segment g, int index)
        {
            Entity e = g.Chunk;
            if (Frame % 24 == 0)
            {
                ChunkOf(e).Hit.Clear();
                ChunkOf(e).Crush.Clear();
            }
            Entity owner = ChunkOf(e).Owner;
            if (!owner.IsNone && owner != Me)                           // bị giật đứt
            {
                S.Flying.Add(new CentipedeMemory.Loose { Chunk = e, Left = 3 });
                Fx.Ring(g.X, g.Y, 18, 0xffd27a);
                Fx.Spark(g.X, g.Y, 14, 0xf0d3a8, -30);
                Fx.Shake(6);
                Fx.HitStop(2);
                HurtSelf(10, Element.Earth);
                return "GIẬT ĐỨT ĐỐT XƯƠNG!";
            }
            if (Tugging(e))                                             // rết kéo lại, và đầu rết bị ghì ngược
            {
                g.Tugged = true;
                TugPull(e, 1.08);
                double dx = g.X - Cx;
                double dy = g.Y - Cy;
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                if (d > Spacing * (index + 1) * .9)
                {
                    S.PullX += dx / d * 190;
                    S.PullY += dy / d * 190;
                }
                if (!(B.TellTime > 0)) Say("GIẰNG CO ĐỐT XƯƠNG #" + (index + 1) + "!", .3);
            }
            if (ChunkOf(e).Live < DMath.Max(12, g.InitialLive * .48))    // bị chém, bẻ, đục mất quá nửa
            {
                double hot = ChunkOf(e).Hot;
                RetireChunk(e);
                for (int k = 0; k < 10 && GrainsFree > 25; k++)
                {
                    double a = Random.Next() * Math.PI * 2;
                    double sp = 85 + Random.Next() * 130;
                    W.Spawn(g.X, g.Y, Mat.Gravel, DMath.Cos(a) * sp, DMath.Sin(a) * sp - 40, element: Element.Earth, heat: (int)hot);
                }
                Fx.Ring(g.X, g.Y, 18, 0xf0d3a8);
                Fx.Shake(6);
                HurtSelf(9, Element.Neutral);
                return "VỠ ĐỐT XƯƠNG — RẾT MẤT KHỚP!";
            }
            return Temperature(g);
        }

        /// <summary>
        /// Lửa và dung nham quanh đốt nung nó nóng dần, nước làm nguội. Đốt nóng gặp nước thì nứt vỡ; quá nhiệt thì cháy hay
        /// chảy.
        /// </summary>
        string Temperature(Segment g)
        {
            int fire = 0, water = 0;
            Disc.Cursor it = new Disc(g.X, g.Y, 9).Cells();
            while (it.Next())
            {
                byte m = G.Mat[it.I];
                if (m == Mat.Fire) fire++;
                else if (m == Mat.Lava) fire += 3;
                else if (G.Heat[it.I] > 140) fire++;
                else if (m == Mat.Water) water++;
            }
            ref Chunk c = ref ChunkOf(g.Chunk);
            if (fire >= 2)
            {
                Warm(g.Chunk, (50 + fire * 12) * Dt);
                g.HotFlash = .15;
            }
            else if (c.Hot > 0) c.Hot = DMath.Max(0, c.Hot - (water >= 3 ? 60 : 12) * Dt);
            bool wood = g.Material == Mat.Wood;
            if (water >= 4 && c.Hot >= 145)
            {
                Do.Place(g.X, g.Y, Mat.Steam, 16, 10, new LifeRange(45, 80));
                Break(g, Element.Water, 0xcfeaff);
                return "SỐC NHIỆT — VỠ ĐỐT XƯƠNG!";
            }
            if (c.Hot < (wood ? N.WoodBurnAt : N.StoneMeltAt)) return null;
            Do.Heat(g.X, g.Y, 14, 230);
            Do.Place(g.X, g.Y, wood ? Mat.Fire : Mat.Lava, 14, 8, new LifeRange(40, 75));
            Break(g, Element.Fire, 0xff7a2f);
            return "ĐỐT XƯƠNG KHÔ BỐC CHÁY ĐỨT KHỚP!";
        }

        void Break(Segment g, Element by, int rgb)
        {
            RetireChunk(g.Chunk);
            Fx.Ring(g.X, g.Y, 18, rgb);
            Fx.Shake(7);
            HurtSelf(11, by);
        }

        /// <summary>Đốt đã rời thân mà bị ném hoặc phản ngược trúng Hộp Sọ: choáng ngay.</summary>
        bool BonkedByOwnBone()
        {
            for (int k = S.Flying.Count - 1; k >= 0; k--)
            {
                CentipedeMemory.Loose f = S.Flying[k];
                f.Left -= Dt;
                if (!W.Chunks.Alive(f.Chunk) || f.Left <= 0)
                {
                    S.Flying.RemoveAt(k);
                    continue;
                }
                ref Chunk c = ref ChunkOf(f.Chunk);
                if (c.Owner.IsNone || c.Owner == Me || !c.HeldBy.IsNone || DMath.Hypot(c.Vx, c.Vy) <= 95
                    || DMath.Hypot(c.Cx - Cx, c.Cy - Cy) >= 20)
                    continue;
                S.Flying.RemoveAt(k);
                Bonk(14, 120);
                return true;
            }
            return false;
        }

        void Bonk(double damage, double fall) => Collapse("ĐỐT XƯƠNG ĐẬP NGƯỢC VÀO SỌ — CHOÁNG LÕI!", damage, Element.Wind, 0x8fe3d0, fall);

        /// <summary>Hộp Sọ chúi xuống đất, Lõi Tủy hở.</summary>
        void Collapse(string tell, double damage, Element by, int rgb, double fall)
        {
            if (B.Stagger > 0 || S.ImmuneTime > 0) return;
            B.WindowDamage = 0;
            S.Landed = S.FollowY = false;
            if (B.Move != null)
            {
                B.Move = null;
                B.Cooldown = .9;
            }
            Stagger(N.StaggerTime);
            StunAtLeast(Me, .55);
            Body.Vy = fall;
            Say(tell, 1.6);
            HurtSelf(damage, by);
            Fx.Ring(Cx, Cy, 28, rgb);
            Fx.Spark(Cx, Cy, 20, 0xf0d3a8, -40);
            Fx.Shake(10);
            Fx.HitStop(3);
        }

        /// <summary>Hộp Sọ bay tới độ cao mong muốn; các đốt trườn theo, đốt sau bám đốt trước.</summary>
        void Slither()
        {
            ref Body p = ref Body;
            bool down = B.Stagger > 0;
            if (!down)
            {
                double want = S.FollowY ? Clamp((S.WantY - Cy) * 7.5, -240, 240)
                    : Piloted ? PilotClimb(155, FlyTop, GH - 36)
                    : Clamp((Clamp(S.HoverY, FlyTop, FlyBottom) - Cy) * 5.2, -165, 165);
                p.Vx += S.PullX * Dt * 2.2;
                Hover(want + S.PullY * .45, 8.5);
            }
            else if (p.Ground && !S.Landed)
            {
                S.Landed = true;
                Fx.Shake(8);
                Fx.Ring(Cx, p.Y + p.H, 22, 0xffd27a);
                Fx.Spark(Cx, p.Y + p.H, 14, 0xf0d3a8, -45);
            }
            // đòn tự lái các đốt
            if (B.Move != null && (B.Move.Def.Id == "coilWheel" || B.Move.Def.Id == "tailWhip" || B.Move.Def.Id == "ribCageTrap")) return;

            double px = Cx, py = Cy;
            for (int k = 0; k < S.Spine.Count; k++)
            {
                Segment g = S.Spine[k];
                if (!Look(g)) continue;
                if (!g.Tugged) Follow(g, k, px, py, down);
                px = g.X;
                py = g.Y;
            }
        }

        void Follow(Segment g, int index, double px, double py, bool down)
        {
            double dx = g.X - px;
            double dy = g.Y - py;
            double d = DMath.Hypot(dx, dy);
            if (d < 1)
            {
                dx = -Face;
                dy = -.2;
                d = 1;
            }
            double ux = dx / d;
            double uy = dy / d;
            double wave = down ? 0 : DMath.Sin(Frame * .14 - index * .85) * 4.5;
            double tx = Clamp(px + ux * Spacing - uy * wave, 12, GW - 13);
            double ty = down
                ? DMath.Min(GH - 18, SurfaceBelow(DMath.Round(tx), DMath.Round(py) - 10) - 6)
                : Clamp(py + uy * Spacing + ux * wave, 18, GH - 19);
            Steer(g.Chunk, tx, ty, down ? 8 : 13, down ? 160 : 285, down ? 8 : 13);
            ref Chunk c = ref ChunkOf(g.Chunk);
            if (!down && d > Spacing * 1.65 && DMath.Hypot(c.Vx, c.Vy) < 18) c.Vy -= 120 * Dt * 8;    // kẹt gờ thấp: nhấc lên một chút
        }
    }
}
