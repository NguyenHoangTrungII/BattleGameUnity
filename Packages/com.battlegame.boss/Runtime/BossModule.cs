using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;
using Battle.State;

namespace Battle.Bosses
{
    /// <summary>
    /// MODULE BOSS — nhân vật nhiều chi bằng pixel thật, có pha máu, đòn theo bước và người lái. Cắm vào Actors qua cổng IActorDriver và
    /// vào Vật chất qua cổng IHeldCells; hai module đó không biết boss là gì.
    /// </summary>
    public sealed class BossModule : IEngineModule
    {
        /// <summary>Bản chụp: đọc sau nhân vật, khối và đạn; trước luật ván đấu.</summary>
        const int StateOrder = 85;
        readonly BossCatalog _catalog;
        public BossModule(BossCatalog catalog) { _catalog = catalog; }
        public string Name => "boss";
        public IReadOnlyList<string> Requires { get; } = new[] { "elements" };

        public void Install(ModuleContext ctx)
        {
            if (ctx.Resource<GameModel>() != _catalog.Model)
                throw new InvalidOperationException("Engine phải được dựng bằng BossCatalog.Model (bản dữ liệu đã có nhân vật và trạng thái của boss)");
            var w = new BossWorld(ctx.World, ctx.Resource<ElementsWorld>(), _catalog);
            ctx.Provide(w);
            w.Elements.Matter.Ports.Held.Add(w.Driver);
            ctx.AddState(StateOrder, new BossesSection(w, ctx.Resource<StateRefs>()));
        }
    }

    sealed class BossesSection : IStateSection
    {
        readonly BossWorld _w;
        readonly StateRefs _refs;

        public BossesSection(BossWorld w, StateRefs refs)
        {
            _w = w;
            _refs = refs;
        }

        public string Name => "bosses";

        public void Write(StateWriter w)
        {
            w.I32(_w.Bosses.Count, "#");
            var s = new StateSync(w);
            for (int n = 0; n < _w.Bosses.Count; n++)
            {
                Entity e = _w.Bosses[n];
                BossState b = _w.Of(e);
                w.Enter("boss" + n);
                w.I32(_refs.Body(e), "body");
                w.Str(b.Def.Id);
                w.I32(Array.IndexOf(b.Def.Difficulties, b.Difficulty), "difficulty");
                bool piloted = _w.Pilots.Has(e);
                w.Bool(piloted, "piloted");
                if (piloted)
                {
                    BossPilot q = _w.Pilots.Get(e);
                    Pilot(s, b.Def, ref q);
                }
                _w.Sync(b, s, _refs);
                w.Leave();
            }
            w.I32(_w.Captives.Count, "captives#");
            for (int n = 0; n < _w.Captives.Count; n++)
            {
                w.I32(_refs.Body(_w.Captives[n]), "captive");
                w.I32(_w.Captives.Get(_w.Captives[n]).Keys, "keys");
            }
        }

        public void Read(StateReader r)
        {
            var s = new StateSync(r);
            for (int n = r.I32(); n > 0; n--)
            {
                Entity e = _refs.Body(r.I32());
                string id = r.Str();
                BossDef def = _w.Catalog.Find(id)
                    ?? throw new InvalidOperationException("Bản chụp có boss '" + id + "' mà game này không có");
                int difficulty = r.I32();
                if (r.Bool())
                {
                    var q = new BossPilot();
                    Pilot(s, def, ref q);
                    _w.Pilots.Add(e, q);
                }
                _w.Restore(e, def, difficulty, s, _refs);
            }
            for (int n = r.I32(); n > 0; n--) _w.Captives.Add(_refs.Body(r.I32()), new Captive { Keys = r.I32() });
        }

        static void Pilot(StateSync s, BossDef def, ref BossPilot q)
        {
            s.F64(ref q.DirX, "dirX");
            s.F64(ref q.DirY, "dirY");
            s.F64(ref q.AimX, "aimX");
            s.F64(ref q.AimY, "aimY");
            s.F64(ref q.Radius, "radius");
            s.Bool(ref q.Primary, "primary");
            s.Bool(ref q.Secondary, "secondary");
            s.Bool(ref q.Melee, "melee");
            s.Bool(ref q.Mobility, "mobility");
            int want = q.Want == null ? -1 : q.Want.Index;
            s.I32(ref want, "want");
            q.Want = want < 0 ? null : def.Moves[want];
            s.F64(ref q.WantTime, "wantT");
            s.Bool(ref q.Cancel, "cancel");
            s.Bool(ref q.IgnoreCooldown, "ignoreCd");
        }
    }
}
