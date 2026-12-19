using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Phản xạ giữ thăng bằng. Não cảm nhận trễ vài khung (choáng, thiếu hơi thì trễ hơn và nhiễu), rồi ra lệnh: dang chân trên nền
    /// trơn, né chân đau, nghiêng hông, vung tay, che đầu, chống tay khi ngã.
    /// </summary>
    sealed class ReflexOps
    {
        readonly BodyWorld _w;
        public ReflexOps(BodyWorld w) { _w = w; }

        double _dt, _slipRisk;
        int _face;
        LivingBody _b;
        Locomotion _loc;
        Reflex _reflex;
        Skeleton _sk;
        StepFacts _facts;

        /// <summary>Vừa bị đẩy. Đang chạy mà bị xô thì bước lệch vài nhịp chứ không khựng lại.</summary>
        public void OnImpulse(LivingBody b, double dvx)
        {
            Reflex reflex = b.Reflex;
            if (!b.Alive) return;
            double mag = Abs(dvx);

            // người gọi đã cộng dvx vào vận tốc, nên phải trừ lại mới biết trước đó có đang chạy không
            double vBefore = b.Vx - dvx;
            if (Abs(vBefore) > 18 && mag >= 10)
            {
                reflex.GaitPerturb = Clamp(reflex.GaitPerturb + mag / 42, 0, 1.25);
                reflex.GaitPerturbDir = Sign(Or(dvx, 1));
            }
        }

        /// <summary>Trúng đầu: choáng, và giơ cánh tay còn lành gần phía đòn lên che.</summary>
        public void OnHeadImpact(LivingBody b, double force, double dirX)
        {
            Reflex reflex = b.Reflex;
            if (!b.Alive) return;
            double intensity = Clamp(force / 240, 0.22, 1.0);
            reflex.Concussion = Clamp(reflex.Concussion + intensity * 0.78, 0, 1.0);
            reflex.HeadImpactDir = Sign(Or(dirX, -b.Face));
            reflex.HeadGuardTimer = Max(reflex.HeadGuardTimer, Clamp(0.45 + intensity * 0.85, 0.45, 1.25));
            double frontArm = _w.Skeleton.ArmSupport(b, Side.Front);
            double backArm = _w.Skeleton.ArmSupport(b, Side.Back);
            bool blowFromFront = reflex.HeadImpactDir * b.Face <= 0;
            if (blowFromFront) reflex.HeadGuardSide = frontArm >= 0.25 ? Side.Front : backArm >= 0.25 ? Side.Back : Side.Front;
            else reflex.HeadGuardSide = backArm >= 0.25 ? Side.Back : frontArm >= 0.25 ? Side.Front : Side.Back;
            NoteHead(b);
        }

        public void Step(LivingBody b, double dt, StepFacts facts)
        {
            _b = b;
            _dt = dt;
            _facts = facts;
            _reflex = _b.Reflex;
            _loc = _b.Locomotion;
            _sk = _b.Skeleton;
            if (!_b.Alive) return;
            _face = _b.Face;
            Recover();
            Sense();
            ChooseStance();
            FavorLeg();
            Counter();
            BreakFall();
        }

        /// <summary>Choáng, che đầu, bước lệch đều tự hết dần.</summary>
        void Recover()
        {
            if (_reflex.Concussion > 0) _reflex.Concussion = Max(0, _reflex.Concussion - 0.38 * _dt);
            if (_reflex.HeadGuardTimer > 0) _reflex.HeadGuardTimer = Max(0, _reflex.HeadGuardTimer - _dt);
            if (_reflex.GaitPerturb > 0) _reflex.GaitPerturb = Max(0, _reflex.GaitPerturb - 1.15 * _dt);
        }

        /// <summary>Não nhận hình ảnh của vài khung TRƯỚC: choáng, thiếu hơi, tổn thương não thì trễ hơn và rung lắc.</summary>
        void Sense()
        {
            double oxyLag = (1 - Clamp(_b.Oxygen / 100, 0, 1)) * 75;
            double brainLag = (1 - Clamp(_b.BrainFrac, 0, 1)) * 130;
            double concLag = _reflex.Concussion * 155;
            double baseDelay = 38 + Clamp((_loc.MassRatio - 0.85) * 14, 0, 22);
            double delayMs = Clamp(baseDelay + concLag + oxyLag + brainLag, 34, 260);
            _reflex.Ring[_reflex.RingIdx] = new SensorSample { ComErr = _loc.ComErr, Disturb = _facts.Disturb, RootAngle = _sk.RootAngle };
            int delayFrames = Clamp(Round(delayMs / 1000 / (1.0 / 60)), 1, Reflex.RingLength - 1);
            int readIdx = (_reflex.RingIdx - delayFrames + Reflex.RingLength) % Reflex.RingLength;
            _reflex.RingIdx = (_reflex.RingIdx + 1) % Reflex.RingLength;
            SensorSample delayed = _reflex.Ring[readIdx];
            double noiseAmp = _reflex.Concussion * 1.9 + (_b.Oxygen < 35 ? (35 - _b.Oxygen) * 0.03 : 0);
            _reflex.VestibularNoise = noiseAmp > 0.02
                ? noiseAmp * (0.70 * Sin(_w.Frame * 0.23 + _b.Id * 1.7) + 0.30 * Cos(_w.Frame * 0.41 + _b.Id * 2.3))
                : 0;
            _reflex.SensedComErr = delayed.ComErr + _reflex.VestibularNoise * 0.55;
            _reflex.SensedDisturb = delayed.Disturb + _reflex.VestibularNoise * 4.5;
            _reflex.SensedTilt = delayed.RootAngle + _reflex.VestibularNoise * 0.04;
            _reflex.PerceivedCaptureX = _loc.ComX + _reflex.SensedDisturb / Max(2.0, _facts.Omega);
        }

        /// <summary>Nền trơn: dang chân, hạ người, bước ngắn lại.</summary>
        void ChooseStance()
        {
            double effMu = Min(_loc.ActiveMu, _facts.Ground.Mu);
            _slipRisk = _b.Ground && !_facts.Crawling ? Clamp((0.58 - effMu) / 0.48, 0, 1) : 0;
            double targetWide = Lerp(0.95, 1.85, _slipRisk);
            double mildPushWide = _loc.Footing == Footing.Balanced && Abs(_reflex.SensedDisturb) > 8 && _facts.MoveDir == 0
                ? Clamp(Abs(_reflex.SensedDisturb) * 0.022, 0, 0.55)
                : 0;
            _reflex.StanceHalfWidth = Lerp(_reflex.StanceHalfWidth, Clamp(targetWide + mildPushWide, 0.95, 2.05), Min(1, _dt * 8));
            _reflex.StrideScale = Lerp(1.0, 0.66, _slipRisk);
        }

        /// <summary>Một chân đau rõ hơn chân kia: dồn trọng lượng sang chân lành.</summary>
        void FavorLeg()
        {
            _reflex.AntalgicSide = null;
            _reflex.AntalgicBias = 0;
            _reflex.ComShiftX = 0;
            if (!_facts.Crawling && _b.Posture == Posture.Stand)
            {
                double diff = Abs(_facts.FrontLeg - _facts.BackLeg);
                double minL = Min(_facts.FrontLeg, _facts.BackLeg);
                if (diff >= 0.12 && minL < 0.88)
                {
                    _reflex.AntalgicSide = _facts.FrontLeg < _facts.BackLeg ? Side.Front : Side.Back;
                    _reflex.AntalgicBias = Clamp(diff / 0.48, 0, 1);
                    int healthySign = _reflex.AntalgicSide == Side.Front ? -1 : 1;
                    _reflex.ComShiftX = -_face * healthySign * _reflex.AntalgicBias * 0.65;
                }
            }
        }

        /// <summary>Giữ thăng bằng bằng cổ chân, hông và vung tay.</summary>
        void Counter()
        {
            double hipLean = 0;
            double hipTorque = 0;
            double crouch = _slipRisk * 0.92;
            double windmill = 0;
            double power = _loc.MusclePower;
            double legHealth = Clamp((_facts.FrontLeg + _facts.BackLeg) * 0.5, 0, 1);
            if (_b.Ground && !_facts.Crawling && _loc.Footing == Footing.Balanced && _loc.Jump == JumpPhase.None && !_facts.WantJump)
            {
                if (Abs(_reflex.SensedDisturb) > 6 || Abs(_reflex.SensedComErr) > 0.25 || _reflex.Concussion > 0.15)
                {
                    double leanCmd = -_reflex.SensedDisturb * _face * 0.0095 - _reflex.SensedComErr * _face * 0.11;
                    hipLean = Clamp(leanCmd, -0.34, 0.34);
                    crouch += Clamp(Abs(_reflex.SensedDisturb) * 0.018 + Abs(_reflex.SensedComErr) * 0.28, 0, 0.95);
                    windmill = Clamp(-_reflex.SensedDisturb * _face * 0.032 - _reflex.SensedComErr * _face * 0.35, -1.0, 1.0);
                    hipTorque = Clamp((-_reflex.SensedTilt * 58 - _reflex.SensedComErr * _face * 18) * power * legHealth, -95, 95);
                }
                if (_reflex.GaitPerturb > 0.08)
                {
                    windmill = Clamp(windmill - _reflex.GaitPerturbDir * _face * _reflex.GaitPerturb * 0.85, -1.0, 1.0);
                    crouch += _reflex.GaitPerturb * 0.32;
                }
            }
            else if (_loc.Footing == Footing.Stumble)
            {
                windmill = Clamp(-_reflex.SensedDisturb * _face * 0.045 - _loc.ComErr * _face * 0.45, -1.0, 1.0);
                crouch += 0.55;
                hipTorque = Clamp(-_sk.RootAngle * 42 * power * legHealth, -80, 80);
            }
            if (_reflex.HeadGuardTimer > 0) crouch += 0.45 * Clamp(_reflex.HeadGuardTimer / 0.6, 0, 1);
            if (_reflex.AntalgicSide != null) hipLean += (_reflex.AntalgicSide == Side.Front ? -0.10 : 0.10) * _reflex.AntalgicBias;
            _reflex.HipLean = Lerp(_reflex.HipLean, hipLean, Min(1, _dt * 14));
            _reflex.HipTorque = hipTorque;
            _reflex.CrouchBias = Lerp(_reflex.CrouchBias, Clamp(crouch, 0, 1.8), Min(1, _dt * 10));
            _reflex.ArmWindmill = Lerp(_reflex.ArmWindmill, windmill, Min(1, _dt * 12));
        }

        /// <summary>Ngã tới nơi rồi: đưa tay ra đỡ.</summary>
        void BreakFall()
        {
            bool fallArmOk = Max(_facts.FrontArm, _facts.BackArm) >= 0.35;
            bool impendingFall = _loc.Footing == Footing.Fallen && _loc.FallTimer < 0.38
                || !_b.Ground && _b.Vy > 38 && Abs(_sk.RootAngle) > 0.46;
            _reflex.FallBreak = fallArmOk && impendingFall && !_facts.Crawling;
        }

        void NoteHead(LivingBody b) =>
            _w.Host.Note("CHOÁNG " + Round(b.Reflex.Concussion * 100) + "%", b.Parts.Head.Wx, b.Parts.Head.Wy - 4, 0xff72ce);
    }
}
