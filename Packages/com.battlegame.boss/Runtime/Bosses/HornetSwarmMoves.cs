using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;
using Squad = Battle.Bosses.HornetSwarmMove.Squad;

namespace Battle.Bosses
{
    /// <summary>Năm đội hình. Đội hình mất quá nhiều con giữa chừng thì đòn tan.</summary>
    public sealed partial class HornetSwarmScript
    {
        double TargetX => Piloted ? HandX : FoeX;

        /// <summary>Bắt đầu tụ một hình mới.</summary>
        void Gather()
        {
            Disband();
            S.Forming = true;
            M.Ready = true;
        }

        void Finish(double cooldown)
        {
            Disband();
            End(cooldown);
        }

        void Finish(string next, string tell)
        {
            Disband();
            Chain(next, 0, tell);
        }

        // ================================================================ cự kiếm
        void GatherSword()
        {
            Gather();
            M.X = Clamp(M.Chained ? TargetX : Now.X, 28, GW - 29);
            M.Y = Clamp(DMath.Min(SurfaceBelow(DMath.Round(M.X), 40) - 64, 96), 62, 118);
            Recruit(M.Form, 44, M.X, M.Y - 24);
        }

        void SwordDrop()
        {
            BossMove m = Now;
            if (!M.Ready) GatherSword();
            Muster(M.Form);
            if (m.Sub == 0)                                             // bám theo mục tiêu nửa đầu, rồi khoá cột đâm
            {
                if (m.T < .24)
                    M.X += (Clamp(Piloted ? HandX : FoeX + (HasFoe ? BodyOf(Foe).Vx * .16 : 0), 28, GW - 29) - M.X) * DMath.Min(1, Dt * 8);
                B.GoalX = Clamp(M.X + (Cx >= M.X ? 64 : -64), 32, GW - 33);
                S.HoverY = 54;
                if (M.Form.Count < 14)
                {
                    Say("CỰ KIẾM VỠ GIỮA TRỜI!", 1);
                    Fx.Spark(M.X, M.Y - 20, 12, 0xffd86b, -30);
                    Finish(.9);
                    return;
                }
                Arrange(M.Form, HornetShape.Sword(M.X, M.Y));
                M.Lock = Clamp(m.T / .42, 0, 1);
                if (m.T < .44) return;
                Fx.Ring(M.X, M.Y - 24, 18, 0xffd86b);
                Next("CỰ KIẾM GIÁNG TRẦN!");
            }
            else if (m.Sub == 1) Plunge(m);
            else if (m.T >= .14) SweepFloor(m);
        }

        /// <summary>Bổ thẳng xuống, dừng khi cắm sâu vào đá dày hay chạm đáy.</summary>
        void Plunge(BossMove m)
        {
            double from = M.Y;
            M.Y += 440 * Dt;
            Arrange(M.Form, HornetShape.Sword(M.X, M.Y), .68);
            foreach (Entity f in Enemies())
            {
                Body b = BodyOf(f);
                if (M.Hit.Contains(f) || !(b.X + b.W > M.X - 9 && b.X < M.X + 9 && b.Y + b.H > M.Y - 46 && b.Y < M.Y + 2)) continue;
                M.Hit.Add(f);
                if (Hit(f, N.SwordDmg, Element.Wind, (b.Cx < M.X ? -1 : 1) * 175, 120, .36))
                {
                    Fx.HitStop(3);
                    Fx.Shake(7);
                }
            }
            int rock = 0, x = DMath.Round(M.X);
            for (int y = DMath.Floor(from); y <= DMath.Floor(M.Y); y += 2)
            {
                byte at = G.At(x, y);
                if (at == Mat.Stone || at == Mat.Bed) rock++;
            }
            if (Frame % 2 == 0) W.Carve(x, DMath.Round(M.Y - 2), 6, 2.1, .55, 125);
            if (rock < 4 && M.Y < GH - 15 && m.T < .48) return;
            M.Y = DMath.Min(M.Y, GH - 16);
            W.Carve(x, DMath.Round(M.Y), 10, 2.8, .7, 155);
            Do.Hit(M.X, M.Y, 22, 7, 180, 150, new Cause(Me, Element.Wind), .28);
            Do.Flash(M.X, M.Y, Element.Wind);
            StructureChanged(true);
            Fx.Shake(9);
            Fx.HitStop(3);
            Fx.Ring(M.X, M.Y, 24, 0xffd86b);
            Next(Stage == 3 ? "SONG KIẾM QUÉT SÀN!" : "TAN ĐÀN QUÉT SÀN!");
        }

