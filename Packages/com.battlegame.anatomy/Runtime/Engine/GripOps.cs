using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Mép phẳng ở đầu tường mà người leo có thể trèo qua.</summary>
    struct Ledge
    {
        public double EdgeX, LedgeX, LedgeY, StandX, StandY, HandX, HandY;
        public int Dir;
    }

    /// <summary>Bàn tay và địa hình: đầu chi đang ở đâu, quanh đó có chỗ nào bám được, và bắt đầu hay bỏ một kiểu bám.</summary>
    sealed class GripOps
    {
        static readonly double[] WallSteps = { 4.4, 3.5, 2.7, 1.9, 1.1 }, FloorSteps = { 4.2, 3.3, 2.5, 1.7 };
        static readonly double[] HopHeights = { -4.2, -3.2, -2.2, -1.2, -0.2, 0.8 };

        readonly BodyWorld _w;
        public GripOps(BodyWorld w) { _w = w; }

        bool Solid(double x, double y) => _w.Host.IsSolid(x, y);

        // ------------------------------------------------------------------------------------------------ đầu chi
        /// <summary>Lòng bàn tay hoặc mu bàn chân theo khung xương; cụt thì là đầu mẩu còn lại, mất cả khớp trên thì không có.</summary>
        public Point? TipOf(LivingBody b, ContactKind kind, Side side)
        {
            JointSet js = b.Skeleton.Joints;
            bool hand = kind == ContactKind.Hand;
            Joint end = hand ? js.Wrist[side] : js.Ankle[side];
            Joint stump = hand ? js.Elbow[side] : js.Knee[side];
            if (end.Health != JointHealth.Severed) return Along(end, end.Len * (hand ? 0.85 : 0.7));
            return stump.Health != JointHealth.Severed ? Along(stump, stump.Len) : (Point?)null;
        }

        static Point Along(Joint j, double distance) => new Point(j.Wx - Sin(j.WorldAngle) * distance, j.Wy + Cos(j.WorldAngle) * distance);

        /// <summary>Chi nặng bao nhiêu khi vung ra đánh, so với người thường. Bọc đá thì nặng hơn.</summary>
        public double StrikeMass(LivingBody b, ContactKind kind, Side side)
        {
            double d2 = b.Plan.Dens * b.Plan.Dens;
            PartSet p = b.Parts;
            if (kind == ContactKind.Hand)
                return Clamp((p.Hand[side].LiveWeight + p.Forearm[side].LiveWeight + p.UpperArm[side].LiveWeight * 0.45) / d2 / 5.5, 0.35,
                    3.2);
            return Clamp((p.Foot[side].LiveWeight + p.Shin[side].LiveWeight + p.Thigh[side].LiveWeight * 0.5) / d2 / 7.5, 0.45, 3.5);
        }

        public static double ArmLength(LivingBody b, Side side) => b.Skeleton.Joints.Shoulder[side].Len + b.Skeleton.Joints.Elbow[side].Len;

        // ------------------------------------------------------------------------------------------------ tìm chỗ bám
        /// <summary>Ô rắn gần (x, y) nhất mà có mặt thoáng, kèm pháp tuyến hướng ra ngoài.</summary>
        public Surface? SurfaceNear(double x, double y, int radius)
        {
            int cx = Floor(x), cy = Floor(y);
            Surface? best = null;
            double nearest = 1e9;
            for (int sy = cy - radius; sy <= cy + radius; sy++)
                for (int sx = cx - radius; sx <= cx + radius; sx++)
                {
                    if (sx < 4 || sx >= _w.Width - 4 || sy < 2 || sy >= _w.Height - 2 || !Solid(sx, sy)) continue;
                    double d2 = (sx + 0.5 - x) * (sx + 0.5 - x) + (sy + 0.5 - y) * (sy + 0.5 - y);
                    if (d2 >= nearest || !FaceOf(sx, sy, out double nx, out double ny)) continue;
                    nearest = d2;
                    best = new Surface
                    {
                        Sx = sx,
                        Sy = sy,
                        Nx = nx,
                        Ny = ny,
                        X = sx + 0.5 + nx * 0.45,
                        Y = sy + 0.5 + ny * 0.45,
                        Mu = _w.Host.Cell(sx, sy).Mu
                    };
                }
            return best;
        }

        bool FaceOf(int sx, int sy, out double nx, out double ny)
        {
            int x = 0, y = 0, open = 0;
            for (int oy = -1; oy <= 1; oy++)
                for (int ox = -1; ox <= 1; ox++)
                {
                    if (ox == 0 && oy == 0 || Solid(sx + ox, sy + oy)) continue;
                    x += ox;
                    y += oy;
                    open++;
                }
            double length = Or(Hypot(x, y), 1);
            nx = x / length;
            ny = y / length;
            return open > 0;
        }

        /// <summary>Đầu tường ngay trên có mép phẳng, đủ chỗ đứng và đủ trống để trèo qua không.</summary>
        public Ledge? LedgeAbove(LivingBody b, double? wall, int dir)
        {
            if (wall == null || dir == 0) return null;
            double wallX = wall.Value;
            int near = Clamp(Floor(wallX + dir * 2.2), 5, _w.Width - 6);
            int far = Clamp(Floor(wallX + dir * 4.2), 5, _w.Width - 6);
            int y = Clamp(Floor(b.Y - 4), 18, _w.Height - 10);
            int last = Clamp(Floor(b.Y + 11.5), 18, _w.Height - 6);
            while (y <= last && !(Solid(near, y) && !Solid(near, y - 1))) y++;
            if (y > last || !Solid(far, y) && !Solid(far, y + 1)) return null;
            for (int k = 1; k <= 15; k++)
                if (Solid(near, y - k) || k <= 13 && Solid(far, y - k)) return null;
            if (b.Y + 6.5 > y + 6.5 || b.Y + 18 <= y + 2.2) return null;    // vai chưa tới mép, hoặc chân đã ở trên mép
            return new Ledge
            {
                LedgeX = near + 0.5,
                LedgeY = y,
                EdgeX = wallX,
                StandX = Clamp(wallX + dir * 4.6, 10, _w.Width - 11),
                StandY = y - 17.6,
                HandX = Clamp(wallX + dir * 1.4, 6, _w.Width - 7),
                HandY = y - 0.35,
                Dir = dir
            };
        }

        /// <summary>Chỗ bám kế tiếp cho tay rảnh, theo hướng đang leo.</summary>
        public Surface? NextHold(LivingBody b, Side free, Grip grip)
        {
            Limbs limbs = b.Limbs;
            Joint shoulder = b.Skeleton.Joints.Shoulder[free];
            if (shoulder.Health == JointHealth.Severed || grip == null) return null;
            double reach = ArmLength(b, free) + 0.85;
            if (limbs.Climb != ClimbSurface.Wall)
            {
                int dirX = Abs(limbs.ClimbIntentX) > 0.15 ? Sign(limbs.ClimbIntentX) : b.Face;
                foreach (double step in FloorSteps)
                    if (SurfaceNear(shoulder.Wx + dirX * step, grip.Y, 2) is Surface s && (s.X - grip.X) * dirX >= 1.1
                        && Near(s, shoulder, reach + 0.8))
                        return s;
                return null;
            }
            int dirY = limbs.ClimbIntentY > 0.25 ? 1 : -1;
            int inward = grip.Nx < 0 ? 1 : -1;
            double wallX = limbs.ClimbWallX ?? grip.X;
            foreach (double step in WallSteps)
                if (SurfaceNear(wallX + inward * 0.4, shoulder.Wy + dirY * step, 2) is Surface s && (s.Y - grip.Y) * dirY >= 1.1
                    && Near(s, shoulder, reach + 0.8))
                    return s;
            if (dirY > 0) return null;
            Surface? top = SurfaceNear(wallX + inward * 2.4, shoulder.Wy - 2.0, 3);
            return top != null && top.Value.Y < grip.Y - 0.8 && Near(top.Value, shoulder, reach + 1.0) ? top : null;
        }

        static bool Near(in Surface s, Joint shoulder, double reach) => Hypot(s.X - shoulder.Wx, s.Y - shoulder.Wy) <= reach;

        /// <summary>
        /// Dò lần lượt các độ cao (tính từ vai) trên mặt tường, lấy chỗ đầu tiên cách vai không quá <paramref name="reach"/>.
        /// </summary>
        public Surface? FirstHold(LivingBody b, Side side, double? wallX, int dir, double[] heights, double reach)
        {
            Joint shoulder = b.Skeleton.Joints.Shoulder[side];
            if (wallX == null || shoulder.Health == JointHealth.Severed) return null;
            foreach (double dy in heights)
                if (SurfaceNear(wallX.Value + dir * 0.4, shoulder.Wy + dy, 2) is Surface s && Near(s, shoulder, reach)) return s;
            return null;
        }

        /// <summary>Chỗ bám trên tường trong tầm tay, ưu tiên cao hơn <paramref name="above"/>.</summary>
        public Surface? HoldAbove(LivingBody b, Side side, double? wallX, int wallDir, double above)
        {
            Joint shoulder = b.Skeleton.Joints.Shoulder[side];
            if (wallX == null || shoulder.Health == JointHealth.Severed) return null;
            double reach = ArmLength(b, side) + 2.4;
            double x = wallX.Value + (wallDir != 0 ? wallDir : b.Face) * 0.4;
            foreach (double dy in HopHeights)
                if (SurfaceNear(x, shoulder.Wy + dy, 2) is Surface s && s.Y <= above - 0.5 && Near(s, shoulder, reach)) return s;
            foreach (double dy in HopHeights)
                if (SurfaceNear(x, shoulder.Wy + dy, 2) is Surface s && Near(s, shoulder, reach)) return s;
            return null;
        }

        // ------------------------------------------------------------------------------------------------ bám và nhả
        public static Grip NewGrip(in Surface s, double cursorX, double cursorY, LivingBody b, bool auto = false) => new Grip
        {
            X = s.X,
            Y = s.Y,
            Sx = s.Sx,
            Sy = s.Sy,
            Nx = s.Nx,
            Ny = s.Ny,
            Mu = s.Mu,
            LastCurX = cursorX,
            LastCurY = cursorY,
            DesBodyX = b.X,
            DesBodyY = b.Y,
            StartBodyX = b.X,
            StartBodyY = b.Y,
            AutoLatched = auto,
            AutoHoldTimer = auto ? 2.4 : 0
        };

        static void LetGo(LimbTrack arm)
        {
            arm.Grip = null;
            arm.Reach = null;
            arm.DynoLockout = false;
        }

        /// <summary>Nhả mọi thứ: thôi leo, thôi bò, huỷ cú búng và cú nhảy tay.</summary>
        public static void ReleaseAll(Limbs limbs)
        {
            foreach (Side side in Sides.All)
            {
                LetGo(limbs.Arms[side]);
                limbs.Arms[side].Touch = null;
            }
            limbs.Climbing = limbs.ProneGripping = limbs.ClimbSlipping = limbs.UpLocked = false;
            limbs.SwitchGrace = limbs.DynoTimer = 0;
            limbs.Launch = null;
            limbs.Mantle = null;
            limbs.Hop = null;
        }

        /// <summary>Hai tay rời chỗ đang bám để chuyển sang một động tác khác.</summary>
        static void LeaveHolds(Limbs limbs)
        {
            LetGo(limbs.Arms.Front);
            LetGo(limbs.Arms.Back);
            limbs.SwitchGrace = 0;
        }

        void Dust(int count, double x, double y, double nx, double side, double sideVar, double up, double upVar, double life, int color)
        {
            IBodyHost host = _w.Host;
            for (int k = 0; k < count; k++)
                host.Spark(x, y, nx * (side + host.FxRandom() * sideVar), up + host.FxRandom() * upVar, life, color);
        }

        /// <summary>Bắt đầu trèo qua mép.</summary>
        public void StartMantle(LivingBody b, in Ledge ledge)
        {
            Limbs limbs = b.Limbs;
            LeaveHolds(limbs);
            limbs.DynoTimer = 0;
            limbs.Launch = null;
            limbs.Hop = null;
            limbs.UpLocked = false;
            limbs.Climbing = true;
            limbs.ClimbSlipping = false;
            limbs.Mantle = new Mantle
            {
                EdgeX = ledge.EdgeX,
                LedgeX = ledge.LedgeX,
                LedgeY = ledge.LedgeY,
                StandX = ledge.StandX,
                StandY = ledge.StandY,
                HandX = ledge.HandX,
                HandY = ledge.HandY,
                Dir = ledge.Dir
            };
            b.Face = ledge.Dir;
            IBodyHost host = _w.Host;
            for (int k = 0; k < 5; k++)
                host.Spark(ledge.HandX, ledge.HandY, -ledge.Dir * (10 + host.FxRandom() * 18), -16 - host.FxRandom() * 16, 0.28, 0x4fd18b);
        }

        /// <summary>Nhảy tay: buông, tụt một đoạn ngắn rồi bật lên bằng chính tay đó.</summary>
        public void StartHop(LivingBody b, Side side, double? wallX, int wallDir, double wallNx, double mu, HopWay way)
        {
            Limbs limbs = b.Limbs;
            Grip old = limbs.Arms[side].Grip;
            double oldY = old != null ? old.Y : Or(limbs.SlowGripY, b.Y + 6);
            Surface? hold = HoldAbove(b, side, wallX, wallDir, oldY);
            LeaveHolds(limbs);
            limbs.Arms[side].DynoLockout = true;
            limbs.DynoTimer = 0;
            limbs.Launch = null;
            limbs.Climbing = limbs.ClimbSlipping = false;
            if (way == HopWay.Up) limbs.UpLocked = true;
            int dir = wallDir != 0 ? wallDir : b.Face;
            limbs.Hop = new HandHop
            {
                Side = side,
                Way = way,
                StartY = b.Y,
                MaxDropY = b.Y,
                OldGripY = oldY,
                WallX = wallX ?? 0,
                WallDir = dir,
                WallNx = Or(wallNx, -dir),
                Mu = Clamp(mu, 0.25, 1.0),
                Hold = hold
            };
            limbs.HopCooldown = 0.16;
            b.Vy = Max(b.Vy, 12);
            if (wallX != null) Dust(4, wallX.Value, oldY, Or(wallNx, -b.Face), 10, 14, 8, 16, 0.22, 0xf4d35e);
        }

        /// <summary>Búng đà: vẩy tay mạnh thì người bật khỏi chỗ bám, tay kia sẽ tự chụp chỗ mới.</summary>
        public void QueueLaunch(LivingBody b, Side pull, Grip g, double flickVy, double flickVx)
        {
            Limbs limbs = b.Limbs;
            double mass = Max(0.50, b.Locomotion.MassRatio);
            double scale = Sqrt(b.Locomotion.MusclePower / mass) * Clamp(g.Mu / 0.80, 0.45, 1.0);
            double flick = Clamp(flickVy, 52, 195);
            limbs.Launch = new Launch
            {
                Vx = Abs(flickVx) > 40 ? Clamp(-flickVx * 0.30, -48, 48) * scale : 0,
                Vy = -Clamp(64 + (flick - 50) * 0.72, 68, 146) * scale,
                HandFn = Clamp(flick * 2.2 * mass, 120, 380)
            };
            LeaveHolds(limbs);
            limbs.Arms[pull].DynoLockout = true;
            limbs.DynoTimer = 0.44;
            limbs.DynoCooldown = 0.24;
            limbs.DynoCatchSide = pull.Other();
            limbs.DynoWallX = g.X;
            limbs.DynoWallDir = limbs.ClimbWallDir != 0 ? limbs.ClimbWallDir : g.Nx < 0 ? 1 : -1;
            limbs.UpLocked = false;
            b.Oxygen = Max(4, b.Oxygen - Clamp(3.4 * mass, 2.2, 7.2));
            IBodyHost host = _w.Host;
            for (int k = 0; k < 7; k++)
                host.Spark(g.X, g.Y, g.Nx * (16 + host.FxRandom() * 24) + (host.FxRandom() - 0.5) * 18, 12 + host.FxRandom() * 28, 0.30,
                    k % 2 == 1 ? 0xffd27a : 0x3fd6c3);
        }
    }
}
