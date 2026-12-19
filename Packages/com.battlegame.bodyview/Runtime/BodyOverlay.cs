using System;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Embody;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using Battle.View;

namespace Battle.BodyView
{
    /// <summary>
    /// Phần hiển thị của cơ thể giải phẫu, ghép vào BattleView: võ sĩ có thân thì vẽ từng đoạn thân bằng vi điểm ảnh thay cho
    /// hình võ sĩ hộp, cộng xác và chi đứt, nắm đất trong tay, máu, chữ nổi, và bảng hai bàn tay của người chơi.
    /// </summary>
    public sealed class BodyOverlay : ViewExtension
    {
        readonly EmbodyWorld _w;
        readonly ActorWorld _a;
        readonly Match _match;
        readonly SkinPainter _skin;
        readonly BodyFxState _fx;
        readonly LimbOverlay _limbs = new LimbOverlay();
        readonly HandHud _hands;
        /// <summary>Đang xem lớp tải trọng: cơ thể tô theo ứng suất.</summary>
        bool _strain;

        public BodyOverlay(Engine engine)
        {
            World w = engine.World;
            _w = w.Resource<EmbodyWorld>();
            _a = _w.Actors;
            _match = w.Resource<Match>();
            _skin = new SkinPainter(_w.Def.Body);
            _fx = new BodyFxState(w, _a.Matter);
            _hands = new HandHud(_w);
        }

        // ---------------------------------------------------------------- mỗi khung
        public override void AfterTick(double dt, bool fresh)
        {
            if (fresh)
            {
                _skin.Clear();
                _fx.Clear();
                _limbs.Clear();
            }
            _fx.Step(dt);
            if (Mine(out Entity me)) _limbs.Remember(_w.Embodied.Get(me).Body);
        }

        /// <summary>Người chơi đang lái một cơ thể bằng cả bốn chi.</summary>
        bool Mine(out Entity me)
        {
            me = _match.Player;
            return !me.IsNone && _w.Embodied.Has(me) && _w.Shares.Has(me) && _w.Shares.Get(me).On && _a.IsAlive(me);
        }

        // ---------------------------------------------------------------- thế giới
        public override void DrawUnder(Pen pen, int frame)
        {
            foreach (RigidPiece r in _w.Anatomy.Pieces)
                if (!r.Dead) _skin.Draw(pen.Canvas, r, frame, _strain, 0);
        }

        public override bool DrawActor(Pen pen, Entity e, int frame)
        {
            if (!_w.Embodied.Has(e)) return false;
            LivingBody b = _w.Embodied.Get(e).Body;
            if (!b.Alive) return true;                                  // đã thành xác, vẽ ở lớp dưới
            Canvas c = pen.Canvas;
            double inv = _a.Vitals.Get(e).Invulnerable;
            double flash = inv > 0 && (int)(inv * 40) % 2 == 0 ? .55 : 0;
            foreach (BodyPart p in b.Parts.Order) _skin.Draw(c, p, frame, _strain, flash);
            if (_a.Armors.Has(e) && _a.Armors.Get(e).Count >= 12) Armor(pen, b, _a.Armors.Get(e));
            ref StatusSet s = ref _a.Statuses.Get(e);
            BodyPart torso = b.Parts.Torso;
            if (s.Has(Status.Armored)) c.Circle(torso.Wx, torso.Wy, 10, .8, 0xf0d3a8, .6);
            if (s.Has(Status.Entangled))
            {
                Body box = _a.Bodies.Get(e);
                for (int k = 0; k < 3; k++)
                    c.Line(box.X - 1, box.Y + box.H - 2 - k * 4, box.X + box.W + 1, box.Y + box.H - 5 - k * 4, .9, 0x47b863, .9);
            }
            double x = b.Parts.Head.Wx, y = b.Parts.Head.Wy - 5.2;
            c.Triangle(x - 2, y - 2.5, x + 2, y - 2.5, x, y, _match.ColorOf(e));
            return true;
        }

        /// <summary>Giáp đá của hệ Đất bọc lấy ngực, vai và nắm tay, nghiêng theo mình.</summary>
        static void Armor(Pen g, LivingBody b, in StoneArmor a)
        {
            bool hot = false;
            for (int k = 0; k < a.Count; k++) hot |= a.Heats[k] > 140;
            int rock = hot ? 0xb86c4a : 0x6c7498;
            int edge = hot ? 0xffae66 : 0xd9b589;
            BodyPart t = b.Parts.Torso;
            g.Around(t.Wx, t.Wy, t.Ang);
            g.Rect(t.Wx - 3.4, t.Wy - 4, 6.8, 6.4, rock);
            g.Rect(t.Wx - 2.6, t.Wy - 3.2, 5.2, .8, edge);
            if (a.Tier >= 2)
            {
                g.Rect(t.Wx - 4.6, t.Wy - 4.8, 2.6, 3.2, rock);
                g.Rect(t.Wx + 2, t.Wy - 4.8, 2.6, 3.2, rock);
            }
            g.Reset();
            if (a.Tier >= 3) g.Rect(b.Parts.Head.Wx - 2.8, b.Parts.Head.Wy - 4, 5.6, 1.8, rock);
            foreach (Side side in Sides.All)
            {
                BodyPart hand = b.Parts.Hand[side];
                if (hand.LiveCount == 0) continue;
                double r = 1.2 + a.Tier * .45;
                g.Disc(hand.Wx, hand.Wy, r, rock);
                g.Rect(hand.Wx - r * .6, hand.Wy - r * .5, r * 1.2, .7, edge);
            }
        }

        public override void DrawOver(Pen pen, int frame, bool pointerInside)
        {
            Canvas c = pen.Canvas;
            foreach (Clump o in _w.Anatomy.Clumps)
                if (!o.Dead) Handful(c, o);
            _fx.Draw(c);
            if (!Mine(out Entity me)) return;
            _limbs.Draw(c, _w.Embodied.Get(me).Body);
            _hands.DrawWorld(c, me, _w.Shares.Get(me), _a.Model.ElementOf(_a.ElementOf(me)).Glow);
        }

        /// <summary>Nắm đất đá: các ô thật đã bốc, xếp xoắn ốc quanh lòng bàn tay.</summary>
        static void Handful(Canvas c, Clump o)
        {
            int n = Math.Min(o.Cells, 12);
            for (int k = 0; k < n; k++)
            {
                double a = k * 2.39996 + o.Ang;
                double r = o.Radius * Math.Sqrt((k + .5) / n);
                c.Rect(o.Wx + Math.Cos(a) * r - .5, o.Wy + Math.Sin(a) * r - .5, 1, 1, o.Color);
            }
        }

        // ---------------------------------------------------------------- HUD
        public override string DrawHud(Hud hud, BattleView view)
        {
            _strain = view.Layer == ViewLayer.Load;
            _fx.DrawNotes(hud, BattleView.Zoom);
            if (!Mine(out Entity me)) return "";
            HandShare s = _w.Shares.Get(me);
            _hands.Draw(hud, me, s);
            if (view.PointerInside) _hands.DrawWord(hud, me, s, BattleView.Zoom);
            return HandHud.Keys;
        }
    }
}