        /// <summary>Kiếm tách làm hai dải lưỡi quét sát đất sang hai bên.</summary>
        void SweepFloor(BossMove m)
        {
            M.Reach += (Stage == 3 ? 270 : 210) * Dt;
            int half = (M.Form.Count + 1) / 2;
            double floor = M.Y - 5;
            for (int side = -1; side <= 1; side += 2)
            {
                double tip = Clamp(M.X + side * (12 + M.Reach), 10, GW - 11);
                double tail = Clamp(M.X + side * DMath.Max(4, M.Reach - 16), 10, GW - 11);
                for (int k = 0; k < half; k++)
                {
                    int at = side < 0 ? k : half + k;
                    if (at >= M.Form.Count) continue;
                    double t = k / (double)Math.Max(1, half - 1);
                    M.Form[at].SlotX = Lerp(tail, tip, t);
                    M.Form[at].SlotY = floor + (k % 2 == 0 ? -3 : 3) * (1 - t);
                }
                foreach (Entity f in Enemies())
                {
                    Body b = BodyOf(f);
                    if (M.Swept.Contains(f) || Math.Abs(b.Cx - tip) >= 14 || Math.Abs(b.Y + b.H - M.Y) >= 18) continue;
                    M.Swept.Add(f);
                    Hit(f, Stage == 3 ? 8 : 5, Element.Wind, side * 165, -125, .25);
                }
            }
            if (m.T < .44) return;
            Disband();
            if (Manual || Stage == 1 || S.Fit < 24 || !(Random.Next() < (Stage == 3 ? .75 : .55)))
            {
                End(Stage == 3 ? .45 : .65);
                return;
            }
            Chain("prismDrill", 0, "NỐI CHUỖI — MŨI KHOAN!");
            M.Bounces = Stage == 3 ? 2 : 1;
        }

        // ================================================================ mũi khoan
        void GatherDrill()
        {
            Gather();
            if (M.Bounces < 0) M.Bounces = Stage - 1;
            Recruit(M.Form, 36, Cx, Cy);
            M.Angle = DMath.Atan2(FoeY - Cy, FoeX - Cx);
        }

        void PrismDrill()
        {
            BossMove m = Now;
            if (!M.Ready) GatherDrill();
            Muster(M.Form);
            if (M.Form.Count < 10)
            {
                Finish(.75);
                return;
            }
            ref Body p = ref Body;
            double speed = Stage == 3 ? 355 : 320;
            double drop = W.Rules.Gravity * Dt;
            if (m.Sub == 0)                                             // khoá góc phóng
            {
                m.Drive = 0;
                M.Angle = DMath.Atan2((Piloted ? HandY : FoeY) - Cy, TargetX - Cx);
                Arrange(M.Form, HornetShape.Drill(Cx, Cy, M.Angle, M.Form.Count));
                if (m.T < (M.Again ? .18 : .30)) return;
                M.Ux = DMath.Cos(M.Angle);
                M.Uy = DMath.Sin(M.Angle);
                p.Vx = M.Ux * speed;
                p.Vy = M.Uy * speed - drop;
                M.Hit.Clear();
                Fx.Ring(Cx, Cy, 16, 0x5ce1e6);
                Next("PHÓNG MŨI KHOAN!");
                return;
            }
            m.Drive = M.Ux * speed;
            p.Vy = M.Uy * speed - drop;
            Arrange(M.Form, HornetShape.Drill(Cx, Cy, M.Angle, M.Form.Count), .65);
            double nx = Cx + M.Ux * 18, ny = Cy + M.Uy * 18;
            if (Frame % 2 == 0)
            {
                W.Carve(DMath.Round(nx), DMath.Round(ny), 6, 1.6, .35, 100);
                Fx.Streak(Cx - M.Ux * 14, Cy - M.Uy * 14, nx, ny, .14);
            }
            foreach (Entity f in Enemies())
            {
                if (M.Hit.Contains(f) || DMath.Hypot(BodyOf(f).Cx - (Cx + M.Ux * 6), BodyOf(f).Cy - (Cy + M.Uy * 6)) >= 18) continue;
                M.Hit.Add(f);
                if (Hit(f, N.DrillDmg, Element.Wind, M.Ux * 250, DMath.Min(-80, M.Uy * 210 - 50), .32))
                {
                    Fx.HitStop(2);
                    Fx.Shake(6);
                }
            }
            byte ahead = G.At(DMath.Round(nx), DMath.Round(ny));
            if (ahead == Mat.Stone || ahead == Mat.Bed || Cx < 14 || Cx > GW - 15 || Cy < 18 || p.Ground)
            {
                StrikeWall(m, nx, ny, ahead);
                return;
            }
            if (m.T < .52) return;
            if (M.Bounces > 0)
            {
                AimAgain(m);
                Say("ZÍC-ZẮC NHỊP TIẾP!", .5);
                return;
            }
            S.HoverY = Clamp(Cy, FlyTop, FlyBottom);
            Finish(.55);
        }

