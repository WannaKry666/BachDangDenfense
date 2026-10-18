using BachDang.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BachDang.UI
{
    /// <summary>
    /// Dịch chữ đặt sẵn trong cảnh (nút menu, tiêu đề, nhãn HUD) ngay khi cảnh nạp.
    ///
    /// Chữ dựng bằng code thì tự gọi L.T; còn chữ gõ thẳng vào cảnh hay prefab
    /// thì không ai gọi cả. Thay vì gắn một component dịch lên từng ô chữ ở hai
    /// cảnh, quét một lượt mọi TMP_Text lúc cảnh vừa nạp — chạy sau Awake,
    /// trước Start, nên UI dựng trong Start vẫn đè lên bằng chữ đã dịch của nó.
    /// </summary>
    static class SceneTranslator
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (L.Current == Language.Vietnamese) return;

            foreach (var root in scene.GetRootGameObjects())
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                string translated = L.T(text.text);
                if (!ReferenceEquals(translated, text.text)) text.text = translated;
            }
        }
    }
}
