using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Embody;
using Battle.Matter;
using Battle.Numerics;
using Battle.View;

namespace Battle.BodyView
{
    /// <summary>Máu, vụn áo, tia lửa, vệt chém và chữ nổi của cơ thể. Chỉ để nhìn: xoá hết cũng không đổi trận đấu.</summary>
    sealed class BodyFxState
    {
        const int MostBits = 900, MostSparks = 300, MostNotes = 24;
        const double SlashSeconds = .28, NoteSeconds = 1.25;

        struct Mark
        {
            public BodySlashFx S;
            public double Left;
        }

        sealed class Note
        {
            public BodyNoteFx N;
            public double Age;
        }

        readonly World _w;
        readonly MatterWorld _m;
        readonly List<BodyBitFx> _bits = new List<BodyBitFx>();
        readonly List<BodySparkFx> _sparks = new List<BodySparkFx>();
        readonly List<Mark> _slashes = new List<Mark>();
        readonly List<Note> _notes = new List<Note>();

        public BodyFxState(World w, MatterWorld m)
        {
            _w = w;
            _m = m;
        }

        public void Clear()
        {
            _bits.Clear();
            _sparks.Clear();
            _slashes.Clear();
            _notes.Clear();
        }

        public void Step(double dt)
        {
            Age(dt);
            foreach (BodyBitFx b in _w.Events<BodyBitFx>())
                if (_bits.Count < MostBits) _bits.Add(b);
            foreach (BodySparkFx s in _w.Events<BodySparkFx>())
                if (_sparks.Count < MostSparks) _sparks.Add(s);
            foreach (BodySlashFx s in _w.Events<BodySlashFx>()) _slashes.Add(new Mark { S = s, Left = SlashSeconds });
            foreach (BodyNoteFx n in _w.Events<BodyNoteFx>())
                if (_notes.Count < MostNotes && !Repeats(n)) _notes.Add(new Note { N = n });
        }

        /// <summary>Cùng chữ, cùng chỗ trong chốc lát thì không chồng thêm.</summary>
        bool Repeats(in BodyNoteFx n)
        {
            foreach (Note o in _notes)
                if (o.N.Text == n.Text && o.Age < .8 && Math.Abs(o.N.X - n.X) < 12) return true;
            return false;
        }

        bool Solid(double x, double y)
        {
            int ix = DMath.Floor(x);
            int iy = DMath.Floor(y);
            int i = iy * GridSpec.GW + ix;
            if (ix < 0 || ix >= GridSpec.GW || iy >= GridSpec.GH) return true;
            return iy >= 0 && (_m.Table.Blocks[_m.Cells.Mat[i]] || _m.Cells.Dyn[i] != 0);
        }

        void Age(double dt)
        {
            for (int k = _bits.Count - 1; k >= 0; k--)
            {
                BodyBitFx b = _bits[k];
                b.Life -= dt;
                b.Vy += 300 * dt;
                double x = b.X + b.Vx * dt, y = b.Y + b.Vy * dt;
                if (Solid(x, y))
                {
                    b.Vx *= -.2;
                    b.Vy = 0;
                }
                else
                {
                    b.X = x;
                    b.Y = y;
                }
                Keep(_bits, k, b, b.Life > 0);
            }
            for (int k = _sparks.Count - 1; k >= 0; k--)
            {
                BodySparkFx s = _sparks[k];
                s.Life -= dt;
                s.Vy += 400 * dt;
                s.X += s.Vx * dt;
                s.Y += s.Vy * dt;
                Keep(_sparks, k, s, s.Life > 0);
            }
            for (int k = _slashes.Count - 1; k >= 0; k--)
            {
                Mark m = _slashes[k];
                m.Left -= dt;
                Keep(_slashes, k, m, m.Left > 0);
            }
            foreach (Note n in _notes)
            {
                n.Age += dt;
                n.N.Y -= 14 * dt;
            }
            _notes.RemoveAll(n => n.Age >= NoteSeconds);
        }

        static void Keep<T>(List<T> list, int k, in T item, bool alive)
        {
            if (alive)
            {
                list[k] = item;
                return;
            }
            list[k] = list[list.Count - 1];
            list.RemoveAt(list.Count - 1);
        }

        public void Draw(Canvas c)
        {
            foreach (BodyBitFx b in _bits) c.Rect(b.X, b.Y, Math.Max(.5, b.Size), Math.Max(.5, b.Size), b.Rgb, Math.Min(1, b.Life * 2));
            foreach (BodySparkFx s in _sparks) c.Rect(s.X, s.Y, .8, .8, s.Rgb, Math.Min(1, s.Life * 5));
            foreach (Mark m in _slashes)
                c.Line(m.S.X0, m.S.Y0, m.S.X1, m.S.Y1, .7, m.S.Blocked ? 0xffd278 : 0xebf5ff, m.Left / SlashSeconds * .85);
        }

        public void DrawNotes(Hud hud, double zoom)
        {
            foreach (Note n in _notes)
            {
                double alpha = Math.Min(1, (NoteSeconds - n.Age) * 3);
                double half = hud.Meter.Width(n.N.Text, HudFont.Strong, 11) / 2 + 4;
                double x = DMath.Clamp(n.N.X * zoom, half, BattleView.Width - half);
                double y = n.N.Y * zoom;
                hud.Text(x + 1, y + 1, n.N.Text, 11, 0x12141f, HudFont.Strong, 0, alpha, true);
                hud.Text(x, y, n.N.Text, 11, n.N.Rgb, HudFont.Strong, 0, alpha, true);
            }
        }
    }
}
