using System;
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
    /// <summary>Năm đòn của rết xương. Ba đòn đầu và đòn cuộn lồng tự xếp chỗ cho từng đốt.</summary>
    public sealed partial class CentipedeScript
    {
        double TargetX => Piloted ? HandX : FoeX;
        double TargetY => Piloted ? HandY : FoeY;

        /// <summary>Lái đốt thứ k tới điểm cách (x, y) một đoạn r theo góc angle.</summary>
        void Place(Segment g, double x, double y, double angle, double r, double margin, double gain, double max, double rate)
        {
            if (!W.Chunks.Alive(g.Chunk) || g.Tugged) return;
            Steer(g.Chunk, Clamp(x + DMath.Cos(angle) * r, 12, GW - 13), Clamp(y + DMath.Sin(angle) * r, margin, GH - margin), gain, max,
                rate);
        }

        // ================================================================ quất đuôi
        void AimWhip()
        {
            M.Ready = true;
            M.Dir = Toward(Cx, TargetX);
            M.X = TargetX;
            M.Y = TargetY;
        }

        void TailWhip()
        {
            BossMove m = Now;
            if (!M.Ready) AimWhip();
            int n = S.Spine.Count;
            if (n < 2)
            {
                S.FollowY = false;
                End(.7);
                return;
            }
            S.FollowY = true;
            B.GoalX = Clamp(Cx, 28, GW - 29);
            S.WantY = Clamp(Cy, FlyTop, FlyBottom - 24);
            m.Drive = 0;
            double back = M.Dir > 0 ? Math.PI : 0;
            if (m.Sub == 0)                                             // co cả chuỗi đốt cong ra sau lưng lấy đà
            {
                for (int k = 0; k < n; k++)
                    Place(S.Spine[k], Cx, Cy, back + M.Dir * (.55 + (k + 1) / (double)n * 1.15), (k + 1) * Spacing * .9, 20, 15, 290, 15);
                if (m.T < .44) return;
                M.X = TargetX;
                M.Y = TargetY;
                Fx.Ring(Cx, Cy, 16, 0xffd27a);
                Next("QUẤT ĐUÔI XƯƠNG!");
                return;
            }
            double swing = Clamp(m.T / .34, 0, 1);
            double aim = DMath.Atan2(M.Y - Cy, M.X - Cx);               // vụt ngang tới mục tiêu, đuôi trễ hơn gốc
            for (int k = 0; k < n; k++)
            {
                Segment g = S.Spine[k];
                double from = back + M.Dir * (.55 + (k + 1) / (double)n * 1.15);
                Place(g, Cx, Cy, Lerp(from, aim, Clamp(swing * 1.25 - k * .06, 0, 1)), (k + 1) * Spacing, 18, 20, 420, 18);
                if (k == n - 1 && Frame % 2 == 0 && !g.Tugged && Look(g) && PunchedBack(g)) return;
            }
            if (m.T < .44) return;
            S.FollowY = false;
            if (!Manual && Stage == 3 && Random.Next() < .6) Chain("fangLunge", 0, "NỐI ĐÒN — ĐỚP NGOẠM!");
            else End(.72);
        }

        /// <summary>Chưởng Phong đập trúng đầu roi thì roi quật ngược vào sọ.</summary>
        bool PunchedBack(Segment tail)
        {
            Fx.Spark(tail.X, tail.Y, 1, 0xffd27a, -20, .4);
            foreach (Entity f in Enemies())
            {
                if (A.ElementOf(f) != Element.Wind || !E.Punches.Has(f)) continue;
                RecentPunch p = E.Punches.Get(f);
                if (DMath.Hypot(p.X - tail.X, p.Y - tail.Y) >= 28) continue;
                Bonk(12, 90);
                return true;
            }
            return false;
        }

        // ================================================================ bánh xe
        void AimWheel()
        {
            M.Ready = true;
            M.Dir = Toward(Cx, TargetX);
        }

        void CoilWheel()
        {
            BossMove m = Now;
            ref Body p = ref Body;
            if (!M.Ready) AimWheel();
            int n = S.Spine.Count, dir = M.Dir;
            if (n < 3)
            {
                S.FollowY = false;
                End(.8);
                return;
            }
            M.Turn += dir * (m.Sub == 0 ? 5.5 : 13.5) * Dt;
            double radius = 19 + Math.Min(6, n);
            for (int k = 0; k < n; k++) Place(S.Spine[k], Cx, Cy, M.Turn + k / (double)n * Math.PI * 2, radius, 18, 19, 390, 18);
            S.FollowY = true;
            if (m.Sub == 0)
            {
                m.Drive = 0;
                S.WantY = DMath.Min(GH - 38, SurfaceBelow(DMath.Round(Cx), DMath.Round(Cy)) - 22);
                if (m.T < .48) return;
                Fx.Ring(Cx, Cy, radius + 8, 0xffd27a);
                Fx.Shake(5);
                Next("BÁNH XE LĂN CÀN SÀN!");
                return;
            }
            m.Drive = dir * (Stage == 3 ? 255 : 225);                   // lăn sát đất, cày vỡ đất và gỗ
            S.WantY = DMath.Min(GH - 36, SurfaceBelow(DMath.Round(Cx + dir * 12), DMath.Round(Cy) - 24) - 20);
            M.PeakSpeed = DMath.Max(M.PeakSpeed, Math.Abs(p.Vx));
            if (Frame % 2 == 0)
            {
                W.Carve(DMath.Round(Cx + dir * 16), DMath.Round(Cy + 10), 8, 1.7, .5, 120);
                Do.Force(Cx + dir * 16, Cy + 10, 26, 340, 90, Effects.Flow.Forward, dir);
                Fx.Spark(Cx, Cy + 18, 1, 0xf0d3a8, -35, .5);
            }
            byte ahead = G.At(DMath.Round(Cx + dir * 24), DMath.Round(Cy));
            bool wall = (ahead == Mat.Stone || ahead == Mat.Bed) && Math.Abs(p.Vx) < 35 && M.PeakSpeed > 105;
            M.Stalled = wall ? M.Stalled + Dt : 0;
            if (M.Stalled >= .08)                                       // đâm sầm vào tường đá dày: bung cuộn
            {
                S.FollowY = false;
                p.Vx = -dir * 140;
                p.Vy = -120;
                Fx.Shake(8);
                Fx.Ring(Cx + dir * 18, Cy, 22, 0xf0d3a8);
                Say("BÁNH XE ĐÂM TƯỜNG ĐÁ — BUNG CUỘN!", 1.1);
                End(1.3);
                return;
            }
            Ram(radius + 8, N.WheelDmg, dir * 280, -135, .38, 8);
            if (m.T < 1.05 && !(Manual && !Held && m.T >= .32)) return;
            S.FollowY = false;
            if (!Manual && Stage == 3 && Random.Next() < .65) Chain("tailWhip", 0, "NỐI ĐÒN — QUẤT ĐUÔI XƯƠNG!");
            else End(.9);
        }

        /// <summary>Húc ai trong bán kính r, mỗi người một lần mỗi đòn.</summary>
        void Ram(double r, double damage, double kx, double ky, double stun, double shake)
        {
            foreach (Entity f in Enemies())
            {
                if (M.Hit.Contains(f) || DMath.Hypot(BodyOf(f).Cx - Cx, BodyOf(f).Cy - Cy) >= r) continue;
                M.Hit.Add(f);
                if (Hit(f, damage, Element.Earth, kx, ky, stun))
                {
                    Fx.HitStop(3);
                    Fx.Shake(shake);
                }
            }
        }

        // ================================================================ đớp ngoạm
        void AimLunge()
        {
            M.Ready = true;
            M.X = TargetX;
            M.Y = TargetY;
        }

        void FangLunge()
        {
            BossMove m = Now;
            if (!M.Ready) AimLunge();
            S.JawOpen = 1;
            S.FollowY = true;
            if (m.Sub == 0)                                             // há ngàm, lùi lại lấy đà
            {
                m.Drive = 0;
                M.X = Piloted ? HandX : FoeX + (HasFoe ? BodyOf(Foe).Vx * .18 : 0);
                M.Y = TargetY;
                double dx = M.X - Cx;
                double dy = M.Y - Cy;
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                S.WantY = Clamp(Cy - dy / d * 12, FlyTop, FlyBottom);
                if (m.T < .40) return;
                M.Ux = dx / d;
                M.Uy = dy / d;
                Fx.Ring(Cx, Cy, 16, 0xff9d57);
                Next("LAO ĐỚP XUYÊN ĐỊA!");
                return;
            }
            m.Drive = M.Ux * (Stage == 3 ? 320 : 285);
            S.WantY = Clamp(Cy + M.Uy * 48, FlyTop, GH - 24);
            if (Frame % 2 == 0) W.Carve(DMath.Round(Cx + M.Ux * 10), DMath.Round(Cy + M.Uy * 10), 7, 1.8, .45, 115);
            Ram(18, N.LungeDmg, M.Ux * 260, -125, .36, 7);
            if (m.T < .52) return;
            S.FollowY = false;
            End(Stage == 3 ? .55 : .8);
        }

        // ================================================================ cuộn lồng xương sườn
        void AimCage()
        {
            M.Ready = true;
            M.X = Clamp(TargetX, 48, GW - 49);
            M.Y = Clamp(TargetY, 48, GH - 34);
            M.Radius = 44;
        }

        /// <summary>Các đốt xếp vòng quanh con mồi, chừa khe trên đỉnh, rồi siết vào tâm.</summary>
        void RibCageTrap()
        {
            BossMove m = Now;
            if (!M.Ready) AimCage();
            int n = S.Spine.Count;
            if (n < 3)
            {
                S.FollowY = false;
                End(.8);
                return;
            }
            S.FollowY = true;
            B.GoalX = M.X;
            S.WantY = Clamp(M.Y - M.Radius - 6, FlyTop, FlyBottom);
            if (m.Sub == 0)
            {
                if (m.T < .25)
                {
                    M.X += (Clamp(TargetX, 48, GW - 49) - M.X) * DMath.Min(1, Dt * 6);
                    M.Y += (Clamp(TargetY, 48, GH - 34) - M.Y) * DMath.Min(1, Dt * 6);
                }
                Ring(n);
                if (m.T >= .58) Next("SIẾT NÁT LỒNG XƯƠNG!");
                return;
            }
            M.Radius = DMath.Max(12, M.Radius - 155 * Dt);
            Ring(n);
            if (M.Radius <= 15 && !M.Crushed)
            {
                M.Crushed = true;
                W.Carve(DMath.Round(M.X), DMath.Round(M.Y), 12, 2.2, .5, 125);
                Do.Hit(M.X, M.Y, 24, N.TrapDmg, 130, 175, new Cause(Me, Element.Earth), .42);
                Do.Flash(M.X, M.Y, Element.Earth);
                Fx.Ring(M.X, M.Y, 26, 0xffd27a);
                Fx.Shake(9);
                Fx.HitStop(3);
            }
            if (m.T < .42) return;
            S.FollowY = false;
            End(.95);
        }

        void Ring(int n)
        {
            for (int k = 0; k < n; k++)
                Place(S.Spine[k], M.X, M.Y, -Math.PI * .22 + k / (double)Math.Max(1, n - 1) * Math.PI * 1.44, M.Radius, 18, 17, 340, 16);
        }

        // ================================================================ bắn đốt xương
        /// <summary>Tách đốt đuôi phóng đi. Gió phản được, Đất chụp được.</summary>
        void SpineVolley()
        {
            BossMove m = Now;
            if (S.Spine.Count < 4)
            {
                End(.7);
                return;
            }
            if (m.Sub != 0)
            {
                if (m.T >= .22) End(.75);
                return;
            }
            Segment tail = S.Spine[S.Spine.Count - 1];
            if (W.Chunks.Alive(tail.Chunk) && !tail.Tugged)
                Steer(tail.Chunk, Clamp(Cx, 20, GW - 21), Clamp(Cy - 22, 22, GH - 30), 16, 300, 16);
            if (m.T < .34) return;
            S.Spine.RemoveAt(S.Spine.Count - 1);
            if (Look(tail))
            {
                double dx = (Piloted ? HandX : FoeX + (HasFoe ? BodyOf(Foe).Vx * .16 : 0)) - tail.X;
                double dy = (Piloted ? HandY : FoeY - 6) - tail.Y;
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                ThrowChunk(tail.Chunk, dx / d * 365, dy / d * 365 - 38);
                S.Flying.Add(new CentipedeMemory.Loose { Chunk = tail.Chunk, Left = 3.5 });
                Fx.Streak(tail.X, tail.Y, tail.X + dx / d * 30, tail.Y + dy / d * 30, .2);
                Fx.Ring(tail.X, tail.Y, 16, 0xe8dfc8);
                Fx.Shake(4);
            }
            Next();
        }
    }
}
