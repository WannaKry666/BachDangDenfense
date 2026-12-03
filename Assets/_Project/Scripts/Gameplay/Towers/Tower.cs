using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Tháp trên bờ: chọn mục tiêu, quay nòng, bắn theo nhịp.
    /// Ưu tiên chiếc đi xa nhất dọc luồng sông — chuẩn của thể loại,
    /// và ở đây còn hợp lý hơn vì chiếc đó gần phòng tuyến nhất.
    /// </summary>
    public sealed class Tower : MonoBehaviour, IPlaceable, IUpgradeable
    {
        [SerializeField] TowerData data;
        [SerializeField] Transform muzzle;
        [SerializeField] Transform turret;

        [Header("Phản hồi khi bắn")]
        [Tooltip("Góc vung ngược của cánh tay khi bắn, tính bằng độ. Để 0 là tắt. " +
                 "Máy bắn đá cần con số lớn vì nó bắn thưa; cung thủ bắn dày nên để nhỏ, " +
                 "không thì nòng rung liên tục trông như hỏng.")]
        [Range(0f, 60f)][SerializeField] float fireKickAngle = 26f;

        [Tooltip("Cú vung tắt dần trong bao lâu, tính bằng giây.")]
        [Range(0.05f, 1.5f)][SerializeField] float fireKickDecay = 0.35f;

        ObjectPool<Projectile> projectiles;
        System.Action<Projectile> releaseProjectile;   // cache: method group cấp phát delegate mới mỗi phát bắn
        Quaternion aimRotation = Quaternion.identity;
        float fireKick;              // 1 ngay lúc bắn, tắt dần về 0
        Transform poolHolder;
        Vector2Int cell;
        float cooldown;
        float supportTimer;
        float supportBonus;
        int upgradeLevel;
        string displayName;
        DamageType damageType;

        public TowerData Data => data;
        public Vector2Int Cell => cell;
        public int UpgradeLevel => upgradeLevel;

        /// <summary>Tên hiện tại — một bậc "hoá thành" đổi được nó (Cung thủ → Nỏ liên châu).</summary>
        public string DisplayName => displayName ?? (data != null ? data.displayName : "");

        /// <summary>Kiểu sát thương hiện tại — một bậc "hoá thành" đổi được nó.</summary>
        public DamageType DamageType => damageType;

        public string StatLine => data == null ? "" :
            "Sát thương " + Mathf.RoundToInt(EffectiveDamage)
            + "   ·   Tầm " + (data.rangeInCells + BonusRangeCells).ToString("0.#") + " ô";

        // Đọc được từ ngoài để bảng thông tin hiện chỉ số sau nâng cấp, nhưng
        // chỉ chính tháp mới sửa được — nâng cấp phải đi qua TryUpgrade.
        public float BonusDamage { get; private set; }
        public float BonusFireRate { get; private set; }
        public float BonusRangeCells { get; private set; }

        public float RangeWorld
        {
            get
            {
                if (data == null) return 0f;
                float cellSize = GridManager.Instance != null ? GridManager.Instance.CellSize : 1f;
                return (data.rangeInCells + BonusRangeCells) * cellSize;
            }
        }

        float rallyTimer;
        float rallyBonus;

        // Hào quang (support) và Trống thúc quân (rally) lấy cái CAO HƠN, không
        // nhân nhau. Nhân thì tháp đứng cạnh Ngô Quyền lúc gióng trống được +68% —
        // trống thành thứ chỉ dùng chồng lên hào quang, không còn là một lựa chọn riêng.
        float EffectiveFireRate =>
            (data.fireRate + BonusFireRate)
            * (1f + Mathf.Max(supportTimer > 0f ? supportBonus : 0f,
                              rallyTimer > 0f ? rallyBonus : 0f))
            * (AmbushStruck ? 1f + ambushFireRateBonus : 1f);

        float EffectiveDamage => (data.damage + BonusDamage) * (AmbushStruck ? ambushDamageMul : 1f);

        // ---- phục binh lau sậy (docs/PLAN-Gameplay-BamSu-TD.md, mục 3) ----
        //
        // Bản 2026-10-21 lần 3: phục binh BẮN NGAY khi dựng, giá như tháp thường.
        // Nét lịch sử còn lại là cú PHỤC KÍCH lúc triều rút: Nước Rút Lớn tới thì
        // chúng bừng lên theo dải (MatchDirector.SignalAmbush) và bắn mạnh gấp bội.

        [Header("Phục binh")]
        [Tooltip("Lúc phục kích (triều rút), sát thương nhân bấy nhiêu lần.")]
        [SerializeField] float ambushDamageMul = 2.5f;
        [Tooltip("Lúc phục kích, nhịp bắn tăng bấy nhiêu phần (0.3 = +30%).")]
        [SerializeField] float ambushFireRateBonus = 0.3f;

        /// <summary>Tháp dựng cạnh lau sậy — phục binh: bắn như thường, triều rút thì phục kích.</summary>
        public bool IsAmbush { get; private set; }

        /// <summary>Đã phục kích (Nước Rút Lớn): sát thương và nhịp bắn tăng tới hết trận.</summary>
        public bool AmbushStruck { get; private set; }

        /// <summary>Không còn cơ chế nấp — luôn false. Giữ để ShipGunner và code cũ đọc được.</summary>
        public bool Concealed => false;

        float revealTimer = -1f;

        /// <summary>TowerPlacer gọi khi dựng trên ô phục binh.</summary>
        public void MakeAmbush() => IsAmbush = true;

        /// <summary>Hiệu lệnh phục kích: bừng lên sau <paramref name="delay"/> giây.</summary>
        public void RevealAmbush(float delay)
        {
            if (!IsAmbush || AmbushStruck) return;
            revealTimer = Mathf.Max(0f, delay);
        }

        void TickAmbush()
        {
            if (revealTimer < 0f) return;
            revealTimer -= Time.deltaTime;
            if (revealTimer > 0f) return;
            revealTimer = -1f;
            AmbushStruck = true;
            BuildPop.Play(gameObject);
            ImpactVfx.CastPulse(transform.position, 2.5f, new Color(1f, 0.75f, 0.3f, 0.8f));
        }

        void Awake()
        {
            // Tháp đặt sẵn trong scene không đi qua Initialize, nên dựng pool ở đây.
            if (data != null && projectiles == null) BuildPool();
            if (data != null) ResetIdentity();
        }

        void Start()
        {
            // Suy ô từ vị trí cho tháp đặt sẵn, giống Stake và SupportTower đã
            // làm. Thiếu bước này thì Cell của chúng vĩnh viễn là (0,0) —
            // hôm nay chưa ai đọc nên chưa hỏng, nhưng ai dùng tới là dính bẫy.
            // Ở Start chứ không phải Awake: GridManager.Instance chỉ chắc chắn
            // có sau khi mọi Awake đã chạy xong.
            if (data != null && cell == Vector2Int.zero && GridManager.Instance != null)
                cell = GridManager.Instance.WorldToCell(transform.position);
        }

        void OnEnable() => TowerRegistry.Register(this);
        void OnDisable() => TowerRegistry.Unregister(this);

        public void Initialize(TowerData towerData, Vector2Int gridCell)
        {
            data = towerData;
            cell = gridCell;
            BuildPool();
            ResetIdentity();
        }

        void ResetIdentity()
        {
            displayName = data.displayName;
            damageType = data.damageType;
        }

        void BuildPool()
        {
            // Dọn kho cũ trước. Tháp dựng từ bệ đi qua CẢ Awake lẫn Initialize —
            // Awake thấy prefab đã có sẵn data nên dựng một kho, rồi Initialize
            // dựng thêm kho nữa. Kho đầu bị bỏ rơi nhưng vẫn treo làm con của
            // tháp, mang theo 4 viên đạn nạp sẵn không ai bắn. Không lỗi, không
            // thấy — chỉ lặng lẽ nhân đôi.
            if (poolHolder != null) Destroy(poolHolder.gameObject);
            projectiles = null;

            if (data == null || data.projectilePrefab == null) return;

            poolHolder = new GameObject($"{data.displayName} — đạn").transform;
            poolHolder.SetParent(transform, false);
            projectiles = new ObjectPool<Projectile>(data.projectilePrefab, poolHolder, 4);
            releaseProjectile = projectiles.Release;
        }

        /// <summary>Hào quang Ngô Quyền gọi mỗi khung hình; hết hạn thì buff tự tắt.</summary>
        public void ApplySupport(float fireRateBonus, float hold)
        {
            if (fireRateBonus > supportBonus || supportTimer <= 0f) supportBonus = fireRateBonus;
            supportTimer = Mathf.Max(supportTimer, hold);
        }

        /// <summary>
        /// Quân lệnh "Trống thúc quân" gọi một lần, hiệu lực trong một khoảng.
        /// Tách khỏi ApplySupport vì cái kia phải được làm mới mỗi khung hình.
        /// </summary>
        public void ApplyRally(float fireRateBonus, float duration)
        {
            rallyBonus = Mathf.Max(rallyBonus, fireRateBonus);
            rallyTimer = Mathf.Max(rallyTimer, duration);
        }

        /// <summary>Bậc nâng cấp kế tiếp, hoặc null nếu đã tối đa.</summary>
        public TowerUpgrade NextUpgrade =>
            data != null && data.upgrades != null && upgradeLevel < data.upgrades.Length
                ? data.upgrades[upgradeLevel]
                : null;

        /// <summary>
        /// Áp dụng bậc nâng cấp kế tiếp. Việc trừ quân lương do bên gọi lo
        /// (TowerPlacer.Upgrade hỏi EconomySystem trước).
        /// </summary>
        public bool TryUpgrade()
        {
            var next = NextUpgrade;
            if (next == null) return false;

            Apply(next);
            return true;
        }

        /// <summary>
        /// Áp lại <paramref name="level"/> bậc đầu, không tính tiền. TowerPlacer
        /// gọi sau khi đổi hình ở một bậc "hoá thành": tháp mới dựng từ prefab
        /// mới, nên phải được trả lại đúng những bậc tháp cũ đã mua.
        /// </summary>
        public void RestoreUpgrades(int level)
        {
            while (upgradeLevel < level && NextUpgrade != null) Apply(NextUpgrade);
        }

        void Apply(TowerUpgrade step)
        {
            BonusDamage += step.damageBonus;
            BonusFireRate += step.fireRateBonus;
            BonusRangeCells += step.rangeBonus;
            if (!string.IsNullOrEmpty(step.becomes)) displayName = step.becomes;
            if (step.changeDamageType) damageType = step.damageType;
            upgradeLevel++;
        }

        void Update()
        {
            if (data == null) return;

            if (supportTimer > 0f) supportTimer -= Time.deltaTime;
            if (rallyTimer > 0f)
            {
                rallyTimer -= Time.deltaTime;
                if (rallyTimer <= 0f) rallyBonus = 0f;
            }
            TickAmbush();

            cooldown -= Time.deltaTime;
            if (fireKick > 0f) fireKick -= Time.deltaTime / Mathf.Max(0.01f, fireKickDecay);

            float interval = 1f / Mathf.Max(0.01f, EffectiveFireRate);
            var target = FindTarget();
            if (target == null)
            {
                // Không có mục tiêu thì không tích đạn: tối đa sẵn sàng bắn ngay một phát.
                if (cooldown < 0f) cooldown = 0f;
                return;
            }

            AimAt(target.transform.position);

            if (cooldown <= 0f)
            {
                Fire(target);
                // Cộng dồn chứ không đặt lại: phần dư của khung hình được giữ, nên nhịp
                // bắn không bị làm tròn lên theo khung — DPS như nhau ở ×1 lẫn ×4.
                cooldown = Mathf.Max(cooldown + interval, -interval);
            }
        }

        EnemyShip FindTarget()
        {
            float rangeSqr = RangeWorld * RangeWorld;
            EnemyShip best = null;
            float bestProgress = -1f;

            var list = EnemyRegistry.Active;
            for (int i = 0; i < list.Count; i++)
            {
                var enemy = list[i];
                if (enemy == null || !enemy.IsAlive || enemy.Untargetable) continue;

                if ((enemy.transform.position - transform.position).sqrMagnitude > rangeSqr) continue;

                if (enemy.PathProgress > bestProgress)
                {
                    bestProgress = enemy.PathProgress;
                    best = enemy;
                }
            }

            return best;
        }

        /// <summary>
        /// Quay về phía mục tiêu, và giật một cái mỗi khi bắn.
        ///
        /// Cú giật không phải để đẹp. Máy bắn đá bắn 0,35 phát mỗi giây — gần ba
        /// giây mới một phát — nên gần như lúc nào nhìn vào nó cũng thấy đứng im.
        /// Người chơi bỏ 130 quân lương rồi kết luận nó hỏng, trong khi nó vẫn
        /// bắn và vẫn giết đều. Một thứ CHẠY ĐÚNG mà trông như chết thì vẫn là
        /// hỏng, chỉ là hỏng ở chỗ khác.
        ///
        /// Giữ hướng ngắm riêng khỏi hướng hiển thị: nếu cộng thẳng góc giật vào
        /// turret.rotation thì khung sau Slerp sẽ nội suy từ cái tư thế đã giật,
        /// và nòng trôi dần đi mỗi phát bắn.
        /// </summary>
        void AimAt(Vector3 worldPoint)
        {
            if (turret == null) return;

            Vector3 flat = worldPoint - turret.position;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.0001f) return;

            aimRotation = Quaternion.Slerp(
                aimRotation,
                Quaternion.LookRotation(flat, Vector3.up),
                12f * Time.deltaTime);

            // Vung ngược ra sau rồi trả về — đọc ra ngay là "vừa ném một phát".
            float kick = fireKick * fireKick;
            turret.rotation = aimRotation * Quaternion.Euler(-fireKickAngle * kick, 0f, 0f);
        }

        void Fire(EnemyShip target)
        {
            fireKick = 1f;

            var shot = new ShotPayload(
                new DamagePacket(EffectiveDamage, damageType, this),
                data.burnDamagePerSecond,
                data.burnDuration);

            if (projectiles == null)
            {
                // Không có prefab đạn thì đánh thẳng vào mục tiêu.
                target.Health.TakeDamage(shot.Packet);
                if (shot.CausesBurn)
                    BurningStatus.Apply(target.gameObject,
                        shot.BurnDamagePerSecond, shot.BurnDuration, this);
                return;
            }

            Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up;
            var bullet = projectiles.Get(origin, Quaternion.identity);

            if (!data.ballistic)
            {
                GameAudio.Play(Sfx.BowShot, 0.6f);
                bullet.Launch(target, shot, releaseProjectile);
                return;
            }

            GameAudio.Play(Sfx.CatapultShot);

            // Máy bắn đá: ngắm vào chỗ thuyền SẼ tới, không phải chỗ nó đang đứng.
            // Thời gian bay tính từ khoảng cách hiện tại rồi tính lại một lượt
            // nữa cho điểm đón — một vòng lặp là đủ, hai vòng không khác gì.
            float distance = Vector3.Distance(origin, target.transform.position);
            float travel = distance / data.projectileSpeed;

            Vector3 aim = target.PredictPosition(travel);
            travel = Vector3.Distance(origin, aim) / data.projectileSpeed;
            aim = target.PredictPosition(travel);

            bullet.LaunchAt(aim, data.SplashRadiusWorld, travel, shot, releaseProjectile);
        }

        void OnDrawGizmosSelected()
        {
            if (data == null) return;
            Gizmos.color = new Color(0.55f, 0.29f, 0.18f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, RangeWorld);
        }
    }
}
