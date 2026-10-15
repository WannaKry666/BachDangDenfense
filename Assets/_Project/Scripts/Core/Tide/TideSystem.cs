using System;
using UnityEngine;

namespace BachDang.Core
{
    /// <summary>
    /// Nguồn chân lý duy nhất về thuỷ triều. Mặt nước, cọc, giao diện và âm thanh
    /// đều đọc từ đây — tuyệt đối không để nơi nào khác tự tính mực nước.
    /// </summary>
    public sealed class TideSystem : MonoBehaviour
    {
        public static TideSystem Instance { get; private set; }

        [SerializeField] TideProfile profile;
        [SerializeField] bool running = true;

        float elapsed;
        TidePhase phase = TidePhase.High;
        float previousLevel;

        /// <summary>Mực nước chuẩn hoá, 0 = nước kiệt, 1 = đỉnh triều.</summary>
        public float NormalizedLevel { get; private set; } = 1f;

        public TidePhase Phase => phase;
        public TideProfile Profile => profile;

        /// <summary>Cao độ Y của mặt nước trong thế giới.</summary>
        public float WaterY => profile == null
            ? 0f
            : Mathf.Lerp(profile.waterYAtLow, profile.waterYAtHigh, NormalizedLevel);

        /// <summary>Cọc có đang lộ ra và gây sát thương hay không.</summary>
        public bool StakesActive => profile != null && NormalizedLevel < profile.stakeThreshold;

        /// <summary>
        /// 0 ngay tại ngưỡng, 1 khi nước kiệt hoàn toàn.
        /// Dùng để nội suy sát thương của cọc theo độ nông của nước.
        /// </summary>
        public float StakeSeverity => profile == null
            ? 0f
            : Mathf.InverseLerp(profile.stakeThreshold, 0f, NormalizedLevel);

        /// <summary>Tiến độ trong chu kỳ hiện tại, 0..1.</summary>
        public float CycleProgress => profile == null
            ? 0f
            : Mathf.Repeat(elapsed / profile.cycleSeconds + profile.startPhase, 1f);

        // ĐÃ GỠ: SecondsUntilStakeChange — giải ngược công thức cos để biết còn
        // bao lâu nữa cọc bật/tắt. Nó chỉ có nghĩa khi triều còn cắt qua ngưỡng
        // cọc mỗi chu kỳ. Nay triều dập dềnh giữa idleFloor (0.55) và 1, không
        // bao giờ chạm ngưỡng 0.40, nên hàm ấy vĩnh viễn đếm tới một mốc không
        // bao giờ đến. Đồng hồ người chơi cần bây giờ là
        // MatchDirector.SecondsUntilGreatEbb.

        public event Action<TidePhase> PhaseChanged;
        public event Action<float> LevelChanged;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (profile == null)
            {
                Debug.LogError("[TideSystem] Chưa gán TideProfile. Hệ thống triều sẽ đứng yên.", this);
                enabled = false;
                return;
            }

            Recalculate();
            previousLevel = NormalizedLevel;
            phase = EvaluatePhase(0f);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (!running || profile == null) return;

            // Nước Rút Lớn chạy đồng hồ riêng và đè lên chu kỳ triều.
            if (greatEbbTimer > 0f)
            {
                greatEbbTimer -= Time.deltaTime;
                previousLevel = NormalizedLevel;
                Recalculate();
                LevelChanged?.Invoke(NormalizedLevel);

                var ebbPhase = EvaluatePhase(NormalizedLevel - previousLevel);
                if (ebbPhase != phase)
                {
                    phase = ebbPhase;
                    PhaseChanged?.Invoke(phase);
                }
                return;
            }

            elapsed += Time.deltaTime;
            if (rehearsalTimer > 0f) rehearsalTimer -= Time.deltaTime;
            previousLevel = NormalizedLevel;
            Recalculate();

            LevelChanged?.Invoke(NormalizedLevel);

            var next = EvaluatePhase(NormalizedLevel - previousLevel);
            if (next != phase)
            {
                phase = next;
                PhaseChanged?.Invoke(phase);
            }
        }

        void Recalculate()
        {
            // Nước Rút Lớn đè lên mọi thứ: nó là kịch bản, không phải chu kỳ.
            if (greatEbbTimer > 0f)
            {
                float elapsedInEbb = GreatEbbDuration - greatEbbTimer;
                NormalizedLevel = elapsedInEbb < profile.greatEbbFall
                    ? Mathf.Lerp(profile.idleFloor, 0f, elapsedInEbb / profile.greatEbbFall)
                    : 0f;
                return;
            }

            // Bình thường: dập dềnh giữa idleFloor và 1, KHÔNG BAO GIỜ chạm
            // ngưỡng cọc. Suốt 8 đợt, bãi cọc chỉ là một lời hứa nằm dưới nước.
            float theta = CycleProgress * Mathf.PI * 2f;
            float wave = 0.5f + 0.5f * Mathf.Cos(theta);
            NormalizedLevel = Mathf.Lerp(profile.idleFloor, 1f, wave);

            // Diễn tập: kéo mực nước khỏi chu kỳ xuống một lúc rồi thả về.
            if (rehearsalTimer > 0f)
                NormalizedLevel = Mathf.Lerp(NormalizedLevel, rehearsalLevel, RehearsalDepth());
        }

