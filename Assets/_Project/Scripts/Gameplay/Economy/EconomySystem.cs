using System;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Quân lương và lá cờ.
    ///
    /// Không có thu nhập thụ động — mọi đồng đều đến từ một quyết định chiến thuật.
    /// Hai hệ số nhân là đòn bẩy dạy người chơi cơ chế triều: giết bằng cọc ×3,
    /// giết ở khúc thượng lưu ×1,5. Người chơi kiên nhẫn giàu gấp bốn lần rưỡi
    /// người bắn địch ngay cửa sông.
    /// </summary>
    public sealed class EconomySystem : MonoBehaviour
    {
        public static EconomySystem Instance { get; private set; }

        [Header("Khởi đầu")]
        [SerializeField] int startingSupplies = 200;
        [SerializeField] int startingFlags = 20;

        public int StartingFlags => startingFlags;

        [Header("Hệ số nhân")]
        [Tooltip("Nhân quân lương khi địch chết vì cọc Bạch Đằng.")]
        [SerializeField] float stakeMultiplier = 3f;

        [Tooltip("Nhân quân lương khi địch chết ở khúc thượng lưu.")]
        [SerializeField] float upstreamMultiplier = 1.5f;

        [Tooltip("Từ tiến độ này trở đi được tính là khúc thượng lưu.")]
        [Range(0f, 1f)][SerializeField] float upstreamThreshold = 0.667f;

        [Header("Thưởng cầm cự")]
        [Tooltip("Cứ bấy nhiêu giây không mất lá cờ nào thì được thưởng.\n\n" +
                 "Nói thẳng ra rằng CẦM CỰ LÀ HÀNH ĐỘNG ĐƯỢC TƯỞNG THƯỞNG. " +
                 "Không có nó thì hệ thống tiền vẫn ngầm bảo người chơi rằng " +
                 "giết mới là việc đáng làm, trong khi điều kiện thắng lại bảo " +
                 "ngược lại — hai tín hiệu đánh nhau.")]
        [Min(5f)][SerializeField] float holdBonusInterval = 30f;

        [Min(0)][SerializeField] int holdBonusAmount = 50;

        [Tooltip("Con số thưởng cầm cự bay lên ở đây. Để trống thì tự tìm soái kỳ.")]
        [SerializeField] Transform holdBonusAnchor;

        float holdTimer;
        WaveRunner waves;

        [Tooltip("Thuyền sa bẫy (đã vượt qua bãi cọc lúc Nước Rút Lớn) bị diệt thì tiền thưởng nhân bấy nhiêu.")]
        [Min(1f)][SerializeField] float trappedMultiplier = 2f;

        // ---- thống kê cho bảng tổng kết ----
        public int Kills { get; private set; }
        public int StakeKills { get; private set; }
        public int TrappedKills { get; private set; }
        public int TrappedStakeKills { get; private set; }
        public int Leaks { get; private set; }
        public readonly System.Collections.Generic.Dictionary<string, int> KillsByType = new();

        /// <summary>
        /// Điểm chiến công: từ Nước Rút Lớn quân lương thôi về (trận sắp xong, không
        /// còn chỗ tiêu), phần thưởng của mỗi mạng giết cộng vào đây — bảng tổng kết in ra.
        /// </summary>
        public int Merit { get; private set; }

        public int Supplies { get; private set; }
        public int Flags { get; private set; }
        public bool OutOfFlags => Flags <= 0;

        /// <summary>
        /// Quân lương thôi về sau khi trận đã phân thắng thua (không thì thưởng cầm cự cứ
        /// cộng sau màn tổng kết). Đợt 8 thả liên tục nên vẫn trả lương tới cuối (2026-10-23).
        /// </summary>
        static bool IncomeClosed
        {
            get
            {
                var d = MatchDirector.Instance;
                return d != null && d.IsOver;
            }
        }

        public event Action<int> SuppliesChanged;
        public event Action<int> FlagsChanged;

        /// <summary>Vị trí, số quân lương nhận được, và mô tả hệ số — để UI cho con số bay lên.</summary>
        public event Action<Vector3, int, string> RewardGranted;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            Supplies = Mathf.RoundToInt(startingSupplies * Core.DifficultySettings.StartingSupplies);
            Flags = startingFlags;
        }

        void Start()
        {
            SuppliesChanged?.Invoke(Supplies);
            FlagsChanged?.Invoke(Flags);

            // Tìm một lần ở đây — tìm trong Update thì scene không có WaveRunner
            // sẽ quét cả scene mỗi khung hình.
            waves = UnityEngine.Object.FindFirstObjectByType<WaveRunner>();
            if (holdBonusAnchor == null)
            {
                var flag = GameObject.Find("SoaiKy");
                if (flag != null) holdBonusAnchor = flag.transform;
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (holdBonusAmount <= 0 || OutOfFlags || IncomeClosed) return;

            // Đợt 1 còn chờ ra quân thì chưa có gì để cầm cự — không thì đứng
            // im ở màn chờ cũng cày được quân lương.
            if (waves != null && waves.WaitingForPlayer) return;
            // Pha cắm cọc / triều lên chưa tính giờ — cũng không cày được.
            var director = MatchDirector.Instance;
            if (director != null && (director.State == MatchState.Planting || director.State == MatchState.Rising)) return;

            holdTimer += Time.deltaTime;
            if (holdTimer < holdBonusInterval) return;

            holdTimer = 0f;
            Supplies += holdBonusAmount;
            SuppliesChanged?.Invoke(Supplies);

            // Cho thưởng cầm cự một con số bay lên như mọi khoản thu khác.
            // Không có nó, người chơi thấy quân lương tự tăng mà không biết vì
            // sao — và bài học "cầm cự cũng được thưởng" mất luôn.
            if (holdBonusAnchor != null)
                RewardGranted?.Invoke(holdBonusAnchor.position + Vector3.up * 2f, holdBonusAmount, Core.L.T("giữ vững"));
        }

        public bool CanAfford(int cost) => Supplies >= cost;

        public bool TrySpend(int cost)
        {
            if (cost > Supplies) return false;
            Supplies -= cost;
            SuppliesChanged?.Invoke(Supplies);
            return true;
        }

        public void Refund(int amount)
        {
            if (amount <= 0) return;
            Supplies += amount;
            SuppliesChanged?.Invoke(Supplies);
        }

        /// <summary>Địch bị tiêu diệt. killer quyết định hệ số nhân.</summary>
        public void RegisterKill(EnemyShip ship, UnityEngine.Object killer)
        {
            if (ship == null || ship.Data == null) return;

            float reward = ship.Data.bounty * Core.DifficultySettings.Bounty;
            string note = string.Empty;

            bool byStake = killer is StakeField;
            Kills++;
            if (byStake) StakeKills++;
            if (ship.Trapped)
            {
                TrappedKills++;
                if (byStake) TrappedStakeKills++;
            }
            if (ship.Data != null)
            {
                KillsByType.TryGetValue(ship.Data.displayName, out int n);
                KillsByType[ship.Data.displayName] = n + 1;
            }

            if (byStake)
            {
                reward *= stakeMultiplier;
                note = Core.L.F("cọc ×{0}", stakeMultiplier.ToString("0.#"));
            }

            // Sa bẫy: thuyền bị dụ vào sâu quá bãi cọc lúc triều rút — thưởng gấp đôi.
            if (ship.Trapped)
            {
                reward *= trappedMultiplier;
                note = string.IsNullOrEmpty(note)
                    ? Core.L.F("sa bẫy ×{0}", trappedMultiplier.ToString("0.#"))
                    : note + " · " + Core.L.F("sa bẫy ×{0}", trappedMultiplier.ToString("0.#"));
            }

            if (ship.PathProgress >= upstreamThreshold)
            {
                reward *= upstreamMultiplier;
                note = string.IsNullOrEmpty(note)
                    ? Core.L.F("thượng lưu ×{0}", upstreamMultiplier.ToString("0.#"))
                    : note + " · " + Core.L.F("thượng lưu ×{0}", upstreamMultiplier.ToString("0.#"));
            }

            int granted = Mathf.RoundToInt(reward);
            if (IncomeClosed)
            {
                Merit += granted;
                return;
            }
            Supplies += granted;

            SuppliesChanged?.Invoke(Supplies);
            RewardGranted?.Invoke(ship.transform.position, granted, note);
        }

        /// <summary>Địch lọt qua phòng tuyến thượng lưu.</summary>
        public void RegisterLeak(EnemyShip ship)
        {
            var director = MatchDirector.Instance;
            // Phim kỳ hạm chìm: thắng đã định, tàu sót lại lọt qua không trừ cờ nữa.
            if (director != null && (director.IsOver || director.InFinale)) return;

            int cost = ship != null && ship.Data != null ? ship.Data.flagCost : 1;
            Leaks++;

            Flags = Mathf.Max(0, Flags - cost);
            FlagsChanged?.Invoke(Flags);

            // Mất cờ thì đồng hồ thưởng cầm cự bắt đầu lại từ đầu.
            holdTimer = 0f;

            // Trả công cho phần máu đã bào được, dù không kịp kết liễu.
            //
            // Ở vòng lặp cầm cự, càng về cuối càng phải chấp nhận cho địch lọt.
            // Nếu chỉ trả tiền cho mạng giết được thì người chơi bị phạt hai lần
            // cho cùng một chiếc thuyền: mất cờ, và mất luôn cả công bắn nó.
            if (ship == null || ship.Data == null || ship.Health == null || IncomeClosed) return;

            float dealt = 1f - ship.Health.Normalized;
            int consolation = Mathf.RoundToInt(ship.Data.bounty * Core.DifficultySettings.Bounty * dealt);
            if (consolation <= 0) return;

            Supplies += consolation;
            SuppliesChanged?.Invoke(Supplies);
            RewardGranted?.Invoke(ship.transform.position, consolation, Core.L.T("đã bào"));
        }
    }
}
