using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Menu tạm dừng: tiếp tục, chơi lại, về menu chính.
    ///
    /// Phím Esc đã có hai chỗ dùng trước nó — bỏ chọn tháp đang cầm, và đóng
    /// vòng nút công trình. Esc phải huỷ THỨ CỤ THỂ NHẤT trước; mở menu
    /// là việc cuối cùng khi không còn gì để huỷ. Người chơi đang rê bóng mờ
    /// mà bấm Esc lại nhảy ra menu thì lần sau họ không dám bấm Esc nữa.
    ///
    /// Không tự mở khi trận đã kết thúc: bảng thắng/thua đã chiếm màn hình và
    /// cũng đã đặt timeScale = 0, chồng thêm menu là hai lớp cùng dừng game rồi
    /// giành nhau lúc trả tốc độ.
    /// </summary>
    public sealed class PauseMenu : MonoBehaviour
    {
        [SerializeField] RectTransform panel;
        [SerializeField] Button resumeButton;
        [SerializeField] Button restartButton;
        [SerializeField] Button menuButton;
        [SerializeField] TMP_Text bestText;

        [Header("Nhường phím Esc")]
        [SerializeField] BuildRing buildRing;
        [SerializeField] TowerInspector inspector;
        [SerializeField] MatchEndScreen endScreen;

        [Tooltip("Tên cảnh menu chính.")]
        [SerializeField] string menuScene = "MainMenu";

        bool paused;

        /// <summary>Menu tạm dừng đang mở — nút tốc độ không được nhả cú dừng của nó.</summary>
        public bool IsOpen => paused;

        void Start()
        {
            if (buildRing == null) buildRing = Object.FindFirstObjectByType<BuildRing>();
            if (inspector == null) inspector = Object.FindFirstObjectByType<TowerInspector>();
            if (endScreen == null) endScreen = Object.FindFirstObjectByType<MatchEndScreen>();

            if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
            if (restartButton != null) restartButton.onClick.AddListener(AskRestart);
            if (menuButton != null) menuButton.onClick.AddListener(AskToMenu);
            UIBuild.ClickSound(resumeButton);
            UIBuild.ClickSound(restartButton);
            UIBuild.ClickSound(menuButton);

            if (menuButton != null)
            {
                var box = menuButton.transform.parent as RectTransform;
                var settings = SettingsPanel.Attach(menuButton, 78f, box);
                ControlsPanel.Attach(settings, 78f, box);
            }

            if (panel != null) panel.gameObject.SetActive(false);

            Core.ScoreStore.Cleared += ShowBest;
        }

        void OnDestroy() => Core.ScoreStore.Cleared -= ShowBest;

        void ShowBest()
        {
            if (bestText != null) bestText.text = BestLine();
        }

        void Update()
        {
            var keys = Keyboard.current;
            if (keys == null || !keys.escapeKey.wasPressedThisFrame) return;
            Escape();
        }

        /// <summary>
        /// Làm đúng việc phím Esc làm với menu — để nút "Esc" trên HUD gọi chung,
        /// người chơi chỉ dùng chuột vẫn mở / đóng được menu tạm dừng.
        /// </summary>
        public void Escape()
        {
            // Bảng điều khiển nằm trên cùng: Esc thuộc về nó (nó tự đóng).
            if (ControlsPanel.IsOpen || ControlsPanel.ClosedFrame == Time.frameCount) return;

            // Esc đóng thứ trên cùng trước: hộp hỏi và bảng cài đặt nằm đè lên menu tạm dừng.
            if (ConfirmDialog.IsOpen) { ConfirmDialog.Close(); return; }
            if (SettingsPanel.IsOpen) { SettingsPanel.Close(); return; }
            if (paused) { Resume(); return; }

            if (endScreen != null && endScreen.IsShown) return;
            // Đang chiếu phim (HUD bị ẩn) thì Esc là bỏ qua phim, không mở menu.
            if (BachDang.Gameplay.MatchDirector.CinematicBusy) return;
            // Esc phải huỷ thứ CỤ THỂ NHẤT trước; mở menu là việc cuối cùng.
            if (BachDang.Gameplay.PointerArbiter.MenuOpen) return;
            if (BuildRing.EscapeConsumedFrame == Time.frameCount) return;
            if (BachDang.Gameplay.CommanderAbilities.EscapeConsumedFrame == Time.frameCount) return;
            if (inspector != null && inspector.IsBusy) return;

            Pause();
        }

        void Pause()
        {
            paused = true;
            if (panel != null) panel.gameObject.SetActive(true);
            ShowBest();

            // Đè một lớp dừng; tốc độ người chơi chọn vẫn nằm nguyên trong GameSpeed.
            Core.GameSpeed.Hold();
        }

        void Resume()
        {
            paused = false;
            if (panel != null) panel.gameObject.SetActive(false);

            // Nhả lớp của mình. Màn kết thúc (nếu đã hiện) vẫn giữ lớp của nó nên game
            // không chạy tiếp sau lưng bảng thắng; còn không thì về đúng tốc độ người chơi chọn.
            Core.GameSpeed.Release();
        }

        /// <summary>Chơi lại cũng là bỏ ván đang đánh: hỏi lại như nút về menu.</summary>
        void AskRestart()
        {
            ConfirmDialog.Ask(restartButton,
                Core.L.T("Chơi lại từ đầu?"),
                Core.L.T("Trận đang đánh sẽ bị bỏ, mọi tiến trình của ván này sẽ mất."),
                Core.L.T("Chơi lại"),
                Core.L.T("Ở lại"),
                Restart);
        }

        void Restart()
        {
            // Trả tốc độ trước khi nạp: timeScale sống qua chuyển cảnh.
            Core.GameSpeed.Reset();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        /// <summary>
        /// Về menu giữa trận là bỏ ván: hỏi lại trước khi đi, mặc định là ở lại.
        /// </summary>
        void AskToMenu()
        {
            ConfirmDialog.Ask(menuButton,
                Core.L.T("Về menu chính?"),
                Core.L.T("Trận đang đánh sẽ bị bỏ, mọi tiến trình của ván này sẽ mất."),
                Core.L.T("Về menu"),
                Core.L.T("Ở lại"),
                ToMenu);
        }

        void ToMenu()
        {
            Core.GameSpeed.Reset();
            SceneManager.LoadScene(menuScene);
        }

        static string BestLine() =>
            Core.ScoreStore.HasWon
                ? Core.L.F("Kỷ lục: thắng với {0} lá cờ", Core.ScoreStore.BestFlags)
                : Core.L.F("Chưa thắng lần nào · đợt xa nhất {0}", Core.ScoreStore.FurthestWave);
    }
}
