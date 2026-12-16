using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;
using Pillar = Battle.Bosses.WalkerMemory.Pillar;

namespace Battle.Bosses
{
    /// <summary>Năm đòn của cỗ máy. Đòn nào dùng chân thì khoá chân đó lại và tự lái mũi chân.</summary>
    public sealed partial class WalkerScript
    {
        double TargetX => Piloted ? HandX : FoeX;
        double FloorAt(double x) => DMath.Min(GH - 10, SurfaceBelow(DMath.Round(x), 110));

        /// <summary>Chân lành gần x nhất, ưu tiên chân trước. −1 nếu gãy hết.</summary>
        int NearestLeg(double x)
        {
            int best = -1;
            double near = 1e9;
            for (int k = 0; k < S.Legs.Length; k++)
            {
                double d = Math.Abs(S.Legs[k].FootX - x) + (Shape(k).Back ? 70 : 0);
                if (S.Legs[k].Broken || d >= near) continue;
                near = d;
                best = k;
            }
            return best;
        }

        /// <summary>Giành quyền lái một chân cho đòn này. False (và hủy đòn) nếu không còn chân nào.</summary>
        bool Seize(int leg)
        {
            if (leg < 0)
            {
                End(.6);
                return false;
            }
            M.Leg = leg;
            S.Legs[leg].Locked = true;
            S.Legs[leg].Stepping = false;
            return true;
        }

        /// <summary>Chân đang dùng; null (và kết thúc đòn) nếu nó vừa gãy.</summary>
        Pillar LegInUse()
        {
            Pillar l = M.Leg < 0 ? null : S.Legs[M.Leg];
            if (l != null && !l.Broken) return l;
            if (l != null) l.Locked = false;
            End(.9);
            return null;
        }

        // ================================================================ giáng trụ
        void LiftForStomp()
        {
            double x = Clamp(TargetX, 24, GW - 25);
            if (!Seize(NearestLeg(x))) return;
            Pillar l = S.Legs[M.Leg];
            if (G.At(DMath.Round(l.FootX), DMath.Round(l.FootY) - 2) == Mat.Water) l.Drip = 1.6;
            M.X0 = l.FootX;
            M.Y0 = l.FootY;
            M.X1 = x;
            M.Y1 = FloorAt(x);
        }

        void ColossusStomp()
        {
            BossMove m = Now;
            Pillar l = LegInUse();
            if (l == null) return;
            m.Drive = 0;
            if (m.Sub == 0)                                             // nhấc cao chân, bám theo mục tiêu một lúc
            {
                if (m.T < .36)
                {
                    double want = Clamp(Piloted ? HandX : FoeX + (HasFoe ? BodyOf(Foe).Vx * .16 : 0), l.HipX - 95, l.HipX + 95);
                    M.X1 += (Clamp(want, 20, GW - 21) - M.X1) * DMath.Min(1, Dt * 6);
                    M.Y1 = FloorAt(M.X1);
                }
                double k = Clamp(m.T / .55, 0, 1);
                l.FootX = Lerp(M.X0, M.X1, k);
                l.FootY = Lerp(M.Y0, DMath.Max(84, M.Y1 - 98), k);
                if (m.T < .62) return;
                M.DropY = l.FootY;
                Next("GIÁNG TRỤ NGHIỀN SÀN!");
                return;
            }
            if (m.Sub == 1)
            {
                double k = Clamp(m.T / .16, 0, 1);
                l.FootX = M.X1;
                l.FootY = Lerp(M.DropY, M.Y1, k * k);
                if (k < 1) return;
                Splash(M.X1, M.Y1, 22, 175);
                W.Carve(DMath.Round(M.X1), DMath.Round(M.Y1), 16, 3.1, .75, 155);
                Do.Force(M.X1, M.Y1, N.StompR + 12, 480, 170, Effects.Flow.Outward);
                Do.Hit(M.X1, M.Y1, N.StompR, N.StompDmg, 230, 220, new Cause(Me, Element.Earth), .4);
                Do.Flash(M.X1, M.Y1, Element.Earth);
                StructureChanged(true);
                Fx.Shake(12);
                Fx.HitStop(3);
                Fx.Ring(M.X1, M.Y1, N.StompR, 0x5ef2c8);
                Fx.Spark(M.X1, M.Y1 - 3, 22, 0xf0d3a8, -75);
                if (Stage == 3) ShakeCeiling(2);
                Next();
                return;
            }
            if (m.T < .40) return;                                      // ghim chân một nhịp: lúc để bám lên hay đập gối
            l.Locked = false;
            End(Stage == 3 ? .85 : 1.15);
        }

