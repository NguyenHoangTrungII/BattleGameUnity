using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Numerics;

namespace Battle.View
{
    /// <summary>Võ sĩ: thân theo màu nhân vật, dấu hệ trên đầu, giáp đá, trạng thái, và mũi tên màu chỗ ngồi.</summary>
    sealed class ActorPainter
    {
        readonly ElementsWorld _e;
        readonly ActorWorld _a;
        readonly Match _match;
        readonly IViewExtension[] _extra;

        public ActorPainter(ElementsWorld e, Match match, IViewExtension[] extra)
        {
            _extra = extra;
            _e = e;
            _a = e.Actors;
            _match = match;
        }

        public void Draw(Canvas c, Pen pen, int frame)
        {
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity p = _a.Characters[n];
                if (_a.IsAlive(p) && !DrawnElsewhere(pen, p, frame)) Draw(c, p, frame);
            }
        }

        bool DrawnElsewhere(Pen pen, Entity p, int frame)
        {
            foreach (IViewExtension x in _extra)
                if (x.DrawActor(pen, p, frame)) return true;
            return false;
        }

        void Draw(Canvas c, Entity p, int frame)
        {
            ref Body b = ref _a.Bodies.Get(p);
            CharacterDef d = _a.Characters.Get(p).Def;
            int face = _a.Motors.Get(p).Face;
            double inv = _a.Vitals.Get(p).Invulnerable;
            bool flash = inv > 0 && (int)(inv * 40) % 2 == 0;
            int x = DMath.Round(b.X);
            int y = DMath.Round(b.Y);
            int body = flash ? 0xffffff : d.Color;
            double cx = x + 4.5;
            c.Rect(x, y + 6, 9, 8, body);
            c.Rect(x + 1, y + 14, 3, 4, body);
            c.Rect(x + 5, y + 14, 3, 4, body);
            c.Disc(cx, y + 3.5, 3.6, body);
            Mark(c, d.Element, x, y, cx, frame, flash ? 0xffffff : d.Accent);
            c.Rect(cx + (face > 0 ? .5 : -2.5), y + 2.5, 2, 1.5, 0x12141f);
            c.Rect(cx + (face > 0 ? 3 : -7), y + 7, 4, 3, body);
            if (_a.Armors.Has(p) && _a.Armors.Get(p).Count >= 12) Armor(c, _a.Armors.Get(p), x, y, face, flash);
            double hot = d.Element == Element.Fire && _e.HandPool.Has(p) ? ((FireKit)_e.KitOf(Element.Fire)).Of(p).Overheat : 0;
            if (hot >= .35) c.Frame(x - 1, y - 1, 11, 20, .7, 0xffd27a, .35 + hot * .45);
            ref StatusSet s = ref _a.Statuses.Get(p);
            if (s.Has(Status.Armored)) c.Frame(x - 1, y - .5, 11, 19, .8, 0xf0d3a8, .78);
            if (s.Has(Status.Entangled))
            {
                c.Line(x - 1, y + 16, x + 10, y + 12, .9, 0x47b863, .9);
                c.Line(x - 1, y + 11, x + 10, y + 8, .9, 0x47b863, .9);
            }
            c.Triangle(cx - 2, y - 6, cx + 2, y - 6, cx, y - 3.5, _match.ColorOf(p));
        }

        static void Mark(Canvas c, Element el, int x, int y, double cx, int frame, int rgb)
        {
            switch (el)
            {
                case Element.Earth:
                    c.Rect(x, y + 6, 2, 3, rgb);
                    c.Rect(x + 7, y + 6, 2, 3, rgb);
                    break;
                case Element.Water:
                    c.Rect(x, y + 9, 9, 1, rgb);
                    c.Rect(cx - 1, y - 1, 2, 1, rgb);
                    break;
                case Element.Fire:
                    {
                        int f = frame >> 2 & 1;
                        c.Rect(cx - 2, y - 1 - f, 1, 2, rgb);
                        c.Rect(cx, y - 2 + f, 1, 2, rgb);
                        c.Rect(cx + 2, y - 1, 1, 1, rgb);
                        break;
                    }
                case Element.Wind:
                    {
                        int f = frame >> 3 & 1;
                        c.Rect(cx - 3 + f, y - 1, 3, 1, rgb);
                        c.Rect(cx - f, y - 3, 3, 1, rgb);
                        break;
                    }
                case Element.Wood:
                    c.Rect(cx - 3, y - 1, 2, 1, rgb);
                    c.Rect(cx + 1, y - 1, 2, 1, rgb);
                    c.Rect(cx - 1, y - 2, 2, 2, rgb);
                    break;
            }
        }

        static void Armor(Canvas c, in StoneArmor a, int x, int y, int face, bool flash)
        {
            bool hot = false;
            for (int k = 0; k < a.Count; k++)
                if (a.Heats[k] > 140)
                {
                    hot = true;
                    break;
                }
            int rock = flash ? 0xffffff : hot ? 0xb86c4a : 0x6c7498;
            int edge = flash ? 0xffffff : hot ? 0xffae66 : 0xd9b589;
            c.Rect(x - 1, y + 6, 11, 8, rock);
            if (a.Tier >= 2)
            {
                c.Rect(x - 2, y + 5, 3, 5, rock);
                c.Rect(x + 8, y + 5, 3, 5, rock);
            }
            if (a.Tier >= 3) c.Rect(x, y - 1, 9, 3, rock);
            int fist = 3 + a.Tier, fx = face > 0 ? x + 8 : x - fist + 1;
            c.Rect(fx, y + 6, fist, fist + 1, rock);
            c.Rect(fx + 1, y + 7, Math.Max(1, fist - 2), 1, edge);
        }
    }
}