        void AimAgain(BossMove m)
        {
            M.Bounces--;
            M.Again = true;
            m.Sub = 0;
            m.T = 0;
            m.Drive = 0;
        }

        /// <summary>Đâm vào tường đá dựng giữa sân quá sớm thì tan đội hình; còn lại thì đạp tường đổi hướng.</summary>
        void StrikeWall(BossMove m, double nx, double ny, byte ahead)
        {
            ref Body p = ref Body;
            if (ahead == Mat.Stone && Cx > 26 && Cx < GW - 27 && !p.Ground && Cy > 32 && m.T < .32)
            {
                for (int k = 0; k < Math.Min(8, M.Form.Count); k++)
                {
                    Hornet h = M.Form[k];
                    h.Scatter = 1.3;
                    h.Vx = -M.Ux * 180 + (Random.Next() - .5) * 140;
                    h.Vy = -M.Uy * 180 - 60;
                }
                p.Vx = -M.Ux * 130;
                p.Vy = -120;
                Fx.Shake(7);
                Fx.Ring(nx, ny, 20, 0xf0d3a8);
                Say("ĐÂM TƯỜNG ĐÁ — TAN MŨI KHOAN!", 1);
                Finish(1);
                return;
            }
            if (M.Bounces > 0)
            {
                AimAgain(m);
                p.Vx = -M.Ux * 80;
                p.Vy = -90;
                Fx.Spark(nx, ny, 10, 0x5ce1e6, -25);
                Fx.Ring(nx, ny, 15, 0xffd86b);
                Say("ĐẠP TƯỜNG — ĐỔI HƯỚNG!", .6);
                return;
            }
            S.HoverY = Clamp(Cy - 28, FlyTop, FlyBottom);
            Finish(Stage == 3 ? .45 : .65);
        }

        // ================================================================ vòng cưa
        void GatherSaw()
        {
            Gather();
            int dir = Toward(Cx, FoeX);
            M.X = Clamp(Cx + dir * 24, 24, GW - 25);
            M.Y = Clamp(Cy + 14, 24, GH - 34);
            M.Vx = dir * 185;
            M.Vy = 40;
            Recruit(M.Form, 36, M.X, M.Y);
        }

