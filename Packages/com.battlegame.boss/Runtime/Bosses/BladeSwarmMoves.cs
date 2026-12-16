using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>Bốn vũ khí và cú lao đi gặm. Đòn vũ khí nào cũng đúc ngay lúc bắt đầu; không đủ vật chất thì thôi.</summary>
    public sealed partial class BladeSwarmScript
    {
        const string NotEnough = "KHÔNG ĐỦ VẬT CHẤT!";
        double TargetX => Piloted ? HandX : FoeX;
        double TargetY => Piloted ? HandY : FoeY;
        bool InHand(SwarmWeapon w) => W.Chunks.Alive(w.Chunk);

        static string Named(string weapon, byte m, string wood, string stone, string dirt) =>
            weapon + (m == Mat.Wood ? wood : m == Mat.Stone ? stone : dirt);

        /// <summary>Con Mắt Chúa bám vào chuôi ở (x, y).</summary>
        void RideHilt(double x, double y, double lowest)
        {
            S.FollowY = true;
            B.GoalX = x;
            S.WantY = Clamp(y, FlyTop, lowest);
        }

        /// <summary>Đòn vũ khí đã xong: thôi lái vũ khí rồi nghỉ.</summary>
        void Sheathe(double cooldown)
        {
            LetGoWeapons(false);
            End(cooldown);
        }

        void Sheathe(string next, string tell)
        {
            LetGoWeapons(false);
            Chain(next, 0, tell);
        }

        // ================================================================ cự kiếm
        bool ForgeSword()
        {
            LetGoWeapons(false);
            SwarmWeapon w = Forge(Clamp(TargetX, 30, GW - 31), Clamp(DMath.Min(TargetY - 62, 92), 46, 108), SwordMold);
            if (w == null)
            {
                End(.6, NotEnough);
                return false;
            }
            M.A = w;
            Say(Named("CỰ KIẾM ", w.Material, "GỖ (SIÊU NHANH!)", "ĐÁ (HẠNG NẶNG!)", "ĐẤT") + "!");
            return true;
        }

        void GreatSword()
        {
            BossMove m = Now;
            if (M.A == null && !ForgeSword()) return;
            SwarmWeapon w = M.A;
            if (!InHand(w))
            {
                if (!w.Thrown)
                {
                    End(.8);
                    return;
                }
                if (!Manual && Random.Next() < (Stage == 3 ? .85 : Stage == 2 ? .62 : .30))
                    Sheathe(Random.Next() < .55 ? "jaggedLance" : "twinCleaver", "NỐI CHUỖI — ĐÚC ĐÒN TIẾP!");
                else Sheathe(Stage == 3 ? .35 : .52);
                return;
            }
            Entity e = w.Chunk;
            double cx = ChunkOf(e).Cx, cy = ChunkOf(e).Cy;
            RideHilt(cx, ChunkOf(e).Top - 9, GH - 30);
            if (m.Sub == 0)
            {
                if (Tugging(e))
                {
                    TugPull(e, 1.15);
                    Say("GIẰNG CO CỰ KIẾM!");
                    return;
                }
                double windup = .42 / w.Speed, aimed = windup * .68;
                M.Charge = Clamp(m.T / windup, 0, 1);
                if (Manual)
                {
                    if (Held && m.T < N.HoldMax)
                    {
                        Steer(e, HandX, Clamp(HandY - 12, 30, GH - 36), 14, 280, 14);
                        return;
                    }
                }
                else                                                    // bám trên đầu đối thủ, rồi chốt cột và giơ cao lấy đà
                {
                    double x = m.T < aimed ? Clamp(FoeX + (HasFoe ? BodyOf(Foe).Vx * .18 : 0), 28, GW - 29)
                        : double.IsNaN(M.LockX) ? cx
                        : M.LockX;
                    if (m.T >= aimed && double.IsNaN(M.LockX)) M.LockX = x;
                    Steer(e, x, Clamp(DMath.Min(FoeY - 68, 86) - (m.T > windup * .6 ? 12 : 0), 34, 108), 15, 300, 15);
                    if (m.T < windup) return;
                }
                w.Thrown = true;
                double vx = 0, vy = 390 * w.Speed;
                if (Manual && Flick(out double fx, out double fy) > 60)
                {
                    vx = Clamp(fx * .9, -320, 320);
                    vy = Clamp(fy * 1.1, -240, 440);
                }
                ThrowChunk(e, vx, vy);
                Fx.Streak(cx, cy - 16, cx + vx * .08, cy + 34, .22);
                Fx.Ring(cx, cy, 16, 0xff5e6c);
                Next("CỰ KIẾM GIÁNG TRẦN!");
                return;
            }
            if (ChunkOf(e).Vy > 120 && Frame % 2 == 0) W.Carve(DMath.Round(cx), DMath.Round(ChunkOf(e).Bottom + 2), 5, 1.5, .35, 105);
            if (m.T >= .95) Sheathe(.48);
        }

        // ================================================================ thương xuyên
        bool ForgeLance()
        {
            LetGoWeapons(false);
            M.Dir = Toward(Cx, TargetX);
            SwarmWeapon w = Forge(Cx + M.Dir * 22, Cy, M.Dir > 0 ? LanceMold : LanceMoldLeft);
            if (w == null)
            {
                End(.6, NotEnough);
                return false;
            }
            M.A = w;
            Say(Named("THƯƠNG XUYÊN ", w.Material, "GỖ!", "ĐÁ!", "ĐẤT!"));
            return true;
        }

        /// <summary>Vừa phóng đã đập vào tường đá chắn trước mặt: gãy mũi, phản chấn.</summary>
        void SnapOnWall() => Recoil("THƯƠNG ĐÂM TƯỜNG ĐÁ — GÃY MŨI!", 8, Element.Earth, 0xff6b6b, -M.Dir * 160, -120);

        void JaggedLance()
        {
            BossMove m = Now;
            if (M.A == null && !ForgeLance()) return;
            SwarmWeapon w = M.A;
            if (!InHand(w))
            {
                if (m.Sub == 1 && m.T < .16 && w.Thrown) SnapOnWall(); else Sheathe(Stage == 3 ? .35 : .52);
                return;
            }
            Entity e = w.Chunk;
            double cx = ChunkOf(e).Cx, cy = ChunkOf(e).Cy;
            RideHilt(M.Dir > 0 ? ChunkOf(e).Left - 9 : ChunkOf(e).Right + 9, cy, GH - 24);
            if (m.Sub == 0)
            {
                if (Tugging(e))
                {
                    TugPull(e, 1.1);
                    Say("GIẰNG CO THƯƠNG XUYÊN!");
                    return;
                }
                Steer(e, Clamp(Cx + M.Dir * 24, 24, GW - 25), Clamp(TargetY, 34, GH - 30), 15, 290, 15);
                if (m.T < .36 / w.Speed || (Manual && Held && m.T < .6)) return;
                w.Thrown = true;
                double dx = (Piloted ? HandX : FoeX + (HasFoe ? BodyOf(Foe).Vx * .14 : 0)) - cx;
                double dy = (Piloted ? HandY : FoeY - 4) - cy;
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                double speed = 400 * w.Speed;
                ThrowChunk(e, dx / d * speed, dy / d * speed - 22);
                Fx.Streak(cx, cy, cx + dx / d * 34, cy + dy / d * 34, .2);
                Fx.Ring(cx, cy, 15, 0xff5e6c);
                Next("PHÓNG THƯƠNG XUYÊN!");
                return;
            }
            if (m.T < .14 && DMath.Hypot(ChunkOf(e).Vx, ChunkOf(e).Vy) < 40)
            {
                SnapOnWall();
                return;
            }
            if (m.T < .72) return;
            if (!Manual && Stage == 3 && Random.Next() < .6) Sheathe("greatSword", "NỐI CHUỖI — CỰ KIẾM!");
            else Sheathe(.45);
        }

        // ================================================================ song đao
        bool ForgeCleavers()
        {
            LetGoWeapons(false);
            double x = Clamp(TargetX, 52, GW - 53);
            double y = Clamp(TargetY, 48, GH - 36);
            SwarmWeapon left = Forge(x - 38, y - 4, CleaverMold);
            SwarmWeapon right = Forge(x + 38, y - 4, CleaverMoldLeft);
            if (left == null && right == null)
            {
                End(.6, NotEnough);
                return false;
            }
            M.A = left;
            M.B = right;
            M.X = x;
            M.Y = y;
            Say("SONG ĐAO KẸP CHÉM!");
            return true;
        }

        void TwinCleaver()
        {
            BossMove m = Now;
            if (M.A == null && M.B == null && !ForgeCleavers()) return;
            bool left = M.A != null && InHand(M.A);
            bool right = M.B != null && InHand(M.B);
            if (!left && !right)
            {
                Sheathe(.5);
                return;
            }
            RideHilt(M.X, M.Y - 28, FlyBottom);
            if (m.Sub == 0)
            {
                if (m.T < .24)
                {
                    double ease = DMath.Min(1, Dt * 8);
                    M.X += (Clamp(TargetX, 52, GW - 53) - M.X) * ease;
                    M.Y += (Clamp(TargetY, 48, GH - 36) - M.Y) * ease;
                }
                if (left) Flank(M.A.Chunk, M.X - 38);
                if (right) Flank(M.B.Chunk, M.X + 38);
                if (m.T < .44 / (M.A ?? M.B).Speed) return;
                if (left)
                {
                    M.A.Thrown = true;
                    ThrowChunk(M.A.Chunk, 355 * M.A.Speed, -28);
                }
                if (right)
                {
                    M.B.Thrown = true;
                    ThrowChunk(M.B.Chunk, -355 * M.B.Speed, -28);
                }
                Fx.Ring(M.X, M.Y, 20, 0xff5e6c);
                Fx.Shake(5);
                Next("CẮT KÉO SONG ĐAO!");
                return;
            }
            if (m.T < .55) return;
            if (!Manual && Stage > 1 && Random.Next() < N.ChainChance) Sheathe("warHammer", "NỐI CHUỖI — ĐẠI BÚA!");
            else Sheathe(Stage == 3 ? .38 : .55);
        }

        void Flank(Entity e, double x)
        {
            if (Tugging(e)) TugPull(e, 1.05); else Steer(e, x, M.Y, 15, 290, 15);
        }

        // ================================================================ đại búa
        bool ForgeHammer()
        {
            LetGoWeapons(false);
            M.Dir = Toward(Cx, TargetX);
            SwarmWeapon w = Forge(Cx - M.Dir * 18, Clamp(Cy - 24, 34, 120), HammerMold, Mat.Stone);
            if (w == null)
            {
                End(.6, NotEnough);
                return false;
            }
            M.A = w;
            Say(Named("ĐẠI BÚA ", w.Material, "GỖ!", "ĐÁ (NGHIỀN NÁT!)", "ĐẤT!"));
            return true;
        }

        void WarHammer()
        {
            BossMove m = Now;
            if (M.A == null && !ForgeHammer()) return;
            SwarmWeapon w = M.A;
            if (!InHand(w))
            {
                Sheathe(.55);
                return;
            }
            Entity e = w.Chunk;
            double cx = ChunkOf(e).Cx, cy = ChunkOf(e).Cy;
            RideHilt(cx - M.Dir * 12, ChunkOf(e).Top - 9, GH - 30);
            if (m.Sub == 0)
            {
                if (Tugging(e))
                {
                    TugPull(e, 1.2);
                    Say("GIẰNG CO ĐẠI BÚA!");
                    return;
                }
                double windup = .48 / w.Speed;
                double swing = Lerp(-Math.PI * .78, -Math.PI * .22, Clamp(m.T / windup, 0, 1));    // vung một vòng cung qua đỉnh đầu
                if (Manual) Steer(e, HandX, HandY, 14, 280, 14);
                else
                    Steer(e, Clamp(FoeX - M.Dir * 32 + DMath.Cos(swing) * 28 * M.Dir, 26, GW - 27),
                        Clamp(DMath.Min(FoeY - 48, 108) + DMath.Sin(swing) * 26, 28, 122), 14, 280, 14);
                if (m.T < windup || (Manual && Held && m.T < N.HoldMax)) return;
                w.Thrown = true;
                double dx = TargetX - cx;
                double dy = (Piloted ? HandY : FoeY + 8) - cy;
                double d = DMath.Or(DMath.Hypot(dx, dy), 1);
                double speed = 370 * w.Speed;
                ThrowChunk(e, dx / d * speed, DMath.Max(120, dy / d * speed));
                Fx.Streak(cx, cy, cx + dx / d * 32, cy + dy / d * 32, .22);
                Fx.Ring(cx, cy, 18, 0xffd27a);
                Next("GIÁNG ĐẠI BÚA!");
                return;
            }
            if (m.T >= .85) Sheathe(.55);
        }

        // ================================================================ lao đi gặm
        void PickFeast()
        {
            Spot at = FindFeast(FoeX, FoeY, out M.Material);
            M.Ready = true;
            M.X = at.X;
            M.Y = at.Y;
        }

        /// <summary>Lướt tới bãi vật chất, quệt ai trên đường, gặm đầy túi rồi nối thẳng sang một vũ khí.</summary>
        void GnawRush()
        {
            BossMove m = Now;
            if (!M.Ready) PickFeast();
            RideHilt(M.X, M.Y - 12, GH - 24);
            foreach (Entity f in Enemies())
            {
                double x = BodyOf(f).Cx;
                if (M.Hit.Contains(f) || DMath.Hypot(x - Cx, BodyOf(f).Cy - Cy) >= 20) continue;
                M.Hit.Add(f);
                Hit(f, N.GnawDmg, Element.Earth, (x < Cx ? -1 : 1) * 145, -85, .2);
            }
            if (!M.Gnawed && (DMath.Hypot(Cx - M.X, Cy - (M.Y - 12)) < 26 || m.T >= .34))
            {
                M.Gnawed = true;
                Gnaw(M.X, M.Y, 19, 72, M.Material);
                Fx.Ring(M.X, M.Y, 18, 0xff9d57);
                Next("ĐẦY KHOANG — ĐÚC VŨ KHÍ!");
                return;
            }
            if (m.Sub == 0 || m.T < .14) return;
            S.FollowY = false;
            Chain(Random.Next() < .55 ? "greatSword" : Random.Next() < .65 ? "jaggedLance" : "twinCleaver", 0, "NỐI CHUỖI — ĐÚC VŨ KHÍ!");
        }
    }
}
