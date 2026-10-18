using System;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    public enum MatchState
    {
        Preparing,
        Running,      // các đợt thường
        BossPhase,    // kỳ hạm đã vào sông
        GreatEbb,     // nước rút lớn — cao trào
        Won,
        Lost
    }

    /// <summary>
    /// Điều phối trận đấu.
    ///
    /// Điều kiện thắng đã ĐẢO NGƯỢC so với bản cũ. Trước đây thắng bằng cách
    /// diệt sạch mọi đợt — một điều kiện chẳng dính dáng gì tới thuỷ triều, nên
    /// người chơi có thể bắn chết mọi thứ ở cửa sông mà không cần nhìn thước
    /// triều lần nào, và cả hệ thống triều trở thành trang trí.
    ///
    /// Nay:
    ///
    ///   Preparing -> Running -> BossPhase -> GreatEbb -> Won | Lost
    ///
    ///  · THẮNG khi kỳ hạm chết trên bãi cọc trong lúc NƯỚC RÚT LỚN. Nước rút
    ///    tự nó không phải là thắng — cọc phải trừ hết máu kỳ hạm đã.
    ///  · THẮNG khi kỳ hạm bị bắn hết máu TRƯỚC nước rút: Hoằng Tháo quay đầu
    ///    rút quân, trận kết thúc sau một nhịp ngắn.
    ///  · THUA khi hết lá cờ, hoặc khi kỳ hạm sống sót qua bãi cọc và thoát ra
    ///    cửa sông — nghĩa là người chơi đã bỏ bê việc gia cố bãi cọc.
    ///
    /// Người chơi KHÔNG THỂ giết hết địch. Việc của họ là cầm cự đủ lâu.
    ///
    /// Một chỗ cố ý khác bản cũ: kỳ hạm không còn quay đầu vì tụt máu. Luật cũ
    /// phạt người chơi vì bắn mạnh, vô lý với một game tower defense. Nay chính
    /// NƯỚC RÚT làm cả hạm đội hoảng loạn quay đầu — vừa đúng lịch sử, vừa khiến
    /// cú kết hoành tráng hơn vì cả hạm đội cùng quay một lúc.
    /// </summary>
    public sealed class MatchDirector : MonoBehaviour
    {
        public static MatchDirector Instance { get; private set; }

        [SerializeField] WaveRunner waves;
        [SerializeField] EconomySystem economy;

        [Tooltip("Chờ bấy nhiêu giây sau khi Nước Rút Lớn kết thúc rồi mới " +
                 "kết luận kỳ hạm đã thoát.")]
        [SerializeField] float ebbGrace = 3f;

        [Header("Diễn tập — đợt 1")]
        [Tooltip("Trong đợt đầu, cho nước rút ngắn một lần khi thuyền đầu tiên vào " +
                 "bãi cọc, để người chơi TẬN MẮT thấy cọc làm gì trước phút thứ tám.\n\n" +
                 "TẮT mặc định (2026-09-25): người chơi thử thấy cọc tự dưng trồi lên ở " +
                 "đợt 1 và tưởng là lỗi. Giữ luật 8 đợt không có cọc cho rõ ràng.")]
        [SerializeField] bool rehearsalEnabled = false;

        public bool RehearsalEnabled => rehearsalEnabled;

        [Tooltip("Không có thuyền nào vào bãi cọc sau bấy nhiêu giây thì vẫn rút.")]
        [Min(1f)][SerializeField] float rehearsalMaxWait = 15f;

        [SerializeField] float rehearsalFall = 1.5f;
        [SerializeField] float rehearsalHold = 4f;
        [SerializeField] float rehearsalRise = 3f;

        [Tooltip("Mực nước đáy của lần diễn tập. Phải đủ thấp để một nhát cọc " +
                 "giết được Mông đồng: sát thương = baseDamage × độ nông.")]
        [Range(0f, 0.35f)][SerializeField] float rehearsalLevel = 0.1f;

        [Tooltip("Kỳ hạm bị bắn hết máu thì quay đầu rút quân; chờ bấy nhiêu giây " +
                 "rồi mới báo THẮNG, để người chơi kịp thấy nó bỏ chạy.")]
        [Min(0f)][SerializeField] float defeatWinDelay = 2.5f;

        float graceTimer;
        float defeatTimer = -1f;
        int flagshipsSunk;
        bool flagshipEscaped;

        public MatchState State { get; private set; } = MatchState.Preparing;
        public WaveRunner Waves => waves;

        public event Action<MatchState> StateChanged;

        /// <summary>
        /// Giây còn lại cho tới NƯỚC RÚT LỚN — đồng hồ thắng cuộc.
        ///
        /// Đây là câu trả lời cho "tôi phải sống thêm bao lâu nữa", thứ duy nhất
        /// giữ cho tám phút cầm cự có nghĩa. EbbClock hiện nó to và luôn hiện.
        /// </summary>
        public float SecondsUntilGreatEbb =>
            State == MatchState.GreatEbb || State == MatchState.Won || State == MatchState.Lost
                ? 0f
                : waves != null ? waves.SecondsUntilLastWaveEnds : 0f;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            if (waves == null) waves = UnityEngine.Object.FindFirstObjectByType<WaveRunner>();
            if (economy == null) economy = UnityEngine.Object.FindFirstObjectByType<EconomySystem>();

            if (waves == null)
            {
                Debug.LogError("[MatchDirector] Không có WaveRunner, trận đấu không chạy được.", this);
                return;
            }

            waves.WaveStarted += OnWaveStarted;
            waves.AllWavesFinished += OnAllWavesFinished;

            SetState(MatchState.Running);
            waves.Begin();
        }

        void OnEnable()
        {
            Flagship.Sunk += OnFlagshipSunk;
            Flagship.Escaped += OnFlagshipEscaped;
            Flagship.Defeated += OnFlagshipDefeated;
        }

        void OnFlagshipSunk(Flagship _) => flagshipsSunk++;

        // Kỳ hạm đã thua mà chạy thoát thì không phải thua màn — nó rút vì thua.
        void OnFlagshipEscaped(Flagship f)
        {
            if (f != null && f.IsDefeated) return;
            flagshipEscaped = true;
        }

        /// <summary>
        /// Kỳ hạm bị bắn hết máu và rút quân → thắng, sau một nhịp ngắn để
        /// người chơi kịp thấy nó quay đầu trước khi bảng kết quả che mất.
        /// </summary>
        void OnFlagshipDefeated(Flagship _)
        {
            if (State == MatchState.Won || State == MatchState.Lost) return;
            if (defeatTimer < 0f) defeatTimer = defeatWinDelay;
        }

        void OnDisable()
        {
            Flagship.Sunk -= OnFlagshipSunk;
            Flagship.Escaped -= OnFlagshipEscaped;
            Flagship.Defeated -= OnFlagshipDefeated;

            if (waves == null) return;
            waves.WaveStarted -= OnWaveStarted;
            waves.AllWavesFinished -= OnAllWavesFinished;
        }

        void OnWaveStarted(int index, WaveData wave)
        {
            if (wave != null && wave.isBossWave) SetState(MatchState.BossPhase);
            if (index == 0 && rehearsalEnabled) StartCoroutine(Rehearsal());
        }

        /// <summary>
        /// Chờ thuyền đầu tiên lọt vào bãi cọc rồi rút nước một lần ngắn.
        /// Chờ thuyền chứ không hẹn giờ: rút lúc lòng sông còn trống thì người
        /// chơi chỉ thấy nước xuống rồi lên, không thấy cọc làm được gì.
        /// </summary>
        System.Collections.IEnumerator Rehearsal()
        {
            float waited = 0f;

            while (waited < rehearsalMaxWait)
            {
                if (State != MatchState.Running) yield break;
                if (ShipOverStakes()) break;

                waited += Time.deltaTime;
                yield return null;
            }

            TideSystem.Instance?.TriggerRehearsalEbb(
                rehearsalFall, rehearsalHold, rehearsalRise, rehearsalLevel);
        }

        static bool ShipOverStakes()
        {
            var field = StakeField.Existing;
            if (field == null) return false;

            var ships = EnemyRegistry.Active;
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship != null && ship.IsAlive && field.HasStakeAt(ship.transform.position))
                    return true;
            }
            return false;
        }

        /// <summary>Đợt cuối kết thúc — nước rút, và hạm đội quay đầu.</summary>
        void OnAllWavesFinished() => BeginGreatEbb();

        /// <summary>
        /// Vào NƯỚC RÚT LỚN: đổi trạng thái, rút nước, cả hạm đội quay đầu.
        ///
        /// Mọi đường dẫn tới nước rút đều phải đi qua đây — hết lịch, phím thử T.
        /// Gọi thẳng TideSystem thì nước rút thật nhưng trận vẫn kẹt ở BossPhase,
        /// hạm đội không quay đầu, không ai kết luận thắng thua, rồi hết lịch lại
        /// gọi nước rút lần nữa.
        /// </summary>
        /// <returns>false nếu đã ở nước rút hoặc trận đã xong.</returns>
        public bool BeginGreatEbb()
        {
            if (State == MatchState.GreatEbb || State == MatchState.Won || State == MatchState.Lost)
                return false;

            if (waves != null && !waves.AllWavesSpawned) waves.EndEarly();

            SetState(MatchState.GreatEbb);
            TideSystem.Instance?.TriggerGreatEbb();
            OrderFleetToFlee();
            return true;
        }

        /// <summary>
        /// Nước cạn dưới chân — cả hạm đội hoảng loạn quay đầu cùng một lúc,
        /// lao ngược qua chính bãi cọc mà chúng vừa đi qua lúc tiến vào.
        /// </summary>
        void OrderFleetToFlee()
        {
            var flagships = Flagship.Active;
            for (int i = 0; i < flagships.Count; i++)
                if (flagships[i] != null) flagships[i].BeginRetreat();

            // Thuyền thường cũng quay đầu. Bản trước chỉ kỳ hạm chạy, còn cả hạm
            // đội vẫn tiến và làm mất cờ ngay giữa cú kết — người chơi thua vì
            // mấy chiếc thuyền lẻ trong lúc đang nhìn bãi cọc xé kỳ hạm.
            // Quét cả scene chứ không hỏi EnemyRegistry: thuyền còn ngoài biển chưa
            // vào danh sách, bỏ sót thì chúng vào sông giữa lúc nước rút. Chạy một
            // lần mỗi trận nên không đáng lo chi phí.
            var ships = UnityEngine.Object.FindObjectsByType<EnemyShip>(FindObjectsSortMode.None);
            for (int i = 0; i < ships.Length; i++)
                if (ships[i] != null && ships[i].Flagship == null) ships[i].BeginFlee();
        }

        void Update()
        {
            if (State == MatchState.Won || State == MatchState.Lost) return;

            // Kỳ hạm đã bị bắn hết máu và đang rút quân: trận đã thắng, chỉ
            // chờ hết nhịp. Đặt trước mọi điều kiện thua — nó thua trước rồi.
            if (defeatTimer >= 0f)
            {
                defeatTimer -= Time.deltaTime;
                if (defeatTimer <= 0f) SetState(MatchState.Won);
                return;
            }

            if (economy != null && economy.OutOfFlags)
            {
                SetState(MatchState.Lost);
                return;
            }

            if (State != MatchState.GreatEbb) return;

            if (flagshipEscaped)
            {
                SetState(MatchState.Lost);
                return;
            }

            CheckEbbOutcome();
        }

        /// <summary>
        /// Phân định trong lúc NƯỚC RÚT LỚN.
        ///
        /// Nước rút KHÔNG phải là thắng — nó chỉ làm cọc trồi lên và bắt đầu
        /// xé thuyền. Thắng khi và chỉ khi bãi cọc thật sự đánh chìm kỳ hạm.
        /// Hết nước rút (cộng thời gian chờ) mà kỳ hạm chưa chìm thì thua: nó
        /// đã chịu được cả bãi cọc, hoặc chẳng có kỳ hạm nào trên sông để giết.
        ///
        /// Bản cũ lấy "không tìm thấy object kỳ hạm nào" làm thắng. Chơi thử
        /// cho thấy nó thắng ngay khung hình nước vừa rút: kỳ hạm chưa vào
        /// sông, hoặc đã lọt qua, hoặc vừa bị Destroy lúc thoát — cả ba đều
        /// "không còn object", và cả ba đều bị tính nhầm là cọc giết.
        /// </summary>
        void CheckEbbOutcome()
        {
            if (flagshipsSunk > 0 && !FlagshipAfloat())
            {
                SetState(MatchState.Won);
                return;
            }

            var tide = TideSystem.Instance;
            if (tide != null && tide.IsGreatEbb) { graceTimer = 0f; return; }

            graceTimer += Time.deltaTime;
            if (graceTimer >= ebbGrace) SetState(MatchState.Lost);
        }

        /// <summary>Còn kỳ hạm nào đang nổi trên sông không.</summary>
        static bool FlagshipAfloat()
        {
            var flagships = Flagship.Active;
            for (int i = 0; i < flagships.Count; i++)
            {
                var f = flagships[i];
                if (f == null || f.HasEscaped) continue;

                var ship = f.Ship;
                if (ship != null && ship.IsAlive) return true;
            }
            return false;
        }

        void SetState(MatchState next)
        {
            if (State == next) return;
            State = next;
            StateChanged?.Invoke(State);

            switch (next)
            {
                case MatchState.BossPhase:
                    Debug.Log("[MatchDirector] Kỳ hạm Hoằng Tháo đã vào sông.");
                    break;
                case MatchState.GreatEbb:
                    Debug.Log("[MatchDirector] NƯỚC RÚT LỚN — bãi cọc thức dậy.");
                    break;
                case MatchState.Won:
                    Debug.Log("[MatchDirector] THẮNG — hạm đội Nam Hán tan trên bãi cọc.");
                    break;
                case MatchState.Lost:
                    Debug.Log("[MatchDirector] THUA.");
                    break;
            }
        }
    }
}
