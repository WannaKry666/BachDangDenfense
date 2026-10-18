using UnityEditor;
using UnityEditor.SceneManagement;

namespace BachDang.EditorTools
{
    /// <summary>
    /// Nút Play trong Editor mặc định chạy cảnh đang mở — đang sửa bản đồ mà bấm
    /// Play là vào thẳng trận, bỏ qua màn tiêu đề. Bản build thì luôn mở cảnh
    /// đầu tiên trong Build Settings (MainMenu); công cụ này cho Editor làm y vậy.
    ///
    /// Muốn test thẳng màn chơi: bỏ tick "BachDang/Play từ Main Menu".
    /// Cảnh đang mở vẫn được giữ nguyên, thoát Play là quay về đúng cảnh đó.
    /// </summary>
    [InitializeOnLoad]
    static class PlayFromMainMenu
    {
        const string MenuPath = "BachDang/Play từ Main Menu";
        const string PrefKey = "BachDang.PlayFromMainMenu";

        static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        static PlayFromMainMenu() => EditorApplication.delayCall += Apply;

        [MenuItem(MenuPath)]
        static void Toggle()
        {
            Enabled = !Enabled;
            Apply();
        }

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }

        static void Apply()
        {
            SceneAsset start = null;
            if (Enabled)
            {
                foreach (var s in EditorBuildSettings.scenes)
                {
                    if (!s.enabled) continue;
                    start = AssetDatabase.LoadAssetAtPath<SceneAsset>(s.path);
                    if (start != null) break;
                }
            }
            EditorSceneManager.playModeStartScene = start;
        }
    }
}