        // ================================================================ quét ống chân
        void CoilForSweep()
        {
            M.Dir = Toward(Cx, TargetX);
            if (!Seize(NearestLeg(Cx + M.Dir * 60))) return;
            Pillar l = S.Legs[M.Leg];
            M.X0 = Clamp(l.HipX + M.Dir * 95, 16, GW - 17);
            M.X1 = Clamp(l.HipX - M.Dir * 85, 16, GW - 17);
            M.Y0 = Clamp(SurfaceBelow(DMath.Round(M.X0), 110) - 8, 155, 208);
        }

        void LegSweep()
        {
            BossMove m = Now;
            Pillar l = LegInUse();
            if (l == null) return;
            m.Drive = 0;
            if (m.Sub == 0)
            {
                double ease = DMath.Min(1, Dt * 8);
                l.FootX += (M.X0 - l.FootX) * ease;
                l.FootY += (M.Y0 - 26 - l.FootY) * ease;
                if (m.T < .54) return;
                Fx.Ring(l.FootX, l.FootY, 16, 0x5ef2c8);
                Next("QUÉT ỐNG CHÂN SAN SÀN!");
                return;
            }
            double k = Clamp(m.T / (Stage == 3 ? .46 : .58), 0, 1);
            l.FootX = Lerp(M.X0, M.X1, k);
            l.FootY = M.Y0 - DMath.Sin(k * Math.PI) * 8;
            if (Frame % 2 == 0)
            {
                Splash(l.FootX, l.FootY + 8, 6, 130);
                W.Carve(DMath.Round(l.FootX), DMath.Round(l.FootY), 8, 2.2, .55, 145);
                Do.Force(l.FootX, l.FootY, 22, 400, 110, Effects.Flow.Forward, -M.Dir);
            }
            foreach (Entity f in Enemies())                             // ai đã bám lên chân thì không bị quét
            {
                if (M.Hit.Contains(f) || IsRiding(S.Riders, f)) continue;
                double x = BodyOf(f).Cx, y = BodyOf(f).Cy;
                if (ToSegment(x, y, l.KneeX, l.KneeY, l.FootX, l.FootY) > 15 || y <= 140) continue;
                M.Hit.Add(f);
                if (Hit(f, N.SweepDmg, Element.Earth, -M.Dir * 310, -140, .38))
                {
                    Fx.HitStop(3);
                    Fx.Shake(8);
                }
            }
            if (k < 1) return;
            l.Locked = false;
            StructureChanged(true);
            End(1.1);
        }

        // ================================================================ tia quét gầm
        void AimBeam()
        {
            M.Dir = Toward(Cx, TargetX);
            M.X0 = Clamp(TargetX - M.Dir * 75, 22, GW - 23);
            M.X1 = Clamp(M.X0 + M.Dir * 160, 22, GW - 23);
            M.BeamX = M.X0;
            M.BeamY = SurfaceBelow(DMath.Round(M.BeamX), 44);
        }

        void SkyBeam()
        {
            BossMove m = Now;
            m.Drive = 0;
            if (m.Sub == 0)
            {
                M.BeamY = SurfaceBelow(DMath.Round(M.X0), 44);
                Fx.SparkIn(Cx, Cy + 8, 18, 0, 1, 0x5ef2c8, 35, .5, .75);
                if (m.T < .72) return;
                Fx.Shake(6);
                Fx.Ring(Cx, Cy + 6, 22, 0x5ef2c8);
                Next("PHÓNG TIA QUÉT GẦM BỤNG!");
                return;
            }
            double k = Clamp(m.T / (Stage == 3 ? 1.15 : .95), 0, 1);
            M.BeamX = Manual ? Lerp(M.BeamX, HandX, DMath.Min(1, Dt * 5)) : Lerp(M.X0, M.X1, k);
            M.BeamY = DMath.Min(GH - 10, SurfaceBelow(DMath.Round(M.BeamX), 44));
            if (Frame % 2 == 0)                                         // cày rãnh, nung nóng dọc đường rọi
            {
                Do.Heat(M.BeamX, M.BeamY, 12, 230);
                W.Carve(DMath.Round(M.BeamX), DMath.Round(M.BeamY), Stage == 3 ? 8 : 6, 2.3, .5, 120);
                Do.Place(M.BeamX, M.BeamY, Mat.Fire, 2, 5, new LifeRange(30, 55));
                Fx.Spark(M.BeamX, M.BeamY - 2, 2, 0x5ef2c8, -60, .6);
            }
            CountDown(M.Burnt);
            foreach (Entity f in Enemies())
            {
                if (IsSpared(M.Burnt, f) || ToSegment(BodyOf(f).Cx, BodyOf(f).Cy, Cx, Cy + 8, M.BeamX, M.BeamY) > (Stage == 3 ? 12 : 9))
                    continue;
                M.Burnt.Add(new HitDelay { Who = f, Left = .24 });
                if (Hit(f, N.BeamDmg, Element.Fire, M.Dir * 160, -100, .22)) A.Apply(f, Status.Burning, 1.4);
            }
            if (k < 1) return;
            StructureChanged(true);
            End(1.25);
        }

