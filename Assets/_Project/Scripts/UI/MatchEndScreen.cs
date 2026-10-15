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
            if (restartButton != null) restartButton.onClick.AddListener(Restart);

            Subscribe();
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
                titleText.text = won ? "HẠM ĐỘI NAM HÁN TAN TRÊN BÃI CỌC" : LoseTitle();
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
                ? "HOẰNG THÁO THOÁT KHỎI BÃI CỌC"
                : "PHÒNG TUYẾN VỠ TRƯỚC KHI NƯỚC KỊP RÚT";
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

            string line = won
                ? "Giữ được " + flags + " lá cờ qua trọn " + total + " đợt."
                : "Vỡ ở đợt " + wave + "/" + total + ".";

            string best = ScoreStore.HasWon
                ? "Kỷ lục: thắng với " + ScoreStore.BestFlags + " lá cờ"
                : "Chưa thắng lần nào · đợt xa nhất " + ScoreStore.FurthestWave;

            return line + "\nQuân lương còn lại: " + supplies + "\n" + best;
        }

        void Restart()
        {
            // Trả tốc độ TRƯỚC khi nạp cảnh: timeScale sống qua chuyển cảnh.
            Core.GameSpeed.Reset();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
