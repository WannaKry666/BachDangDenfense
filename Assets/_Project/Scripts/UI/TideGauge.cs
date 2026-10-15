using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Thước triều — thứ quan trọng nhất trên màn hình.
    ///
    /// Nghiệm thu tuần 6 chỉ có một câu: người chưa nghe ai giải thích phải tự
    /// hiểu cơ chế thuỷ triều trong hai phút. Cả giao diện này tồn tại vì câu đó.
    ///
    /// Bốn quyết định, và đều không phải chuyện thẩm mỹ:
    ///
    ///  · DỰNG ĐỨNG, không phải đồng hồ tròn. Mực nước là chuyển động theo trục
    ///    đứng. Thước đứng khớp với thứ người chơi thấy ngoài sông, đồng hồ tròn
    ///    bắt họ dịch nghĩa thêm một lần.
    ///  · NGƯỠNG 40% VẼ RÕ THÀNH VẠCH. Đây là con số duy nhất quyết định thắng
    ///    thua. Ẩn nó đi là bắt người chơi đoán.
    ///  · ĐỔI MÀU KHI QUA NGƯỠNG, không chỉ đổi chữ. Người chơi đang nhìn mặt
    ///    sông chứ không nhìn thước; chuyển màu bắt được bằng khoé mắt.
    ///  · NÓI THẲNG CỌC ĐANG LÀM GÌ. "Triều 38%" là dữ liệu, "CỌC ĐANG GIẾT" là
    ///    thông tin. Người chơi cần cái thứ hai.
    /// </summary>
    public sealed class TideGauge : MonoBehaviour
    {
        [Header("Thành phần")]
        [SerializeField] RectTransform fill;
        [SerializeField] RectTransform thresholdMark;
        [SerializeField] Image fillImage;
        [SerializeField] TMP_Text levelText;
        [SerializeField] TMP_Text phaseText;
        [SerializeField] TMP_Text stakeText;
        [SerializeField] Image stakeChip;
        [SerializeField] TMP_Text countdownText;

        [Header("Màu")]
        [SerializeField] Color highColor = new(0.30f, 0.55f, 0.72f);
        [SerializeField] Color lowColor = new(0.78f, 0.45f, 0.20f);
        [SerializeField] Color chipOn = new(0.72f, 0.32f, 0.16f);
        [SerializeField] Color chipOff = new(0.24f, 0.26f, 0.28f);

        float height;
        float countdownBaseSize;
        string countdownShown;

        void Awake()
        {
            if (fill != null && fill.parent is RectTransform track)
                height = track.rect.height;

            if (countdownText != null)
            {
                countdownBaseSize = countdownText.fontSize;
                countdownText.enableAutoSizing = false;
                countdownText.textWrappingMode = TextWrappingModes.NoWrap;
            }
        }

        void Update()
        {
            var tide = TideSystem.Instance;
            if (tide == null) return;

            float level = tide.NormalizedLevel;
            bool active = tide.StakesActive;

            if (fill != null)
                fill.sizeDelta = new Vector2(fill.sizeDelta.x, height * level);

            if (thresholdMark != null && tide.Profile != null)
                thresholdMark.anchoredPosition = new Vector2(
                    thresholdMark.anchoredPosition.x, height * tide.Profile.stakeThreshold);

            if (fillImage != null)
                fillImage.color = active ? lowColor : highColor;

            if (levelText != null)
                levelText.text = Mathf.RoundToInt(level * 100f) + "%";

            if (phaseText != null)
                phaseText.text = PhaseName(tide.Phase);

            if (stakeChip != null)
                stakeChip.color = active ? chipOn : chipOff;

            if (stakeText != null)
                stakeText.text = active ? "CỌC ĐANG XÉ" : "CỌC CHỜ NƯỚC RÚT";

            UpdateCountdown(tide, active);
            if (countdownText != null && countdownBaseSize > 0) FitCountdown();
        }

        /// <summary>
        /// Đếm ngược tới NƯỚC RÚT LỚN — đồng hồ thắng cuộc.
        ///
        /// Đây là con số quan trọng nhất trên màn hình, và là thứ duy nhất giữ
        /// cho tám phút cầm cự có nghĩa. Người chơi không cần biết mực nước là
        /// bao nhiêu phần trăm; họ cần biết CÒN PHẢI SỐNG THÊM BAO LÂU.
        ///
        /// Đọc từ MatchDirector chứ không tự tính: lịch các đợt nằm ở đó, nên
        /// chỉ nơi đó mới biết con số thật. Đồng hồ nói dối một lần là người
        /// chơi hết tin nó mãi mãi.
        /// </summary>
        void UpdateCountdown(TideSystem tide, bool active)
        {
            if (countdownText == null) return;

            var countdown = countdownText.rectTransform;

            if (tide.IsGreatEbb)
            {
                countdownText.text = "NƯỚC ĐANG RÚT — " + Mathf.CeilToInt(tide.GreatEbbRemaining) + "s";
                countdownText.color = lowColor;
                countdown.localScale = Vector3.one;
                return;
            }

            var director = MatchDirector.Instance;
            if (director == null)
            {
                countdownText.text = string.Empty;
                return;
            }

            if (tide.IsRehearsal)
            {
                countdownText.text = "DIỄN TẬP — NƯỚC RÚT NGẮN";
                countdownText.color = lowColor;
                countdown.localScale = Vector3.one;
                return;
            }

            float left = director.SecondsUntilGreatEbb;
            int minutes = Mathf.FloorToInt(left / 60f);
            int seconds = Mathf.CeilToInt(left - minutes * 60f);
            if (seconds == 60) { minutes++; seconds = 0; }

            countdownText.text = WaveLabel(director) + "  ·  NƯỚC RÚT SAU " + minutes + ":" + seconds.ToString("00");

            // Dưới một phút thì đổi màu và đập nhẹ theo nhịp. Người chơi đang
            // nhìn mặt sông chứ không nhìn đồng hồ; chuyển màu và chuyển động
            // bắt được bằng khoé mắt.
            bool urgent = left <= 60f;
            if (urgent)
            {
                float beat = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f);
                countdownText.color = Color.Lerp(lowColor, Color.white, beat * 0.35f);
                countdown.localScale = Vector3.one * (1f + 0.06f * beat);
            }
            else
            {
                countdownText.color = Color.white;
                countdown.localScale = Vector3.one;
            }
        }

        /// <summary>
        /// Dòng đếm ngược nay mang thêm "ĐỢT x/8 ·" nên dài gần gấp đôi. Co cỡ
        /// chữ cho vừa đúng một dòng trong ô cũ — tự xuống dòng thì "SAU 8:07"
        /// rơi xuống dưới khung thước, còn tràn thì chữ lòi ra ngoài thước.
        /// Chỉ tính lại khi chữ đổi, tức mỗi giây một lần.
        /// </summary>
        void FitCountdown()
        {
            if (countdownText.text == countdownShown) return;
            countdownShown = countdownText.text;

            countdownText.fontSize = countdownBaseSize;
            float room = countdownText.rectTransform.rect.width;
            float need = countdownText.preferredWidth;
            if (need > room && need > 0f)
                countdownText.fontSize = Mathf.Max(9f, Mathf.Floor(countdownBaseSize * room / need));
        }

        /// <summary>"ĐỢT 3/8" — hoặc "CHUẨN BỊ" trước khi đợt đầu vào sông.</summary>
        static string WaveLabel(MatchDirector director)
        {
            var waves = director.Waves;
            if (waves == null || waves.CurrentWaveIndex < 0) return "CHUẨN BỊ";
            return "ĐỢT " + (waves.CurrentWaveIndex + 1) + "/" + waves.WaveCount;
        }

        static string PhaseName(TidePhase phase) => phase switch
        {
            TidePhase.High => "TRIỀU CAO",
            TidePhase.Falling => "NƯỚC ĐANG RÚT",
            TidePhase.Low => "NƯỚC KIỆT",
            TidePhase.Rising => "NƯỚC ĐANG LÊN",
            _ => phase.ToString()
        };
    }
}
