using Battle.Actors;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;

namespace Battle.Modes
{
    /// <summary>
    /// Bộ module chuẩn của game. Unity, server, bộ test và công cụ xem trước đều ráp engine ở đây để chắc chắn chạy cùng một thứ.
    /// </summary>
    public static class BattleEngine
    {
        /// <param name="extra">Module thêm vào (vũ khí, thân giải phẫu, boss…). Thứ tự không quan trọng, EngineBuilder tự sắp
        /// theo phụ thuộc.</param>
        public static Engine Create(GameModel model, params IEngineModule[] extra)
        {
            EngineBuilder b = new EngineBuilder().Add(new MatterModule(model)).Add(new ActorsModule()).Add(new ElementsModule())
                .Add(new ModesModule());
            foreach (IEngineModule m in extra) b.Add(m);
            return b.Build();
        }
    }
}
