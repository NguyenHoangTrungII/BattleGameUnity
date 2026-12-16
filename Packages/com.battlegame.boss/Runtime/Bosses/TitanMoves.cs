using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>Năm đòn của cự thú.</summary>
    public sealed partial class TitanScript
    {
        double TargetX => Piloted ? HandX : FoeX;
        double GoalInLair(double x) => Clamp(x, Def.Body.AreaX0, Def.Body.AreaX1);
        int FloorBelowBody(double x) => SurfaceBelow(DMath.Round(x), DMath.Round(Cy) + 20);

        // ================================================================ tìm phiến đá
        /// <summary>AI: đá trên cao (cầu, tháp) trong tầm tay.</summary>
        Spot? SlabNearFoe()
        {
            double px = Body.Cx, py = Body.Cy;
            return Scan(Mat.Stone, 20, GW - 21, 8, 110, 224, 8, (x, y) => {
                double d = DMath.Hypot(x - px, y - py);
                return d > ArmReach || d < 32 ? double.NaN : (y < 195 ? 45 : 0) - Math.Abs(d - 110) * .4;
            });
        }

        /// <summary>Người lái: đá gần tay nhất.</summary>
        Spot? SlabUnderHand()
        {
            double px = Body.Cx, py = Body.Cy;
            int ax = DMath.Round(HandX);
            int ay = DMath.Round(HandY);
            int r = (int)DMath.Max(10, B.HandR + 4);
            return Scan(Mat.Stone, Math.Max(8, ax - r), Math.Min(GW - 8, ax + r), 2, Math.Max(24, ay - r), Math.Min(GH - 15, ay + r), 2,
                (x, y) => {
                    double d = DMath.Hypot(x - px, y - py);
                    double hand = DMath.Hypot(x - ax, y - ay);
                    return d > ArmReach || d < 24 || hand > r ? double.NaN : -hand;
                });
        }

        // ================================================================ đạp sập
        void AimStomp()
        {
            M.Dir = Toward(Cx, TargetX);
            M.X0 = Clamp(Cx + M.Dir * 72, 26, GW - 27);
            M.Y = FloorBelowBody(M.X0);
        }

        void TitanStomp()
        {
            BossMove m = Now;
            if (m.Sub == 0)                                             // nhấc bổng cả thân lấy đà
            {
                B.GoalY = 56;
                B.GoalX = GoalInLair(M.X0 - M.Dir * 44);
                M.Y = FloorBelowBody(M.X0);
                Fx.SparkIn(M.X0, M.Y - 2, 16, 0, 1, 0xffd27a, -35, .4, .5);
                if (m.T >= .64) Next("ĐẠP SẬP ĐỊA CHẤN!");
                return;
            }
            if (m.Sub == 1)
            {
                m.Speed = 2.4;
                B.GoalY = 100;
                if (m.T < .18) return;
                m.Speed = 1;
                double x = M.X0, y = FloorBelowBody(x);
                S.StompGrace = .35;
                S.StompX = x;
                W.Carve(DMath.Round(x), DMath.Round(y), 18, 3.1, .75, 155);
                Do.Force(x, y, N.StompR + 10, 460, 180, Effects.Flow.Outward);
                Do.Hit(x, y, N.StompR, N.StompDmg, 220, 235, new Cause(Me, Element.Earth, M.Dir), .42);
                Do.Flash(x, y, Element.Earth);
                StructureChanged(true);
                Fx.Shake(12);
                Fx.HitStop(3);
                Fx.Ring(x, y, N.StompR, 0xffd27a);
                Fx.Spark(x, y - 2, 24, 0xf0d3a8, -75);
                if (Stage > 1) ShakeCeiling(Stage);
                Next();
                return;
            }
            B.GoalY = m.T < .32 ? 98 : 76;                              // còn thấp một nhịp: lúc để bám chân leo lên
            if (m.T < .58) return;
            if (!Manual && Stage == 3 && Random.Next() < .55) Chain("colossusSweep", 0, "NỐI ĐÒN — QUÉT TAY ĐÁ!");
            else End(1.3);
        }

        // ================================================================ quét tay
        void AimSweep()
        {
            M.Ready = true;
            M.Dir = Toward(Cx, TargetX);
            M.X0 = Clamp(Cx + M.Dir * 142, 16, GW - 17);
            M.X1 = Clamp(Cx - M.Dir * 52, 16, GW - 17);
            M.Y = Clamp(SurfaceBelow(DMath.Round(M.X0), 110) - 10, 145, 206);
        }

        void ColossusSweep()
        {
            BossMove m = Now;
            if (!M.Ready) AimSweep();
            Arm arm = ArmOn(M.Dir);
            if (m.Sub == 0)
            {
                ReachTo(arm, M.X0, M.Y - 26, .48);
                if (m.T < .54) return;
                Fx.Ring(M.X0, M.Y, 16, 0xffd27a);
                Next("QUÉT SAN PHẲNG SÀN ĐẤU!");
                return;
            }
            double k = Clamp(m.T / (Stage == 3 ? .46 : .56), 0, 1);
            arm.Active = true;
            arm.TipX = Lerp(M.X0, M.X1, k);
            arm.TipY = M.Y - DMath.Sin(k * Math.PI) * 10;
            if (Frame % 2 == 0)
            {
                W.Carve(DMath.Round(arm.TipX), DMath.Round(arm.TipY), 8, 2.3, .6, 145);
                Do.Force(arm.TipX, arm.TipY, 22, 380, 110, Effects.Flow.Forward, -M.Dir);
                Fx.Spark(arm.TipX, arm.TipY + 4, 2, 0xf0d3a8, -40, .5);
            }
            foreach (Entity f in Enemies())                             // nhảy cao hay leo lên lưng thì né trọn
            {
                double x = BodyOf(f).Cx, y = BodyOf(f).Cy;
                if (M.Hit.Contains(f) || ToSegment(x, y, arm.RootX, arm.RootY, arm.TipX, arm.TipY) > 15 || y <= Cy + 42) continue;
                M.Hit.Add(f);
                if (Hit(f, N.SweepDmg, Element.Earth, -M.Dir * 300, -135, .4))
                {
                    Fx.HitStop(3);
                    Fx.Shake(8);
                }
            }
            if (k < 1) return;
            StructureChanged(true);
            End(1.25);
        }

        // ================================================================ húc
        void AimRam()
        {
            S.Facing = M.Dir = Toward(Cx, TargetX);
            M.X1 = M.Dir > 0 ? Def.Body.AreaX1 : Def.Body.AreaX0;
        }

        void RamBulldoze()
        {
            BossMove m = Now;
            S.Facing = M.Dir;
            if (m.Sub == 0)                                             // hạ sừng sát đất
            {
                B.GoalY = 96;
                B.GoalX = GoalInLair(Cx - M.Dir * 16);
                S.Shudder = .6;
                Fx.Spark(Cx + M.Dir * 72, Cy + 80, 2, 0xf0d3a8, -45, .5, .7);
                if (m.T < .68) return;
                Fx.Shake(7);
                Fx.Ring(Cx + M.Dir * 68, Cy + 58, 28, 0xff9d57);
                Next("HÚC SAN BẰNG!");
                return;
            }
            m.Speed = 2.45;
            B.GoalX = M.X1;
            B.GoalY = 94;
            double x = Cx + M.Dir * 80, y = Cy + 62;
            if (Frame % 2 == 0)
            {
                W.Carve(DMath.Round(x), DMath.Round(y), 15, 2.9, .7, 165);
                Do.Force(x, y, 30, 460, 150, Effects.Flow.Forward, M.Dir);
                Fx.Shake(4);
            }
            foreach (Entity f in Enemies())                             // người trên lưng thì cưỡi theo, không sao
            {
                if (M.Hit.Contains(f) || IsRiding(S.Riders, f) || Math.Abs(BodyOf(f).Cx - x) >= 34 || BodyOf(f).Cy <= Cy + 28) continue;
                M.Hit.Add(f);
                if (Hit(f, N.RamDmg, Element.Earth, M.Dir * 340, -165, .45))
                {
                    Fx.HitStop(3);
                    Fx.Shake(10);
                }
            }
            if (m.T < 1.05 && Math.Abs(Cx - M.X1) >= 12) return;
            m.Speed = 1;
            B.GoalY = 74;
            StructureChanged(true);
            End(1.45);
        }

        // ================================================================ rũ thân
        void ShakeOff()
        {
            BossMove m = Now;
            if (m.Sub != 0)
            {
                if (m.T >= .38) End(1.1);
                return;
            }
            S.Shudder = 1;
            B.GoalY = 84 + DMath.Sin(Frame * 1.1) * 4;
            Fx.SparkIn(Cx, Cy + 14, 90, 0, 2, 0xffd27a, -40, .5, .65);
            if (m.T < .72) return;
            B.GoalY = 58;
            foreach (Entity f in Enemies())
            {
                double x = BodyOf(f).Cx;
                if (!IsRiding(S.Riders, f) && !(Math.Abs(x - Cx) < 82 && BodyOf(f).Cy < Cy + 62)) continue;
                Hit(f, N.ShakeDmg, Element.Earth, (x < Cx ? -1 : 1) * 280, -225, .38);
            }
            Do.Force(Cx, Cy + 16, 78, 520, 220, Effects.Flow.Outward);
            Fx.Ring(Cx, Cy + 16, 68, 0xffd27a);
            Fx.Spark(Cx, Cy + 16, 24, 0xf0d3a8, -60);
            Fx.Shake(9);
            Fx.HitStop(2);
            S.RiderTime = 0;
            S.ShakeCooldown = 3.8;
            Next("RŨ THÂN HẤT BÁM!");
        }

        // ================================================================ ném phế tích
        void RuinAvalanche()
        {
            BossMove m = Now;
            Arm arm = ArmToward(m.X);
            if (m.Sub == 0)
            {
                ReachTo(arm, m.X, m.Y, .45);
                if (m.T < .48) return;
                Entity got = RipChunk(m.X, m.Y, Mat.Stone, 135, Slab);
                if (got.IsNone)
                {
                    End(.9);
                    return;
                }
                arm.Chunk = got;
                Next("NÉM PHIẾN ĐÁ KHỔNG LỒ!");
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
                TugPull(e, 1.25);
                Say("GIẰNG CO PHIẾN ĐÁ!");
                return;
            }
            if (Manual)
            {
                if (Held && m.T < N.HoldMax)
                {
                    Steer(e, HandX, HandY, 12, 240, 12);
                    return;
                }
                double speed = Flick(out double vx, out double vy);
                double k = speed > 55 ? DMath.Min(1.2, 360 / speed) : 0;
                if (k > 0) ThrowChunk(e, vx * k, vy * k - 35);
                else ThrowChunk(e, ChunkOf(e).Vx * .3, DMath.Max(0, ChunkOf(e).Vy * .3));
                End(1.3);
                return;
            }
            Steer(e, Clamp(Cx + arm.Side * 38, 24, GW - 24), Clamp(Cy - 18, 24, 92), 12, 230, 12);
            if (m.T < .68) return;                                      // nhấc qua vai rồi ném sập xuống mục tiêu
            double dx = FoeX - cx;
            double dy = FoeY - 10 - cy;
            double d = DMath.Or(DMath.Hypot(dx, dy), 1);
            ThrowChunk(e, dx / d * 345, dy / d * 345 - 55);
            Fx.Streak(cx, cy, cx + dx / d * 28, cy + dy / d * 28, .22);
            Fx.Shake(5);
            End(1.4);
        }
    }
}
