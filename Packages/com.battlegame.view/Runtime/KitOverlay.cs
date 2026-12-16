using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Numerics;

namespace Battle.View
{
    /// <summary>
    /// Phần hiển thị riêng của một hệ: nét vẽ thêm quanh tay và dòng chữ trên HUD. Thêm hệ mới thì thêm một lớp con và một dòng
    /// trong <see cref="For"/>.
    /// </summary>
    abstract class KitOverlay
    {
        protected ElementsWorld E;
        protected ActorWorld A;
        protected Match Match;
        protected int Frame;
        /// <summary>Luôn vẽ, kể cả khi không bấm nút.</summary>
        public virtual void Always(Canvas c, Entity p, in Hand h, bool human, bool pointerInside) { }
        /// <summary>Vẽ khi đang giữ một nút.</summary>
        public virtual void Active(Canvas c, Entity p, in Hand h) { }

        /// <summary>Đường nối từ người trỏ tới đâu (mặc định: khối đang cầm, hoặc tay).</summary>
        public virtual bool Tether(Entity p, out double x, out double y)
        {
            x = y = 0;
            return false;
        }

        /// <summary>Chữ nối sau tên trên HUD; "" = để mặc định.</summary>
        public virtual string Status(Entity p, in Hand h, bool pointerInside) => "";

        /// <summary>Vạch tài nguyên riêng dưới vạch mana (0..1), −1 = không có.</summary>
        public virtual double Gauge(Entity p, out int rgb)
        {
            rgb = 0;
            return -1;
        }

        internal void At(int frame) => Frame = frame;

        public static KitOverlay[] For(ElementsWorld e, Match match)
        {
            var all = new KitOverlay[7];
            void Put(Element el, KitOverlay o)
            {
                o.E = e;
                o.A = e.Actors;
                o.Match = match;
                all[(int)el] = o;
            }
            Put(Element.Earth, new EarthOverlay());
            Put(Element.Water, new WaterOverlay());
            Put(Element.Fire, new FireOverlay());
            Put(Element.Wind, new WindOverlay());
            Put(Element.Wood, new WoodOverlay());
            return all;
        }

        protected static string Percent(double v) => DMath.Round(v * 100) + "%";
    }

    sealed class EarthOverlay : KitOverlay
    {
        EarthKit Kit => (EarthKit)E.KitOf(Element.Earth);

        public override void Always(Canvas c, Entity p, in Hand h, bool human, bool pointerInside)
        {
            ref EarthHand s = ref Kit.Of(p);
            ref Body b = ref A.Bodies.Get(p);
            for (int k = 0; k < s.Orbit.Count; k++)
            {
                if (!E.Matter.Chunks.Alive(s.Orbit[k])) continue;
                ref Chunk q = ref E.Matter.Chunks.Get(s.Orbit[k]);
                int glow = E.Model.ElementOf(Element.Earth).Glow;
                c.Line(b.Cx, b.Cy, q.Cx, q.Cy, .6, glow, .35);
                c.Frame(q.Left - .5, q.Top - .5, q.Right - q.Left + 2, q.Bottom - q.Top + 2, .6, glow, .78);
            }
        }

        public override void Active(Canvas c, Entity p, in Hand h)
        {
            ref EarthHand s = ref Kit.Of(p);
            if (h.Secondary && s.Sculpting) c.Line(s.SculptX, s.SculptY, h.Cx, h.Cy, 1.1, 0xf4d35e, .85);
        }

