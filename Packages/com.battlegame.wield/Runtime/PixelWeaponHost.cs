using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Embody;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using Battle.Weapons;
using static Battle.Matter.GridSpec;

namespace Battle.Wield
{
    /// <summary>Thế giới pixel, võ sĩ và cơ thể dưới mắt của engine vũ khí.</summary>
    sealed class PixelWeaponHost : IWeaponHost
    {
        /// <summary>Da thịt và giáp đá của hệ Đất cứng tới đâu đối với lưỡi.</summary>
        const double SkinHard = 1.3, StoneHard = 3, CrushRadius = 2.8;
        readonly EmbodyWorld _b;
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly CellGrid _g;
        readonly SimRandom _fx = new SimRandom(3);
        readonly EventQueue<BodySparkFx> _sparks;
        readonly EventQueue<BodyNoteFx> _notes;

        public PixelWeaponHost(World w, EmbodyWorld bodies)
        {
            _b = bodies;
            _a = bodies.Actors;
            _m = _a.Matter;
            _g = _m.Cells;
            _sparks = w.Events<BodySparkFx>();
            _notes = w.Events<BodyNoteFx>();
        }

        public int Width => GW;
        public double Gravity => BodyWorld.Gravity;
        public double Random() => _m.Random.Next();
        public double FxRandom() => _fx.Next();

        // ---------------------------------------------------------------- địa hình
        public byte MatAt(double x, double y) => _g.At(DMath.Floor(x), DMath.Floor(y));

        public bool IsSolid(double x, double y)
        {
            int ix = DMath.Floor(x), iy = DMath.Floor(y);
            if (ix < 0 || ix >= GW || iy >= GH) return true;
            if (iy < 0) return false;
            int i = iy * GW + ix;
            return _g.Dyn[i] != 0 || _m.Table.Blocks[_g.Mat[i]] && (_m.Rules.JsParity || !_g.IsDebris(ix, iy));
        }

        /// <summary>Mặt đất đầu tiên ở cột x, tìm từ hàng <paramref name="from"/> trở xuống.</summary>
        public int SurfaceY(double x, int from)
        {
            int y = from;
            while (y < GH - 1 && !IsSolid(x, y)) y++;
            return y;
        }

        static bool Inside(int x, int y) => x >= 0 && x < GW && y >= 0 && y < GH;

        public bool Take(int x, int y, out byte mat)
        {
            mat = Mat.Empty;
            if (!Inside(x, y)) return false;
            int i = y * GW + x;
            mat = _g.Mat[i];
            if (mat == Mat.Empty || mat == Mat.Bed || _g.Dyn[i] != 0 || _g.Pocc[i] != 0) return false;
            _g.Set(i, Mat.Empty);
            return true;
        }

        public bool Put(int x, int y, byte mat)
        {
            if (!Inside(x, y)) return false;
            int i = y * GW + x;
            if (_g.Mat[i] != Mat.Empty || _g.Dyn[i] != 0 || _g.Pocc[i] != 0) return false;
            _g.Set(i, mat);
            return true;
        }

        public bool Emit(double x, double y, byte mat, double vx, double vy)
        {
            _m.Spawn(DMath.Clamp(x, 4.5, GW - 4.5), DMath.Clamp(y, 0, GH - 1), mat, vx, vy);
            return true;
        }

        public void Wake(double x, double y) => _g.Wake(DMath.Floor(x), DMath.Floor(y));

        // ---------------------------------------------------------------- người
        public void Targets(Entity owner, List<WeaponTarget> into)
        {
            bool anyone = owner.IsNone || !_a.Characters.Has(owner);    // người ném đã rời trận: vũ khí trúng ai cũng được
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity e = _a.Characters[n];
                if (!(anyone ? _a.IsAlive(e) : _a.IsEnemy(owner, e))) continue;
                ref Body b = ref _a.Bodies.Get(e);
                into.Add(new WeaponTarget { Who = e, X = b.X, Y = b.Y, W = b.W, H = b.H });
            }
        }

        /// <summary>
        /// Cơ thể thật thì lưỡi cắt đúng đường nó đi, búa nện đúng chỗ, rồi mới tới máu và cú hất. Võ sĩ hộp và boss thì chỉ có phần sau.
        /// </summary>
        public HitAnswer Deliver(in WeaponHit h)
        {
            bool blunt = h.Kind == HitKind.Blunt;
            double push = DMath.Clamp(h.Force * (blunt ? .75 : .45), 50, 300);
            double lift = DMath.Clamp(30 + h.Force * (blunt ? .22 : .12), 35, 170);
            var blow = new Blow(h.Damage, Element.Neutral, DMath.SignOr(h.Vx, 1) * push, -lift, h.Stun);
            if (!_b.Embodied.Has(h.Target))
            {
                bool hurt = _a.Hit(h.Target, blow);
                bool stone = _a.Armors.Has(h.Target) && _a.Armors.Get(h.Target).Count > 0;
                return new HitAnswer { Hit = hurt, Damage = hurt ? h.Damage : 0, Hard = stone ? StoneHard : SkinHard };
            }
            LivingBody body = _b.Embodied.Get(h.Target).Body;
            if (!body.Alive || !Wound(body, h, out double hard)) return default;
            bool landed = _b.LandWounded(h.Target, blow);
            return new HitAnswer { Hit = true, Damage = landed ? h.Damage : 0, Hard = hard };
        }

        bool Wound(LivingBody body, in WeaponHit h, out double hard)
        {
            hard = SkinHard;
            if (h.Kind == HitKind.Blunt)
                return _b.Anatomy.Crush(body, h.X, h.Y, h.Vx, h.Vy, CrushRadius, h.Force, h.Weapon.Name.ToUpperInvariant());
            SlashResult r = _b.Anatomy.Slash(body, new Slash { X0 = h.X0, Y0 = h.Y0, X1 = h.X1, Y1 = h.Y1, Force = h.Force });
            if (r.Blocker != null) hard = DMath.Or(r.Blocker.Hard, SkinHard);    // chạm xương hay giáp đá: lưỡi mòn nhanh hơn
            return r.Hit;
        }

        // ---------------------------------------------------------------- dấu vết
        public void Spark(double x, double y, double vx, double vy, double life, int color)
        {
            if (_m.Fx.Enabled) _sparks.Emit(new BodySparkFx { X = x, Y = y, Vx = vx, Vy = vy, Life = life, Rgb = color });
        }

        public void Note(string text, double x, double y, int color)
        {
            if (_m.Fx.Enabled) _notes.Emit(new BodyNoteFx { Text = text, X = x, Y = y, Rgb = color });
        }
    }
}
