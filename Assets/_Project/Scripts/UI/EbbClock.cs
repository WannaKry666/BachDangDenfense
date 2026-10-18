using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Đồng hồ thắng cuộc giữa trên màn hình: NƯỚC RÚT SAU m:ss.
    ///
    /// Plan GameplayV2 mục G gọi đây là thứ quan trọng nhất trên màn hình.
    /// To, ở giữa, trong mặt đồng hồ trống đồng. Dưới 60 giây: đỏ son và
    /// đập theo nhịp. Lúc Nước Rút Lớn: đếm giây cọc còn xé.
    ///
    /// Đây là chỉ báo thuỷ triều DUY NHẤT trên HUD. Thước triều đứng cũ đã bỏ:
    /// triều chỉ rút một lần ở cuối trận nên thước đứng yên gần cả ván. Những
    /// gì thước còn nói được (diễn tập, cọc đang xé) nay nằm ở dòng nhãn.
    /// </summary>
    public sealed class EbbClock : MonoBehaviour
    {
        [SerializeField] TMP_Text timeText;
        [SerializeField] TMP_Text labelText;
        [SerializeField] Color calm = new(1f, 0.93f, 0.74f);
        [SerializeField] Color urgent = new(0.95f, 0.30f, 0.22f);
        [SerializeField] Color label = new(0.89f, 0.71f, 0.33f);

        WaveRunner waves;
        float baseSize;
        int shownSeconds = int.MinValue;   // dựng lại chuỗi chỉ khi số giây đổi — không cấp phát mỗi khung

        void Start()
        {
            waves = Object.FindFirstObjectByType<WaveRunner>();
            if (timeText != null) baseSize = timeText.fontSize;
        }

        void Update()
        {
            if (timeText == null) return;
            var director = MatchDirector.Instance;
            var tide = TideSystem.Instance;

            if (tide != null && tide.IsGreatEbb)
            {
                SetLabel(L.T("NƯỚC RÚT — CỌC ĐANG XÉ"));
                int remaining = Mathf.CeilToInt(tide.GreatEbbRemaining);
                if (shownSeconds != -1 - remaining)   // âm: phân biệt với đồng hồ đếm ngược
                {
                    shownSeconds = -1 - remaining;
                    timeText.text = remaining + "s";
                }
                Pulse(true);
                return;
            }

            float left = director != null ? director.SecondsUntilGreatEbb : 0f;
            int total = Mathf.CeilToInt(left);
            if (shownSeconds != total)
            {
                shownSeconds = total;
                timeText.text = (total / 60) + ":" + (total % 60).ToString("00");
            }

            if (tide != null && tide.IsRehearsal) SetLabel(L.T("DIỄN TẬP — NƯỚC RÚT NGẮN"));
            else if (waves != null && waves.WaitingForPlayer) SetLabel(L.T("CHỜ LỆNH RA QUÂN"));
            else SetLabel(L.T("NƯỚC RÚT SAU"));

            Pulse(left > 0f && left < 60f);
        }

        void SetLabel(string text)
        {
            if (labelText == null || labelText.text == text) return;
            labelText.text = text;
            labelText.color = label;
        }

        void Pulse(bool on)
        {
            if (!on)
            {
                timeText.color = calm;
                timeText.fontSize = baseSize;
                return;
            }
            // Đập theo giờ thật: nhịp trống không được chậm lại khi tua ×2.
            float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f)), 4f);
            timeText.color = Color.Lerp(urgent, Color.white, beat * 0.4f);
            timeText.fontSize = baseSize * (1f + 0.08f * beat);
        }
    }
}
