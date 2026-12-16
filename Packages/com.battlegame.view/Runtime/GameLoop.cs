using System;
using System.Diagnostics;
using Battle.Modes;
using Battle.Modules;

namespace Battle.View
{
    /// <summary>
    /// Nhịp chơi: đổi thời gian thật thành các khung mô phỏng 60 Hz cố định, áp khựng hình (hit-stop), quay chậm, tốc độ và tạm
    /// dừng. Những thứ này chỉ đổi lúc nào thì chạy khung kế tiếp, không đổi kết quả của khung.
    /// </summary>
    public sealed class GameLoop
    {
        public readonly Engine Engine;
        public readonly BattleView View;
        public readonly Match Match;
        readonly Stopwatch _watch = new Stopwatch();
        double _owed;
        public double Speed { get => View.Speed; set => View.Speed = value; }
        public bool Paused { get => View.Paused; set => View.Paused = value; }
        /// <summary>Gọi ngay trước mỗi khung mô phỏng: nơi client ghi đầu vào.</summary>
        public event Action BeforeTick;

        public GameLoop(Engine engine, BattleView view)
        {
            Engine = engine;
            View = view;
            Match = engine.World.Resource<Match>();
        }

        /// <summary>Cho thời gian thật trôi qua <paramref name="realSeconds"/> giây.</summary>
        public void Advance(double realSeconds)
        {
            double step = Engine.TickSeconds;
            _owed += Math.Min(.1, realSeconds) * (Paused ? 0 : Speed) * (View.Fx.SlowMotion > 0 ? .5 : 1);
            int most = Math.Max(5, (int)Math.Ceiling(Speed) + 2);
            for (int n = 0; _owed >= step && n < most; n++)
            {
                if (View.Fx.HitStop > 0 && Speed <= 1) View.Fx.Freeze(step); else Step();
                _owed -= step;
            }
            if (_owed > step) _owed = 0;                                // máy chậm thì chơi chậm lại, không dồn khung
        }

        /// <summary>Chạy đúng một khung mô phỏng.</summary>
        public void Step()
        {
            BeforeTick?.Invoke();
            _watch.Restart();
            Engine.Tick();
            _watch.Stop();
            View.SimulationMs = View.SimulationMs * .95 + _watch.Elapsed.TotalMilliseconds * .05;
            View.AfterTick();
        }
    }
}
