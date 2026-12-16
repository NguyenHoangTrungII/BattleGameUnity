using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>Năm đòn của lò rèn. Đòn nào cũng nung vỏ nóng thêm, trừ xả khói.</summary>
    public sealed partial class FurnaceScript
    {
        static readonly GrainEffect HotSlag = new GrainEffect
        {
            Damage = .4,
            Push = 8,
            Statuses = new[] { new StatusDose(Status.Burning, 1.4) }
        };

        static readonly GrainEffect HotVent = new GrainEffect
        {
            Damage = .45,
            Push = 10,
            Statuses = new[] { new StatusDose(Status.Burning, 1) }
        };

        static readonly GrainEffect DullVent = new GrainEffect { Damage = .25, Push = 10 };
        static readonly StatusDose[] SlamBurn = { new StatusDose(Status.Burning, 1.6) }, KilnBurn = { new StatusDose(Status.Burning, 2.2) };

        void FaceFoe() => M.Dir = Toward(Cx, FoeX);

        // ================================================================ đúc chùy đá nung
        /// <summary>AI: đá (không có thì đất) vừa tay, ưu tiên trên cao và về phía đối thủ, không đào ngay dưới chân mình.</summary>
        Spot? RockNearFoe()
        {
            Body p = Body;
            double px = p.Cx, py = p.Cy, floor = p.Y + p.H - 2;
            Spot? Look(byte m) => Scan(m, Math.Max(12, DMath.Round(px - ArmReach)), Math.Min(GW - 13, DMath.Round(px + ArmReach)), 6,
                Math.Max(24, DMath.Round(py - 90)), Math.Min(GH - 15, DMath.Round(py + 45)), 6, (x, y) => {
                    double d = DMath.Hypot(x - px, y - py);
                    if (d > ArmReach || d < 22 || (Math.Abs(x - px) < 18 && y >= floor)) return double.NaN;
                    return (DMath.Sign(FoeX - px) == DMath.Sign(x - px) ? 18 : 0) + (y < 195 ? 24 : 0) - Math.Abs(d - 64) * .45;
                });
            return Look(Mat.Stone) ?? Look(Mat.Dirt);
        }

        /// <summary>Người lái: đá hay đất gần tay nhất.</summary>
        Spot? RockUnderHand()
        {
            double px = Body.Cx, py = Body.Cy;
            int ax = DMath.Round(HandX);
            int ay = DMath.Round(HandY);
            int r = (int)DMath.Max(8, B.HandR + 4);
            Spot? Look(byte m) =>
                Scan(m, Math.Max(8, ax - r), Math.Min(GW - 8, ax + r), 1, Math.Max(8, ay - r), Math.Min(GH - 15, ay + r), 1, (x, y) => {
                    double hand = DMath.Hypot(x - ax, y - ay);
                    double d = DMath.Hypot(x - px, y - py);
                    return hand > r || d > ArmReach || d < 16 ? double.NaN : -hand;
                });
            return Look(Mat.Stone) ?? Look(Mat.Dirt);
        }

        void ForgeSlag()
        {
            BossMove m = Now;
            Arm arm = ArmToward(m.X);
            if (m.Sub == 0)
            {
                ReachTo(arm, m.X, m.Y, .38);
                if (m.T < .42) return;
                bool dirt = G.At(DMath.Round(m.X), DMath.Round(m.Y)) == Mat.Dirt;
                Entity got = RipChunk(m.X, m.Y, dirt ? Mat.Dirt : Mat.Stone, 92, Lump);
                if (got.IsNone) got = RipChunk(m.X, m.Y, dirt ? Mat.Stone : Mat.Dirt, 92, Lump);
                if (got.IsNone)
                {
                    End(.8);
                    return;
                }
                arm.Chunk = got;
                Next("NUNG ĐỎ TẢNG ĐÁ!");
                return;
            }
            Entity e = arm.Chunk;
            if (!Holds(e))
            {
                End(1.1);
                return;
            }
            double cx = ChunkOf(e).Cx, cy = ChunkOf(e).Cy;
            arm.TipX = cx;
            arm.TipY = cy;
            if (Tugging(e))
            {
                TugPull(e, 1.15);
                Say("GIẰNG CO KHỐI ĐÁ NUNG!");
                return;
            }
            if (!Manual || DMath.Hypot(cx - Cx, cy - Cy) < 52)          // ép gần bụng lò thì cả khối lẫn vỏ lò cùng nóng lên
            {
                Stoke(34 * Dt);
                ChunkOf(e).Hot = DMath.Max(ChunkOf(e).Hot, 80);
                Warm(e, 195 * Dt);
                M.Glow = Clamp((ChunkOf(e).Hot - 60) / 195, 0, 1);
                Fx.SparkIn(cx, cy, 8, 8, 1, 0xffd27a, -25, .4, .55);
            }
            if (Manual)
            {
                HoldSlag(m, e, cx, cy);
                return;
            }
            Steer(e, Clamp(Cx + Toward(Cx, FoeX) * 24, 18, GW - 18), Clamp(Cy - 10, 22, GH - 28), 14, 240, 14);
            if (m.T < .78) return;
            double dx = FoeX - cx;
            double dy = FoeY - 14 - cy;
            double d = DMath.Or(DMath.Hypot(dx, dy), 1);
            double v = Clamp(290 + d * .65, 295, 390);
            ThrowChunk(e, dx / d * v, dy / d * v - 55);
            Fx.Streak(cx, cy, cx + dx / d * 24, cy + dy / d * 24, .22);
            Fx.Shake(4);
            End(1.35);
        }

        /// <summary>Người lái đang cầm khối: nút phải thì đập nát thành mưa xỉ, thả thì ném theo cú vẩy.</summary>
        void HoldSlag(BossMove m, Entity e, double cx, double cy)
        {
            if (Pressed(BossButton.Secondary))
            {
                double dx = HandX - cx;
                double dy = HandY - cy;
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                double ux = dx / d;
                double uy = dy / d;
                Chunk c = ChunkOf(e);
                for (int k = 0; k < c.N; k++)
                {
                    if (c.Mats[k] == 0 || GrainsFree < 25) continue;
                    double sp = 210 + Random.Next() * 140;
                    double turn = (Random.Next() - .5) * .45;
                    double cs = DMath.Cos(turn);
                    double sn = DMath.Sin(turn);
                    W.Spawn(c.Xs[k] + c.Ox + .5, c.Ys[k] + c.Oy + .5, Mat.Gravel, (ux * cs - uy * sn) * sp, (ux * sn + uy * cs) * sp - 35,
                        Me, true, HotSlag, Element.Fire, c.Heats[k]);
                }
                RetireChunk(e);
                Fx.Shake(7);
                Fx.Ring(cx, cy, 20, 0xff9d57);
                End(1.3, "MƯA XỈ NUNG!");
                return;
            }
            if (Held && m.T < N.HoldMax)
            {
                Steer(e, HandX, HandY, 13, 250, 13);
                Say("NUNG ĐÁ (" + DMath.Round(ChunkOf(e).Hot) + "°) · PHẢI: MƯA XỈ · THẢ: NÉM");
                return;
            }
            double speed = Flick(out double vx, out double vy);
            if (speed > 55)
            {
                double k = DMath.Min(1.25, 380 / speed);
                ThrowChunk(e, vx * k, vy * k - 35);
                Fx.Streak(cx, cy, cx + vx / speed * 24, cy + vy / speed * 24, .2);
            }
            else ThrowChunk(e, ChunkOf(e).Vx * .3, DMath.Max(0, ChunkOf(e).Vy * .3));
            End(1.3);
        }

        // ================================================================ húc lò rèn
        /// <summary>Ngay trước mặt là vách đá dày.</summary>
        bool WallAhead(int dir)
        {
            Body p = Body;
            int x0 = dir > 0 ? DMath.Floor(p.X + p.W) : DMath.Floor(p.X) - 1;
            int hits = 0;
            for (int dy = 2; dy < p.H - 4; dy += 2)
                for (int s = 0; s < 3; s++)
                {
                    byte m = G.At(x0 + dir * s, DMath.Floor(p.Y + dy));
                    if (m != Mat.Stone && m != Mat.Bed) continue;
                    hits++;
                    break;
                }
            return hits >= 5;
        }

        void FurnaceCharge()
        {
            BossMove m = Now;
            ref Body p = ref Body;
            int dir = M.Dir;
            if (m.Sub == 0)                                             // gồng nung đỏ vỏ: lúc để dội nước hay dựng tường
            {
                m.Drive = 0;
                Stoke(125 * Dt);
                Fx.SparkIn(Cx, Cy, 18, 18, 1, 0xffd27a, -35, .5, .75);
                if (m.T < .55) return;
                S.Heat = DMath.Max(S.Heat, N.HotAt + 12);
                Fx.Ring(Cx, Cy, 22, 0xff7a2f);
                Fx.Shake(5);
                Next("HÚC LÒ RÈN!");
                return;
            }
            m.Drive = dir * 245;
            Stoke(24 * Dt);
            M.PeakSpeed = DMath.Max(M.PeakSpeed, Math.Abs(p.Vx));
            if (Frame % 3 == 0)                                         // cày đất, gỗ, dây leo; đá dày thì không
            {
                double x = Cx + dir * 11, y = Cy + 2;
                Do.Heat(x, y, 12, 220);
                W.Carve(DMath.Round(x), DMath.Round(y), 7, 1.65, .5, 120);
                Do.Place(x, y, Mat.Fire, 3, 6, new LifeRange(35, 65));
            }
            if (Frame % 4 == 0) Do.Place(Cx - dir * 10, p.Y + p.H - 3, Mat.Fire, 2, 4, new LifeRange(40, 75));
            foreach (Entity f in Enemies())
            {
                Body b = BodyOf(f);
                if (M.Hit.Contains(f) || !(b.X < p.X + p.W + 4 && b.X + b.W > p.X - 4 && b.Y < p.Y + p.H + 2 && b.Y + b.H > p.Y - 2))
                    continue;
                M.Hit.Add(f);
                if (!Hit(f, N.ChargeDmg, Element.Fire, dir * 310, -125, .42)) continue;
                A.Apply(f, Status.Burning, 2.5);
                Fx.HitStop(3);
                Fx.Shake(8);
            }
            M.Stalled = WallAhead(dir) && Math.Abs(p.Vx) < 35 && M.PeakSpeed > 110 ? M.Stalled + Dt : 0;
            if (M.Stalled >= .06)                                       // đâm sầm vào tường đá: tự nứt vỏ
            {
                m.Drive = 0;
                p.Vx = -dir * 120;
                p.Vy = -70;
                if (!Crack("ĐÂM TƯỜNG ĐÁ — NỨT VỎ!", 10, Element.Earth))
                {
                    Fx.Shake(7);
                    Fx.Spark(Cx + dir * 12, Cy, 14, 0xf0d3a8, -30);
                }
                End(1.4);
                return;
            }
            if (m.T < .82 && !(Manual && !Held && m.T >= .28)) return;
            End(1.25);
        }

        // ================================================================ búa đe
        void AnvilSlam()
        {
            BossMove m = Now;
            ref Body p = ref Body;
            if (m.Sub == 0)
            {
                m.Drive = 0;
                Stoke(65 * Dt);
                if (m.T < .38) return;
                p.Vy = -195;
                Next("GIÁNG BÚA ĐE!");
                return;
            }
            if (m.Sub == 2)
            {
                m.Drive = 0;
                if (m.T >= .32) End(1.3);
                return;
            }
            m.Drive = M.Dir * 95;
            if (m.T >= .18 && p.Vy > -20) p.Vy = DMath.Min(420, p.Vy + 1600 * Dt);
            if (!(p.Ground && m.T >= .16) && m.T < .9) return;
            m.Drive = 0;
            double x = Cx, y = p.Y + p.H;
            Do.Heat(x, y, 22, 215);
            W.Carve(DMath.Round(x), DMath.Round(y), 15, 2.8, .7, 145);
            Do.Hit(x, y, N.SlamR, N.SlamDmg, 165, 225, new Cause(Me, Element.Fire, M.Dir), .4, true, SlamBurn);
            Do.Flash(x, y, Element.Fire);
            StructureChanged(true);
            Fx.Ring(x, y, N.SlamR, 0xff9d57);
            Fx.Spark(x, y - 2, 18, 0xffd27a, -65);
            Fx.Shake(9);
            Fx.HitStop(3);
            int jets = Stage == 1 ? 0 : Stage == 2 ? 10 : 16;           // từ pha 2: dung nham phun từ vết nứt nền
            for (int k = 0; k < jets && GrainsFree > 20; k++)
            {
                int side = k % 2 == 0 ? 1 : -1;
                double jx = x + side * (6 + Random.Next() * 8);
                double vx = side * (75 + Random.Next() * 120);
                double vy = -110 - Random.Next() * 110;
                W.Spawn(jx, y - 3, Mat.Lava, vx, vy, Me, element: Element.Fire, heat: 255);
            }
            Next();
        }

        // ================================================================ xả khói, mưa xỉ
        void SlagVent()
        {
            BossMove m = Now;
            m.Drive = 0;
            if (m.Sub == 0)
            {
                if (m.T < .3) return;
                S.Heat = DMath.Max(RestHeat, S.Heat - 48);              // hạ nhiệt để tránh bị sốc nhiệt hay tự chảy
                Next("PHỤT XỈ LÒ!");
                return;
            }
            if (Frame % 3 == 0)
            {
                int dir = M.Dir;
                double dx = FoeX - Cx;
                double dy = FoeY - Cy;
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                double ux = dx / d;
                double uy = dy / d;
                bool hot = S.Heat >= 140;
                Do.Force(Cx + dir * 24, Cy - 2, 30, 420, 75, Effects.Flow.Forward, dir);
                Do.Place(Cx + dir * 24, Cy - 2, StatusOf(Me)[Status.Wet] > 0 ? Mat.Steam : Mat.Smoke, 5, 9, new LifeRange(65, 110));
                for (int k = 0; k < 3 && GrainsFree > 25; k++)
                {
                    double turn = (Random.Next() - .5) * .35;
                    double sp = 210 + Random.Next() * 120;
                    double cs = DMath.Cos(turn);
                    double sn = DMath.Sin(turn);
                    double y = Cy - 2 + (Random.Next() - .5) * 8;
                    W.Spawn(Cx + dir * 12, y, Mat.Gravel, (ux * cs - uy * sn) * sp, (ux * sn + uy * cs) * sp - 25, Me, true,
                        hot ? HotVent : DullVent, Element.Fire, hot ? 210 : 80);
                }
            }
            if (m.T >= .48) End(1.1);
        }

        // ================================================================ đúc vòm lò
        Spot? GroundUnderFoe()
        {
            if (!HasFoe || !BodyOf(Foe).Ground) return null;
            Body f = BodyOf(Foe);
            int x = DMath.Round(Clamp(f.Cx + f.Vx * .22, 28, GW - 29));
            int y = SurfaceBelow(x, DMath.Round(f.Y + f.H) - 3);
            return y < GH - 4 ? new Spot(x, y) : (Spot?)null;
        }

        Spot? GroundUnderHand()
        {
            if (Stage == 1) return null;
            int x = DMath.Round(Clamp(FoeX, 28, GW - 29));
            int y = SurfaceBelow(x, DMath.Round(FoeY) - 6);
            return y < GH - 4 ? new Spot(x, y) : (Spot?)null;
        }

        /// <summary>Hai vách đá nóng mọc lên kẹp hai bên, cong vào trong nhưng chừa nóc để nhảy thoát, rồi lửa phụt vào giữa.</summary>
        void KilnDome()
        {
            BossMove m = Now;
            m.Drive = 0;
            if (m.Sub == 0)
            {
                Stoke(50 * Dt);
                Fx.SparkIn(m.X - 18, m.Y - 2, 4, 0, 1, 0xff9d57, -45, .4, .65);
                Fx.SparkIn(m.X + 18, m.Y - 2, 4, 0, 1, 0xff9d57, -45, .4, .65);
                if (m.T < N.KilnTell) return;
                Fx.Shake(5);
                Next("NUNG KÍN LÒ!");
                return;
            }
            M.Grown += RaiseWalls(m.X, (int)m.Y, DMath.Ceil(34 * DMath.Min(1, m.T / .22)));
            if (m.T < .26) return;
            if (M.Grown > 0) StructureChanged(true);
            Do.Heat(m.X, m.Y - 12, 17, 235);
            Do.Place(m.X, m.Y - 12, Mat.Fire, 14, 12, new LifeRange(40, 75));
            Do.Hit(m.X, m.Y - 12, 17, 7, 40, 75, new Cause(Me, Element.Fire), .3, true, KilnBurn);
            Do.Flash(m.X, m.Y - 12, Element.Fire);
            Fx.Ring(m.X, m.Y - 12, 20, 0xff7a2f);
            End(1.55);
        }

        int RaiseWalls(double cx, int ground, int rows)
        {
            int made = 0;
            for (int side = -1; side <= 1; side += 2)
                for (int dy = 1; dy <= Math.Min(rows, 34); dy++)
                {
                    int curve = dy > 18 ? DMath.Round((dy - 18) * .45) : 0;
                    int bx = DMath.Round(cx + side * (18 - curve));
                    int y = ground - dy;
                    for (int t = 0; t < 3; t++)
                    {
                        int x = bx + side * t;
                        if (x < 6 || x >= GW - 6 || y < 16 || y >= GH - 14 || G.At(x, y) == Mat.Stone || E.Vines.NearAnyone(x, y)) continue;
                        if (Grow(x, y, Mat.Stone, 205) >= 0) made++;
                    }
                }
            return made;
        }
    }
}