        public override string Status(Entity p, in Hand h, bool pointerInside)
        {
            string t = "";
            ref EarthHand s = ref Kit.Of(p);
            if (E.Matter.Chunks.Alive(h.Chunk))
            {
                ref ChunkGrip g = ref E.Grip.Of(h.Chunk);
                t += g.Tug
                    ? " · GIẰNG CO " + DMath.Round(((g.Holder == p ? g.Balance : -g.Balance) + 1) * 50) + "%"
                    : " · CẦM " + E.Matter.Chunks.Get(h.Chunk).Live + " PX ĐÁ";
            }
            if (s.Orbit.Count > 0) t += " · QUỸ ĐẠO " + s.Orbit.Count + "/" + Kit.MaxOrbit;
            if (A.Armors.Has(p) && A.Armors.Get(p).Count > 0)
                t += " · GIÁP ĐÁ " + A.Armors.Get(p).Count + "/" + StoneArmor.Max + " (C" + A.Armors.Get(p).Tier + ")";
            return t;
        }

        public override double Gauge(Entity p, out int rgb)
        {
            rgb = 0xc09060;
            return A.Armors.Has(p) && A.Armors.Get(p).Count > 0 ? (double)A.Armors.Get(p).Count / StoneArmor.Max : -1;
        }
    }

    sealed class WaterOverlay : KitOverlay
    {
        WaterKit Kit => (WaterKit)E.KitOf(Element.Water);

        bool Prisoner(Entity p, out double x, out double y)
        {
            Entity t = Kit.Of(p).Prisoner;
            x = y = 0;
            if (t.IsNone || !A.IsAlive(t)) return false;
            ref Body b = ref A.Bodies.Get(t);
            x = b.Cx;
            y = b.Cy;
            return true;
        }

        public override bool Tether(Entity p, out double x, out double y) => Prisoner(p, out x, out y);

        public override void Active(Canvas c, Entity p, in Hand h)
        {
            if (!Prisoner(p, out double x, out double y)) return;
            double r = 13 + Math.Sin(Frame * .25) * 1.2;
            c.Disc(x, y, r, 0x388ae8, .306);
            c.Circle(x, y, r, 1, 0xbfe3ff, .9);
        }

        public override string Status(Entity p, in Hand h, bool pointerInside)
        {
            int held = E.Matter.Grains.HeldBy(p, Mat.Water);
            ref WaterHand s = ref Kit.Of(p);
            string flow = s.Flow >= .1 ? " · THUỶ LƯU " + Percent(s.Flow) : "";
            return held == 0 ? flow : (s.Prisoner.IsNone ? " · ROI NƯỚC " + held + " PX" : " · NGỤC NƯỚC (" + held + " PX)") + flow;
        }

        public override double Gauge(Entity p, out int rgb)
        {
            CharacterDef d = A.Characters.Get(p).Def;
            rgb = E.Model.Materials.Defs[d.ReserveMaterial].Color;
            return d.HasReserve ? A.Energies.Get(p).Reserve / d.ReserveMax : -1;
        }
    }

    sealed class FireOverlay : KitOverlay
    {
        FireKit Kit => (FireKit)E.KitOf(Element.Fire);

        public override void Active(Canvas c, Entity p, in Hand h)
        {
            double heat = Kit.Of(p).Heat;
            if (!h.Secondary || heat <= .05) return;
            double k = Math.Min(1, heat / 1.2);
            c.Disc(h.Cx, h.Cy, h.R * (.4 + k * .65), 0xff6a1e, .2 + k * .35);
            c.Circle(h.Cx, h.Cy, Math.Max(2, h.R * (1 - k * .6)), 1, 0xffd27a, .85);
        }

        public override string Status(Entity p, in Hand h, bool pointerInside)
        {
            ref FireHand s = ref Kit.Of(p);
            return (s.Heat > Kit.MeltAfter ? " · NUNG CHẢY DUNG NHAM!" : "")
                + (s.Overheat >= .1 ? " · NHIỆT TÍCH " + Percent(s.Overheat) : "");
        }

        public override double Gauge(Entity p, out int rgb)
        {
            rgb = 0xffd27a;
            double o = Kit.Of(p).Overheat;
            return o > .05 ? o : -1;
        }
    }

    sealed class WindOverlay : KitOverlay
    {
        WindKit Kit => (WindKit)E.KitOf(Element.Wind);

