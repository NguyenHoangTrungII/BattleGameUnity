using UnityEngine;

namespace Battle.Client
{
    /// <summary>
    /// Bấm Play ở scene nào cũng vào game: scene chưa có <see cref="BattleGame"/> thì tạo một cái. Muốn tự xếp scene thì đặt sẵn
    /// component BattleGame lên một GameObject, đoạn này sẽ tự nhường. Không muốn tự chạy thì thêm BATTLE_NO_BOOTSTRAP vào
    /// Project Settings ▸ Player ▸ Scripting Define Symbols.
    /// </summary>
    static class BattleBootstrap
    {
#if !BATTLE_NO_BOOTSTRAP
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Run()
        {
            if (Object.FindAnyObjectByType<BattleGame>() != null) return;
            new GameObject("Battle Game").AddComponent<BattleGame>();
        }
#endif
    }
}
