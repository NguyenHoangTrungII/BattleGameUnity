using System.Collections.Generic;
using Battle.BodyView;
using Battle.Bosses;
using Battle.BossView;
using Battle.Embody;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using Battle.View;
using Battle.Weapons;
using Battle.WeaponView;
using Battle.Wield;

namespace Battle.Game
{
    /// <summary>
    /// Toàn bộ dữ liệu của game, đã nạp và kiểm tra. Gõ sai ở đâu thì <see cref="Load"/> ném ContentException chỉ đúng chỗ đó.
    /// </summary>
    public sealed class GameContent
    {
        /// <summary>Vật chất, hệ, nhân vật, kỹ năng, sân đấu; đã gồm nhân vật và trạng thái của boss.</summary>
        public readonly GameModel Model;
        public readonly BossCatalog Bosses;
        public readonly EmbodyDef Bodies;
        public readonly WeaponCatalog Weapons;

        GameContent(BossCatalog bosses, EmbodyDef bodies, WeaponCatalog weapons)
        {
            Model = bosses.Model;
            Bosses = bosses;
            Bodies = bodies;
            Weapons = weapons;
        }

        public static GameContent Load(IContentSource source)
        {
            BossCatalog bosses = BossCatalog.Load(source, GameModel.Load(source));
            return new GameContent(bosses, EmbodyDef.Load(source, bosses.Model), WeaponCatalog.Load(source, bosses.Model));
        }
    }

    /// <summary>
    /// GAME ĐẦY ĐỦ: mọi module mô phỏng và mọi phần hiển thị, ráp ở một chỗ. Client Unity, bộ test và công cụ xem trước đều lấy
    /// engine ở đây nên chắc chắn chạy cùng một thứ. Có module mới thì thêm vào đây.
    /// </summary>
    public static class FullGame
    {
        public static Engine Create(IContentSource source, params IEngineModule[] more) => Create(GameContent.Load(source), more);

        public static Engine Create(GameContent content, params IEngineModule[] more)
        {
            var modules = new List<IEngineModule> { new BossModule(content.Bosses), new BossFightModule(),
                new EmbodyModule(content.Bodies), new WieldModule(content.Weapons) };
            modules.AddRange(more);
            return BattleEngine.Create(content.Model, modules.ToArray());
        }

        public static BattleView CreateView(Engine engine) => new BattleView(engine, new BossOverlay(engine), new BodyOverlay(engine),
            new WeaponOverlay(engine));
    }
}
