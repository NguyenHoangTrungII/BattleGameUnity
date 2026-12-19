using System;
using System.Collections.Generic;
using Battle.Anatomy;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;

namespace Battle.Embody
{
    /// <summary>Nhân vật mang thể hình nào, và khi chập mạnh hai lòng bàn tay thì tung phép hệ nào.</summary>
    public sealed class FighterBody
    {
        public string Build;
        public Element Palm;
    }

    /// <summary>Luật chia hai nút chuột giữa tay thật và phép. Mọi khoảng cách tính bằng ô.</summary>
    public sealed class HandRules
    {
        /// <summary>Con trỏ cách chỗ nắm của vật tối đa chừng này mới tính là trỏ trúng vật.</summary>
        public readonly double ObjectPad;
        /// <summary>Quanh hộp thân đối thủ · cộng vào tầm với khi xét đối thủ · khi xét chỗ bám.</summary>
        public readonly double EnemyPad, ReachPad, GripPad;
        /// <summary>Lúc đứng, mặt bám phải cao hơn đỉnh đầu + chừng này mới là tường hay gờ để leo, không phải nền dưới chân.</summary>
        public readonly double LedgeY;
        /// <summary>Đang leo, đang nằm: bấm xa hơn tầm với + chừng này là phép.</summary>
        public readonly double ClimbRange, DownRange;
        /// <summary>Giữ S rồi bấm nền sát chân = bò. Tự đứng dậy khi ngã. Tay rảnh khẽ hướng theo con trỏ.</summary>
        public readonly bool CrouchCrawl, AutoGetup, HoverAim;
        /// <summary>Tay còn giơ ít nhất bao lâu sau một phép bấm một lần.</summary>
        public readonly double CastSeconds;
        /// <summary>Một nấc lăn chuột xoay cổ tay bao nhiêu radian khi đang cầm vật.</summary>
        public readonly double WristStep;
        public readonly int MinRadius, MaxRadius;

        internal HandRules(Json j)
        {
            ObjectPad = j.Num("objectPad");
            EnemyPad = j.Num("enemyPad");
            ReachPad = j.Num("reachPad");
            GripPad = j.Num("gripPad");
            LedgeY = j.Num("ledgeY");
            ClimbRange = j.Num("climbRange");
            DownRange = j.Num("downRange");
            CrouchCrawl = j.Bool("crouchCrawl");
            AutoGetup = j.Bool("autoGetup");
            HoverAim = j.Bool("hoverAim");
            CastSeconds = j.Num("castSeconds");
            WristStep = j.Num("wristStep");
            MinRadius = j.Int("minRadius");
            MaxRadius = j.Int("maxRadius");
            j.Done();
        }
    }

    /// <summary>Cú lướt của kit khi có thân: người chạy vọt đi theo đà rồi hãm lại, chứ không trượt dài như bị xô.</summary>
    public readonly struct DashRules
    {
        /// <summary>Trên đất mà chậm hơn chừng này thì hết lướt, chân tự lo phần còn lại.</summary>
        public readonly double MinSpeed;
        /// <summary>Mỗi giây chậm đi bao nhiêu: trên đất, trên không, và khi lao bằng giáp đá.</summary>
        public readonly double Ground, Air, Ram;
        /// <summary>
        /// Đang lướt mà bị đẩy thêm cùng chiều (gió của chính mình), nhẹ hơn chừng này thì chỉ lao nhanh hơn chứ không loạng
        /// choạng.
        /// </summary>
        public readonly double Tailwind;

        internal DashRules(Json j)
        {
            MinSpeed = j.Num("minSpeed");
            Ground = j.Num("ground");
            Air = j.Num("air");
            Ram = j.Num("ram");
            Tailwind = j.Num("tailwind");
            j.Done();
        }
    }

    /// <summary>Cách bot có thân thật thoát khỏi chỗ bị tường chặn.</summary>
    public readonly struct BotRules
    {
        /// <summary>Muốn đi mà quanh quẩn trong khoảng <see cref="SameSpot"/> ô lâu chừng này giây thì lướt qua.</summary>
        public readonly double Patience, SameSpot;
        /// <summary>Nhảy trước khi lướt chừng này giây, để lướt lúc đang ở trên cao.</summary>
        public readonly double JumpLead;
        /// <summary>Hướng lướt: tới trước và lên cao bao nhiêu ô tính từ ngực.</summary>
        public readonly double AimX, AimY;

        internal BotRules(Json j)
        {
            Patience = j.Num("patience");
            SameSpot = j.Num("sameSpot");
            JumpLead = j.Num("jumpLead");
            AimX = j.Num("aimX");
            AimY = j.Num("aimY");
            j.Done();
        }
    }

    /// <summary>Đổi lực va chạm của thân thể thành máu mất, cú hất và choáng của võ sĩ.</summary>
    public sealed class ImpactRules
    {
        readonly double _forcePerDamage, _push, _lift, _liftBase, _stun, _forcePerStun, _maxStun;
        readonly double[] _damage, _pushRange, _liftRange;

