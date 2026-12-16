using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using Battle.Numerics;

namespace Battle.Bosses
{
    /// <summary>MODULE CHẾ ĐỘ ĐÁNH BOSS — cắm vào Match như một chế độ chơi.</summary>
    public sealed class BossFightModule : IEngineModule
    {
        public string Name => "boss-fight";
        public IReadOnlyList<string> Requires { get; } = new[] { "boss", "modes" };

        public void Install(ModuleContext ctx) => ctx.Resource<Match>()
            .Register(MatchMode.Boss, ctx.Provide(new BossFight(ctx.Resource<BossWorld>())));
    }

    /// <summary>
    /// Một người chơi đối đầu một boss trong hang. Cũng chơi ngược lại được: bạn lái boss, nhân vật bạn chọn do bot cầm.
    /// </summary>
    public sealed class BossFight : IMatchMode
    {
        readonly BossWorld _w;
        readonly ActorWorld _a;

        internal BossFight(BossWorld w)
        {
            _w = w;
            _a = w.Elements.Actors;
        }

        public double RestartSeconds => _w.Catalog.Fight.RestartSeconds;
        /// <summary>Boss của ván đang chơi (None ngoài chế độ đánh boss).</summary>
        public Entity Boss => _w.Bosses.Count > 0 ? _w.Bosses[0] : Entity.None;

        BossDef Chosen(MatchSetup s) => _w.Catalog.Find(s.Boss) ?? _w.Catalog.Bosses[0];

        public void Start(Match match)
        {
            MatchSetup s = match.Setup;
            FightRules r = _w.Catalog.Fight;
            match.Build(r.Arena);
            BossDef def = Chosen(s);
            Entity hero = s.PilotBoss
                ? match.Bot(_a.Model.Character(s.Player), r.PlayerX, 1, 0, 0, "BOT", _a.Model.Modes.SlotColors[0])
                : match.PlacePlayer(r.PlayerX);
            double x = r.BossX - def.W / 2;
            double y = def.Body.Hangs ? r.HangY : _w.Elements.Matter.Cells.SurfaceBelow((int)r.BossX, 120) - def.H;
            Entity boss = _w.Spawn(def, x, y, def.DifficultyIndex(s.Difficulty));
            match.Names.Add(boss, new Nameplate { Label = "", Color = def.SlotColor });
            match.Face(hero, boss);
            if (s.PilotBoss)
                _w.SetPilot(boss, true, new BossPilot { AimX = _a.Bodies.Get(boss).Cx, AimY = _a.Bodies.Get(boss).Cy, Radius = 11 });
        }

        public string Judge(Match match)
        {
            Entity boss = Boss;
            bool bossUp = _a.IsAlive(boss), heroUp = false;
            for (int n = 0; n < _a.Characters.Count; n++) heroUp |= _a.Characters[n] != boss && _a.IsAlive(_a.Characters[n]);
            BossText t = _w.Of(boss).Def.Text;
            return !heroUp ? match.Setup.PilotBoss ? "Boss của bạn đã thắng!" : t.PlayerDown : !bossUp ? t.Defeated : null;
        }
    }

    /// <summary>
    /// Game đầy đủ: vật chất, nhân vật, năm hệ, các chế độ chơi và boss. Client Unity, bộ test và công cụ xem trước đều ráp ở
    /// đây. Module của riêng bạn đưa vào <c>more</c>.
    /// </summary>
    public static class FullGame
    {
        public static Engine Create(IContentSource content, params IEngineModule[] more) =>
            Create(BossCatalog.Load(content, GameModel.Load(content)), more);

        public static Engine Create(BossCatalog catalog, params IEngineModule[] more)
        {
            var modules = new List<IEngineModule> { new BossModule(catalog), new BossFightModule() };
            modules.AddRange(more);
            return BattleEngine.Create(catalog.Model, modules.ToArray());
        }
    }
}
