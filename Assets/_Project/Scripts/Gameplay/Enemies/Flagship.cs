using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Kỳ hạm Lưu Hoằng Tháo.
    ///
    /// Giai đoạn 1: tiến vào thượng lưu, gọi thuyền hộ tống. Gần như bất tử.
    /// Giai đoạn 2 (khi NƯỚC RÚT LỚN bắt đầu): KHÔNG quay đầu (2026-10-22,
    /// docs/PLAN-NuocRut-KhongThaoChay.md). Hoằng Tháo ham đuổi, cứ thúc tiến về
    /// đài chỉ huy; nước rút nhanh, thân nặng chạm đáy, cọc xé gấp ba. Tới được
    /// đài chỉ huy thì người chơi thua.
    ///
    /// Hồi III bản 2026-10-23: kỳ hạm đi CUỐI đợt 8, triều rút theo tiến độ của nó.
    /// Chưa mắc cọc: giáp trận tiền, máu không xuống dưới untrappedFloorFraction (50%).
    /// MẮC CỌC (bãi cọc xé nó lần đầu, EnemyShip.Trapped): mất giáp, cọc ×3, nổi giận
    /// bắn thuyền ta, báo TrappedOnStakes để Tổng phản công ùa ra. Hết máu thật thì
    /// GỤC (Sinking) và phim FlagshipSinkCinematic cho nó chìm — Hoằng Tháo tử trận.
    /// (captureMode bật lại luật cũ: mắc cọc rồi áp mạn bắt sống.)
    ///
    /// Bản 2026-10-26 (noHealth, mặc định): kỳ hạm KHÔNG CHẾT ĐƯỢC — vẫn có thanh máu, tháp,
    /// cọc, quân lệnh vẫn bắn vào nhưng chỉ trầy xước (chipDamageScale, sàn chipFloorFraction);
    /// thuyền ta không chặn được. Tới Ô Nước Kiệt (marker Diem Nuoc Kiet, WaveRunner.LowWaterProgress)
    /// thì triều đã cạn đúng lúc: nó MẮC CỌC đứng im, Tổng phản công ùa ra, thuyền ta áp mạn đủ
    /// boardSeconds (thanh máu tụt theo) thì phim chìm.
    /// </summary>
    [RequireComponent(typeof(EnemyShip))]
    public sealed class Flagship : MonoBehaviour
    {
        [Header("Hộ tống")]
        [SerializeField] EnemyData escort;
        [SerializeField] int escortsPerCall = 2;
        [SerializeField] float escortInterval = 15f;

        [Header("Kỳ hạm không máu (2026-10-26)")]
        [Tooltip("Bật (mặc định): kỳ hạm không chết được (chỉ trầy xước), không bị chặn; tới Ô Nước Kiệt thì mắc cọc, " +
                 "thuyền ta áp mạn đủ boardSeconds thì chìm. Tắt: luật có máu 2026-10-23 bên dưới.")]
        [SerializeField] bool noHealth = true;

        /// <summary>Luật kỳ hạm không chết được (chỉ mắc cọc + áp mạn mới gục) đang bật.</summary>
        public bool NoHealth => noHealth;

        [Tooltip("Không chết được: sát thương nhận vào nhân hệ số này — tháp bắn chỉ trầy xước.")]
        [Range(0f, 0.2f)][SerializeField] float chipDamageScale = 0.03f;

        [Tooltip("Không chết được: trước khi áp mạn, máu không xuống dưới tỷ lệ này dù bị bắn bao lâu.")]
        [Range(0.1f, 1f)][SerializeField] float chipFloorFraction = 0.6f;

        [Tooltip("Áp mạn đủ lâu thì thanh máu tụt về tỷ lệ này rồi phim chìm (Scuttle lo về 0).")]
        [Range(0.01f, 0.2f)][SerializeField] float boardedFloorFraction = 0.03f;

        float wreckedNormalized = 1f;

        [Tooltip("Không máu: thuyền ta phải áp mạn cộng dồn bấy nhiêu giây mới bắt được Hoằng Tháo " +
                 "(thay boardSeconds). Lâu hơn luật bắt cũ: trong lúc ấy quân cứu viện tràn về tuyến cờ.")]
        [Min(0.5f)][SerializeField] float noHealthBoardSeconds = 20f;

        [Tooltip("Không máu: đang bị áp mạn thì cứ bấy nhiêu giây Hoằng Tháo gọi một tốp cứu viện.")]
        [Min(0.5f)][SerializeField] float reliefInterval = 2f;

        [Min(0)][SerializeField] int reliefPerCall = 6;

        [Tooltip("Loại thuyền cứu viện, lần lượt xoay vòng. Trống thì dùng escort.")]
        [SerializeField] EnemyData[] relief;

        float reliefTimer;
        int reliefIndex;

        float BoardSeconds => noHealth ? noHealthBoardSeconds : boardSeconds;

        [Header("Giáp trận tiền (luật có máu)")]
        [Tooltip("Sát thương kỳ hạm nhận TRƯỚC khi nước rút, tính theo tỷ lệ. " +
                 "0.15 nghĩa là tháp chỉ bào được 15%.\n\n" +
                 "Không có nó thì chơi thử cho kết quả: tháp bắn chết kỳ hạm ngay " +
                 "trong đợt boss, MatchDirector thấy không còn kỳ hạm nào và tuyên bố " +
                 "thắng cùng khung hình với Nước Rút Lớn — cao trào của cả ván bị bỏ qua sạch.\n\n" +
                 "Kỳ hạm phải là bức tường không giết nổi. Nó chỉ gục trên bãi cọc, " +
                 "lúc nước rút. Đúng như trận đánh thật.")]
        [Range(0.02f, 1f)][SerializeField] float frontlineDamageScale = 0.15f;

        [Tooltip("Chưa mắc cọc thì máu không xuống dưới tỷ lệ này (2026-10-23). Giữ 1 máu " +
                 "như cũ thì tháp bào cạn từ trước, mắc cọc phát là phim chìm chạy ngay — " +
                 "người chơi không phải đánh. Mắc cọc rồi sàn về 1: đánh hết phần còn lại mới gục.")]
        [Range(0f, 1f)][SerializeField] float untrappedFloorFraction = 0.5f;

        [Header("Nước Rút Lớn")]
        [Tooltip("Nhân sát thương cọc trong lúc Nước Rút Lớn.")]
        [SerializeField] float stakeVulnerability = 3f;

        [Header("Bắt giết Hoằng Tháo")]
        [Tooltip("Bật (luật 2026-10-21): cọc không đánh chìm kỳ hạm mà làm nó MẮC CỌC " +
                 "(Wrecked) — thuyền ta phải áp mạn đủ boardSeconds để bắt giết Hoằng Tháo.\n" +
                 "Tắt (mặc định, Hồi III bản 2026-10-22): cọc, tháp, thủy quân phản công cùng đánh; " +
                 "mắc cọc rồi hết máu thì gục và phim FlagshipSinkCinematic cho nó chìm.")]
        public bool captureMode = false;

        [Tooltip("Thuyền ta áp mạn cộng dồn bấy nhiêu giây thì bắt được Hoằng Tháo.")]
        [Min(0.5f)] public float boardSeconds = 4f;

        [Tooltip("Bật: bắn kỳ hạm tụt hết máu TRƯỚC nước rút thì Hoằng Tháo bỏ chạy và tính " +
                 "thắng (luật cũ). Tắt (bám sử): trước nước rút kỳ hạm là bức tường, chỉ thua " +
                 "trên bãi cọc lúc nước rút.")]
        public bool allowFrontlineDefeat = false;

        [Tooltip("Mắc cọc thì thân nghiêng bấy nhiêu độ.")]
        [Range(0f, 30f)] [SerializeField] float wreckTilt = 14f;

        [Header("Mắc cọc — đánh chìm (2026-10-23)")]
        [Tooltip("Mắc cọc rồi kỳ hạm nổi giận: bắn thuyền ta trong bán kính này (ô lưới).")]
        [Min(0f)][SerializeField] float rageRangeCells = 6f;

        [Tooltip("Sát thương mỗi loạt tên của kỳ hạm lên thuyền ta (sau khi mắc cọc).")]
        [Min(0f)][SerializeField] float rageDamage = 18f;

        [Min(0.1f)][SerializeField] float rageInterval = 1f;

        float rageTimer;

        /// <summary>Kỳ hạm vừa gục giữa bãi cọc — MatchDirector bật phim kết trận.</summary>
        public static event System.Action<Flagship> Sinking;

        /// <summary>Đã gục, đang chìm (phim kết trận).</summary>
        public bool IsSinking { get; private set; }

        static readonly System.Collections.Generic.List<Flagship> active = new();

        /// <summary>Kỳ hạm đang có trong scene — MatchDirector hỏi ở đây thay vì quét scene.</summary>
        public static System.Collections.Generic.IReadOnlyList<Flagship> Active => active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            active.Clear();
            Sunk = null;
            Breached = null;
            Defeated = null;
            Wrecked = null;
            Captured = null;
            Sinking = null;
            TrappedOnStakes = null;
        }

        /// <summary>Kỳ hạm vừa mắc cọc lần đầu — MatchDirector cho Tổng phản công ùa ra.</summary>
        public static event System.Action<Flagship> TrappedOnStakes;

        bool trappedRaised;

        /// <summary>Kỳ hạm vừa mắc cọc, nằm im giữa bãi — chờ thuyền ta áp mạn bắt.</summary>
        public static event System.Action<Flagship> Wrecked;

        /// <summary>Thuyền ta áp mạn đủ lâu: bắt được Hoằng Tháo. MatchDirector lấy đây làm THẮNG.</summary>
        public static event System.Action<Flagship> Captured;

        /// <summary>Đang mắc cọc (đã bị cọc xé hết sức, chưa bị bắt).</summary>
        public bool IsWrecked { get; private set; }

        /// <summary>Đã bắt được Hoằng Tháo.</summary>
        public bool IsCaptured { get; private set; }

        /// <summary>Tiến độ áp mạn bắt Hoằng Tháo, 0..1.</summary>
        public float CaptureProgress => BoardSeconds > 0f ? Mathf.Clamp01(boardTimer / BoardSeconds) : 0f;

        /// <summary>Giây kể từ lúc mắc cọc — bảng tổng kết ghi bắt nhanh hay chậm.</summary>
        public float SecondsSinceWrecked => IsWrecked || IsCaptured ? Time.time - wreckedAt : 0f;

        float boardTimer;
        float wreckedAt;
        float tiltNow;
        Quaternion wreckBase = Quaternion.identity;

        EnemyShip ship;
        Health health;
        WaveRunner runner;
        float escortTimer;

        public EnemyShip Ship => ship;

        /// <summary>Đã mắc cọc (bãi cọc xé nó ít nhất một lần): hết giáp trận tiền, cọc xé gấp ba.</summary>
        public bool IsTrapped
        {
            get
            {
                // Không máu: chỉ mắc ở Ô Nước Kiệt — cọc dọc đường làm chậm chứ không giữ được.
                if (noHealth) return IsWrecked;
                // Awake không chạy trong EditMode test — lấy thuyền khi cần.
                if (ship == null) ship = GetComponent<EnemyShip>();
                return ship != null && ship.Trapped;
            }
        }

        /// <summary>Tên cũ của <see cref="IsTrapped"/> — "phơi sườn" nay là mắc cọc, không còn Nước Rút Lớn.</summary>
        public bool IsExposed => IsTrapped;
        public float StakeVulnerability => IsTrapped ? stakeVulnerability : 1f;

        /// <summary>Kỳ hạm tới đài chỉ huy — người chơi thua màn.</summary>
        public bool HasBreached { get; private set; }

        /// <summary>
        /// Một kỳ hạm vừa bị đánh chìm. MatchDirector lấy đây làm điều kiện thắng.
        ///
        /// Báo bằng sự kiện chứ không để MatchDirector tự đếm object: kỳ hạm chìm
        /// thì bị Destroy, và "không còn object kỳ hạm nào" cũng đúng khi nó CHƯA
        /// TỪNG vào sông hay đã lọt qua — cả hai lần đều bị tính nhầm là thắng.
        /// </summary>
        public static event System.Action<Flagship> Sunk;

        /// <summary>Một kỳ hạm vừa lọt tới đài chỉ huy (cuối luồng).</summary>
        public static event System.Action<Flagship> Breached;

        /// <summary>
        /// Luật cũ (allowFrontlineDefeat): kỳ hạm bị bắn hết máu trước nước rút —
        /// Hoằng Tháo bỏ trận. MatchDirector tính đây là THẮNG.
        /// </summary>
        public static event System.Action<Flagship> Defeated;

        /// <summary>Đã bị bắn hết máu trước nước rút (luật cũ).</summary>
        public bool IsDefeated { get; private set; }

        /// <summary>EnemyShip gọi khi kỳ hạm đi hết luồng.</summary>
        public void NotifyBreached()
        {
            if (HasBreached) return;
            HasBreached = true;
            Breached?.Invoke(this);
        }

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
            if (noHealth) ApplyChipArmor();
        }

        /// <summary>
        /// Không chết được: vẫn bị nhắm và trầy xước (thanh máu tụt chút ít), nhưng sàn
        /// chipFloorFraction giữ nó sống tới Ô Nước Kiệt; không ai chặn được. Gọi mỗi khung vì
        /// EnemyShip.Spawn cấu hình lại máu sau Awake. Mắc cọc rồi thì DrainWhileBoarded lo sàn.
        /// </summary>
        void ApplyChipArmor()
        {
            if (health != null)
            {
                health.DamageScale = chipDamageScale;
                if (!IsWrecked) health.Floor = Mathf.Max(1f, health.MaxHealth * chipFloorFraction);
            }
            if (ship == null) return;
            // Trước khi mắc cọc không ai giữ chân được — giữ được là tiến độ đứng yên,
            // triều (đi theo tiến độ) không bao giờ cạn. Mắc rồi thì phải áp mạn để bắt.
            ship.Unblockable = !IsWrecked;
        }

        WaveRunner Runner
        {
            get
            {
                if (runner == null) runner = Object.FindFirstObjectByType<WaveRunner>();
                return runner;
            }
        }

        /// <summary>Không máu: kỳ hạm đã tới Ô Nước Kiệt trên luồng của nó.</summary>
        bool ReachedLowWaterCell() =>
            !ship.IsApproaching && Runner != null && ship.PathProgress >= Runner.LowWaterProgress;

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

        /// <summary>Máu chạm sàn: không chìm (sàn giữ nó lại) — mắc cọc, hoặc theo luật cũ thì bỏ trận.</summary>
        void OnDamaged(float amount, DamagePacket packet)
        {
            if (noHealth) return;   // chỉ áp mạn mới làm nó gục — xem DrainWhileBoarded
            // Bám sử: lúc nước rút, CỌC đâm thủng nốt chỗ thân còn lại thì MẮC CỌC.
            // Chỉ cọc mới làm mắc cọc: tháp bắn tụt sàn thì nó vẫn lết tới với 1 máu,
            // bỏ trống luồng thì nó tới đài chỉ huy — đúng bài học của trận đánh.
            if (captureMode && IsTrapped && !IsWrecked && !IsCaptured
                && packet.Source is StakeField && health.Current <= health.Floor)
            {
                Wreck();
                return;
            }

            // Luật đánh chìm: đã mắc cọc mà HẾT MÁU (chạm sàn 1) thì gục — phim kết trận.
            // Sàn giữ 1 chứ không về 0: tới 0 thì EnemyShip.OnDied tắt thuyền và gắn
            // SinkingWreck ngay, giành quyền với phim.
            // So với 1 chứ không với Floor: khung mắc cọc đầu tiên sàn còn ở 50% (Update
            // mới hạ), so với Floor là phim chạy ngay lúc mắc.
            if (!captureMode && IsTrapped && !IsSinking && health.Current <= 1f)
            {
                BeginSinking();
                return;
            }

            if (!allowFrontlineDefeat) return;
            if (IsDefeated || IsTrapped || health.Floor <= 0f) return;
            if (health.Current > health.Floor) return;

            IsDefeated = true;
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
            if (IsSinking) return;   // phim kết trận lái thân thuyền

            if (noHealth) { UpdateNoHealth(); return; }

            // Chưa mắc cọc thì gần như không giết nổi; mắc cọc thì phơi sườn hoàn
            // toàn. Xem ghi chú ở frontlineDamageScale.
            bool trapped = IsTrapped;
            if (health != null)
            {
                health.DamageScale = trapped ? 1f : frontlineDamageScale;
                // Đặt mỗi khung chứ không ở Awake: EnemyShip.Spawn đổi máu tối đa theo
                // độ khó sau Awake. Mắc cọc rồi thì sàn về 1 — phải đánh hết mới gục.
                if (!trapped && !captureMode)
                    health.Floor = Mathf.Max(1f, health.MaxHealth * untrappedFloorFraction);
                else if (trapped && !IsWrecked)
                    health.Floor = 1f;
            }

            if (trapped && !trappedRaised)
            {
                trappedRaised = true;
                Debug.Log("[Flagship] Kỳ hạm Hoằng Tháo MẮC CỌC — mất giáp, thủy quân ta xuất kích.");
                TrappedOnStakes?.Invoke(this);
            }

            if (IsWrecked) { Wallow(); return; }
            if (trapped) Rage();
            // Còn ngoài biển thì chưa gọi hộ tống ra cửa sông; mắc cọc rồi thì thôi gọi.
            if (!trapped && !ship.IsApproaching) CallEscorts();
        }

        /// <summary>
        /// Luật không máu: đi tới Ô Nước Kiệt (triều theo tiến độ nó, cạn đúng lúc tới),
        /// mắc cọc ở đó — Tổng phản công — rồi chờ thuyền ta áp mạn, vừa bắn trả.
        /// </summary>
        void UpdateNoHealth()
        {
            ApplyChipArmor();

            if (!IsWrecked)
            {
                if (ReachedLowWaterCell())
                {
                    Wreck();
                    ship.Unblockable = false;
                    trappedRaised = true;
                    TrappedOnStakes?.Invoke(this);
                    return;
                }
                if (!ship.IsApproaching) CallEscorts();
                return;
            }

            Rage();
            CallRelief();
            Wallow();
        }

        /// <summary>
        /// Không máu, đang mắc cọc: Hoằng Tháo gọi cứu viện theo nhịp tới khi bị bắt. Áp mạn lâu
        /// (noHealthBoardSeconds) cộng cứu viện là áp lực của đợt 8 — thủy quân phải vừa bắt vừa chặn.
        /// </summary>
        void CallRelief()
        {
            if (IsCaptured || reliefPerCall <= 0 || Runner == null) return;
            reliefTimer -= Time.deltaTime;
            if (reliefTimer > 0f) return;
            reliefTimer = reliefInterval;
            for (int i = 0; i < reliefPerCall; i++)
            {
                var data = relief != null && relief.Length > 0 ? relief[reliefIndex++ % relief.Length] : escort;
                if (data != null) Runner.SpawnRelief(data);
            }
        }

        /// <summary>
        /// Mắc cọc: thân thủng, nằm nghiêng giữa bãi, không chạy được nữa. Hoằng
        /// Tháo còn trên boong — việc còn lại là của thuyền ta (sử chép quân ta bắt
        /// được Hoằng Tháo và giết đi).
        /// </summary>
        void Wreck()
        {
            IsWrecked = true;
            wreckedAt = Time.time;
            wreckBase = transform.rotation;
            boardTimer = 0f;
            if (health != null && !noHealth) health.Floor = 1f;
            wreckedNormalized = health != null ? health.Normalized : 1f;
            // Từ giờ kỳ hạm tự giữ chỗ (Wallow) — nhưng KHÔNG tắt EnemyShip: tắt là
            // rời EnemyRegistry, và thuyền ta mất dấu nó. Xem DrivenExternally.
            ship.DrivenExternally = true;
            ship.ExternalSpeed = 0f;
            // Tháp thôi bắn — Hoằng Tháo phải bị bắt, không phải bắn chết. Luật không chết được thì
            // cứ bắn (chỉ trầy xước); thanh máu tụt theo áp mạn ở DrainWhileBoarded.
            if (!noHealth) ship.Untargetable = true;
            Debug.Log("[Flagship] Kỳ hạm Hoằng Tháo MẮC CỌC — chờ thuyền ta áp mạn.");
            Wrecked?.Invoke(this);
        }

        /// <summary>Nằm mắc cọc: nghiêng dần, đếm thời gian bị áp mạn.</summary>
        void Wallow()
        {
            ship.ExternalSpeed = 0f;

            // Đứng yên tại chỗ mắc, chỉ nổi theo mặt nước — không gọi PlaceOnRoute,
            // vì nó xoay mũi mỗi khung và sẽ giằng co với độ nghiêng.
            var tide = TideSystem.Instance;
            if (tide != null && ship.Data != null)
            {
                var p = transform.position;
                p.y = tide.WaterY - ship.Data.draft - 0.15f * (tiltNow / Mathf.Max(1f, wreckTilt));
                transform.position = p;
            }

            tiltNow = Mathf.MoveTowards(tiltNow, wreckTilt, wreckTilt * Time.deltaTime);
            transform.rotation = wreckBase * Quaternion.Euler(0f, 0f, tiltNow);

            if (IsCaptured) return;
            if (ship.IsEngaged) boardTimer += Time.deltaTime;
            if (noHealth) DrainWhileBoarded();
            if (boardTimer < BoardSeconds) return;

            IsCaptured = true;
            Debug.Log("[Flagship] BẮT ĐƯỢC HOẰNG THÁO.");
            // Không máu: áp mạn đủ lâu là gục — phim chìm lo kết trận (không qua Captured,
            // nhánh ấy của MatchDirector báo thắng không phim).
            if (noHealth) { BeginSinking(); return; }
            Captured?.Invoke(this);
        }

        /// <summary>
        /// Không chết được, đang bị áp mạn: thanh máu tụt theo CaptureProgress từ mức lúc mắc cọc
        /// về boardedFloorFraction. Hạ sàn cùng lúc, kẻo đòn trầy xước kế tiếp kéo máu lên sàn cũ.
        /// </summary>
        void DrainWhileBoarded()
        {
            if (health == null) return;
            float target = Mathf.Lerp(wreckedNormalized, boardedFloorFraction, CaptureProgress);
            health.Floor = Mathf.Max(1f, health.MaxHealth * target);
            if (health.Normalized > target) health.SetNormalized(target);
        }

        /// <summary>
        /// Gục giữa bãi cọc: thôi chạy, thôi nhận sát thương, tháp thôi bắn. Phim
        /// FlagshipSinkCinematic lo phần còn lại và gọi Scuttle khi tới cảnh chìm.
        /// </summary>
        void BeginSinking()
        {
            IsSinking = true;
            if (health != null) health.DamageScale = 0f;
            ship.DrivenExternally = true;
            ship.ExternalSpeed = 0f;
            ship.Untargetable = true;
            Debug.Log("[Flagship] Kỳ hạm Hoằng Tháo GỤC giữa bãi cọc — phim kết trận.");
            Sinking?.Invoke(this);
        }

        /// <summary>
        /// Lính trên kỳ hạm bắn trả thuyền ta đang vây — Tổng phản công phải trả giá,
        /// không phải một cuộc dạo chơi.
        /// </summary>
        void Rage()
        {
            if (rageDamage <= 0f || rageRangeCells <= 0f) return;
            rageTimer -= Time.deltaTime;
            if (rageTimer > 0f) return;
            rageTimer = rageInterval;

            float cell = GridManager.Instance != null ? GridManager.Instance.CellSize : 1f;
            float range = rageRangeCells * cell;
            AlliedUnit target = null;
            float best = range * range;
            var allies = AllyRegistry.Active;
            for (int i = 0; i < allies.Count; i++)
            {
                var a = allies[i];
                if (a == null || !a.IsAlive) continue;
                Vector3 d = a.transform.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; target = a; }
            }
            if (target == null || target.Health == null) return;
            target.Health.TakeDamage(new DamagePacket(rageDamage, DamageType.Arrow, this));
            ImpactVfx.Play(ImpactKind.ArrowHit, target.transform.position + Vector3.up * 0.6f);
        }

        /// <summary>Kết liễu: cho kỳ hạm chìm hẳn (bảng tổng kết, tiền thưởng).</summary>
        public void Scuttle()
        {
            if (health == null || !health.IsAlive) return;
            IsWrecked = false;
            health.Floor = 0f;
            health.DamageScale = 1f;
            health.TakeDamage(new DamagePacket(health.Current + 10f, DamageType.Impact, this));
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
