using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>Tám đòn của nhện. Nhánh Manual là phần riêng của người lái; nhánh còn lại là AI.</summary>
    public sealed partial class SpiderScript
    {
        // ================================================================ tìm mục tiêu trên địa hình
        /// <summary>Trụ gỗ gần đối thủ, ưu tiên trụ đang đỡ đá phía trên (rút là sập cầu).</summary>
        Spot? Pillar() => Scan(Mat.Wood, 36, GW - 36, 6, 132, 210, 6, (x, y) => {
            double me = DMath.Hypot(x - Cx, y - Cy);
            if (me > Reach || me < 20) return double.NaN;
            bool bridge = false;
            for (int up = y - 4; up >= Math.Max(40, y - 48) && !bridge; up -= 4) bridge = G.Mat[up * GW + x] == Mat.Stone;
            return (bridge ? 60 : 0) - DMath.Hypot(x - FoeX, y - FoeY) * .7 - me * .25;
        });

        /// <summary>Con mồi đang trong kén: trụ đỡ đá ngay phía trên nó.</summary>
        Spot? PillarAboveFoe() => Scan(Mat.Wood, 36, GW - 36, 6, 132, 210, 6, (x, y) => {
            double me = DMath.Hypot(x - Cx, y - Cy);
            return me > Reach || me < 20 || Math.Abs(x - FoeX) > 60 ? double.NaN : -Math.Abs(x - FoeX) - me * .2;
        });

        /// <summary>Tảng đá trong tầm, ưu tiên đá trên cao (cầu) và cách Lõi một quãng vừa tay.</summary>
        Spot? Stone() => Scan(Mat.Stone, 24, GW - 24, 8, 104, 228, 6, (x, y) => {
            double me = DMath.Hypot(x - Cx, y - Cy);
            return me > Reach || me < 24 ? double.NaN : (y < 190 ? 55 : 0) - Math.Abs(me - 78) * .5;
        });

        /// <summary>Người lái: ô đúng chất gần tay nhất, trong vùng tay, miễn là tay rễ với tới.</summary>
        Spot? NearHand(byte mat, double least)
        {
            int ax = DMath.Round(HandX);
            int ay = DMath.Round(HandY);
            int r = (int)DMath.Max(6, B.HandR + 3);
            return Scan(mat, Math.Max(8, ax - r), Math.Min(GW - 8, ax + r), 1, Math.Max(8, ay - r), Math.Min(GH - 16, ay + r), 1,
                (x, y) => {
                    double hand = DMath.Hypot(x - ax, y - ay);
                    double me = DMath.Hypot(x - Cx, y - Cy);
                    return hand > r || me > Reach || me < least ? double.NaN : -hand;
                });
        }

        Spot? AimWood() => NearHand(Mat.Wood, 20);
        Spot? AimStone() => NearHand(Mat.Stone, 24);

        /// <summary>Chuột trái: tay chạm trụ gỗ hay tảng đá thì nắm cái gần tay hơn.</summary>
        string GrabNearest()
        {
            Spot? wood = AimWood(), stone = AimStone();
            if (wood == null && stone == null) return null;
            if (stone == null) return "pillarYank";
            if (wood == null) return "rockShield";
            return DMath.Hypot(wood.Value.X - HandX, wood.Value.Y - HandY) <= DMath.Hypot(stone.Value.X - HandX, stone.Value.Y - HandY)
                ? "pillarYank"
                : "rockShield";
        }

        bool HandOnGround => SurfaceBelow(DMath.Round(HandX), DMath.Round(HandY) - 4) - HandY <= 12;

        /// <summary>
        /// Người lái đang giữ nút: khối bay theo tay. Thả (hoặc giữ quá lâu): vẩy nhanh thì ném theo cú vẩy, thả nhẹ thì buông rơi tại chỗ.
        /// True khi đã buông.
        /// </summary>
        bool CarryByHand(Arm arm, Entity e, double gain, double max, double rate, string tell)
        {
            double cx = ChunkOf(e).Cx, cy = ChunkOf(e).Cy;
            arm.TipX = cx;
            arm.TipY = cy;
            if (Held && Now.T < N.HoldMax)
            {
                Steer(e, HandX, HandY, gain, max, rate);
                Say(tell);
                return false;
            }
            double speed = Flick(out double vx, out double vy);
            if (speed > 55)
            {
                double k = DMath.Min(1.2, 380 / speed);
                ThrowChunk(e, vx * k, vy * k - 30);
                Fx.Streak(cx, cy, cx + vx / speed * 24, cy + vy / speed * 24, .2);
            }
            else ThrowChunk(e, ChunkOf(e).Vx * .3, DMath.Max(0, ChunkOf(e).Vy * .3));
            return true;
        }

        // ================================================================ giăng tơ
        void Weave()
        {
            BossMove m = Now;
            Arm arm = ArmToward(m.X);
            if (m.Sub == 0)                                             // tay phóng xuống chân sợi
            {
                ReachTo(arm, m.X, m.Y, .3);
                if (m.T < .34) return;
                M.Grown = SpinStrand((int)m.X, (int)m.Y);
                Next();
            }
            else if (m.T >= .14) End(M.Grown > 0 ? N.WeaveCd : .5, M.Grown > 0 ? null : "KHÔNG CÓ CHỖ GIĂNG TƠ");
        }

        // ================================================================ rút trụ, dựng khiên, bẻ đá
        void PillarYank()
        {
            BossMove m = Now;
            Arm arm = ArmToward(m.X);
            if (m.Sub == 0)
            {
                ReachTo(arm, m.X, m.Y, .48);
                if (m.T < .52) return;
                Entity got = RipChunk(m.X, m.Y, Mat.Wood, 95, Tall);
                if (got.IsNone)
                {
                    End(.9);
                    return;
                }
                arm.Chunk = got;
                Next("NÉM TRỤ GỖ!");
                return;
            }
            Entity e = arm.Chunk;
            if (!Holds(e, false))
            {
                End(1.1);
                return;
            }
            if (Manual)
            {
                if (CarryByHand(arm, e, 11, 240, 12, "CẦM TRỤ GỖ · THẢ ĐỂ NÉM")) End(1.5);
                return;
            }
            double cx = ChunkOf(e).Cx, cy = ChunkOf(e).Cy;              // AI: nhấc lên ngang vai rồi ném
            arm.TipX = cx;
            arm.TipY = cy;
            Steer(e, Clamp(Cx + (Cx > FoeX ? 30 : -30), 24, GW - 24), Clamp(Cy - 18, 28, 120), 11, 240, 12);
            if (m.T < .65) return;
            double dx = FoeX - cx;
            double dy = FoeY - 8 - cy;
            double d = DMath.Or(DMath.Hypot(dx, dy), 1);
            ThrowChunk(e, dx / d * 340, dy / d * 340 - 45);
            Fx.Streak(cx, cy, cx + dx / d * 24, cy + dy / d * 24, .2);
            End(1.5);
        }

        void RockShield()
        {
            BossMove m = Now;
            Arm arm = ArmToward(m.X);
            if (m.Sub == 0)
            {
                ReachTo(arm, m.X, m.Y, .42);
                if (m.T < .45) return;
                Entity got = RipChunk(m.X, m.Y, Mat.Stone, 105, Wide);
                if (got.IsNone)
                {
                    End(.9);
                    return;
                }
                arm.Chunk = got;
                Next("KHIÊN ĐÁ KIẾN TRÚC");
                return;
            }
            Entity e = arm.Chunk;
            if (!Holds(e))
            {
                End(1.2);
                return;
            }
            double cx = ChunkOf(e).Cx, cy = ChunkOf(e).Cy;
            if (ChunkOf(e).Hot > N.ShieldHotDrop)                       // đá bị nung quá nóng: bỏng tay, đánh rơi
            {
                arm.Heat = 255;
                Fx.Spark(cx, cy, 12, 0xff7a2f, -30);
                End(1.4, "KHIÊN QUÁ NÓNG — ĐÁNH RƠI!", loose: true);
                return;
            }
            arm.TipX = cx;
            arm.TipY = cy;
            if (Tugging(e))
            {
                TugPull(e, 1.05);
                Say("GIẰNG CO KHIÊN ĐÁ!");
                return;
            }                                                           // Thạch đang cướp khiên
            if (Manual)
            {
                if (Pressed(BossButton.Secondary))                      // tay kia nắm nốt, bẻ đôi
                {
                    Arm other = ArmOn(-arm.Side);
                    other.Active = true;
                    other.Chunk = e;
                    Chain("twinSnap", 1, "ĐANG BẺ ĐÔI TẢNG ĐÁ!");
                    M.Chunk = e;
                    return;
                }
                if (CarryByHand(arm, e, 14, 260, 14, "CẦM KHIÊN ĐÁ · PHẢI: BẺ ĐÔI · THẢ: NÉM")) End(1.4);
                return;
            }
            double dx = FoeX - Cx;
            double dy = FoeY - Cy;
            double d = DMath.Or(DMath.Hypot(dx, dy), 1);
            Steer(e, Clamp(Cx + dx / d * 28, 18, GW - 18), Clamp(Cy + dy / d * 24, 18, GH - 26), 14, 260, 14);
            if (m.T < 2.1) return;
            ThrowChunk(e, dx / d * 355, dy / d * 355 - 40);             // giữ khiên đủ lâu thì ném luôn
            End(1.4);
        }

        void TwinSnap()
        {
            BossMove m = Now;
            Arm left = ArmOn(-1), right = ArmOn(1);
            if (m.Sub == 0)                                             // hai tay cùng vươn tới hai đầu tảng đá
            {
                double t = Clamp(m.T / .42, 0, 1);
                left.Active = right.Active = true;
                left.TipX = Lerp(Cx - 6, m.X - 10, t);
                left.TipY = Lerp(Cy, m.Y, t);
                right.TipX = Lerp(Cx + 6, m.X + 10, t);
                right.TipY = Lerp(Cy, m.Y, t);
                if (m.T < .45) return;
                Entity got = RipChunk(m.X, m.Y, Mat.Stone, 130, Wide);
                if (got.IsNone)
                {
                    End(.9);
                    return;
                }
                left.Chunk = right.Chunk = M.Chunk = got;
                Next("ĐANG BẺ ĐÔI TẢNG ĐÁ!");
                return;
            }
            Entity e = M.Chunk;
            if (!Holds(e))
            {
                End(1.2);
                return;
            }
            double cx = ChunkOf(e).Cx, cy = ChunkOf(e).Cy;
            left.TipX = ChunkOf(e).Left + 2;
            left.TipY = cy;
            right.TipX = ChunkOf(e).Right - 2;
            right.TipY = cy;
            if (Tugging(e))
            {
                TugPull(e, 1.15);
                return;
            }
            if (Manual) Steer(e, HandX, HandY, 11, 240, 12);
            else Steer(e, Clamp(Lerp(Cx, FoeX, .55), 40, GW - 40), Clamp(DMath.Min(Cy - 12, FoeY - 72), 34, 128), 11, 240, 12);
            if (m.T > .42)                                              // giơ cao trên đầu đối thủ rồi kéo nứt
            {
                M.Snap = DMath.Min(1, M.Snap + Dt * N.SnapRate * (FoeInCocoon ? 1.6 : 1));
                Fx.Spark(cx, cy, 1, M.Snap > .55 ? 0xff7a2f : 0xffd9a0, -20, .4, .5);
            }
            if (M.Snap < 1) return;
            SplitChunk(e, SplitStone);
            End(1.7);
        }

        // ================================================================ trói kén
        /// <summary>Tơ vừa rung: vồ đúng người chạm tơ, gần như không gồng.</summary>
        void StartSnare()
        {
            if (!Trembling || (Piloted && HasFoe && S.TremorBy != Foe))
            {
                M.Prey = Foe;
                return;
            }
            M.Prey = S.TremorBy;
            M.Fast = true;
            S.TremorTime = 0;
            Say("TƠ RUNG — VỒ MỒI!");
        }

        void SnareSlam()
        {
            BossMove m = Now;
            bool hasPrey = A.IsAlive(M.Prey);
            double tx = hasPrey ? BodyOf(M.Prey).Cx : FoeX;
            double ty = hasPrey ? BodyOf(M.Prey).Cy : FoeY;
            Arm arm = ArmToward(tx);
            if (m.Sub == 0)                                             // gồng tay, mắt khoá theo mục tiêu
            {
                arm.Active = true;
                arm.TipX = Cx + arm.Side * 12;
                arm.TipY = Cy + 4;
                m.X = tx;
                m.Y = ty;
                if (m.T >= (M.Fast ? .12 : .42)) Next();
            }
            else if (m.Sub == 1)                                        // phóng tơ tới chỗ mục tiêu vừa đứng
            {
                double t = Clamp(m.T / .24, 0, 1);
                arm.TipX = Lerp(Cx, m.X, t);
                arm.TipY = Lerp(Cy, m.Y, t);
                if (hasPrey && DMath.Hypot(arm.TipX - tx, arm.TipY - ty) <= 13)
                {
                    arm.Bound = M.Prey;
                    Next();
                    A.Apply(M.Prey, Status.Entangled, 1.6);
                    bool light = Liftable(M.Prey);
                    Say(light ? "TRÓI KÉO!" : "GIÁP QUÁ NẶNG — KHÔNG NHẤC NỔI!");
                    Fx.Ring(tx, ty, 16, light ? 0x7ae891 : 0xff9d57);
                }
                else if (m.T >= .32) End(1.1);
            }
            else Drag(m, arm);
        }

        /// <summary>Giáp Đá dày làm người nặng quá sức tơ.</summary>
        bool Liftable(Entity f) => E.Vines.MassOfFighter(f) <= N.SnareMaxMass;

        void Drag(BossMove m, Arm arm)
        {
            Entity f = arm.Bound;
            bool alive = A.IsAlive(f), light = alive && Liftable(f);
            if (Manual)                                                 // giữ nút kéo theo tay; thả: vẩy = quật, nhẹ = kén
            {
                if (!alive || !Held || m.T >= SnareHold)
                {
                    if (light) LetGo(m, f);
                    End(1.45);
                    return;
                }
            }
            else if (!alive || m.T >= N.KenDrag)                        // AI: kéo về cạnh Lõi rồi bọc kén
            {
                if (light) Wrap(f);
                else if (alive) A.Apply(f, Status.Entangled, 1.2);
                End(1.25);
                return;
            }
            ref Body b = ref BodyOf(f);
            double cx = b.Cx, cy = b.Cy;
            arm.TipX = cx;
            arm.TipY = cy;
            A.Apply(f, Status.Entangled, .22);
            if (!light)
            {
                Fx.Spark(cx, cy, 1, 0xff9d57, -18, .35, .4);
                return;
            }
            double gx = Clamp(Manual ? HandX : Cx + (cx >= Cx ? 44 : -44), 24, GW - 24);
            double k = DMath.Min(1, Dt * 10);
            double gy = Manual ? Clamp(HandY, 24, GH - 26) : Clamp(Cy + 18, 52, 165);
            b.Vx += (Clamp((gx - cx) * 9, -210, 210) - b.Vx) * k;
            b.Vy += (Clamp((gy - cy) * 9, -210, 210) - b.Vy) * k - W.Rules.Gravity * A.StatusFactor(f, ActorWorld.Factor.Gravity) * Dt;
        }

        void LetGo(BossMove m, Entity f)
        {
            ref Body b = ref BodyOf(f);
            double speed = Flick(out double vx, out double vy);
            if (speed > 55 && m.T < SnareHold)
            {
                double k = DMath.Min(1.3, 320 / speed);
                b.Vx = vx * k;
                b.Vy = vy * k - 60;
                StunAtLeast(f, .32);
            }
            else if (m.T >= .9) Wrap(f);
            else
            {
                b.Vx *= .3;
                b.Vy *= .3;
            }
        }

        /// <summary>Bọc kén. Người miễn trói dây leo (Diệp) gỡ được, chỉ bị quật sang một bên.</summary>
        void Wrap(Entity f)
        {
            ref Body b = ref BodyOf(f);
            if (A.Characters.Get(f).Def.StatusResist[(int)Status.Entangled] <= 0)
            {
                b.Vx = (b.Cx > GW / 2 ? 1 : -1) * 260;
                b.Vy = -120;
                StunAtLeast(f, .3);
                Say("MỘC THUẬT GỠ KÉN!", 1.2);
                return;
            }
            A.Apply(f, Cocoon.Id, N.KenTime);
            b.Vx *= .2;
            b.Vy = DMath.Min(b.Vy, 0) * .2;
            Say("BỌC KÉN!", 1);
            Fx.Ring(b.Cx, b.Cy, 18, 0xd9ecb8);
        }

        // ================================================================ cọc rễ trồi
        Spot? SpikeUnderFoe()
        {
            if (!HasFoe || !BodyOf(Foe).Ground) return null;
            ref Body f = ref BodyOf(Foe);
            int x = DMath.Round(f.Cx + f.Vx * .25);
            int y = SurfaceBelow(x, DMath.Round(f.Y + f.H) - 3);
            return y < GH - 2 ? new Spot(x, y) : (Spot?)null;
        }

        Spot? SpikeUnderHand()
        {
            if (Stage == 1) return null;
            int x = DMath.Round(HandX);
            int y = SurfaceBelow(x, DMath.Round(HandY) - 4);
            return y - HandY <= 12 && y < GH - 2 ? new Spot(x, y) : (Spot?)null;
        }

        void RootSpike()
        {
            BossMove m = Now;
            int x = (int)m.X, y = (int)m.Y;
            if (m.Sub == 0)                                             // nứt đất báo trước
            {
                Fx.SparkIn(m.X - 4, m.Y - 1, 8, 0, 1, 0xc9a26b, -50, .4, .6);
                if (m.T < N.SpikeTell) return;
                SpikeHit(x, y);
                Next();
                return;
            }
            // gỗ trồi lên sau lưng người bị hất, đứng lại thành cột
            M.Grown += SpikeGrow(x, y, DMath.Ceil(N.SpikeH * DMath.Min(1, m.T / .12)));
            if (m.T < .3) return;
            if (M.Grown > 0) StructureChanged(true);
            End(1.3);
        }

        void SpikeHit(int x, int y)
        {
            foreach (Entity f in Enemies())
            {
                ref Body b = ref BodyOf(f);
                if (b.X + b.W < x - 3 || b.X > x + 3 || b.Y + b.H < y - N.SpikeH || b.Y > y + 1) continue;
                Hit(f, N.SpikeDmg, Element.Wood, Toward(x, b.Cx) * 60, -290, .4);
            }
            Fx.Spark(x, y - 4, 12, 0xc9a26b, -60);
            Fx.Ring(x, y - 8, 12, 0xc9a26b);
            Fx.Shake(4);
        }

        /// <summary>Ba cột gỗ mọc tới hàng rows; gặp người (vừa bị hất) thì cột đó dừng, không để gỗ lơ lửng rồi rơi thành khối.</summary>
        int SpikeGrow(int x, int y, int rows)
        {
            int n = 0;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = 1; dy <= DMath.Min(rows, dx != 0 ? N.SpikeH - 4 : N.SpikeH); dy++)
                {
                    if (G.At(x + dx, y - dy) == Mat.Wood) continue;
                    if (E.Vines.NearAnyone(x + dx, y - dy) || Grow(x + dx, y - dy, Mat.Wood) < 0) break;
                    n++;
                }
            return n;
        }

        // ================================================================ đu tơ
        /// <summary>Đu sang phía đối thủ, hoặc tránh phía chân vừa cháy; sát mép vùng rình thì đu ngược lại.</summary>
        Spot? SwingAside()
        {
            BodyRule r = Def.Body;
            int dir = S.DodgeSide != 0 ? -S.DodgeSide : Toward(Cx, FoeX);
            double x = Clamp(Cx + dir * 110, r.AreaX0, r.AreaX1);
            if (Math.Abs(x - Cx) < 40) x = Clamp(Cx - dir * 110, r.AreaX0, r.AreaX1);
            return Math.Abs(x - Cx) < 40 ? (Spot?)null : new Spot(x, Cy);
        }

        Spot? SwingToHand()
        {
            double x = Clamp(Cx + Toward(Cx, HandX) * 110, Def.Body.AreaX0, Def.Body.AreaX1);
            return Math.Abs(x - Cx) < 30 ? (Spot?)null : new Spot(x, Cy);
        }

        void WebSwing()
        {
            BossMove m = Now;
            if (m.Sub == 0)
            {
                if (m.T >= .1) Next();
                return;
            }
            m.Speed = 2.4;
            B.GoalX = m.X;
            B.GoalY = Clamp(Cy - 6, Def.Body.AreaY0, Def.Body.AreaY1);
            if (m.T < .55 && Math.Abs(Cx - m.X) >= 8) return;
            S.DodgeSide = 0;
            End(.55);
        }

        // ================================================================ mạng hoá gỗ
        void LignifyWeb()
        {
            BossMove m = Now;
            double wx = Cx + Face * 22;
            if (m.Sub == 0 && m.T >= .35)                               // ba hạt mầm hình quạt, và dây quấn trước mặt
            {
                double aim = DMath.Atan2(FoeY - Cy, FoeX - Cx);
                for (int k = -1; k <= 1; k++)
                    E.Shots.Fire(ShotKind.SeedPod, Me, Cx, Cy + 4, DMath.Cos(aim + k * .2) * 295, DMath.Sin(aim + k * .2) * 295 - 40, 2.6,
                        1.5);
                E.Vines.Wrap(wx, SurfaceBelow(DMath.Round(wx), DMath.Round(Cy) + 10), 16);
                Next();
            }
            else if (m.Sub == 1 && m.T >= .45)                          // hoá gỗ chỗ dây vừa mọc thành bẫy cứng
            {
                int made = 0;
                Disc.Cursor it = new Disc(wx, Cy + 28, 16).Cells();
                while (made < 18 && it.Next())
                    if (G.Mat[it.I] == Mat.Vine && G.Dyn[it.I] == 0 && G.Pocc[it.I] == 0 && !E.Vines.NearAnyone(it.X, it.Y))
                    {
                        G.Set(it.I, Mat.Wood);
                        made++;
                    }
                End(1.4);
            }
        }
    }
}
