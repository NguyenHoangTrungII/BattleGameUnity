using System.IO;
using Battle.Client;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Battle.Client.Editor
{
    /// <summary>
    /// Lần đầu mở dự án: tạo scene Assets/Scenes/Battle.unity, đưa vào danh sách build và đặt vài cài đặt Player. Chỉ chạy khi chưa có
    /// scene đó; muốn làm lại thì vào menu Battle.
    /// </summary>
    [InitializeOnLoad]
    static class BattleSetup
    {
        const string ScenePath = "Assets/Scenes/Battle.unity";

        static BattleSetup()
        {
            if (Application.isBatchMode || File.Exists(ScenePath)) return;
            EditorApplication.delayCall += () => {
                if (!File.Exists(ScenePath) && !EditorApplication.isPlayingOrWillChangePlaymode) Create();
            };
        }

        [MenuItem("Battle/Tạo lại scene Battle")]
        static void Create()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Battle Game").AddComponent<BattleGame>();
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            ApplyPlayerSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("Đã tạo " + ScenePath + ". Bấm Play để vào game.");
        }

        [MenuItem("Battle/Đặt lại cài đặt Player")]
        static void ApplyPlayerSettings()
        {
            PlayerSettings.productName = "Battle";
            PlayerSettings.defaultScreenWidth = 1440;
            PlayerSettings.defaultScreenHeight = 810;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
        }

        [MenuItem("Battle/Mở thư mục nội dung (JSON)")]
        static void OpenContent()
        {
            EditorUtility.RevealInFinder(Path.GetFullPath("Packages/com.battlegame.model/Resources/Battle/characters.json"));
        }
    }
}
