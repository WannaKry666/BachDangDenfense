using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Màn hình kết thúc trận.
    ///
    /// MatchDirector đã phát StateChanged từ tuần 3 nhưng chưa từng có ai nghe:
    /// trận kết thúc thì màn hình đứng im, người chơi không biết mình vừa thắng
    /// hay thua, chỉ thấy địch ngừng xuất hiện.
    ///
    /// Hai điều đáng nói:
    ///
    ///  · DỪNG GAME bằng timeScale = 0. Không dừng thì thuỷ triều vẫn lên
    ///    xuống và tháp vẫn bắn sau lưng bảng kết quả, trông như game chưa
    ///    nhận ra nó đã kết thúc.
    ///  · TRẢ LẠI timeScale trước khi nạp lại cảnh. Time.timeScale là biến
    ///    toàn cục sống qua chuyển cảnh — quên trả thì bấm "Chơi lại" xong
    ///    ngồi nhìn một bản đồ đóng băng.
    /// </summary>
    public sealed class MatchEndScreen : MonoBehaviour
    {
        [SerializeField] RectTransform panel;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text summaryText;
        [SerializeField] Button restartButton;
        [SerializeField] string menuScene = "MainMenu";

        [Tooltip("Khoảng cách từ giữa bảng tới tâm mỗi nút khi hai nút đứng cạnh nhau.")]
        [SerializeField] float buttonOffset = 140f;

        [Header("Màu tiêu đề")]
        [SerializeField] Color winColor = new(0.55f, 0.78f, 0.45f);
        [SerializeField] Color loseColor = new(0.85f, 0.35f, 0.28f);

        MatchDirector director;
        bool shown;

        /// <summary>Bảng kết quả đang hiện. Menu tạm dừng hỏi để khỏi chồng lên.</summary>
        public bool IsShown => shown;

        void Start()
        {
            if (panel != null) panel.gameObject.SetActive(false);
            if (restartButton != null)
            {
                restartButton.onClick.AddListener(Restart);
                AddMenuButton();
                UIBuild.ClickSound(restartButton);
            }

            Subscribe();
        }

        /// <summary>
        /// Nút "Về menu chính" nhân bản từ nút Chơi lại, cùng kiểu với nó, đứng
        /// cạnh nhau: Chơi lại bên trái, Về menu bên phải.
        /// </summary>
        void AddMenuButton()
        {
            var menu = Instantiate(restartButton, restartButton.transform.parent);
            menu.name = "Nut Ve Menu";
            menu.onClick = new Button.ButtonClickedEvent();
            menu.onClick.AddListener(ToMenu);
            UIBuild.ClickSound(menu);

            var label = menu.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = L.T("Về menu chính");

            var restartRect = (RectTransform)restartButton.transform;
            var menuRect = (RectTransform)menu.transform;
            menuRect.anchoredPosition = restartRect.anchoredPosition + new Vector2(buttonOffset, 0f);
            restartRect.anchoredPosition -= new Vector2(buttonOffset, 0f);
        }

        void OnDestroy()
        {
            if (director != null) director.StateChanged -= OnStateChanged;
        }

        void Update()
        {
            // MatchDirector có thể khởi tạo sau UI; thử nối lại cho tới khi được.
            if (director == null) Subscribe();
        }

        void Subscribe()
        {
            var found = MatchDirector.Instance;
            if (found == null || found == director) return;

            director = found;
            director.StateChanged += OnStateChanged;

            // Bắt trường hợp trận đã kết thúc trước khi kịp nối.
            OnStateChanged(director.State);
        }

        void OnStateChanged(MatchState state)
        {
            if (shown) return;
            if (state != MatchState.Won && state != MatchState.Lost) return;

            shown = true;
            Show(state == MatchState.Won);
        }

        void Show(bool won)
        {
            RecordScore(won);

            if (panel != null) panel.gameObject.SetActive(true);

            if (titleText != null)
            {
                titleText.text = won ? L.T("HẠM ĐỘI NAM HÁN TAN TRÊN BÃI CỌC") : LoseTitle();
                titleText.color = won ? winColor : loseColor;
            }

            if (summaryText != null) summaryText.text = Summary(won);

            Time.timeScale = 0f;
        }

        /// <summary>
        /// Có hai kiểu thua hoàn toàn khác nhau, và nói gộp thành "phòng tuyến
        /// vỡ" là bỏ phí cơ hội dạy duy nhất còn lại.
        ///
        ///  · HẾT CỜ giữa chừng — người chơi không cầm cự nổi. Phải cho họ biết
        ///    còn thiếu bao lâu nữa là tới nước rút; đó chính là thứ khiến người
        ///    ta bấm Chơi lại.
        ///  · KỲ HẠM THOÁT — nước đã rút nhưng bãi cọc không đủ sức giữ nó.
        ///    Bài học khác hẳn: lần sau nhớ gia cố bãi cọc.
        /// </summary>
        string LoseTitle()
        {
            var tide = BachDang.Core.TideSystem.Instance;
            bool afterEbb = tide != null && (tide.IsGreatEbb || tide.NormalizedLevel < 0.2f);

            return afterEbb
                ? L.T("HOẰNG THÁO THOÁT KHỎI BÃI CỌC")
                : L.T("PHÒNG TUYẾN VỠ TRƯỚC KHI NƯỚC KỊP RÚT");
        }

        /// <summary>
        /// Ghi kỷ lục TRƯỚC khi dựng dòng tóm tắt, để câu "kỷ lục cũ" trong
        /// tóm tắt đọc ra con số đã cập nhật chứ không phải con số cũ.
        /// </summary>
        void RecordScore(bool won)
        {
            var economy = EconomySystem.Instance;
            var waves = director != null ? director.Waves : null;

            int flags = economy != null ? economy.Flags : 0;
            int wave = waves != null ? Mathf.Max(waves.CurrentWaveIndex + 1, 0) : 0;

            if (waves != null && economy != null)
                ScoreStore.RecordMatchSize(waves.WaveCount, economy.StartingFlags);

            ScoreStore.Record(won, flags, won && waves != null ? waves.WaveCount : wave);
        }

        string Summary(bool won)
        {
            var economy = EconomySystem.Instance;
            var waves = director != null ? director.Waves : null;

            int flags = economy != null ? economy.Flags : 0;
            int supplies = economy != null ? economy.Supplies : 0;
            int wave = waves != null ? Mathf.Max(waves.CurrentWaveIndex + 1, 0) : 0;
            int total = waves != null ? waves.WaveCount : 0;

            // Chữ "sao" chứ không dùng ký tự ★: font Be Vietnam Pro không có
            // glyph đó và TMP chưa có font dự phòng — sẽ hiện ô vuông.
            int stars = ScoreStore.StarsFor(won, flags, economy != null ? economy.StartingFlags : ScoreStore.StartingFlags);
            string line = won
                ? L.F("Giữ được {0} lá cờ qua trọn {1} đợt — {2}/3 sao.", flags, total, stars)
                : L.F("Vỡ ở đợt {0}/{1}.", wave, total);

            string best = L.F("Độ khó {0} · {1}", DifficultySettings.Label(DifficultySettings.Current), ScoreStore.HasWon
                ? L.F("Kỷ lục: thắng với {0} lá cờ ({1}/3 sao)", ScoreStore.BestFlags, ScoreStore.BestStars)
                : L.F("Chưa thắng lần nào · đợt xa nhất {0}", ScoreStore.FurthestWave));

            return line + "\n" + L.F("Quân lương còn lại: {0}", supplies) + "\n" + best;
        }

        void Restart()
        {
            // Trả tốc độ TRƯỚC khi nạp cảnh: timeScale sống qua chuyển cảnh.
            Core.GameSpeed.Reset();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void ToMenu()
        {
            Core.GameSpeed.Reset();
            SceneManager.LoadScene(menuScene);
        }
    }
}
