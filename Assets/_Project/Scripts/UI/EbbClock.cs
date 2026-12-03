using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Đồng hồ giữa trên màn hình: khắc lậu trong lòng mặt trống đồng.
    ///
    /// Plan GameplayV2 mục G gọi đây là thứ quan trọng nhất trên màn hình.
    /// Nước trong bình tụt dần theo giờ tới lúc nước kiệt (đầu đợt 8); dưới đáy
    /// là hàng cọc, trồi lên theo số dải cọc đã lộ. Số m:ss nhỏ nằm trên mặt
    /// nước để ai cần đếm giây vẫn đọc được. Dưới 60 giây: số đỏ son, đập theo nhịp.
    ///
    /// Đây là chỉ báo thuỷ triều DUY NHẤT trên HUD. Thước triều đứng cũ đã bỏ:
    /// triều chỉ rút một lần ở cuối trận nên thước đứng yên gần cả ván — bình
    /// khắc lậu đo GIỜ chứ không đo mực triều thật, nên luôn chảy.
    ///
    /// Không hiện % máu kỳ hạm: thanh máu trên kỳ hạm đã nói việc đó (2026-10-27).
    /// </summary>
    public sealed class EbbClock : MonoBehaviour
    {
        [SerializeField] TMP_Text timeText;
        [SerializeField] TMP_Text labelText;
        [Tooltip("Khối nước trong bình — script kéo mép trên (anchorMax.y) theo mực nước.")]
        [SerializeField] RectTransform water;
        [Tooltip("Khung chứa hàng cọc, mọc từ đáy bình — script kéo mép trên theo số dải cọc đã trồi.")]
        [SerializeField] RectTransform stakes;
        [Tooltip("Ngọn cọc cao bao nhiêu phần lòng bình.")]
        [Range(0.1f, 0.6f)][SerializeField] float stakeTop = 0.34f;
        [Tooltip("Phần đáy bình dành cho chặng cuối (kỳ hạm đang tới bãi cọc).")]
        [Range(0f, 0.4f)][SerializeField] float finalStretch = 0.15f;
        [SerializeField] Color calm = new(1f, 0.93f, 0.74f);
        [SerializeField] Color urgent = new(0.95f, 0.30f, 0.22f);
        [SerializeField] Color label = new(0.89f, 0.71f, 0.33f);

        WaveRunner waves;
        float baseSize;
        int shownSeconds = int.MinValue;   // dựng lại chuỗi chỉ khi số giây đổi — không cấp phát mỗi khung

        // Bình khắc lậu: mực đích theo luật, mực hiện trôi tới đó cho mượt.
        float level = 1f, targetLevel = 1f;
        float stakeShown, targetStakes;
        float longestWait, longestApproach;   // giây dài nhất từng thấy — lấy làm "bình đầy"

        void Start()
        {
            waves = Object.FindFirstObjectByType<WaveRunner>();
            if (timeText != null) baseSize = timeText.fontSize;
        }

        void Update()
        {
            if (timeText == null) return;
            Tick();
            DrawVessel();
        }

        void Tick()
        {
            var director = MatchDirector.Instance;
            var tide = TideSystem.Instance;
            var state = director != null ? director.State : MatchState.Running;

            // Trận đã phân thắng thua: đồng hồ thôi đếm, bình giữ nguyên.
            if (state == MatchState.Won || state == MatchState.Lost)
            {
                SetLabel(state == MatchState.Won ? L.T("THẮNG") : L.T("THUA"));
                SetTime(int.MinValue + 4, "—");
                Pulse(false);
                return;
            }

            // Pha đóng cọc (phim): nước cạn, cọc phơi hết, chưa tính giờ.
            if (state == MatchState.Planting)
            {
                SetLabel(L.T("NƯỚC CẠN — ĐÓNG CỌC"));
                SetTime(int.MinValue + 1, "—");
                Pulse(false);
                Fill(tide != null ? tide.NormalizedLevel : 0f, AboveWater());
                return;
            }
            if (state == MatchState.Rising)
            {
                SetLabel(L.T("TRIỀU ĐANG LÊN — CỌC CHÌM"));
                SetTime(int.MinValue + 2, "~");
                Pulse(false);
                Fill(tide != null ? tide.NormalizedLevel : 1f, AboveWater());
                return;
            }

            // Kỳ hạm mắc cọc: số thành tiến độ áp mạn bắt Hoằng Tháo. Bình đã cạn.
            var wrecked = director != null ? director.WreckedFlagship : null;
            if (wrecked != null && !wrecked.IsCaptured)
            {
                SetLabel(L.T("ÁP MẠN BẮT HOẰNG THÁO"));
                int pct = Mathf.RoundToInt(wrecked.CaptureProgress * 100f);
                SetTime(-100000 - pct, pct + "%");
                Pulse(true);
                Fill(0f, 1f);
                return;
            }

            var flag = ActiveFlagship();
            bool boss = state == MatchState.BossPhase || state == MatchState.GreatEbb;

            // Kỳ hạm không máu (2026-10-26): đếm lúc nó tới Ô Nước Kiệt — cũng là lúc nước kiệt.
            // Chặng này là mấy giọt cuối dưới đáy bình (finalStretch).
            if (boss && flag != null && flag.NoHealth && !flag.Ship.IsApproaching && waves != null)
            {
                SetLabel(L.T("NƯỚC KIỆT SAU"));
                float speed = flag.Ship.Data != null ? Mathf.Max(0.01f, flag.Ship.Data.speed) : 1f;
                float metres = Mathf.Max(0f, waves.LowWaterProgress - flag.Ship.PathProgress) * flag.Ship.RouteLength;
                float left = metres / speed;
                int secs = Mathf.CeilToInt(left);
                SetTime(-500000 - secs, Clock(secs));
                Pulse(secs < 30);
                longestApproach = Mathf.Max(longestApproach, left);
                Fill(finalStretch * Fraction(left, longestApproach), 1f);
                return;
            }

            // Kỳ hạm có máu: thanh máu trên tàu đã kể chuyện máu — đồng hồ chỉ nói nó đang ở đâu.
            if (boss && flag != null && !flag.Ship.IsApproaching && flag.Ship.Health != null)
            {
                SetLabel(flag.IsTrapped ? L.T("TỔNG PHẢN CÔNG")
                       : director != null && director.FlagshipUnguarded ? L.T("KỲ HẠM KHÔNG CÓ CỌC CHẶN")
                       : L.T("KỲ HẠM CHƯA MẮC CỌC"));
                SetTime(int.MinValue + 5, "—");
                Pulse(flag.IsTrapped);
                Fill(0f, 1f);
                return;
            }
            if (boss)
            {
                SetLabel(L.T("HOẰNG THÁO SẮP VÀO SÔNG"));
                SetTime(int.MinValue + 3, "…");
                Pulse(true);
                Fill(finalStretch, 1f);
                return;
            }

            // Đợt 1–7: đếm ngược tới nước kiệt (đầu đợt 8). Bình chảy từ đầy xuống tới chặng cuối.
            float wait = director != null ? director.SecondsUntilLowWater : 0f;
            int total = Mathf.CeilToInt(wait);
            SetTime(total, Clock(total));
            longestWait = Mathf.Max(longestWait, wait);

            var field = StakeField.Existing;
            bool ebbing = tide != null && tide.StakeSeverity > 0f;
            if (tide != null && tide.IsRehearsal) SetLabel(L.T("DIỄN TẬP — NƯỚC RÚT NGẮN"));
            else if (waves != null && waves.WaitingForPlayer) SetLabel(L.T("CHỜ LỆNH RA QUÂN"));
            else if (ebbing && field != null)
                SetLabel(L.F("TRIỀU RÚT · CỌC TRỒI {0}/{1}", field.RevealedBands, field.BandCount));
            else SetLabel(L.F("HỒI {0} · NƯỚC KIỆT SAU", ActNumeral(waves != null ? waves.CurrentAct : 1)));

            Pulse(ebbing || (wait > 0f && wait < 60f));
            float revealed = ebbing && field != null && field.BandCount > 0 ? (float)field.RevealedBands / field.BandCount : 0f;
            Fill(Mathf.Lerp(finalStretch, 1f, Fraction(wait, longestWait)), revealed);
        }

        static Flagship ActiveFlagship()
        {
            var flagships = Flagship.Active;
            for (int i = 0; i < flagships.Count; i++)
            {
                var f = flagships[i];
                if (f != null && !f.IsSinking && f.Ship != null && f.Ship.IsAlive) return f;
            }
            return null;
        }

        /// <summary>Số hồi của con nước (docs/PLAN-Gameplay-BamSu-TD.md, mục 1).</summary>
        static string ActNumeral(int act) => act switch { 1 => "I", 2 => "II", _ => "III" };

        static string Clock(int secs) => (secs / 60) + ":" + (secs % 60).ToString("00");

        static float Fraction(float left, float longest) => longest > 0f ? Mathf.Clamp01(left / longest) : 1f;

        // ---------------------------------------------------------------- bình khắc lậu

        void Fill(float waterLevel, float stakesRisen)
        {
            targetLevel = Mathf.Clamp01(waterLevel);
            targetStakes = Mathf.Clamp01(stakesRisen);
        }

        /// <summary>Lúc cắm cọc và triều lên: cọc lộ đúng phần nằm trên mặt nước đang vẽ.</summary>
        float AboveWater() => Mathf.Clamp01((stakeTop - level) / stakeTop);

        void DrawVessel()
        {
            // Giờ thật: tua ×2 không làm nước giật.
            float k = 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime);
            level = Mathf.Lerp(level, targetLevel, k);
            stakeShown = Mathf.Lerp(stakeShown, targetStakes, k);
            if (water != null) water.anchorMax = new Vector2(1f, level);
            if (stakes != null) stakes.anchorMax = new Vector2(1f, stakeTop * stakeShown);
        }

        // ---------------------------------------------------------------- chữ

        void SetTime(int key, string text)
        {
            if (shownSeconds == key) return;
            shownSeconds = key;
            timeText.text = text;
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
