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

        public int Supplies { get; private set; }
        public int Flags { get; private set; }
        public bool OutOfFlags => Flags <= 0;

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
            if (holdBonusAmount <= 0 || OutOfFlags) return;

            // Đợt 1 còn chờ ra quân thì chưa có gì để cầm cự — không thì đứng
            // im ở màn chờ cũng cày được quân lương.
            if (waves != null && waves.WaitingForPlayer) return;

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

            if (killer is StakeField)
            {
                reward *= stakeMultiplier;
                note = Core.L.F("cọc ×{0}", stakeMultiplier.ToString("0.#"));
            }

            if (ship.PathProgress >= upstreamThreshold)
            {
                reward *= upstreamMultiplier;
                note = string.IsNullOrEmpty(note)
                    ? Core.L.F("thượng lưu ×{0}", upstreamMultiplier.ToString("0.#"))
                    : note + " · " + Core.L.F("thượng lưu ×{0}", upstreamMultiplier.ToString("0.#"));
            }

            int granted = Mathf.RoundToInt(reward);
            Supplies += granted;

            SuppliesChanged?.Invoke(Supplies);
            RewardGranted?.Invoke(ship.transform.position, granted, note);
        }

        /// <summary>Địch lọt qua phòng tuyến thượng lưu.</summary>
        public void RegisterLeak(EnemyShip ship)
        {
            int cost = ship != null && ship.Data != null ? ship.Data.flagCost : 1;

            Flags = Mathf.Max(0, Flags - cost);
            FlagsChanged?.Invoke(Flags);

            // Mất cờ thì đồng hồ thưởng cầm cự bắt đầu lại từ đầu.
            holdTimer = 0f;

            // Trả công cho phần máu đã bào được, dù không kịp kết liễu.
            //
            // Ở vòng lặp cầm cự, càng về cuối càng phải chấp nhận cho địch lọt.
            // Nếu chỉ trả tiền cho mạng giết được thì người chơi bị phạt hai lần
            // cho cùng một chiếc thuyền: mất cờ, và mất luôn cả công bắn nó.
            if (ship == null || ship.Data == null || ship.Health == null) return;

            float dealt = 1f - ship.Health.Normalized;
            int consolation = Mathf.RoundToInt(ship.Data.bounty * Core.DifficultySettings.Bounty * dealt);
            if (consolation <= 0) return;

            Supplies += consolation;
            SuppliesChanged?.Invoke(Supplies);
            RewardGranted?.Invoke(ship.transform.position, consolation, Core.L.T("đã bào"));
        }
    }
}