        public override void Active(Canvas c, Entity p, in Hand h)
        {
            if (!h.Secondary || Kit.Of(p).Vortex <= .05) return;
            double r = h.R + 14;
            for (int k = 0; k < 3; k++)
            {
                double a = Frame * .22 + k * 2.1;
                c.Arc(h.Cx, h.Cy, r * (.45 + k * .22), a, a + 1.2, 1, 0xe4fff8, .75);
            }
        }

        public override string Status(Entity p, in Hand h, bool pointerInside)
        {
            ref WindHand s = ref Kit.Of(p);
            return s.Vortex > .15 ? " · LỐC XOÁY!" + (s.Caught >= 6 ? " (CƯỚP " + s.Caught + ")" : "")
                : s.CounterFlash > 0 ? " · MƯỢN LỰC PHẢN ĐÒN (+30%)!"
                : "";
        }
    }

    sealed class WoodOverlay : KitOverlay
    {
        const int Good = 0x7ae891, Heavy = 0xff9d57, Pale = 0xb5f5c0;
        readonly HashSet<TargetKey> _seen = new HashSet<TargetKey>();
        readonly Random _rnd = new Random(3);
        WoodKit Kit => (WoodKit)E.KitOf(Element.Wood);

        public override void Always(Canvas c, Entity p, in Hand h, bool human, bool pointerInside)
        {
            ref WoodHand w = ref Kit.Of(p);
            ref Body me = ref A.Bodies.Get(p);
            if (w.Grappling) c.Line(me.Cx, me.Cy, w.GrappleX, w.GrappleY, 1.2, Good, Math.Min(1, w.GrappleT / .22));
            if (w.Strands.Count == 0) return;
            if (human && pointerInside && !h.Secondary && !h.Primary)    // ngoặc chọn trên các cụm đang trỏ vào
                foreach (VineCluster k in Kit.Vines.ClustersUnderHand(p, h, h.Mx, h.My))
                {
                    double x0 = k.MinX - 3, x1 = k.MaxX + 3, top = k.MinY - 4;
                    c.Dashes(x0, top + 2.5, x0, top, 2, 2, .85, Pale, .78);
                    c.Dashes(x0, top, x1, top, 2, 2, .85, Pale, .78);
                    c.Dashes(x1, top, x1, top + 2.5, 2, 2, .85, Pale, .78);
                }
            _seen.Clear();
            foreach (Strand s in w.Strands)
                foreach (VineBond b in s.Bonds) Bond(c, w.Strands, s, b, h);
            _seen.Clear();
            foreach (Strand s in w.Strands)
                if (s.Controlled)
                    foreach (VineContact t in s.Contacts)
                        if (_seen.Add(t.Key)) c.Circle(t.X, t.Y, 5 + Math.Sin(Frame * .35) * 1.4, 1, Pale, .85);
        }