        void HexSaw()
        {
            BossMove m = Now;
            if (!M.Ready) GatherSaw();
            Muster(M.Form);
            if (M.Form.Count < 12)
            {
                Finish(.8);
                return;
            }
            M.Angle += 6.8 * Dt;
            M.Angle2 -= 9.5 * Dt;
            if (m.Sub == 0)
            {
                Arrange(M.Form, HornetShape.Saw(M.X, M.Y, M.Angle, M.Angle2));
                if (m.T < .34) return;
                double ax = FoeX - M.X;
                double ay = FoeY - M.Y;
                double d = DMath.Or(DMath.Hypot(ax, ay), 1);
                M.Vx = ax / d * 215;
                M.Vy = ay / d * 180;
                Next("PHÓNG VÒNG CƯA!");
                return;
            }
            if (Manual && Held && m.T < 1.5)                            // người lái giữ nút: lái theo tay
            {
                double ease = DMath.Min(1, Dt * 10);
                M.Vx += (Clamp((HandX - M.X) * 8, -240, 240) - M.Vx) * ease;
                M.Vy += (Clamp((HandY - M.Y) * 8, -240, 240) - M.Vy) * ease;
            }
            else                                                        // lăn sát mặt đất, bám theo đối thủ
            {
                M.Vx = Clamp(M.Vx + (FoeX < M.X ? -1 : 1) * 165 * Dt, -235, 235);
                double want = DMath.Min(SurfaceBelow(DMath.Round(M.X), DMath.Round(M.Y) - 6) - 18, FoeY);
                M.Vy += Clamp((want - M.Y) * 8, -220, 220) * Dt * 2.2;
                M.Vy *= .96;
            }
            M.X = Clamp(M.X + M.Vx * Dt, 22, GW - 23);
            M.Y = Clamp(M.Y + M.Vy * Dt, 22, GH - 24);
            if (M.X <= 23 || M.X >= GW - 24) M.Vx *= -.85;
            Arrange(M.Form, HornetShape.Saw(M.X, M.Y, M.Angle, M.Angle2));
            if (Frame % 3 == 0)
            {
                W.Carve(DMath.Round(M.X), DMath.Round(M.Y + 14), 10, 1.5, .35, 95);
                Fx.SparkIn(M.X, M.Y + 14, 18, 0, 1, 0xffd86b, -35, .5);
            }
            CountDown(M.Sawn);
            foreach (Entity f in Enemies())
            {
                double dx = BodyOf(f).Cx - M.X;
                if (IsSpared(M.Sawn, f) || DMath.Hypot(dx, BodyOf(f).Cy - M.Y) >= 25) continue;
                M.Sawn.Add(new HitDelay { Who = f, Left = .26 });
                Hit(f, N.SawDmg, Element.Wind, DMath.Sign(DMath.Or(DMath.Or(M.Vx, dx), 1)) * 155, -95, .22);
            }
            if (m.T >= (Stage == 3 ? 1.35 : 1.15)) Finish(Stage == 3 ? .4 : .6);
        }

        // ================================================================ lồng kẹp
        void GatherPlates()
        {
            Gather();
            M.X = Clamp(FoeX, 56, GW - 57);
            M.Y = Clamp(FoeY, 42, GH - 36);
            Recruit(M.Form, 40, M.X, M.Y);
            for (int k = 1; k < M.Form.Count; k++)
            {
                M.Right.Add(M.Form[k]);
                M.Form.RemoveAt(k);
            }                                                           // con chẵn bên trái, con lẻ bên phải
        }

        void PrismClap()
        {
            BossMove m = Now;
            if (!M.Ready) GatherPlates();
            Muster(M.Form);
            Muster(M.Right);
            if (m.Sub == 0)
            {
                if (m.T < .24)
                {
                    double ease = DMath.Min(1, Dt * 7);
                    M.X += (Clamp(FoeX, 56, GW - 57) - M.X) * ease;
                    M.Y += (Clamp(FoeY, 42, GH - 36) - M.Y) * ease;
                }
                M.Lock = Clamp(m.T / .48, 0, 1);
                ArrangePlates(0);
                if (M.Form.Count < 6 && M.Right.Count < 6)
                {
                    Say("VỠ MỘT MẶT LỒNG KẸP!", .9);
                    Finish(.8);
                    return;
                }
                if (m.T >= .50) Next("ÉP SẬP LỒNG KẸP!");
                return;
            }
            M.Gap = DMath.Max(4, M.Gap - 290 * Dt);
            ArrangePlates(.65);
            if (M.Gap <= 5 && !M.Clapped) Clap();
            if (m.T < .34) return;
            Disband();
            if (Manual || Stage < 3 || S.Fit < 26 || !(Random.Next() < .65))
            {
                End(Stage == 3 ? .45 : .7);
                return;
            }
            Chain("swordDrop", 0, "NỐI CHUỖI — CỰ KIẾM!");
            M.Chained = true;
        }

        void ArrangePlates(double snap)
        {
            Arrange(M.Form, HornetShape.Plate(M.X - M.Gap, M.Y), snap);
            Arrange(M.Right, HornetShape.Plate(M.X + M.Gap, M.Y), snap);
        }