        // ---- nước rút diễn tập (đợt 1) ----

        float rehearsalTimer;
        float rehearsalFall, rehearsalHold, rehearsalRise, rehearsalLevel;

        float RehearsalDuration => rehearsalFall + rehearsalHold + rehearsalRise;

        /// <summary>
        /// Một lần nước rút NGẮN để dạy cơ chế cọc, đang diễn ra.
        ///
        /// Khác Nước Rút Lớn ở chỗ quan trọng: IsGreatEbb vẫn là false. Cọc
        /// đâm mỗi thuyền một nhát như triều rút thường, không xé liên tục, và
        /// trận không chuyển sang cao trào. Người chơi chỉ được XEM một lần thứ
        /// sẽ xảy ra ở phút thứ tám.
        /// </summary>
        public bool IsRehearsal => rehearsalTimer > 0f && greatEbbTimer <= 0f;

        /// <summary>Đã có ít nhất một lần diễn tập xong trong trận này.</summary>
        public bool RehearsalDone { get; private set; }

        /// <summary>
        /// Rút nước tạm thời xuống targetLevel: xuống trong fall giây, giữ hold
        /// giây, lên lại trong rise giây. Không có tác dụng khi đang Nước Rút Lớn.
        /// </summary>
        public void TriggerRehearsalEbb(float fall, float hold, float rise, float targetLevel = 0.1f)
        {
            if (profile == null || IsGreatEbb) return;

            rehearsalFall = Mathf.Max(0.1f, fall);
            rehearsalHold = Mathf.Max(0f, hold);
            rehearsalRise = Mathf.Max(0.1f, rise);
            rehearsalLevel = Mathf.Clamp01(targetLevel);
            rehearsalTimer = RehearsalDuration;
            RehearsalDone = true;
        }

        /// <summary>0 = mực nước theo chu kỳ, 1 = đã xuống tới đáy diễn tập.</summary>
        float RehearsalDepth()
        {
            float t = RehearsalDuration - rehearsalTimer;
            if (t < rehearsalFall) return Mathf.SmoothStep(0f, 1f, t / rehearsalFall);
            t -= rehearsalFall;
            if (t < rehearsalHold) return 1f;
            t -= rehearsalHold;
            return Mathf.SmoothStep(1f, 0f, t / rehearsalRise);
        }

        float greatEbbTimer;

        float GreatEbbDuration =>
            profile == null ? 0f : profile.greatEbbFall + profile.greatEbbHold;

        /// <summary>Nước Rút Lớn đang diễn ra — cọc chuyển sang chế độ xé liên tục.</summary>
        public bool IsGreatEbb => greatEbbTimer > 0f;

        /// <summary>Giây còn lại của Nước Rút Lớn. 0 nếu chưa bắt đầu hoặc đã xong.</summary>
        public float GreatEbbRemaining => Mathf.Max(0f, greatEbbTimer);

        /// <summary>
        /// Gọi Nước Rút Lớn — cao trào của cả trận đấu.
        ///
        /// MatchDirector gọi khi đợt boss kết thúc. Gọi hai lần không cộng dồn:
        /// lần sau chỉ gia hạn nếu còn dài hơn phần đang chạy.
        /// </summary>
        public void TriggerGreatEbb()
        {
            if (profile == null) return;

            greatEbbTimer = Mathf.Max(greatEbbTimer, GreatEbbDuration);

            previousLevel = NormalizedLevel;
            Recalculate();
            LevelChanged?.Invoke(NormalizedLevel);
        }

        /// <summary>
        /// Kéo Nước Rút Lớn tới sớm — quân lệnh "Quyết chiến Bạch Đằng" dùng hàm này.
        /// Không có tác dụng nếu nước đã rút rồi.
        /// </summary>
        public void HastenGreatEbb()
        {
            if (!IsGreatEbb) TriggerGreatEbb();
        }

        TidePhase EvaluatePhase(float delta)
        {
            if (NormalizedLevel < profile.stakeThreshold) return TidePhase.Low;
            if (NormalizedLevel >= profile.highThreshold) return TidePhase.High;
            return delta < 0f ? TidePhase.Falling : TidePhase.Rising;
        }

        // ĐÃ GỠ: ForceLowTide() và HoldLow() — nhảy tới điểm nước kiệt của chu kỳ
        // rồi giữ ở đó. Cả hai vô hại về mặt biên dịch nhưng ÂM THẦM SAI từ khi
        // triều không còn chạm ngưỡng cọc: ForceLowTide đưa nước về idleFloor
        // (0.55), vẫn trên ngưỡng 0.40, nên cọc không thức và hàm trông như
        // không làm gì. Thứ thay thế chúng là TriggerGreatEbb() / HastenGreatEbb().

        public void SetRunning(bool value) => running = value;
    }
}
