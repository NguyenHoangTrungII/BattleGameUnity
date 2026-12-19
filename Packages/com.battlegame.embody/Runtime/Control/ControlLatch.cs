using System;

namespace Battle.Embody
{
    /// <summary>
    /// Gom phím và chuột của nhiều khung HÌNH thành ý điều khiển của một khung MÔ PHỎNG. Bấm rồi nhả ngay giữa hai khung vẫn tính là
    /// giữ đúng một khung; nhấn đúp một hướng đi rồi giữ là chạy nhanh.
    /// </summary>
    public sealed class ControlLatch
    {
        const BodyKey Ways = BodyKey.Left | BodyKey.Right;
        BodyKey _held, _went, _came, _was, _sprint;
        double _lastLeft = double.NegativeInfinity, _lastRight = double.NegativeInfinity;
        int _wheel;

        /// <summary>Hai lần bấm cách nhau không quá chừng này giây là nhấn đúp. 0 = tắt.</summary>
        public double DoubleTapSeconds = .26;
        public double AimX, AimY;
        public bool AimInside;

        /// <param name="now">Giờ thật, tính bằng giây.</param>
        public void Press(BodyKey key, double now)
        {
            if ((_held & key) != 0) return;
            _held |= key;
            _went |= key;
            if ((key & Ways) == 0) return;
            ref double last = ref key == BodyKey.Left ? ref _lastLeft : ref _lastRight;
            if (DoubleTapSeconds > 0 && now - last <= DoubleTapSeconds) _sprint = key;
            else if (_sprint != key) _sprint = BodyKey.None;
            last = now;
        }

        public void Lift(BodyKey key)
        {
            if ((_held & key) == 0) return;
            _held &= ~key;
            _came |= key;
            if (_sprint == key) _sprint = BodyKey.None;
        }

        /// <summary>Báo tình trạng một nút ở mỗi khung hình. Bấm và nhả ngay trong cùng một khung hình vẫn được nhận.</summary>
        /// <param name="pressed">Vừa bấm xuống trong khung hình này.</param>
        /// <param name="held">Đang giữ.</param>
        public void Feed(BodyKey key, bool pressed, bool held, double now)
        {
            if (pressed) Press(key, now);
            if (!held) Lift(key);
        }

        public void Turn(int notches) => _wheel += notches;

        /// <summary>Nhả hết: cửa sổ mất tiêu điểm, hay vừa đổi người để điều khiển.</summary>
        public void LiftAll()
        {
            foreach (BodyKey k in (BodyKey[])Enum.GetValues(typeof(BodyKey)))
                if (k != BodyKey.None) Lift(k);
        }

        /// <summary>Bắt đầu điều khiển lại từ đây: nút đang giữ sẵn không tính là vừa bấm.</summary>
        public void Resync()
        {
            _was = _held;
            _went = _came = BodyKey.None;
            _wheel = 0;
        }

        /// <summary>Lấy ý điều khiển cho khung mô phỏng sắp chạy.</summary>
        public BodyControls Sample()
        {
            BodyKey on = _held | _went;
            var c = new BodyControls
            {
                AimX = AimX,
                AimY = AimY,
                AimInside = AimInside,
                Held = on,
                Pressed = _went & (~_was | _came),
                Released = _was & (~_held | _came & _went),
                Wheel = _wheel,
                Sprint = (on & (BodyKey.Sprint | _sprint)) != 0
            };
            _was = on;
            _went = _came = BodyKey.None;
            _wheel = 0;
            return c;
        }
    }
}