        void Bond(Canvas c, List<Strand> all, Strand s, VineBond b, in Hand h)
        {
            if (b.Kind == HoldKind.Chunk && !E.Matter.Chunks.Alive(b.Target)) return;
            VineOps v = Kit.Vines;
            TargetKey key = v.KeyOf(b);
            int col = b.CanControl ? Good : Heavy;
            if (_seen.Add(key))                                         // mỗi vật chỉ quấn dây một lần dù bao nhiêu dây cùng bám
            {
                v.BoxOf(b, out double x0, out double y0, out double x1, out double y1);
                double bw = x1 - x0, bh = y1 - y0;
                c.Frame(x0 - .5, y0 - .5, bw + 1, bh + 1, 1.5, 0x2d8a45, .9);
                if (v.BondsOn(all, key) <= 1 || (bw < 28 && bh < 28))
                {
                    c.Line(x0 - 1, y0 + bh * .28, x1 + 1, y0 + bh * .52, 1.05, col, .95);
                    c.Line(x1 + 1, y0 + bh * .28, x0 - 1, y0 + bh * .72, 1.05, col, .95);
                    c.Line(x0 - 1, y0 + bh * .68, x1 + 1, y0 + bh * .84, 1.05, col, .95);
                }
                if (b.HasCrack && b.Snap > .04)
                {
                    double mx = (b.Cx0 + b.Cx1) / 2 + (_rnd.NextDouble() - .5) * 1.6;
                    double my = (b.Cy0 + b.Cy1) / 2 + (_rnd.NextDouble() - .5) * 1.6;
                    int crack = b.Snap > .55 ? 0xff5e4d : 0xffd27a;
                    c.Line(b.Cx0, b.Cy0, mx, my, 1 + b.Snap * 1.2, crack, .65 + b.Snap * .35);
                    c.Line(mx, my, b.Cx1, b.Cy1, 1 + b.Snap * 1.2, crack, .65 + b.Snap * .35);
                }
            }
            v.AttachPoint(b, out double ax, out double ay);
            c.Line(ax - 4, ay - 3, ax + 4, ay + 3, 1.1, col, .95);
            c.Line(ax + 4, ay - 3, ax - 4, ay + 3, 1.1, col, .95);
            if ((!b.CanControl || b.Snap > .04) && h.Secondary && s.Controlled) c.Dashes(ax, ay, h.Cx, h.Cy, 2, 2, .9, 0xff6b6b, .8);
        }

        public override void Active(Canvas c, Entity p, in Hand h)
        {
            ref WoodHand w = ref Kit.Of(p);
            if (h.Primary && !w.Sprouted) c.Circle(h.Cx, h.Cy, h.R * .82, 1, 0xd8b47c, .75);
            if (!h.Secondary) return;
            ref Body b = ref A.Bodies.Get(p);
            bool outside = DMath.Hypot(h.Mx - b.Cx, h.My - b.Cy) > Kit.Def.Reach;
            bool any = false;
            double gx = outside ? DMath.Clamp(h.Mx, 4, GridSpec.GW - 5) : h.Cx;
            double gy = outside ? DMath.Clamp(h.My, 4, GridSpec.GH - 5) : h.Cy;
            int col = outside ? 0xf4d35e : Good;
            foreach (Strand s in w.Strands)
                if (s.Controlled && !s.IsBound)
                {
                    any = true;
                    c.Dashes(s.Tip.X, s.Tip.Y, gx, gy, outside ? 3 : 2, 2, outside ? 1.05 : .7, col, outside ? .8 : .45);
                }
            if (any && outside) c.Circle(gx, gy, 4.5, 1.05, col, .8);
        }

        string NameOf(HoldKind kind, Entity target, byte mat) => (kind == HoldKind.Fighter ? Match.NameOf(target)
            : kind == HoldKind.Chunk ? "Khối " + (E.Matter.Chunks.Alive(target) ? E.Matter.Chunks.Get(target).Live : 0) + " px"
            : E.Model.Materials.Defs[mat].Name).ToUpperInvariant();

        string Describe(VineBond b, List<Strand> all, string release)
        {
            int n = Kit.Vines.BondsOn(all, Kit.Vines.KeyOf(b));
            int snap = DMath.Round(b.Snap * 100);
            string mass = double.IsInfinity(b.Mass) ? "∞" : DMath.Round(b.Mass).ToString();
            string state = snap >= 5 ? "KÉO NỨT " + snap + "%"
                : b.CanControl ? "ĐIỀU KHIỂN ĐƯỢC"
                : n > 1 ? "QUÁ NẶNG · KÉO ĐỂ BẺ GÃY"
                : "QUÁ NẶNG";
            return (n > 1 ? "HỢP SỨC " + n + " DÂY · " : "") + "TRÓI " + NameOf(b.Kind, b.Target, b.Mat) + " (" + mass + "/"
                + DMath.Round(b.Capacity) + " · " + state + (release == "" ? "" : " · " + release) + ")";
        }

