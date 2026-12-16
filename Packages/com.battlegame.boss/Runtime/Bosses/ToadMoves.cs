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
    /// <summary>Năm đòn của cóc.</summary>
    public sealed partial class ToadScript
    {
        static readonly GrainEffect LavaSpit = new GrainEffect { Damage = .5, Statuses = new[] { new StatusDose(Status.Burning, 1.4) } };

        static readonly GrainEffect WaterSpit = new GrainEffect
        {
            Damage = .24,
            Push = 24,
            Stun = .14,
            Cool = true,
            Statuses = new[] { new StatusDose(Status.Wet, 2.5) }
        };

        static readonly GrainEffect MudSpit = new GrainEffect
        {
            Damage = .24,
            Push = 24,
            Stun = .14,
            Cool = true,
            Statuses = new[] { new StatusDose(Status.Slowed, 1.4) }
        };

        static readonly GrainEffect GravelSpit = new GrainEffect { Damage = .42, Push = 10, Stun = .08 };
        static readonly GrainEffect LavaBurst = new GrainEffect { Damage = .45, Statuses = new[] { new StatusDose(Status.Burning, 1.4) } };

        static readonly GrainEffect WaterBurst = new GrainEffect
        {
            Damage = .18,
            Push = 20,
            Cool = true,
            Statuses = new[] { new StatusDose(Status.Wet, 2.2) }
        };

        static readonly GrainEffect GravelBurst = new GrainEffect { Damage = .38, Push = 9 };

        double TargetX => Piloted ? HandX : FoeX;

        void FaceTarget()
        {
            M.Ready = true;
            M.Dir = Toward(Cx, TargetX);
        }

        // ================================================================ hút chân không
        void VacuumInhale()
        {
            BossMove m = Now;
            if (!M.Ready) FaceTarget();
            m.Drive = 0;
            MotorOf(Me).Face = M.Dir;
            if (m.Sub == 0)
            {
                S.Jaw = Clamp(m.T / .28, 0, 1);
                if (m.T >= .28) Next("ĐANG HÚT CHÂN KHÔNG!");
                return;
            }
            if (Inhale(M.Dir, N.VacRange + (Stage == 3 ? 24 : 0), false)) return;
            bool letGo = Manual && !Held && m.T >= .25;
            if (!letGo && m.T < (Stage == 3 ? 1.55 : 1.35) && S.Total < 82 && S.Swallowed.IsNone) return;
            S.Inhaling = false;
            if (!Manual && S.Swallowed.IsNone && Stage > 1 && S.Total >= 24 && Random.Next() < .72)
                Chain("bellySpit", 0, "NUỐT ĐẦY — KHẠC NGƯỢC!");
            else End(.85);
        }

        // ================================================================ khạc
        void LoadSpit()
        {
            FaceTarget();
            M.Load = S.Most;
            M.Fired = false;
        }

        void BellySpit()
        {
            BossMove m = Now;
            if (!M.Ready) LoadSpit();
            m.Drive = 0;
            MotorOf(Me).Face = M.Dir;
            if (m.Sub == 0)
            {
                S.Jaw = Clamp(m.T / .36, 0, 1);
                if (m.T >= .36)
                    Next(M.Load switch
                    {
                        Belly.Fire => "KHẠC HỎA CẦU DUNG NHAM!",
                        Belly.Water => "KHẠC ĐẠI HỒNG THỦY!",
                        Belly.Stone => "KHẠC TẢNG ĐÁ & MƯA SỎI!",
                        _ => "PHÁO KHÍ ÁP!"
                    });
                return;
            }
            if (!M.Fired)
            {
                M.Fired = true;
                double x = Cx + M.Dir * 14;
                double y = Cy - 2;
                double aim = DMath.Atan2((Piloted ? HandY : FoeY - 6) - y,
                    (Piloted ? HandX : FoeX + (HasFoe ? BodyOf(Foe).Vx * .18 : 0)) - x);
                switch (M.Load)
                {
                    case Belly.Fire: SpitFire(x, y, aim); break;
                    case Belly.Water: SpitWater(x, y, aim); break;
                    case Belly.Stone: SpitStone(x, y, aim); break;
                    default: SpitAir(x, y, aim); break;
                }
                Body.Vx -= M.Dir * 120;                                 // giật lùi vì lực khạc
            }
            if (m.T >= .32) End(.95);
        }

        void SpitFire(double x, double y, double aim)
        {
            int balls = S.Fire >= 50 || Stage == 3 ? 3 : 2;
            for (int k = 0; k < balls; k++)
            {
                double a = aim + (k - (balls - 1) / 2.0) * .16;
                E.Shots.Fire(ShotKind.Fireball, Me, x, y, DMath.Cos(a) * 320, DMath.Sin(a) * 320 - 20, 3.6, 1.5, .75);
            }
            for (int k = 0; k < 14 && GrainsFree > 25; k++)
            {
                double a = aim + (Random.Next() - .5) * .35;
                double sp = 210 + Random.Next() * 140;
                W.Spawn(x, y, Mat.Lava, DMath.Cos(a) * sp, DMath.Sin(a) * sp - 30, Me, true, LavaSpit, Element.Fire, 255);
            }
            S.Fire = DMath.Max(0, S.Fire - 48);
            Fx.Ring(x, y, 20, 0xff7a2f);
            Fx.Shake(7);
        }

        void SpitWater(double x, double y, double aim)
        {
            for (int k = 0; k < 34 && GrainsFree > 25; k++)
            {
                double a = aim + (Random.Next() - .5) * .28;
                double sp = 240 + Random.Next() * 150;
                bool mud = k % 4 == 0;
                W.Spawn(x, y, mud ? Mat.Mud : Mat.Water, DMath.Cos(a) * sp, DMath.Sin(a) * sp - 25, Me, true, mud ? MudSpit : WaterSpit,
                    Element.Water);
            }
            Do.Force(x + M.Dir * 22, y, 34, 440, 60, Effects.Flow.Forward, M.Dir);
            S.Water = DMath.Max(0, S.Water - 48);
            Fx.Ring(x, y, 22, 0x3f9bff);
            Fx.Shake(6);
        }

        void SpitStone(double x, double y, double aim)
        {
            bool hot = S.Fire >= 16;
            SpitRock(x + M.Dir * 8, y - 2, DMath.Cos(aim) * 345, DMath.Sin(aim) * 345 - 35, hot);
            for (int k = 0; k < 24 && GrainsFree > 25; k++)
            {
                double a = aim + (Random.Next() - .5) * .36;
                double sp = 220 + Random.Next() * 145;
                W.Spawn(x, y, Mat.Gravel, DMath.Cos(a) * sp, DMath.Sin(a) * sp - 30, Me, true, GravelSpit, Element.Earth, hot ? 180 : 0);
            }
            S.Stone = DMath.Max(0, S.Stone - 48);
            Fx.Ring(x, y, 22, 0xf0d3a8);
            Fx.Shake(8);
        }

        void SpitAir(double x, double y, double aim)
        {
            double fx = x + M.Dir * 28;
            Do.Force(fx, y, 44, 620, 130, Effects.Flow.Forward, M.Dir);
            Do.Kick(fx, y, 36, 260, 110, 40, M.Dir);
            Do.Hit(fx, y, 38, N.SpitAirDmg, 320, 145, new Cause(Me, Element.Wind, M.Dir), .34, radial: false);
            Fx.Streak(x, y, x + DMath.Cos(aim) * 56, y + DMath.Sin(aim) * 56, .24);
            Fx.Ring(x, y, 24, 0xe4fff8);
            Fx.Shake(6);
        }

        /// <summary>Nặn một hòn đá nhỏ từ đá trong bụng rồi khạc ra: khối thật, Gió phản được, Đất chụp được.</summary>
        void SpitRock(double x, double y, double vx, double vy, bool hot)
        {
            var cells = new List<LooseCell>();
            for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    if (dx * dx + dy * dy > 11) continue;
                    int px = DMath.Round(x + dx), py = DMath.Round(y + dy);
                    if (px < 5 || px >= GW - 5 || py < 5 || py >= GH - 14) continue;
                    int i = py * GW + px;
                    if (G.Dyn[i] != 0 || (G.Mat[i] != 0 && !Open(px, py)) || E.Vines.NearAnyone(px, py)) continue;
                    cells.Add(new LooseCell { X = px, Y = py, Mat = Mat.Stone, Heat = (byte)(hot ? 210 : 0) });
                }
            if (cells.Count >= 10) W.Chunks.MakeFrom(cells, vx, vy, Me);
        }

        // ================================================================ phóng lưỡi
        /// <summary>Nhắm người; nếu AI đang đói thì có khi nhắm một tảng đá để gắp vào bụng.</summary>
        void AimTongue()
        {
            M.Ready = true;
            M.X = TargetX;
            M.Y = Piloted ? HandY : FoeY;
            M.Dir = Toward(Cx, M.X);
            MotorOf(Me).Face = M.Dir;
            if (Piloted || S.Total >= 20 || Random.Next() >= .42) return;
            Spot? rock = Scan(Mat.Stone, (int)DMath.Max(12, DMath.Round(Cx - 155)), (int)DMath.Min(GW - 13, DMath.Round(Cx + 155)), 8, 95,
                222, 8, (x, y) => {
                    double d = DMath.Hypot(x - Cx, y - Cy);
                    return d > 36 && d < 155 ? (y < 195 ? 40 : 0) - d * .3 : double.NaN;
                });
            if (rock == null) return;
            M.X = rock.Value.X;
            M.Y = rock.Value.Y;
        }

        void TongueSnatch()
        {
            BossMove m = Now;
            if (!M.Ready) AimTongue();
            Arm t = Tongue;
            m.Drive = 0;
            S.Jaw = 1;
            if (m.Sub == 0)
            {
                t.Active = true;
                t.TipX = Cx + Face * 10;
                t.TipY = Cy - 2;
                if (m.T >= .28) Next("LƯỠI RÊU QUẤT TỚI!");
                return;
            }
            if (m.Sub == 1)
            {
                ShootTongue(m, t);
                return;
            }
            double mx = Cx + Face * 14, my = Cy - 2;                    // cuốn lưỡi về mồm
            if (!t.Chunk.IsNone) ReelRock(m, t, mx, my); else ReelPrey(m, t, mx, my);
        }

        void ShootTongue(BossMove m, Arm t)
        {
            double k = Clamp(m.T / .24, 0, 1);
            t.Active = true;
            t.TipX = Lerp(Cx, M.X, k);
            t.TipY = Lerp(Cy - 2, M.Y, k);
            foreach (Entity f in Enemies())
            {
                ref Body b = ref BodyOf(f);
                if (DMath.Hypot(t.TipX - b.Cx, t.TipY - b.Cy) > 13) continue;
                t.Bound = f;
                A.Apply(f, Status.Entangled, 1.4);
                Fx.Ring(b.Cx, b.Cy, 16, 0x9df57a);
                Next("DÍNH LƯỠI — KÉO VỀ MỒM!");
                return;
            }
            if (k < 1) return;
            Entity got = RipChunk(M.X, M.Y, Mat.Stone, 56, Bite);       // trượt người: gắp thử một tảng đá hay đất
            if (got.IsNone) got = RipChunk(M.X, M.Y, Mat.Dirt, 56, Bite);
            if (got.IsNone)
            {
                End(.95);
                return;
            }
            t.Chunk = got;
            Next("GẮP TẢNG ĐÁ — KÉO VÀO BỤNG!");
        }

        void ReelRock(BossMove m, Arm t, double mx, double my)
        {
            Entity e = t.Chunk;
            if (!Holds(e))
            {
                End(1);
                return;
            }
            double cx = ChunkOf(e).Cx, cy = ChunkOf(e).Cy;
            t.TipX = cx;
            t.TipY = cy;
            if (Tugging(e))
            {
                TugPull(e, 1.15);
                Say("GIẰNG CO LƯỠI CÓC!");
                return;
            }
            Steer(e, mx, my, 13, 270, 13);
            if (DMath.Hypot(cx - mx, cy - my) >= 18 && m.T < .85) return;
            double gained = DMath.Min(34, DMath.Max(16, ChunkOf(e).Live * .55));
            bool hot = ChunkOf(e).Hot >= 135;                           // đá nung nóng thì nuốt luôn cả lửa
            RetireChunk(e);
            t.Chunk = Entity.None;
            ToadMemory.Add(ref S.Stone, gained);
            if (hot) ToadMemory.Add(ref S.Fire, 28);
            Fx.Ring(mx, my, 18, hot ? 0xff7a2f : 0xf0d3a8);
            Fx.Spark(mx, my, 12, 0xffd27a, -30);
            Say(hot ? "NUỐT ĐÁ NUNG NÓNG!" : "NUỐT CHỬNG TẢNG ĐÁ!", .9);
            End(.85);
        }

        void ReelPrey(BossMove m, Arm t, double mx, double my)
        {
            Entity f = t.Bound;
            if (f.IsNone || !A.IsAlive(f) || m.T >= .78)
            {
                End(1);
                return;
            }
            ref Body b = ref BodyOf(f);
            double fx = b.Cx, fy = b.Cy;
            t.TipX = fx;
            t.TipY = fy;
            A.Apply(f, Status.Entangled, .22);
            if (E.Vines.MassOfFighter(f) > N.GulpMaxMass)
            {
                Fx.Spark(fx, fy, 1, 0xff9d57, -20, .35, .35);
                Say("GIÁP QUÁ NẶNG — KHÔNG KÉO NỔI!");
                return;
            }
            double dx = mx - fx;
            double dy = my - fy;
            double d = DMath.Or(DMath.Hypot(dx, dy), 1);
            double k = DMath.Min(1, Dt * 11);
            b.Vx += (dx / d * 240 - b.Vx) * k;
            b.Vy += (dy / d * 240 - b.Vy) * k - W.Rules.Gravity * A.StatusFactor(f, ActorWorld.Factor.Gravity) * Dt;
            if (d >= 18) return;
            Gulp(f, mx, my);
            End(.9);
        }

        // ================================================================ nhảy nện bụng
        void CrouchForSlam()
        {
            FaceTarget();
            M.Hops = Stage == 3 ? 1 : 0;
        }

        void BellySlam()
        {
            BossMove m = Now;
            if (!M.Ready) CrouchForSlam();
            ref Body p = ref Body;
            if (m.Sub == 0)
            {
                m.Drive = 0;
                if (m.T < .36) return;
                bool heavy = S.Stone >= N.StonePopAt;
                p.Vy = heavy ? -245 : -335;
                M.Dir = Toward(Cx, TargetX);
                M.Speed = M.Dir * Clamp(Math.Abs(TargetX - Cx) * 1.35, 95, heavy ? 145 : 225);
                Fx.Spark(Cx, p.Y + p.H, 10, 0x9df57a, -25);
                Next("NỆN BỤNG KHỔNG LỒ!");
                return;
            }
            if (m.Sub == 2)
            {
                m.Drive = 0;
                if (m.T >= .30) End(1.1);
                return;
            }
            m.Drive = M.Speed;
            if (m.T >= .20 && p.Vy > 0) p.Vy = DMath.Min(440, p.Vy + 1400 * Dt);
            if (!(p.Ground && m.T >= .18) && m.T < 1.15) return;
            m.Drive = 0;
            double x = Cx;
            double y = p.Y + p.H;
            double more = S.Stone >= 40 ? 1.35 : 1;                     // bụng càng nặng đá nện càng rộng
            W.Carve(DMath.Round(x), DMath.Round(y), DMath.Round(14 * more), 2.7, .7, 150);
            Do.Force(x, y, 44, 460, 170, Effects.Flow.Outward);
            Do.Hit(x, y, DMath.Round(N.SlamR * more), DMath.Round(N.SlamDmg * more), 220, 225, new Cause(Me, Element.Earth), .4);
            Do.Flash(x, y, Element.Earth);
            StructureChanged(true);
            Fx.Shake(10);
            Fx.HitStop(3);
            Fx.Ring(x, y, DMath.Round(N.SlamR * more), 0xffd27a);
            Fx.Spark(x, y - 2, 20, 0xf0d3a8, -70);
            if (S.Stone >= N.StonePopAt && S.ImmuneTime <= 0)
            {
                TooHeavy(12, Element.Earth, -90);
                return;
            }                                                           // nặng quá: cú đáp làm chính nó lật
            if (M.Hops > 0)
            {
                M.Hops--;
                m.Sub = 0;
                m.T = .12;
                Say("NỆN BỤNG NHỊP 2!", .6);
                return;
            }
            Next();
        }

        // ================================================================ bão khí áp
        void GulletSurge()
        {
            BossMove m = Now;
            m.Drive = 0;
            if (m.Sub == 0)
            {
                if (Inhale(Face, 128, true) || m.T < 1.05) return;
                S.Inhaling = false;
                Next("NỔ KHÍ ÁP TỨ PHÍA!");
                return;
            }
            if (!M.Fired)
            {
                M.Fired = true;
                Burst(S.Most);
            }
            if (m.T >= .38) End(1.25);
        }

        /// <summary>Nổ ra bốn phía, mang theo thứ chiếm nhiều nhất trong bụng.</summary>
        void Burst(Belly load)
        {
            bool fire = load == Belly.Fire, water = load == Belly.Water;
            Do.Force(Cx, Cy, 62, 580, 180, Effects.Flow.Outward);
            Do.Hit(Cx, Cy, 44, 10, 290, 185, new Cause(Me, fire ? Element.Fire : water ? Element.Water : Element.Wind), .38);
            int n = load == Belly.Air ? 0 : 28;
            for (int k = 0; k < n && GrainsFree > 25; k++)
            {
                double a = k / (double)n * Math.PI * 2 + (Random.Next() - .5) * .2;
                double sp = 180 + Random.Next() * 145;
                W.Spawn(Cx, Cy - 2, fire ? Mat.Lava : water ? Mat.Water : Mat.Gravel, DMath.Cos(a) * sp, DMath.Sin(a) * sp - 45, Me, true,
                    fire ? LavaBurst : water ? WaterBurst : GravelBurst,
                    fire ? Element.Fire : water ? Element.Water : Element.Earth, fire ? 255 : 0);
            }
            S.Water *= .45;
            S.Fire *= .45;
            S.Stone *= .45;
            Fx.Ring(Cx, Cy, 54, fire ? 0xff7a2f : water ? 0x3f9bff : 0xe4fff8);
            Fx.Shake(10);
            Fx.HitStop(3);
        }
    }
}
