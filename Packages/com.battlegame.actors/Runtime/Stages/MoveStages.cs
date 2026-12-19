using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Actors
{
    /// <summary>Thân do engine khác chuyển động (BodyEngine): chạy phần của họ rồi sang thẳng công đoạn mặt đất.</summary>
    sealed class DrivenMoveStage : IEntityStage
    {
        readonly ActorWorld _a;
        readonly CollideStage _collide;
        readonly IEntityStage _ground;

        public DrivenMoveStage(ActorWorld a, CollideStage collide, IEntityStage ground)
        {
            _a = a;
            _collide = collide;
            _ground = ground;
        }

        public bool Run(Entity e, in Tick tick)
        {
            Body before = _a.Bodies.Get(e);
            if (!_a.Drivers.Has(e) || !_a.Drivers.Get(e).By.Move(e, tick, _a.Intents.Get(e), _a.Motors.Get(e).Stun <= 0)) return true;
            // bản JS quên: có thân giải phẫu thì húc và nện đều vô hiệu
            if (!_a.Matter.Rules.JsParity) _collide.UseArmor(e, before, tick.Dt);
            _ground.Run(e, tick);
            return false;
        }
    }

    /// <summary>Ý định → vận tốc: tăng tốc, nhảy hai nhịp, leo dây, trọng lực.</summary>
    sealed class WalkStage : IEntityStage
    {
        readonly ActorWorld _a;
        public WalkStage(ActorWorld a) { _a = a; }
        static double Approach(double v, double to, double step) => v < to ? DMath.Min(v + step, to) : DMath.Max(v - step, to);

        public bool Run(Entity e, in Tick tick)
        {
            double dt = tick.Dt;
            CharacterDef def = _a.Characters.Get(e).Def;
            ref Body b = ref _a.Bodies.Get(e);
            ref Motor m = ref _a.Motors.Get(e);
            MoveIntent want = _a.Intents.Get(e);
            bool canAct = m.Stun <= 0;
            bool armored = _a.Armors.Has(e);
            int plates = armored ? _a.Armors.Get(e).Count : 0;
            double weight = plates > 0 ? 1 - DMath.Clamp((double)plates / StoneArmor.Max, 0, 1) * .18 : 1;
            bool climbing = def.Element == Element.Wood && m.OnVine && canAct;
            double move = _a.StatusFactor(e, ActorWorld.Factor.Move) * m.GroundMove * weight;
            double gravity = _a.StatusFactor(e, ActorWorld.Factor.Gravity) * (climbing ? .35 : 1);
            double jump = _a.StatusFactor(e, ActorWorld.Factor.Jump) * m.GroundJump;
            int dir = 0;
            if (canAct)
            {
                if (want.Left) dir--;
                if (want.Right) dir++;
            }
            if (dir != 0) m.Face = dir;
            if (m.Stun > 0) b.Vx = Approach(b.Vx, 0, 250 * dt);
            else if (armored && _a.Armors.Get(e).RamTime > 0) b.Vx = Approach(b.Vx, 0, 210 * dt);
            else b.Vx = Approach(b.Vx, dir * def.Move * move, (b.Ground ? 1300 : 650) * dt);
            if (b.Ground) m.Jumps = 0;
            if (climbing)
            {
                m.Jumps = Math.Min(m.Jumps, 1);
                if (want.Up || want.Jump) b.Vy = DMath.Min(b.Vy, -135);
                else if (b.Vy > 75) b.Vy = 75;
            }
            if (canAct && want.Jump && jump > 0 && !climbing)
            {
                if (b.Ground)
                {
                    b.Vy = -def.Jump * jump;
                    m.Jumps = 1;
                }
                else if (m.Jumps < 2)
                {
                    b.Vy = -def.AirJump * jump;
                    m.Jumps = 2;
                    _a.Fx.Spark(b.X + 4, b.Y + b.H, 5, 0xcfd2ea);
                }
            }
            PhysicsRules rules = _a.Matter.Rules;
            b.Vy = DMath.Min(b.Vy + rules.Gravity * gravity * dt, rules.MaxFall * (gravity < 1 ? .35 : 1));
            return true;
        }
    }

    /// <summary>
    /// Đi từng bước nhỏ qua lưới: bước lên gờ ≤ 4 px, gạt hạt rời sang bên, bị hất vào tường thì đau và đục tường. Sau đó xử lý
    /// cú húc và cú nện bằng giáp đá.
    /// </summary>
    sealed class CollideStage : IEntityStage
    {
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly CellGrid _g;
        readonly SimRandom _rnd;
        readonly List<int> _push = new List<int>();

        public CollideStage(ActorWorld a)
        {
            _a = a;
            _m = a.Matter;
            _g = _m.Cells;
            _rnd = _m.Random;
        }

        public bool Run(Entity e, in Tick tick)
        {
            ref Body b = ref _a.Bodies.Get(e);
            Body before = b;
            before.Vx = 0;                                              // húc tường đã tính ngay trong MoveX
            MoveX(e, ref b, tick.Dt);
            MoveY(ref b, tick.Dt);
            UseArmor(e, before, tick.Dt);
            return true;
        }

        /// <summary>
        /// Đang lao bằng giáp đá thì húc thủng tường và húc người trên đường; vừa chạm đất sau cú bổ nhào thì nện.
        /// </summary>
        /// <param name="before">Hộp thân trước khi đi khung này: lúc đó đang lao nhanh cỡ nào, chân có chạm đất không.</param>
        public void UseArmor(Entity e, in Body before, double dt)
        {
            if (!_a.Armors.Has(e)) return;
            ref Body b = ref _a.Bodies.Get(e);
            ref StoneArmor armor = ref _a.Armors.Get(e);
            int dir = DMath.Sign(before.Vx);
            if (armor.RamTime > 0 && Math.Abs(before.Vx) > RamSpeed && b.Vx * dir < before.Vx * dir * .5 && Walled(b, dir))
                Breach(e, b, dir);
            if (armor.RamTime > 0) Ram(e, ref b, ref armor, dt);
            if (!before.Ground && b.Ground && armor.DiveSlam) Slam(e, ref b, ref armor);
        }

        /// <summary>Lao nhanh hơn chừng này thì tường thủng.</summary>
        const double RamSpeed = 130;

        /// <summary>Trước mặt là tường thật, không phải một bậc thềm bước lên được.</summary>
        bool Walled(in Body b, int dir)
        {
            for (int k = 0; k <= 4; k++)
                if (!Blocked(b, b.X + dir * 3, b.Y - k)) return false;
            return true;
        }

        /// <summary>Húc tường: tường thủng, giáp vỡ.</summary>
        void Breach(Entity e, in Body b, int dir)
        {
            if (!_a.Bout.Fighting) return;
            ref StoneArmor a = ref _a.Armors.Get(e);
            int x = DMath.Round(b.X + b.W / 2 + dir * 6);
            int y = DMath.Round(b.Y + 9);
            _m.Carve(x, y, 8, 2.5 + a.Tier * .6, 1, 130);
            _a.Stone.Shatter(e, Math.Min(a.Count, 6 + a.Tier * 3), x, y, 200, coneX: -dir, coneY: -.3, spread: 1.1);
            a.RamTime = 0;
            _a.Fx.Shake(8);
            _a.Fx.HitStop(2);
        }

        bool Blocked(in Body b, double x, double y) => _m.Blocked(b, x, y);

        void MoveX(Entity e, ref Body b, double dt)
        {
            int n = 0;
            while (Blocked(b, b.X, b.Y) && n++ < 40) b.Y -= 1;          // kẹt trong đất: nhích lên
            ref Motor m = ref _a.Motors.Get(e);
            double rem = Math.Abs(b.Vx * dt);
            int sx = DMath.Sign(b.Vx);
            while (rem > 0)
            {
                double st = DMath.Min(1, rem);
                rem -= st;
                double nx = b.X + sx * st;
                if (!Blocked(b, nx, b.Y))
                {
                    b.X = nx;
                    continue;
                }
                bool ramming = _a.Armors.Has(e) && _a.Armors.Get(e).RamTime > 0;
                bool ok = false;
                if (b.Ground || ramming)
                    for (int k = 1; k <= 4; k++)
                        if (!Blocked(b, nx, b.Y - k))
                        {
                            b.X = nx;
                            b.Y -= k;
                            ok = true;
                            break;
                        }
                if (!ok)                                                // lội qua vách hạt rời mỏng
                {
                    int col = sx > 0 ? DMath.Floor(nx + b.W - .001) : DMath.Floor(nx);
                    if (Shove(b, col, b.Y0, 0, 1, b.Y1 - b.Y0 + 1, sx, -1, 8) != 0 && !Blocked(b, nx, b.Y))
                    {
                        b.X = nx;
                        b.Vx *= .85;
                        ok = true;
                    }
                }
                if (ok) continue;
                if (ramming && Math.Abs(b.Vx) > RamSpeed) Breach(e, b, sx);
                if (m.Stun > .02 && Math.Abs(b.Vx) > 120 && m.WallCooldown <= 0 && _a.Bout.Fighting)    // bị hất vào tường
                {
                    double spd = Math.Abs(b.Vx);
                    _a.Chip(e, DMath.Round(DMath.Clamp(5 + (spd - 120) / 22, 5, 15)), Element.Neutral, true);
                    m.WallCooldown = .5;
                    _a.Fx.Shake(spd > 200 ? 8 : 5);
                    if (spd > 170)
                    {
                        _m.Carve(DMath.Round(b.X + b.W / 2 + sx * 5), DMath.Round(b.Y + 9), 5, 2.2, .65, 95);
                        _a.Fx.HitStop(3);
                    }
                    _a.Fx.Spark(b.X + b.W / 2 + sx * 5, b.Y + 8, spd > 180 ? 14 : 8, 0xffd9a0);
                }
                b.Vx = 0;
                break;
            }
        }

        void MoveY(ref Body b, double dt)
        {
            double rem = Math.Abs(b.Vy * dt);
            int sy = DMath.Sign(b.Vy);
            b.Ground = false;
            while (rem > 0)
            {
                double st = DMath.Min(1, rem);
                rem -= st;
                double ny = b.Y + sy * st;
                if (!Blocked(b, b.X, ny))
                {
                    b.Y = ny;
                    continue;
                }
                if (sy < 0)                                             // nhảy đội vào hạt rời: hất nó ra khỏi đầu
                {
                    int n = Shove(b, b.X0, DMath.Floor(ny), 1, 0, b.X1 - b.X0 + 1, 0, -1, b.W);
                    if (n != 0 && !Blocked(b, b.X, ny))
                    {
                        b.Y = ny;
                        b.Vy *= 1 - .012 * n;
                        continue;
                    }
                }
                if (sy > 0) b.Ground = true;
                b.Vy = 0;
                break;
            }
            if (!b.Ground && b.Vy >= 0 && Blocked(b, b.X, b.Y + 1)) b.Ground = true;
        }

        /// <summary>Gạt hàng/cột hạt rời cản đường thành hạt bay. Trả về 0 nếu còn vật khác cản hoặc có quá nhiều để gạt.</summary>
        int Shove(in Body b, int x, int y, int stepX, int stepY, int count, int dirX, int dirY, double most)
        {
            _push.Clear();
            MaterialTable t = _m.Table;
            for (int k = 0; k < count; k++, x += stepX, y += stepY)
            {
                if (x < 0 || x >= GW || y >= GH) return 0;
                if (y < 0) continue;
                int i = y * GW + x;
                byte m = _g.Mat[i];
                if (_g.Dyn[i] != 0) return 0;
                if (t.Shove[m]) _push.Add(i);
                else if (t.Blocks[m]) return 0;
            }
            if (_push.Count == 0 || _push.Count > most) return 0;
            double cx = b.X + b.W / 2;
            for (int k = 0; k < _push.Count; k++)
            {
                int i = _push[k], px = i % GW, py = i / GW;
                byte m = _g.Mat[i];
                _g.Set(i, 0);
                int side = dirX != 0 ? dirX : px + .5 < cx ? -1 : 1;
                // phóng từ ngoài thân để không rơi lại lên người
                double sx = dirX != 0 ? px + .5 : side < 0 ? DMath.Floor(b.X) - .5 : DMath.Floor(b.X + b.W - .001) + 1.5;
                _m.Spawn(sx, py + .5, m, side * (60 + _rnd.Next() * 60), dirY * (20 + _rnd.Next() * 40));
            }
            return _push.Count;
        }

        void Ram(Entity e, ref Body b, ref StoneArmor armor, double dt)
        {
            armor.RamTime = DMath.Max(0, armor.RamTime - dt);
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity f = _a.Characters[n];
                if (!_a.IsEnemy(e, f) || armor.RamHit.Contains(f)) continue;
                ref Body o = ref _a.Bodies.Get(f);
                if (!(b.X < o.X + o.W + 2 && b.X + b.W + 2 > o.X && b.Y < o.Y + o.H + 2 && b.Y + b.H + 2 > o.Y)) continue;
                armor.RamHit.Add(f);
                int t = armor.Tier;
                int dir = b.Vx > 0 ? 1 : b.Vx < 0 ? -1 : _a.Motors.Get(e).Face;
                if (_a.Hit(f, new Blow(8 + t * 3, Element.Earth, dir * (240 + t * 50), -(105 + t * 20), .38))) _a.Fx.HitStop(3);
                _a.Stone.Shatter(e, Math.Min(armor.Count, 6 + t * 3), o.X + o.W / 2, o.Y + o.H / 2, 215, coneX: dir, coneY: -.25,
                    spread: .8);
                _a.Fx.Shake(8);
            }
        }

        /// <summary>Nện từ trên không xuống: hố lớn, địa chấn, giáp vỡ tung.</summary>
        void Slam(Entity e, ref Body b, ref StoneArmor armor)
        {
            armor.DiveSlam = false;
            int t = armor.Tier;
            double ix = b.X + b.W / 2, iy = b.Y + b.H + 1;
            _m.Carve(DMath.Round(ix), DMath.Round(iy), 14 + t * 3, 2.8 + t * .6, 1, 150);
            _a.Effects.Hit(ix, iy, 28 + t * 8, 7 + t * 3, 130 + t * 35, 210 + t * 30, new Cause(e, Element.Earth, _a.Motors.Get(e).Face),
                .38);
            if (armor.Count > 0) _a.Stone.Shatter(e, Math.Min(armor.Count, 8 + t * 4), ix, iy - 4, 210);
            _a.Fx.Ring(ix, iy, 30 + t * 8, 0xf0d3a8);
            _a.Fx.Shake(9);
        }
    }

    /// <summary>
    /// Đang đứng trong gì, trên gì: chạm dung nham thì bỏng, ngâm nước thì ướt, bùn thì chậm — tất cả đọc từ bảng vật chất.
    /// </summary>
    sealed class GroundStage : IEntityStage
    {
        readonly ActorWorld _a;
        readonly int[] _touch;

        public GroundStage(ActorWorld a)
        {
            _a = a;
            _touch = new int[a.Matter.Table.Count];
        }

        public bool Run(Entity e, in Tick tick)
        {
            ref Motor m = ref _a.Motors.Get(e);
            m.GroundMove = 1;
            m.GroundJump = 1;
            m.OnVine = false;
            if (!_a.Bout.Fighting) return true;
            ref Body b = ref _a.Bodies.Get(e);
            CellGrid g = _a.Matter.Cells;
            MaterialTable t = _a.Matter.Table;
            int x0 = b.X0, x1 = b.X1, y0 = b.Y0, y1 = b.Y1;
            Array.Clear(_touch, 0, _touch.Length);
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) _touch[g.At(x, y)]++;
            m.OnVine = _touch[Mat.Vine] >= 2;
            for (int k = 1; k < t.Count; k++)
            {
                ContactRule c = t.Defs[k].Contact;
                if (c == null || _touch[k] < c.MinCells) continue;
                if (c.Dps != 0)
                {
                    _a.Chip(e, c.Dps * tick.Dt, c.Element);
                    _a.Fx.Spark(b.X + 4, b.Y + 8, 1, t.Defs[k].Color, chance: .3);
                }
                _a.Apply(e, c.Statuses);
                if (c.Move != 0) m.GroundMove *= c.Move;
            }
            int fy = y1 + 1;
            if (!b.Ground || fy >= GH) return true;
            int hot = 0;
            PhysicsRules rules = _a.Matter.Rules;
            for (int x = x0; x <= x1; x++)
                if (x >= 0 && x < GW && g.Heat[fy * GW + x] > rules.HotGroundAt) hot++;
            if (hot > 2)
            {
                _a.Chip(e, rules.HotGroundDps * tick.Dt, Element.Fire);
                _a.Fx.Spark(b.X + 4, b.Y + 17, 1, 0xff6a1e, chance: .3);
            }
            FootingRule feet = t.Defs[g.At(DMath.Floor(b.X + b.W / 2), fy)].Feet;
            if (feet != null)
            {
                m.GroundMove *= feet.Move;
                m.GroundJump *= feet.Jump;
            }
            return true;
        }
    }
}
