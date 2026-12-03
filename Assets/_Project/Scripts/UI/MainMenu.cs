using System.Collections;
using BachDang.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Màn mở game — màn tiêu đề kiểu Dynasty Warriors (PLAN-UXUI mục H1, H5).
    ///
    /// Ba nhịp, mỗi nhịp có việc:
    ///
    ///  1. TIÊU ĐỀ — cảnh sông Bạch Đằng lúc chiều vàng trôi chậm, tên game trên
    ///     vệt mực, "Nhấn phím bất kỳ". Người chơi nhìn thấy chiến trường trước
    ///     khi thấy một cái nút nào: đây là nơi trận đánh sẽ diễn ra.
    ///  2. MENU — Bắt đầu / Cài đặt / Thoát trượt vào bên trái, kèm một câu về
    ///     cơ chế lõi ("giết sớm là sai") và kỷ lục — lý do để chơi lại.
    ///  3. DÀN TRẬN — màn chờ khi nạp cảnh chơi. Cảnh nặng (rừng, núi, hạm đội),
    ///     nạp đồng bộ thì game đứng hình vài giây, người chơi tưởng treo. Nạp
    ///     nền + thanh lửa chạy theo tiến độ + một câu sử để đọc trong lúc chờ.
    ///
    /// Trả Time.timeScale về 1 khi vào menu: người chơi có thể vừa từ một trận
    /// đang tạm dừng bấm "Về menu chính", và timeScale sống qua chuyển cảnh.
    /// Quên trả thì bấm "Bắt đầu" xong ngồi nhìn bản đồ đóng băng.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField] Button playButton;
        [SerializeField] Button quitButton;
        [SerializeField] TMP_Text bestText;

        [Tooltip("Tên cảnh chơi.")]
        [SerializeField] string matchScene = "BachDang_Prototype";

        [Header("Màn tiêu đề")]
        [SerializeField] RectTransform backdrop;
        [SerializeField] CanvasGroup titleGroup;
        [SerializeField] CanvasGroup menuGroup;
        [SerializeField] TMP_Text pressText;

        [Tooltip("Nền phóng to bấy nhiêu và trôi qua lại — đủ để thấy cảnh sống, không đủ để chóng mặt.")]
        [SerializeField] float driftScale = 1.08f;
        [SerializeField] float driftSeconds = 40f;

        [Header("Màn dàn trận")]
        [SerializeField] CanvasGroup loadingGroup;
        [SerializeField] RectTransform loadingFill;
        [SerializeField] TMP_Text loadingTip;

        [Tooltip("Giữ màn dàn trận tối thiểu bấy nhiêu giây để kịp đọc câu sử.")]
        [SerializeField] float minLoadingSeconds = 2.5f;

        static readonly string[] Tips =
        {
            "Năm 938, Ngô Quyền đánh tan thuỷ quân Nam Hán trên sông Bạch Đằng, chấm dứt hơn một nghìn năm Bắc thuộc.",
            "Quân ta đóng cọc gỗ đầu bịt sắt xuống lòng sông. Triều lên, nước che kín cọc; triều rút, cọc trồi lên như một bức tường.",
            "Ngô Quyền cho thuyền nhẹ ra khiêu chiến lúc triều lên, giả thua để nhử hạm đội của Hoằng Tháo vào sâu bãi cọc.",
            "Kiều Công Tiễn giết Dương Đình Nghệ rồi cầu viện Nam Hán. Ngô Quyền kéo quân diệt Công Tiễn trước khi thuỷ quân Hoằng Tháo kịp sang.",
            "Quân ta bắt được Hoằng Tháo — con vua Nam Hán — và giết đi. Lưu Cung ở Hải Môn nghe tin, rút quân về nước.",
            "Bãi cọc đã cắm sẵn từ trước trận. Triều cao thì cọc chìm; từ đợt 6 triều rút dần, cọc trồi lên — nước càng cạn, cọc xé càng mạnh.",
            "Tháp dựng cạnh lau sậy là phục binh: bắn ngay như tháp thường, tới lúc triều rút thì phục kích, bắn mạnh gấp bội.",
            "Thuyền nhẹ khiêu chiến rồi giả thua, dụ giặc vào sâu: thuyền nào nằm quá bãi cọc lúc triều rút là sa bẫy — thưởng gấp đôi.",
            "Kỳ hạm mắc cọc thì quân ta tự tổng phản công: thuyền ta áp mạn, giữ đủ lâu là bắt được Hoằng Tháo.",
            "Kỳ hạm Hoằng Tháo chỉ bị trầy xước và không ai chặn nổi. Tới Ô Nước Kiệt thì nước cạn, nó mắc cọc. Mất hết cờ mới là thua.",
            "Nhấn Space để tạm dừng mà vẫn xây được. Nhấn G để gọi đợt sớm và nhận thêm quân lương."
        };

        const float MenuStep = 84f;   // khoảng cách giữa hai nút menu
        const float MenuLift = 60f;   // đẩy cả khối menu lên cho vừa sáu nút

        enum Phase { Title, Menu, Loading }
        Phase phase = Phase.Title;
        float phaseTime;
        Vector2 menuHome;

        void Start()
        {
            Core.GameSpeed.Reset();

            if (playButton != null) playButton.onClick.AddListener(Play);
            if (quitButton != null) quitButton.onClick.AddListener(Quit);
            UIBuild.ClickSound(playButton);
            UIBuild.ClickSound(quitButton);

            // Nút cài đặt chen giữa "Bắt đầu" và "Thoát", cách đều như hai nút kia.
            if (playButton != null && quitButton != null)
            {
                float gap = ((RectTransform)playButton.transform).anchoredPosition.y
                          - ((RectTransform)quitButton.transform).anchoredPosition.y;
                // Sáu nút với nấc gốc thì dòng kỷ lục rơi khỏi đáy màn hình — khép
                // nấc lại (nút cao 78) và đẩy cả khối lên một chút.
                float step = Mathf.Abs(gap) > 1f ? Mathf.Min(Mathf.Abs(gap), MenuStep) : 70f;
                var quitRect = (RectTransform)quitButton.transform;
                float quitBefore = quitRect.anchoredPosition.y;
                quitRect.anchoredPosition = new Vector2(quitRect.anchoredPosition.x,
                    ((RectTransform)playButton.transform).anchoredPosition.y - step);
                float quitStart = quitRect.anchoredPosition.y;

                // Mỗi nút mới vào chỗ "Thoát" rồi đẩy nó xuống một nấc, nên thứ tự
                // gọi là thứ tự hiện: Bắt đầu · Độ khó · Cài đặt · Điều khiển · Giới thiệu · Thoát.
                AttachDifficulty(step);
                SettingsPanel.Attach(quitButton, step, null);
                ControlsPanel.Attach(quitButton, step, null);
                CreditsPanel.Attach(quitButton, step, null);

                // Dòng kỷ lục (và biểu tượng cờ) đặt sẵn trong cảnh, canh theo bố
                // cục cũ bốn nút: "Thoát" bị đẩy hai nấc gốc khỏi chỗ đặt trong cảnh.
                // Dời chúng theo đúng quãng chênh giữa vị trí "Thoát" cũ và mới.
                float oldQuit = quitBefore - 2f * Mathf.Abs(gap);
                float moved = quitRect.anchoredPosition.y - oldQuit;
                foreach (Transform child in quitRect.parent)
                {
                    if (child.GetComponent<Button>() != null) continue;
                    var r = (RectTransform)child;
                    if (r.anchoredPosition.y < quitStart) r.anchoredPosition += new Vector2(0f, moved);
                }

                if (menuGroup != null)
                    ((RectTransform)menuGroup.transform).anchoredPosition += new Vector2(0f, MenuLift);
            }

            ShowBest();
            ScoreStore.Cleared += ShowBest;

            if (menuGroup != null) menuHome = ((RectTransform)menuGroup.transform).anchoredPosition;
            SetGroup(titleGroup, 0f, false);
            SetGroup(menuGroup, 0f, false);
            SetGroup(loadingGroup, 0f, false);
        }

        void OnDestroy() => ScoreStore.Cleared -= ShowBest;

        /// <summary>
        /// Nút "Độ khó: Thường" — bấm để xoay vòng Dễ → Thường → Khó. Một nút
        /// xoay vòng thay cho một bảng chọn riêng: ba lựa chọn thì không đáng
        /// thêm một màn hình, và người chơi thấy ngay mức đang chọn trên menu.
        /// Kỷ lục bên dưới đổi theo, vì mỗi độ khó giữ kỷ lục riêng.
        /// </summary>
        void AttachDifficulty(float step)
        {
            var button = SettingsPanel.AttachButton(quitButton, step, null, "Nut Do Kho", "");
            if (button == null) return;

            var label = button.GetComponentInChildren<TMP_Text>(true);
            void Redraw()
            {
                if (label != null) label.text = L.F("Độ khó: {0}", DifficultySettings.Label(DifficultySettings.Current));
            }

            button.onClick.AddListener(() =>
            {
                DifficultySettings.Current = (Difficulty)(((int)DifficultySettings.Current + 1) % 3);
                Redraw();
                ShowBest();
            });
            Redraw();
        }

        void ShowBest()
        {
            if (bestText == null) return;
            string level = "(" + DifficultySettings.Label(DifficultySettings.Current) + ") ";
            bestText.text = level + (ScoreStore.HasWon
                ? L.F("Kỷ lục: thắng với {0}/{1} lá cờ · {2}/3 sao",
                      ScoreStore.BestFlags, ScoreStore.StartingFlags, ScoreStore.BestStars)
                : ScoreStore.FurthestWave > 0
                    ? L.F("Đợt xa nhất: {0}/{1} — chưa thắng lần nào", ScoreStore.FurthestWave, ScoreStore.WaveCount)
                    : L.T("Chưa chơi lần nào"));
        }

        static void SetGroup(CanvasGroup g, float alpha, bool interactive)
        {
            if (g == null) return;
            g.alpha = alpha;
            g.interactable = interactive;
            g.blocksRaycasts = interactive;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            phaseTime += dt;
            Drift();

            switch (phase)
            {
                case Phase.Title:
                    // Tiêu đề hiện dần trong 1,2 s; chữ "nhấn phím" chờ thêm một nhịp mới hiện.
                    SetGroup(titleGroup, Mathf.SmoothStep(0f, 1f, phaseTime / 1.2f), false);
                    if (pressText != null)
                    {
                        float show = Mathf.Clamp01((phaseTime - 1.2f) / 0.5f);
                        pressText.alpha = show * (0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 3f));
                    }
                    if (phaseTime > 0.4f && AnyInput()) EnterMenu();
                    break;

                case Phase.Menu:
                    // Menu trượt từ trái vào và hiện dần.
                    float k = Mathf.SmoothStep(0f, 1f, phaseTime / 0.35f);
                    SetGroup(menuGroup, k, k > 0.9f);
                    if (menuGroup != null)
                        ((RectTransform)menuGroup.transform).anchoredPosition = menuHome + new Vector2(-60f * (1f - k), 0f);
                    if (pressText != null) pressText.alpha = Mathf.Max(0f, pressText.alpha - dt * 4f);
                    break;
            }
        }

        void Drift()
        {
            if (backdrop == null) return;
            float t = Time.unscaledTime / Mathf.Max(1f, driftSeconds) * Mathf.PI * 2f;
            float s = Mathf.Lerp(driftScale, driftScale + 0.03f, 0.5f + 0.5f * Mathf.Sin(t * 0.5f));
            backdrop.localScale = new Vector3(s, s, 1f);
            backdrop.anchoredPosition = new Vector2(Mathf.Sin(t) * 28f, Mathf.Cos(t * 0.7f) * 10f);
        }

        static bool AnyInput()
        {
            var keys = Keyboard.current;
            if (keys != null && keys.anyKey.wasPressedThisFrame) return true;
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) return true;
            var pad = Gamepad.current;
            return pad != null && (pad.startButton.wasPressedThisFrame || pad.buttonSouth.wasPressedThisFrame);
        }

        void EnterMenu()
        {
            phase = Phase.Menu;
            phaseTime = 0f;
            // Chọn sẵn "Bắt đầu": người dùng bàn phím / tay cầm bấm Enter là vào trận.
            if (playButton != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(playButton.gameObject);
        }

        void Play()
        {
            if (phase == Phase.Loading) return;
            if (loadingGroup == null) { SceneManager.LoadScene(matchScene); return; }
            StartCoroutine(LoadMatch());
        }

        IEnumerator LoadMatch()
        {
            phase = Phase.Loading;
            SetGroup(menuGroup, menuGroup != null ? menuGroup.alpha : 0f, false);
            if (loadingTip != null) loadingTip.text = L.T(Tips[Random.Range(0, Tips.Length)]);
            SetFill(0f);

            // Màn mực phủ lên trước, rồi mới bắt đầu nạp — khung hình đầu tiên của
            // việc nạp cảnh thường khựng, khựng sau tấm mực thì không ai thấy.
            // Lớp mực hơi trong để cảnh sông mờ lộ ra — nên tiêu đề và menu phải
            // lui đi cùng lúc, không thì chúng hiện mờ chồng lên chữ dàn trận.
            float titleFrom = titleGroup != null ? titleGroup.alpha : 0f;
            float menuFrom = menuGroup != null ? menuGroup.alpha : 0f;
            for (float t = 0f; t < 0.3f; t += Time.unscaledDeltaTime)
            {
                float k = t / 0.3f;
                SetGroup(loadingGroup, k, true);
                SetGroup(titleGroup, titleFrom * (1f - k), false);
                SetGroup(menuGroup, menuFrom * (1f - k), false);
                if (pressText != null) pressText.alpha = 0f;
                yield return null;
            }
            SetGroup(loadingGroup, 1f, true);
            SetGroup(titleGroup, 0f, false);
            SetGroup(menuGroup, 0f, false);

            float started = Time.unscaledTime;
            var op = SceneManager.LoadSceneAsync(matchScene);
            if (op == null) yield break;
            op.allowSceneActivation = false;

            // Phim tranh mở đầu kể bối cảnh 930–938 (docs/KICHBAN-LongTieng.md) — cảnh trận nạp ngầm phía sau.
            bool storyDone = false;
            StoryPlayer.Play(StoryPlayer.Intro, () => storyDone = true);
            while (!storyDone) yield return null;
            started = Time.unscaledTime - minLoadingSeconds * 0.7f;   // xem phim xong rồi thì đừng bắt chờ màn tải lâu

            float shown = 0f;
            while (true)
            {
                // Unity dừng ở 0,9 khi chưa cho kích hoạt cảnh — coi 0,9 là đầy.
                float real = Mathf.Clamp01(op.progress / 0.9f);
                float minimum = Mathf.Clamp01((Time.unscaledTime - started) / minLoadingSeconds);
                shown = Mathf.MoveTowards(shown, Mathf.Min(real, Mathf.Max(minimum, 0.15f)), Time.unscaledDeltaTime * 1.5f);
                SetFill(shown);
                if (real >= 1f && minimum >= 1f && shown >= 0.999f) break;
                yield return null;
            }
            op.allowSceneActivation = true;
        }

        void SetFill(float ratio)
        {
            if (loadingFill == null || loadingFill.parent is not RectTransform track) return;
            loadingFill.sizeDelta = new Vector2(track.rect.width * ratio, loadingFill.sizeDelta.y);
        }

        void Quit()
        {
#if UNITY_EDITOR
            // Trong Editor thì Application.Quit không làm gì, phải tắt play mode.
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