        /// <summary>Hai tấm đập vào nhau; một tấm đã vỡ thì cú kẹp yếu hẳn.</summary>
        void Clap()
        {
            M.Clapped = true;
            bool whole = M.Form.Count >= 7 && M.Right.Count >= 7;
            if (!whole) Say("VỠ MỘT MẶT LỒNG KẸP!", .9);
            W.Carve(DMath.Round(M.X), DMath.Round(M.Y), whole ? 11 : 6, whole ? 2.2 : 1.2, .5, 120);
            Do.Hit(M.X, M.Y, 22, whole ? N.ClapDmg : DMath.Round(N.ClapDmg * .45), whole ? 120 : 70, whole ? 190 : 90,
                new Cause(Me, Element.Wind), whole ? .44 : .2);
            Do.Flash(M.X, M.Y, Element.Wind);
            Fx.Ring(M.X, M.Y, whole ? 26 : 16, whole ? 0xffd86b : 0x5ce1e6);
            Fx.Spark(M.X, M.Y, whole ? 18 : 8, 0xffffff, -30);
            Fx.Shake(whole ? 9 : 4);
            if (whole) Fx.HitStop(3);
        }

        // ================================================================ tản đàn
        void GatherSquads()
        {
            Gather();
            for (int k = -1; k <= 1; k++)
                M.Squads.Add(new Squad
                {
                    OffsetX = k * 54,
                    OffsetY = k == 0 ? -56 : -28,
                    X = Cx + k * 24,
                    Y = Cy - (k == 0 ? 22 : 10),
                    LaunchAt = k < 0 ? .18 : k == 0 ? .32 : .46
                });
            Recruit(M.Form, 27, Cx, Cy);
            for (int k = 0; k < M.Form.Count; k++) M.Squads[k % 3].Hornets.Add(M.Form[k]);
        }

        /// <summary>Ba mũi nhỏ ép góc, phóng lần lượt, rồi gom lại thành khối hình lớn.</summary>
        void SwarmHarass()
        {
            BossMove m = Now;
            if (M.Squads.Count == 0) GatherSquads();
            foreach (Squad q in M.Squads)
            {
                Muster(q.Hornets);
                if (q.Hornets.Count > 0) FlySquad(q, m.T);
            }
            if (m.T < .78) return;
            Disband();
            if (Manual || S.Fit < 24 || !(Random.Next() < (Stage > 1 ? .8 : .45)))
            {
                End(.4);
                return;
            }
            Chain(Random.Next() < .58 ? "swordDrop" : "hexSaw", 0, "GOM ĐÀN TỨC THÌ!");
            M.Chained = true;
        }

        void FlySquad(Squad q, double t)
        {
            if (!q.Launched)
            {
                double ease = DMath.Min(1, Dt * 9);
                q.X += (Clamp(FoeX + q.OffsetX, 20, GW - 21) - q.X) * ease;
                q.Y += (Clamp(FoeY + q.OffsetY, 24, GH - 36) - q.Y) * ease;
                if (t >= q.LaunchAt)
                {
                    double dx = FoeX - q.X;
                    double dy = FoeY - q.Y;
                    double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                    q.Launched = true;
                    q.Vx = dx / d * 320;
                    q.Vy = dy / d * 320;
                    Fx.Streak(q.X, q.Y, q.X + dx / d * 22, q.Y + dy / d * 22, .15);
                }
            }
            else
            {
                q.X = Clamp(q.X + q.Vx * Dt, 10, GW - 11);
                q.Y = Clamp(q.Y + q.Vy * Dt, 12, GH - 16);
                foreach (Entity f in Enemies())
                {
                    if (q.Hit.Contains(f) || DMath.Hypot(BodyOf(f).Cx - q.X, BodyOf(f).Cy - q.Y) >= 13) continue;
                    q.Hit.Add(f);
                    Hit(f, N.HarassDmg, Element.Wind, (q.Vx < 0 ? -1 : 1) * 110, -55, .16);
                }
            }
            double angle = q.Launched ? DMath.Atan2(q.Vy, q.Vx) : DMath.Atan2(FoeY - q.Y, FoeX - q.X);    // đang rình thì chĩa về đối thủ
            HornetShape.Dart(q.X, q.Y, angle, out (double x, double y) tip, out (double x, double y) left, out (double x, double y) right);
            for (int k = 0; k < q.Hornets.Count; k++)
            {
                (double x, double y) to = k == 0 ? tip : k % 2 == 1 ? left : right;
                double at = k / (double)q.Hornets.Count;
                q.Hornets[k].SlotX = Lerp(tip.x, to.x, at);
                q.Hornets[k].SlotY = Lerp(tip.y, to.y, at);
            }
        }
    }
}