        public override string Status(Entity p, in Hand h, bool pointerInside)
        {
            ref WoodHand w = ref Kit.Of(p);
            var t = new List<string>();
            List<Strand> all = w.Strands;
            if (A.Motors.Get(p).OnVine) t.Add("LEO DÂY");
            int reach = 0;
            foreach (Strand s in all)
                if (Kit.Vines.InReach(p, s)) reach++;
            if (all.Count > 0) t.Add(reach + "/" + all.Count + " DÂY TRONG TẦM");
            if (h.Secondary && reach > 0)
            {
                List<Strand> mine = all.FindAll(s => s.Controlled);
                var groups = new HashSet<int>();
                foreach (Strand s in mine) groups.Add(s.Cluster);
                int inReach = Kit.Vines.ClustersInReach(p).Count;
                if (w.Scope == VineScope.Single) t.Add("CỤM ĐƠN");
                else if (w.Scope == VineScope.Group) t.Add("VÙNG TAY (" + groups.Count + " CỤM)");
                else if (inReach > 1) t.Add("TẤT CẢ (" + inReach + " CỤM)");
                _seen.Clear();
                var touch = new List<string>();
                foreach (Strand s in mine)
                    foreach (VineContact q in s.Contacts)
                        if (_seen.Add(q.Key)) touch.Add(NameOf(q.Kind, q.Target, q.Mat));
                _seen.Clear();
                var held = new List<VineBond>();
                foreach (Strand s in mine)
                    foreach (VineBond b in s.Bonds)
                        if (_seen.Add(Kit.Vines.KeyOf(b))) held.Add(b);
                string release = w.Scope == VineScope.Single ? "[F] THẢ CỤM NÀY"
                    : w.Scope == VineScope.Group ? "[F] THẢ NHÓM"
                    : "[F] THẢ TẤT CẢ";
                if (touch.Count > 0) t.Add("CHẠM " + string.Join(", ", touch) + " · [F] TRÓI");
                else if (held.Count > 1) t.Add("ĐANG TRÓI " + held.Count + " MỤC TIÊU · " + release);
                else if (held.Count == 1) t.Add(Describe(held[0], all, release));
                else if (mine.Count > 0)
                {
                    ref Body b = ref A.Bodies.Get(p);
                    double windup = 0;
                    foreach (Strand s in mine) windup = Math.Max(windup, s.Windup);
                    t.Add(DMath.Hypot(h.Mx - b.Cx, h.My - b.Cy) > Kit.Def.Reach ? "LẤY ĐÀ PHÓNG " + Percent(windup) : "DÂY THEO CHUỘT");
                }
            }
            else
            {
                if (pointerInside && !h.Primary && reach > 0)
                {
                    int n = Kit.Vines.ClustersUnderHand(p, h, h.Mx, h.My).Count;
                    if (n > 0) t.Add("VÙNG TAY CHỌN " + n + " CỤM");
                }
                _seen.Clear();
                VineBond only = null;
                foreach (Strand s in all)
                    foreach (VineBond b in s.Bonds)
                        if (_seen.Add(Kit.Vines.KeyOf(b))) only = only ?? b;
                Strand flying = all.Find(s => s.Mode == VineMode.Launch);
                if (_seen.Count > 1) t.Add("ĐANG TRÓI " + _seen.Count + " MỤC TIÊU RIÊNG");
                else if (only != null) t.Add(Describe(only, all, ""));
                else if (flying != null)
                {
                    Strand hit = all.Find(s => s.Contacts.Count > 0);
                    t.Add(hit != null
                        ? "CHẠM " + NameOf(hit.Contacts[0].Kind, hit.Contacts[0].Target, hit.Contacts[0].Mat) + " · [F] TRÓI"
                        : "PHÓNG QUÁN TÍNH!");
                }
                else if (h.Primary && !w.Sprouted) t.Add("HOÁ GỖ");
            }
            return t.Count == 0 ? "" : " · " + string.Join(" · ", t);
        }
    }
}
