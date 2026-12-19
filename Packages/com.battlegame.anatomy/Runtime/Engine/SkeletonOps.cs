using System;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>Khung xương: động học từ mình ra tay chân, sức của từng khớp theo mô còn lại, và mô-men do bị đánh.</summary>
    sealed class SkeletonOps
    {
        readonly BodyWorld _w;
        readonly int[] _seams = new int[BodyDef.PartCount];
        public SkeletonOps(BodyWorld w) { _w = w; }

        // ------------------------------------------------------------------------------------------------ động học
        /// <summary>Đặt mọi đoạn thân vào thế giới theo góc khớp hiện tại.</summary>
        public static void SolveForward(LivingBody b) => Place(b, false);

        /// <summary>Tư thế chuẩn: mọi góc bằng 0.</summary>
        internal static void SolveRestPose(LivingBody b) => Place(b, true);

        static void Place(LivingBody b, bool rest)
        {
            Skeleton sk = b.Skeleton;
            int face = b.Face;
            BodyPart torso = b.Parts.Torso;
            double lean = rest ? 0 : sk.RootAngle;
            torso.Wx = b.X;
            torso.Wy = b.Y + BodyDef.RootRestY + (rest ? 0 : sk.RootYOffset);
            torso.Face = face;
            torso.Ang = -face * lean;
            torso.FacingWorldAngle = lean;
            foreach (Joint j in sk.Joints.Order)
            {
                BodyPart parent = b.Parts[j.Def.Parent];
                BodyPart child = b.Parts[j.Def.Child];
                double cs = Cos(parent.Ang);
                double sn = Sin(parent.Ang);
                double lx = j.Def.AnchorX * face;
                double ly = j.Def.AnchorY;
                j.Wx = parent.Wx + lx * cs - ly * sn;
                j.Wy = parent.Wy + lx * sn + ly * cs;
                j.FacingWorldAngle = parent.FacingWorldAngle + (rest ? 0 : j.Angle);
                j.WorldAngle = -face * j.FacingWorldAngle;
                child.Wx = j.Wx;
                child.Wy = j.Wy;
                child.Ang = j.WorldAngle;
                child.Face = face;
                child.FacingWorldAngle = j.FacingWorldAngle;
            }
        }

        /// <summary>
        /// Hai đoạn nối nhau (đùi + cẳng, cánh tay + cẳng tay) phải gập bao nhiêu để đầu chạm đích. Toạ độ theo hướng mặt: +X là trước
        /// mặt, +Y là xuống. <paramref name="bend"/> −1 = gập ra sau (gối), +1 = gập ra trước (khuỷu).
        /// </summary>
        public static Bend SolveTwoBones(double l1, double l2, double x, double y, int bend)
        {
            double raw = Hypot(x, y);
            double d = Clamp(raw, Abs(l1 - l2) + 0.08, l1 + l2 - 0.06);
            double second = bend * Acos(Clamp((d * d - l1 * l1 - l2 * l2) / (2 * l1 * l2), -1, 1));
            double off = Acos(Clamp((l1 * l1 + d * d - l2 * l2) / (2 * l1 * d), -1, 1));
            return new Bend { A1 = Atan2(x, y) - bend * off, A2 = second };
        }

        /// <summary>Đưa góc về đúng vòng rồi mới chặn trong tầm của khớp, để người nằm ngang không bị kẹt góc.</summary>
        public static double WrapToRange(double a, double lo, double hi)
        {
            double mid = 0.5 * (lo + hi);
            while (a - mid > Pi) a -= Pi * 2;
            while (a - mid < -Pi) a += Pi * 2;
            return Clamp(a, lo, hi);
        }

        // ------------------------------------------------------------------------------------------------ sức của khớp
        static double Frac(int now, int born) => born > 0 ? Clamp((double)now / born, 0, 1) : 1;

        /// <summary>Tính lại sức của mọi khớp từ số vi điểm ảnh còn sống: mối nối, xương, gân, cơ, mỏi, máu và hơi thở.</summary>
        public void SyncJoints(LivingBody b)
        {
            double vital = Clamp(b.Blood / 100, 0.18, 1) * _w.Def.Stamina(b.Oxygen, 0);
            CountSeams(b);
            foreach (Joint j in b.Skeleton.Joints.Order)
            {
                BodyPart child = b.Parts[j.Def.Child];
                BodyPart parent = b.Parts[j.Def.Parent];
                j.LiveSeams = _seams[(int)j.Def.Child];
                double seam = Clamp((double)j.LiveSeams / Math.Max(1, b.Plan.JointSeams[(int)j.Def.Id]), 0, 1);
                if (child.LiveCount == 0 || seam == 0)
                {
                    j.Integrity = j.MotorStrength = 0;
                    j.Health = JointHealth.Severed;
                    j.Inertia = j.Def.BaseInertia;
                    continue;
                }
                double stone = child.LiveStone >= 10 ? Clamp(child.StoneReach, 0, 0.85) : 0;    // đá bọc ngoài thay được một phần xương
                double frame = Max(Frac(child.LiveBone, child.Plan.Bone), stone);
                double tired = 1 - 0.55 * Clamp(child.AvgFatigue / 200, 0, 1);
                double floor = stone > 0.35 ? 0.52 * stone : 0;
                j.Integrity = Clamp(Min(seam, 0.25 + 0.75 * frame), 0, 1);
                j.MotorStrength = j.Def.Passive ? seam
                    : Clamp(Max(Drive(j, child, parent), floor) * tired * vital * (0.25 + 0.75 * seam), 0, 1);
                double ratio = Clamp(child.LiveWeight / (child.Dens * child.Dens) / Max(0.5, child.Def.RefMass), 0.30, 3.6);
                j.Inertia = j.Def.BaseInertia * (0.40 + 0.60 * ratio) + j.CarryInertia;
                j.Health = Grade(j);
            }
        }

        void CountSeams(LivingBody b)
        {
            Array.Clear(_seams, 0, _seams.Length);
            Seam[] seams = b.Plan.Seams;
            BodyPart[] order = b.Parts.Order;
            for (int k = 0; k < seams.Length; k++)
                if (b.SeamAlive[k] != 0 && order[seams[k].PartA].Layer[seams[k].CellA] != 0
                    && order[seams[k].PartB].Layer[seams[k].CellB] != 0)
                    _seams[seams[k].PartB]++;
        }

        /// <summary>Gân và cơ còn kéo được khớp bao nhiêu. Khớp xa (gối, khuỷu) chủ yếu do cơ của đoạn cha kéo.</summary>
        static double Drive(Joint j, BodyPart child, BodyPart parent)
        {
            bool limbParent = parent.Id != PartId.Torso;
            double up = limbParent
                ? 0.55 * Frac(parent.LiveTendon, parent.Plan.Tendon) + 0.45 * Frac(parent.LiveFlesh, parent.Plan.Flesh)
                : 1;
            double own = 0.62 * Frac(child.LiveTendon, child.Plan.Tendon) + 0.38 * Frac(child.LiveFlesh, child.Plan.Flesh);
            if (j.Def.DriveParent is double share && limbParent) return share * up + (1 - share) * own;
            return own * (0.45 + 0.55 * up);
        }

        static JointHealth Grade(Joint j)
        {
            if (j.MotorStrength < 0.22 || j.Integrity < 0.18) return JointHealth.Limp;
            if (j.MotorStrength < 0.55 || j.Integrity < 0.45) return JointHealth.Weak;
            return j.MotorStrength < 0.84 || j.Integrity < 0.80 ? JointHealth.Strained : JointHealth.Ok;
        }

        static double Reach(BodyPart p) => Max(p.RigidReach, p.LiveStone >= 10 ? p.StoneReach : 0);

        /// <summary>Chân này đỡ được người bao nhiêu phần, 0 = không đứng được.</summary>
        public double LegSupport(LivingBody b, Side side)
        {
            JointSet js = b.Skeleton.Joints;
            Joint hip = js.Hip[side];
            Joint knee = js.Knee[side];
            Joint ankle = js.Ankle[side];
            if (hip.Health == JointHealth.Severed || knee.Health == JointHealth.Severed) return 0;
            if (Reach(b.Parts.Thigh[side]) < 0.55 || Reach(b.Parts.Shin[side]) < 0.55) return 0;    // cụt giữa đùi hay giữa cẳng
            bool footless = ankle.Health == JointHealth.Severed;
            double relative = footless ? 1.0 : Clamp(ankle.MotorStrength / Max(0.05, knee.MotorStrength), 0, 1);
            double motor = Min(hip.MotorStrength, knee.MotorStrength) * (0.6 + 0.4 * relative);
            return Clamp(Min(motor * 1.15, Min(hip.Integrity, knee.Integrity) * 1.1) * (footless ? 0.62 : 1.0), 0, 1);
        }

        /// <summary>Tay này còn dùng được bao nhiêu phần.</summary>
        public double ArmSupport(LivingBody b, Side side)
        {
            Joint shoulder = b.Skeleton.Joints.Shoulder[side];
            Joint elbow = b.Skeleton.Joints.Elbow[side];
            if (shoulder.Health == JointHealth.Severed || Reach(b.Parts.UpperArm[side]) < 0.45) return 0;
            bool stump = elbow.Health == JointHealth.Severed || Reach(b.Parts.Forearm[side]) < 0.45;
            return Clamp(shoulder.MotorStrength * (0.45 + 0.55 * elbow.MotorStrength) * (stump ? 0.42 : 1.0), 0, 1);
        }

        // ------------------------------------------------------------------------------------------------ bị đánh
        /// <summary>Lực (fx, fy) tác động lên đoạn <paramref name="part"/> tại (x, y): giật khớp đó rồi lan dần về mình.</summary>
        public void ApplyImpact(LivingBody b, PartId part, double x, double y, double fx, double fy)
        {
            if (!b.Alive) return;
            Skeleton sk = b.Skeleton;
            double gain = 1.0;
            for (Joint j = sk.Joints.Of(part); j != null && j.Health != JointHealth.Severed; j = sk.Joints.Of(j.Def.Parent))
            {
                double torque = -b.Face * ((x - j.Wx) * fy - (y - j.Wy) * fx) * gain;
                j.AngVel = Clamp(j.AngVel + Clamp(torque * 0.032 / Max(0.14, j.Inertia), -20, 20), -26, 26);
                j.ExtTorque = Clamp(j.ExtTorque + Clamp(torque * 0.24, -320, 320), -360, 360);
                gain *= 0.58;
            }
            BodyPart torso = b.Parts.Torso;
            double root = -b.Face * ((x - torso.Wx) * fy - (y - torso.Wy) * fx);
            sk.RootAngVel = Clamp(sk.RootAngVel + Clamp(root * 0.012, -8, 8), -14, 14);
            sk.RootExtTorque = Clamp(sk.RootExtTorque + Clamp(root * 0.08, -120, 120), -160, 160);
        }
    }

    /// <summary>Góc của hai khớp trong một chuỗi hai đoạn.</summary>
    struct Bend { public double A1, A2; }
}
