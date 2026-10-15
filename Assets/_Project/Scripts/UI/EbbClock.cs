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
    /// Plan GameplayV2 mục G gọi đây là thứ quan trọng nhất trên màn hình,
    /// vậy mà trước đây nó là dòng chữ NHỎ NHẤT, nằm dưới đáy thước triều.
    /// Nay to, ở giữa, trong mặt đồng hồ trống đồng. Dưới 60 giây: đỏ son và
    /// đập theo nhịp. Lúc Nước Rút Lớn: đếm giây cọc còn xé.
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
                SetLabel("NƯỚC ĐANG RÚT");
                timeText.text = Mathf.CeilToInt(tide.GreatEbbRemaining) + "s";
                Pulse(true);
                return;
            }

            float left = director != null ? director.SecondsUntilGreatEbb : 0f;
            int total = Mathf.CeilToInt(left);
            timeText.text = (total / 60) + ":" + (total % 60).ToString("00");

            if (waves != null && waves.WaitingForPlayer) SetLabel("CHỜ LỆNH RA QUÂN");
            else SetLabel("NƯỚC RÚT SAU");

            Pulse(left > 0f && left < 60f);
        }

        void SetLabel(string text)
        {
            if (labelText == null) return;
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
