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

        /// <summary>
        /// Cao độ Y của mặt nước trong thế giới. Không kẹp: mực cắm cọc
        /// (plantingLevel) được phép âm — nước lúc cắm cọc cạn hơn cả nước kiệt
        /// của Nước Rút Lớn, để người chơi thấy rõ lòng sông.
        /// </summary>
        public float WaterY => profile == null
            ? 0f
            : Mathf.LerpUnclamped(profile.waterYAtLow, profile.waterYAtHigh, NormalizedLevel);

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
        // cọc mỗi chu kỳ. Nay triều dập dềnh giữa idleFloor (0.65) và 1, không
        // bao giờ chạm ngưỡng 0.40, nên hàm ấy vĩnh viễn đếm tới một mốc không
        // bao giờ đến. Đồng hồ người chơi cần bây giờ là
        // MatchDirector.SecondsUntilLowWater.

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
            if (!running || profile == null || frozen) return;

            elapsed += Time.deltaTime;
            if (rehearsalTimer > 0f) rehearsalTimer -= Time.deltaTime;
            if (riseTimer > 0f) riseTimer -= Time.deltaTime;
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
            // Pha cắm cọc: nước cạn đứng yên, cả lòng sông lộ ra.
            if (holdingLow)
            {
                NormalizedLevel = profile.plantingLevel;
                return;
            }

            // Con nước kịch bản: mực nước do lịch đợt quyết định (3 hồi).
            if (profile.scripted && scriptedLevel != null)
            {
                // Cho phép xuống tới mực cắm cọc (âm): đợt 8 nước kiệt như lúc cắm cọc.
                float target = Mathf.Clamp(scriptedLevel(), Mathf.Min(0f, profile.plantingLevel), 1f);
                NormalizedLevel = riseTimer > 0f
                    ? Mathf.Lerp(riseFrom, target, Mathf.SmoothStep(0f, 1f, 1f - riseTimer / riseDuration))
                    : target;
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

        // ---- con nước kịch bản ----

        Func<float> scriptedLevel;
        bool holdingLow;
        float riseTimer, riseDuration = 1f, riseFrom;

        /// <summary>Đang giữ nước cạn cho pha cắm cọc.</summary>
        public bool IsHoldingLow => holdingLow;

        /// <summary>Đang dâng từ mức cắm cọc lên đầu hồi I.</summary>
        public bool IsRising => riseTimer > 0f && !holdingLow;

        /// <summary>
        /// Nguồn mực nước theo lịch (0..1). MatchDirector gắn
        /// WaveRunner.ScriptedTideLevel vào đây; Core không biết gì về đợt.
        /// </summary>
        public void SetScript(Func<float> source)
        {
            scriptedLevel = source;
            Recalculate();
            LevelChanged?.Invoke(NormalizedLevel);
        }

        /// <summary>Giữ nước cạn (pha cắm cọc trước trận).</summary>
        public void HoldLow()
        {
            if (profile == null) return;
            holdingLow = true;
            riseTimer = 0f;
            Recalculate();
            LevelChanged?.Invoke(NormalizedLevel);
        }

        /// <summary>Thôi giữ cạn: nước dâng mượt về mực kịch bản trong <paramref name="seconds"/> giây.</summary>
        public void ReleaseLow(float seconds)
        {
            if (!holdingLow) return;
            holdingLow = false;
            StartRise(seconds);
        }

        void StartRise(float seconds)
        {
            riseFrom = NormalizedLevel;
            riseDuration = Mathf.Max(0.1f, seconds);
            riseTimer = riseDuration;
        }

        bool frozen;

        /// <summary>
        /// Trận đã phân thắng thua: ghim mực nước tại chỗ. Sau màn tổng kết không
        /// còn gì được đổi — kể cả khi có thứ bật lại timeScale (bot chơi thử).
        /// </summary>
        public void FreezeLevel() => frozen = true;

        // ---- nước rút diễn tập (đợt 1) ----

        float rehearsalTimer;
        float rehearsalFall, rehearsalHold, rehearsalRise, rehearsalLevel;

        float RehearsalDuration => rehearsalFall + rehearsalHold + rehearsalRise;

        /// <summary>
        /// Một lần nước rút NGẮN để dạy cơ chế cọc, đang diễn ra.
        ///
        /// Cọc đâm mỗi thuyền như triều rút thường và trận không chuyển sang cao trào. Người chơi chỉ được XEM một lần thứ
        /// sẽ xảy ra ở phút thứ tám.
        /// </summary>
        public bool IsRehearsal => rehearsalTimer > 0f;

        /// <summary>Đã có ít nhất một lần diễn tập xong trong trận này.</summary>
        public bool RehearsalDone { get; private set; }

        /// <summary>
        /// Rút nước tạm thời xuống targetLevel: xuống trong fall giây, giữ hold
        /// giây, lên lại trong rise giây.
        /// </summary>
        public void TriggerRehearsalEbb(float fall, float hold, float rise, float targetLevel = 0.1f)
        {
            if (profile == null) return;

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

        TidePhase EvaluatePhase(float delta)
        {
            if (NormalizedLevel < profile.stakeThreshold) return TidePhase.Low;
            if (NormalizedLevel >= profile.highThreshold) return TidePhase.High;
            return delta < 0f ? TidePhase.Falling : TidePhase.Rising;
        }

        // ĐÃ GỠ: ForceLowTide() và HoldLow() bản cũ — nhảy tới điểm nước kiệt của
        // CHU KỲ rồi giữ ở đó, tức idleFloor (0.65), vẫn trên ngưỡng cọc nên trông
        // như không làm gì. HoldLow() hiện tại là thứ khác hẳn: ghim nước ở
        // profile.plantingLevel (dưới ngưỡng) cho pha cắm cọc.

        public void SetRunning(bool value) => running = value;
    }
}
