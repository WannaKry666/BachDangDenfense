using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Kỳ hạm Lưu Hoằng Tháo.
    ///
    /// Giai đoạn 1: tiến vào thượng lưu, gọi thuyền hộ tống.
    /// Giai đoạn 2 (khi NƯỚC RÚT LỚN bắt đầu): quay đầu tháo chạy ra cửa sông,
    /// và chịu sát thương gấp ba từ cọc. Bãi cọc bạn đặt lúc nhử địch vào giờ thành
    /// bức tường chặn đường rút — đúng diễn biến lịch sử: quân Nam Hán không
    /// thua lúc tiến, mà thua lúc rút.
    /// </summary>
    [RequireComponent(typeof(EnemyShip))]
    public sealed class Flagship : MonoBehaviour
    {
        [Header("Hộ tống")]
        [SerializeField] EnemyData escort;
        [SerializeField] int escortsPerCall = 2;
        [SerializeField] float escortInterval = 15f;

        [Header("Giáp trận tiền")]
        [Tooltip("Sát thương kỳ hạm nhận TRƯỚC khi nước rút, tính theo tỷ lệ. " +
                 "0.15 nghĩa là tháp chỉ bào được 15%.\n\n" +
                 "Không có nó thì chơi thử cho kết quả: tháp bắn chết kỳ hạm ngay " +
                 "trong đợt boss, MatchDirector thấy không còn kỳ hạm nào và tuyên bố " +
                 "thắng cùng khung hình với Nước Rút Lớn — cao trào của cả ván bị bỏ qua sạch.\n\n" +
                 "Kỳ hạm phải là bức tường không giết nổi. Nó chỉ chết trên bãi cọc, " +
                 "lúc tháo chạy. Đúng như trận đánh thật.")]
        [Range(0.02f, 1f)][SerializeField] float frontlineDamageScale = 0.15f;

        [Header("Tháo chạy")]
        [SerializeField] float retreatSpeed = 2.4f;

        [Tooltip("Nhân sát thương cọc trong giai đoạn tháo chạy.")]
        [SerializeField] float stakeVulnerability = 3f;

        [Tooltip("Lúc tháo chạy, bị thuyền ta (hay thuyền soái) áp mạn thì kỳ hạm đứng lại. " +
                 "Tắt để đo cú kết khi không ai ghim.")]
        public bool pinnable = true;

        static readonly System.Collections.Generic.List<Flagship> active = new();

        /// <summary>Kỳ hạm đang có trong scene — MatchDirector hỏi ở đây thay vì quét scene.</summary>
        public static System.Collections.Generic.IReadOnlyList<Flagship> Active => active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            active.Clear();
            Sunk = null;
            Escaped = null;
            Defeated = null;
        }

        EnemyShip ship;
        Health health;
        WaveRunner runner;
        float escortTimer;
        bool retreating;

        public EnemyShip Ship => ship;

        public bool IsRetreating => retreating;
        public float StakeVulnerability => retreating ? stakeVulnerability : 1f;

        /// <summary>Kỳ hạm thoát ra cửa sông — người chơi thua màn.</summary>
        public bool HasEscaped { get; private set; }

        /// <summary>
        /// Một kỳ hạm vừa bị đánh chìm. MatchDirector lấy đây làm điều kiện thắng.
        ///
        /// Báo bằng sự kiện chứ không để MatchDirector tự đếm object: kỳ hạm chìm
        /// thì bị Destroy, và "không còn object kỳ hạm nào" cũng đúng khi nó CHƯA
        /// TỪNG vào sông hay đã lọt qua — cả hai lần đều bị tính nhầm là thắng.
        /// </summary>
        public static event System.Action<Flagship> Sunk;

        /// <summary>Một kỳ hạm vừa thoát ra cửa sông.</summary>
        public static event System.Action<Flagship> Escaped;

        /// <summary>
        /// Kỳ hạm bị bắn hết máu trước nước rút — Hoằng Tháo bỏ trận, quay đầu
        /// rút quân. MatchDirector tính đây là THẮNG.
        /// </summary>
        public static event System.Action<Flagship> Defeated;

        /// <summary>Đã bị bắn hết máu và đang rút quân vì thua trận.</summary>
        public bool IsDefeated { get; private set; }

        void Awake()
        {
            ship = GetComponent<EnemyShip>();
            health = GetComponent<Health>();
            if (health != null)
            {
                health.Floor = 1f; // chưa rút thì không chìm — xem Health.Floor
                health.Died += OnDied;
                health.Damaged += OnDamaged;
            }
        }

        void OnEnable()
        {
            if (!active.Contains(this)) active.Add(this);
        }

        void OnDisable() => active.Remove(this);

        void OnDestroy()
        {
            if (health == null) return;
            health.Died -= OnDied;
            health.Damaged -= OnDamaged;
        }

        void OnDied(Object killer) => Sunk?.Invoke(this);

        /// <summary>
        /// Trước nước rút, máu chạm sàn nghĩa là "hết máu": không chìm (sàn giữ
        /// nó lại) mà quay đầu rút quân. Đi ngả này chứ không để nó chìm luôn,
        /// vì người chơi cần THẤY hạm đội thua bỏ chạy thì mới đọc ra là thắng.
        /// </summary>
        void OnDamaged(float amount, DamagePacket packet)
        {
            if (IsDefeated || retreating || health.Floor <= 0f) return;
            if (health.Current > health.Floor) return;

            IsDefeated = true;
            BeginRetreat();
            Defeated?.Invoke(this);
        }

        void Start()
        {
            runner = Object.FindFirstObjectByType<WaveRunner>();
            escortTimer = escortInterval;
        }

        void Update()
        {
            if (ship == null || !ship.IsAlive) return;

            // Lúc tiến vào thì gần như không giết nổi; lúc tháo chạy thì phơi
            // sườn hoàn toàn. Xem ghi chú ở frontlineDamageScale.
            if (health != null)
                health.DamageScale = retreating ? 1f : frontlineDamageScale;

            if (retreating) Retreat();
            else if (!ship.IsApproaching) CallEscorts();   // còn ngoài biển thì chưa gọi hộ tống ra cửa sông
        }

        /// <summary>
        /// Quay đầu tháo chạy. MatchDirector gọi khi NƯỚC RÚT LỚN bắt đầu.
        ///
        /// Trước đây kỳ hạm tự quay đầu khi tụt dưới 50% máu. Luật đó phạt người
        /// chơi vì bắn mạnh — vô lý với một game tower defense, nơi người chơi
        /// phải được bắn thoải mái. Nay chính nước cạn làm chúng hoảng loạn,
        /// đúng như trận đánh thật: quân Nam Hán không thua lúc tiến, mà thua
        /// lúc rút.
        /// </summary>
        public void BeginRetreat()
        {
            if (retreating) return;
            retreating = true;
            // Kỳ hạm tự lo di chuyển từ đây — nhưng KHÔNG tắt EnemyShip: tắt là
            // rời EnemyRegistry, và cọc lẫn tháp mất dấu nó. Xem DrivenExternally.
            ship.DrivenExternally = true;
            ship.FacingBack = true;   // quay đầu chạy, không đi lùi
            // Từ giờ bãi cọc giết được — trừ khi nó rút vì đã thua: lúc ấy trận
            // đã thắng, để nó sống mà chạy cho người chơi xem.
            if (health != null && !IsDefeated) health.Floor = 0f;
        }

        void Retreat()
        {
            // Bị áp mạn thì đứng lại trên chỗ đang nằm — thường là giữa bãi cọc.
            // Đây là việc của Ngô Quyền trong cú kết: ghim kỳ hạm cho cọc xé.
            if (pinnable && ship.IsEngaged)
            {
                ship.ExternalSpeed = 0f;
                ship.PlaceOnRoute();
                return;
            }

            // Mắc cọc thì lết chậm lại, đúng như thuyền thường. Bản trước kỳ hạm
            // tự lái nên bỏ qua hẳn việc mắc cạn: cọc xé nhưng không giữ được nó,
            // và nó băng qua cả bãi trong nửa phút.
            float speed = retreatSpeed;
            if (ship.IsGrounded && ship.Data != null) speed *= ship.Data.groundedSpeedFactor;

            ship.ExternalSpeed = -speed;
            float step = speed * Time.deltaTime;
            float progress = ship.PathProgress - step / Mathf.Max(0.01f, ship.RouteLength);

            if (progress <= 0f)
            {
                HasEscaped = true;
                Escaped?.Invoke(this);
                ship.Retire();
                return;
            }

            ship.SetProgress(progress);
            ship.PlaceOnRoute();
        }


        void CallEscorts()
        {
            if (escort == null || runner == null) return;

            escortTimer -= Time.deltaTime;
            if (escortTimer > 0f) return;
            escortTimer = escortInterval;

            for (int i = 0; i < escortsPerCall; i++)
            {
                var spawned = runner.Spawn(escort, runner.RiverRoute);
                if (spawned != null) spawned.SetProgress(i * 0.015f);
            }
        }
    }
}