        internal ImpactRules(Json j)
        {
            _forcePerDamage = j.Num("forcePerDamage");
            _damage = Range(j, "damage");
            _push = j.Num("push");
            _pushRange = Range(j, "pushRange");
            _lift = j.Num("lift");
            _liftBase = j.Num("liftBase");
            _liftRange = Range(j, "liftRange");
            _stun = j.Num("stun");
            _forcePerStun = j.Num("forcePerStun");
            _maxStun = j.Num("maxStun");
            if (_forcePerDamage <= 0 || _forcePerStun <= 0) throw j.Error("forcePerDamage và forcePerStun phải dương");
            j.Done();
        }

        internal static double[] Range(Json j, string key)
        {
            double[] a = j.Numbers(key);
            return a != null && a.Length == 2 && a[0] <= a[1] ? a : throw j.Error("'" + key + "' phải là [nhỏ nhất, lớn nhất]");
        }

        static double Within(double v, double[] range) => DMath.Clamp(v, range[0], range[1]);

        public Blow BlowOf(double force, int dir, double factor = 1) =>
            new Blow(Within(force / _forcePerDamage, _damage) * factor, Element.Neutral,
            dir * Within(force * _push, _pushRange), -Within(_liftBase + force * _lift, _liftRange),
            DMath.Clamp(_stun + force / _forcePerStun, _stun, _maxStun));
    }

    /// <summary>Vết thương mà một đòn phép hay một cú va của game để lại trên thân: vùng ảnh hưởng và độ mạnh theo sát thương.</summary>
    public readonly struct WoundRule
    {
        public readonly double Radius, Base, PerDamage;

        internal WoundRule(Json j)
        {
            Radius = j.Num("radius");
            Base = j.Num("base");
            PerDamage = j.Num("perDamage");
            j.Done();
        }

        public double Power(double damage) => Base + damage * PerDamage;
    }

    /// <summary>Mọi số liệu của việc gắn cơ thể vào võ sĩ (Body/embody.json), kèm số liệu cơ thể của module Anatomy.</summary>
    public sealed class EmbodyDef
    {
        public readonly GameModel Model;
        public readonly BodyDef Body;
        public readonly HandRules Hands;
        public readonly DashRules Dash;
        public readonly BotRules Bots;
        public readonly double HandRadius, FootRadius, LimbCooldown, KickFactor;
        public readonly ImpactRules LimbBlow, ThrownBlow;
        public readonly double ThrownMinSpeed, ThrownImpact;
        public readonly double[] ThrownForce;
        public readonly WoundRule Burn, Soak, Crush;
        readonly Dictionary<string, FighterBody> _fighters = new Dictionary<string, FighterBody>();
        readonly FighterBody _other;
        readonly EffectBag[] _palms;

        public static EmbodyDef Load(IContentSource source, GameModel model) =>
            new EmbodyDef(Json.Parse(source.Read("Body/embody"), "Body/embody.json"), BodyDef.Load(source, model), model);

        EmbodyDef(Json root, BodyDef body, GameModel model)
        {
            Model = model;
            Body = body;
            foreach (KeyValuePair<string, Json> kv in root["fighters"].Members)
            {
                if (!Array.Exists(model.Characters, c => c.Key == kv.Key))
                    throw kv.Value.Error("characters.json không có '" + kv.Key + "'");
                _fighters.Add(kv.Key, ReadFighter(kv.Value));
            }
            _other = ReadFighter(root["others"]);
            Hands = new HandRules(root["hands"]);
            Dash = new DashRules(root["dash"]);
            Bots = new BotRules(root["bots"]);
            Json j = root["limbs"];
            HandRadius = j.Num("handRadius");
            FootRadius = j.Num("footRadius");
            LimbCooldown = j.Num("cooldown");
            KickFactor = j.Num("kick");
            LimbBlow = new ImpactRules(j["blow"]);
            j.Done();
            j = root["thrown"];
            ThrownMinSpeed = j.Num("minSpeed");
            ThrownImpact = j.Num("impact");
            ThrownForce = ImpactRules.Range(j, "force");
            ThrownBlow = new ImpactRules(j["blow"]);
            j.Done();
            j = root["wounds"];
            Burn = new WoundRule(j["burn"]);
            Soak = new WoundRule(j["soak"]);
            Crush = new WoundRule(j["crush"]);
            j.Done();
            _palms = new EffectBag[model.Elements.Length];
            foreach (Json p in root["palms"].Items)
            {
                _palms[(int)GameModel.ElementAt(p["element"])] = model.ReadBag(p["effects"]);
                p.Done();
            }
            if (_palms[(int)Element.Neutral] == null) throw root["palms"].Error("thiếu 'neutral': phép dùng cho hệ không có mục riêng");
            root.Done();
        }

        FighterBody ReadFighter(Json j)
        {
            var f = new FighterBody { Build = j.Str("build"), Palm = GameModel.ElementAt(j["palm"]) };
            if (!Body.HasBuild(f.Build)) throw j["build"].Error("builds.json không có thể hình '" + f.Build + "'");
            j.Done();
            return f;
        }

        /// <summary>Nhân vật chưa có mục riêng trong "fighters" thì dùng mục "others".</summary>
        public FighterBody Of(CharacterDef c) => _fighters.TryGetValue(c.Key, out FighterBody f) ? f : _other;
        public EffectBag PalmOf(Element e) => _palms[(int)e] ?? _palms[(int)Element.Neutral];
    }
}