        // ================================================================ xả khí áp
        void PistonShake()
        {
            BossMove m = Now;
            m.Drive = 0;
            if (m.Sub != 0)
            {
                if (m.T >= .36) End(1.1);
                return;
            }
            S.Shudder = 1;
            foreach (Pillar l in S.Legs)
                if (!l.Broken) Fx.Spark(l.KneeX, l.KneeY, 1, 0xffd27a, -30, .5, .5);
            if (m.T < .70) return;
            Vent(Cx, Cy + 10, 56);
            foreach (Pillar l in S.Legs)
                if (!l.Broken) Vent(l.KneeX, l.KneeY, 34);
            Fx.Shake(9);
            Fx.HitStop(2);
            S.HighTime = 0;
            S.VentCooldown = 4.2;
            Next("XẢ KHÍ ÁP HẤT BÁM!");
        }

        void Vent(double x, double y, double r)
        {
            Do.Force(x, y, r, 520, 180, Effects.Flow.Outward);
            Do.Place(x, y, Mat.Steam, 14, r * .5, new LifeRange(50, 90));
            Do.Hit(x, y, r, N.VentDmg, 270, 210, new Cause(Me, Element.Wind), .36);
            Fx.Ring(x, y, r, 0xcfeaff);
        }

        // ================================================================ đại bộ càn quét
        void PlanMarch()
        {
            M.Dir = Toward(Cx, FoeX);
            for (int k = 0; k < S.Legs.Length && M.Order.Count < 3; k++)
                if (!S.Legs[k].Broken) M.Order.Add(k);
        }

        /// <summary>Ba nhịp dậm liên hoàn, mỗi nhịp một chân, vừa dậm vừa tiến.</summary>
        void MarchCrush()
        {
            const double Lift = .34, Slam = .13;
            BossMove m = Now;
            if (M.Beat >= M.Order.Count)
            {
                End(1.25);
                return;
            }
            m.Drive = M.Dir * 82;
            int leg = M.Order[M.Beat];
            Pillar l = S.Legs[leg];
            if (l.Broken)
            {
                M.Beat++;
                M.Leg = -1;
                return;
            }
            if (M.Leg != leg)
            {
                Seize(leg);
                M.BeatTime = 0;
                M.X0 = l.FootX;
                M.Y0 = l.FootY;
                M.X1 = Clamp(Clamp(FoeX + (M.Beat - 1) * 34, l.HipX - 85, l.HipX + 85), 22, GW - 23);
                M.Y1 = FloorAt(M.X1);
            }
            M.BeatTime += Dt;
            double top = DMath.Max(94, M.Y1 - 76);
            if (M.BeatTime < Lift)
            {
                double k = M.BeatTime / Lift;
                l.FootX = Lerp(M.X0, M.X1, k);
                l.FootY = Lerp(M.Y0, top, k);
                return;
            }
            l.FootX = M.X1;
            if (M.BeatTime < Lift + Slam)
            {
                double k = (M.BeatTime - Lift) / Slam;
                l.FootY = Lerp(top, M.Y1, k * k);
                return;
            }
            l.FootY = M.Y1;
            Splash(M.X1, M.Y1, 16, 155);
            W.Carve(DMath.Round(M.X1), DMath.Round(M.Y1), 13, 2.7, .65, 140);
            Do.Hit(M.X1, M.Y1, 30, 11, 190, 195, new Cause(Me, Element.Earth), .32);
            Do.Flash(M.X1, M.Y1, Element.Earth);
            StructureChanged(true);
            Fx.Shake(9);
            Fx.Ring(M.X1, M.Y1, 30, 0x5ef2c8);
            l.Locked = false;
            M.Leg = -1;
            M.Beat++;
        }
    }
}
