using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;

namespace Battle.Elements
{
    /// <summary>
    /// Hàng đợi lệnh bấm/nhả nút. Nơi nào điều khiển nhân vật (chuột, mạng, file phát lại) thì xếp lệnh vào đây; mô phỏng thực
    /// hiện hết ở đầu khung kế tiếp, đúng thứ tự.
    /// </summary>
    public sealed class HandCommands
    {
        internal readonly List<HandCommand> Queue = new List<HandCommand>();

        public void Add(Entity actor, HandButton button, bool down, double x, double y) =>
            Queue.Add(new HandCommand { Actor = actor, Button = button, Down = down, X = x, Y = y });

        public void Clear() => Queue.Clear();
    }

    /// <summary>Đầu khung: chép ý định đi đứng của người chơi và thực hiện các lệnh bấm nút đã xếp hàng.</summary>
    sealed class CommandSystem : ISystem
    {
        readonly ElementsWorld _e;
        readonly HandCommands _c;

        public CommandSystem(ElementsWorld e, HandCommands c)
        {
            _e = e;
            _c = c;
        }

        public void Update(in Tick tick)
        {
            for (int n = 0; n < _e.Inputs.Count; n++)
            {
                Entity p = _e.Inputs[n];
                ref PlayerInput i = ref _e.Inputs.Get(p);
                _e.Actors.Intents.Get(p) = new MoveIntent { Left = i.Left, Right = i.Right, Jump = i.Jump, Up = i.Up };
            }
            foreach (HandCommand c in _c.Queue)
            {
                if (!_e.HandPool.Has(c.Actor)) continue;
                if (_e.Inputs.Has(c.Actor))
                {
                    ref PlayerInput i = ref _e.Inputs.Get(c.Actor);
                    i.PointerX = c.X;
                    i.PointerY = c.Y;
                }
                if (c.Down) _e.Hands.Press(c.Actor, c.Button); else _e.Hands.Release(c.Actor, c.Button);
            }
            _c.Queue.Clear();
        }
    }

    /// <summary>Bot quyết định đi đâu (chạy trong dây chuyền của module Nhân vật, đúng chỗ của bước ý định).</summary>
    sealed class BotWalkStage : IEntityStage
    {
        readonly ElementsWorld _e;
        public BotWalkStage(ElementsWorld e) { _e = e; }

        public bool Run(Entity p, in Tick tick)
        {
            ref Brain b = ref _e.Actors.Brains.Get(p);
            if (b.IsBot) _e.Actors.Intents.Get(p) = _e.Actors.Bout.Fighting && _e.HandPool.Has(p) ? _e.Bots.Walk(p, b.Opponent) : default;
            return true;
        }
    }

    // ---------------------------------------------------------------- dây chuyền của từng bàn tay
    public static class HandOrder { public const int Fight = 0, Player = 10, Bot = 20, Aim = 30, Keys = 40, Cooldown = 50, Kit = 60; }

    sealed class FightingStage : IEntityStage
    {
        readonly Bout _b;
        public FightingStage(Bout b) { _b = b; }
        public bool Run(Entity p, in Tick tick) => _b.Fighting;
    }

    /// <summary>Người chơi đổi hệ tại chỗ; chế độ luyện tập thì mana hồi nhanh.</summary>
    sealed class PlayerStage : IEntityStage
    {
        readonly ElementsWorld _e;
        public PlayerStage(ElementsWorld e) { _e = e; }

        public bool Run(Entity p, in Tick tick)
        {
            if (!_e.Inputs.Has(p) || !_e.Actors.IsAlive(p)) return true;
            ref PlayerInput i = ref _e.Inputs.Get(p);
            ref Energy n = ref _e.Actors.Energies.Get(p);
            if (i.FastMana)
            {
                n.Mana = DMath.Min(n.MaxMana, n.Mana + 55 * tick.Dt);
                CharacterDef d = _e.Actors.Characters.Get(p).Def;
                if (d.HasReserve) n.Reserve = DMath.Min(d.ReserveMax, n.Reserve + 40 * tick.Dt);
            }
            if (i.SwapTo >= 0) _e.SwapCharacter(p, _e.Model.Characters[i.SwapTo]);
            return true;
        }
    }

    sealed class BotStage : IEntityStage
    {
        readonly ElementsWorld _e;
        public BotStage(ElementsWorld e) { _e = e; }

        public bool Run(Entity p, in Tick tick)
        {
            if (_e.Actors.Brains.Get(p).IsBot) _e.Bots.Think(p, tick);
            return true;
        }
    }

    sealed class AimStage : IEntityStage
    {
        readonly ElementsWorld _e;
        public AimStage(ElementsWorld e) { _e = e; }

        public bool Run(Entity p, in Tick tick)
        {
            _e.Hands.Aim(p);
            return true;
        }
    }

    /// <summary>Phím F và Shift của người chơi (bot tự gọi hai động tác này trong lúc suy nghĩ).</summary>
    sealed class KeysStage : IEntityStage
    {
        readonly ElementsWorld _e;
        public KeysStage(ElementsWorld e) { _e = e; }

        public bool Run(Entity p, in Tick tick)
        {
            if (!_e.Inputs.Has(p) || !_e.Actors.IsAlive(p)) return true;
            PlayerInput i = _e.Inputs.Get(p);
            if (i.Melee) _e.Hands.Melee(p);
            if (i.Mobility) _e.Hands.Mobility(p);
            return true;
        }
    }

    sealed class CooldownStage : IEntityStage
    {
        readonly ElementsWorld _e;
        public CooldownStage(ElementsWorld e) { _e = e; }

        public bool Run(Entity p, in Tick tick)
        {
            ref Hand h = ref _e.HandPool.Get(p);
            if (h.MeleeCooldown > 0) h.MeleeCooldown = DMath.Max(0, h.MeleeCooldown - tick.Dt);
            if (h.MobilityCooldown > 0) h.MobilityCooldown = DMath.Max(0, h.MobilityCooldown - tick.Dt);
            if (!_e.Punches.Has(p)) return true;
            ref RecentPunch punch = ref _e.Punches.Get(p);
            punch.Left -= tick.Dt;
            if (punch.Left <= 0) _e.Punches.Remove(p);
            return true;
        }
    }

    /// <summary>Kit làm việc mỗi khung: nút đang giữ thì làm gì.</summary>
    sealed class KitStage : IEntityStage
    {
        readonly ElementsWorld _e;
        public KitStage(ElementsWorld e) { _e = e; }

        public bool Run(Entity p, in Tick tick)
        {
            if (!_e.Actors.IsAlive(p))
            {
                _e.Hands.LetGo(p, true);
                return false;
            }
            _e.KitOf(p)?.Hold(p, ref _e.HandPool.Get(p), tick);
            return true;
        }
    }

    /// <summary>Sau khi mọi tay đã góp lực: phân xử các cuộc giằng co.</summary>
    sealed class GripSystem : ISystem
    {
        readonly ElementsWorld _e;
        public GripSystem(ElementsWorld e) { _e = e; }

        public void Update(in Tick tick)
        {
            if (_e.Actors.Bout.Fighting) _e.Grip.Step(tick.Dt);
        }
    }
}
