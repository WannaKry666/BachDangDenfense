using System.Collections;
using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Thuyền soái đánh nhau — kiểu tướng tower defense.
    ///
    /// Ông không tự tay chém. Ông đứng mũi thuyền chỉ kiếm; cung thủ trên thuyền
    /// bắn, và thuyền áp mạn giữ chân thuyền địch. Việc chính là CHẶN chứ không
    /// phải giết: trận đấu là cầm cự tới Nước Rút Lớn, nên một chiếc thuyền địch
    /// đứng im giữa sông đáng giá hơn một chiếc bị bắn mất nửa máu.
    ///
    /// Đứng yên thì tự áp mạn chiếc địch gần nhất trong tầm, như tướng Kingdom
    /// Rush tự lao vào lính đi ngang. Người chơi ra lệnh đi thì bỏ ngay mục tiêu
    /// mà đi — lệnh tay luôn thắng. Tới nơi thì chỗ đó thành chỗ canh mới; đánh
    /// xong thì quay về chỗ canh.
    ///
    /// Bị đánh chìm thì rút về soái kỳ, <see cref="respawnSeconds"/> giây sau ra
    /// lại. Không thêm điều kiện thua — thua đã có lá cờ lo. Cái giá là thời gian
    /// vắng mặt: không hào quang, không quân lệnh.
    ///
    /// Áp mạn dùng lại đúng chỗ đậu của thuyền doanh trại (EnemyShip.FindBerth /
    /// TryEngage) qua <see cref="IShipBlocker"/>, nên địch chém lại ông và bắn
    /// tên vào ông theo cùng luật với thuyền ta.
    /// </summary>
    [RequireComponent(typeof(Health))]
    [RequireComponent(typeof(CommanderMotor))]
    public sealed class CommanderCombat : MonoBehaviour, IShipBlocker
    {
        /// <summary>Thuyền soái đang có mặt trên sông. EnemyShip dùng để chọn đích bắn tên.</summary>
        public static CommanderCombat Active { get; private set; }

        [Header("Máu")]
        [Min(1f)] public float maxHealth = 600f;
        [Min(0f)] public float armor = 5f;

        [Tooltip("Không bị đánh bấy nhiêu giây thì bắt đầu hồi máu. Đang áp mạn thì không hồi.")]
        [Min(0f)] public float regenDelay = 5f;
        [Tooltip("Mỗi giây hồi bấy nhiêu phần máu tối đa.")]
        [Range(0f, 1f)] public float regenFraction = 0.04f;

        [Tooltip("Bị đánh chìm thì vắng mặt bấy nhiêu giây rồi ra lại ở soái kỳ.")]
        [Min(1f)] public float respawnSeconds = 20f;

        [Header("Cung thuyền")]
        [Tooltip("Tầm bắn, tính bằng số ô lưới.")]
        [Min(0.5f)] public float bowRangeInCells = 5f;
        [Tooltip("Sát thương mỗi phát — xuyên giáp nhưng thấp. Ông giỏi chặn, dở giết.")]
        [Min(0f)] public float bowDamage = 10f;
        [Min(0.1f)] public float bowInterval = 1f;

        [Tooltip("Mũi tên bay — dùng chung prefab với tháp cung thủ (MuiTenCung). " +
                 "Bỏ trống thì trúng ngay, không có gì bay.")]
        [SerializeField] Projectile arrowPrefab;

        [Tooltip("Phóng to mũi tên. Prefab làm theo cỡ tháp (dài ~1); bay ra từ dưới buồm của " +
                 "một con thuyền dài 9 thì nhìn từ camera TD gần như không thấy.")]
        [Min(0.1f)] public float arrowScale = 1.6f;

        [Tooltip("Tên lửa cho quân lệnh Hỏa công — dùng chung prefab với tháp hoả tiễn (MuiTen). " +
                 "Bỏ trống thì lửa bén ngay tại chỗ, không có gì bay.")]
        [SerializeField] Projectile fireArrowPrefab;

        [Tooltip("Hai mũi liền nhau trong một loạt Hỏa công cách nhau bấy nhiêu giây.")]
        [Min(0f)] public float volleyInterval = 0.08f;

        [Header("Áp mạn")]
        [Tooltip("Đứng yên thì tự áp mạn thuyền địch trong bấy nhiêu ô quanh chỗ canh.")]
        [Min(0.5f)] public float engageRadiusInCells = 3f;
        [Tooltip("Địch kéo ra xa chỗ canh hơn bấy nhiêu ô thì thôi đuổi.")]
        [Min(1f)] public float leashInCells = 5f;
        [Min(0.2f)] public float engageDistance = 1.2f;
        [Tooltip("Nửa bề ngang thân thuyền soái — để tính chỗ đậu sát mạn địch.")]
        [Min(0.2f)] public float halfWidth = 0.9f;

        CommanderMotor motor;
        CommanderAura aura;
        Health health;

        EnemyShip prey;
        bool engaged;
        Vector3 post;
        float stuckTimer;
        float bowTimer;
        float lastHitTime = -999f;

        float downTimer;
        Renderer[] hidden;

        public Health Health => health;

        /// <summary>Đang bị đánh chìm, chờ ra lại ở soái kỳ.</summary>
        public bool IsDown { get; private set; }

        public float RespawnRemaining => IsDown ? Mathf.Max(0f, downTimer) : 0f;

        public bool IsAlive => !IsDown && health != null && health.IsAlive;

        /// <summary>Đang áp mạn chiếc này (null nếu không).</summary>
        public EnemyShip Prey => engaged ? prey : null;

        float Cell => GridManager.Instance != null ? GridManager.Instance.CellSize : 1f;

        void Awake()
        {
            motor = GetComponent<CommanderMotor>();
            aura = GetComponent<CommanderAura>();
            health = GetComponent<Health>();
            health.Configure(maxHealth, armor, 0f);
        }

        void OnEnable()
        {
            Active = this;
            health.Damaged += OnDamaged;
            motor.Ordered += OnOrdered;
        }

        void OnDisable()
        {
            if (Active == this) Active = null;
            health.Damaged -= OnDamaged;
            motor.Ordered -= OnOrdered;
            Release();
        }

        /// <summary>Lệnh đi (của người chơi, hay của chính lớp này khi về chỗ canh): đích thành chỗ canh mới.</summary>
        void OnOrdered(Vector3 destination)
        {
            post = destination;
            Release();
        }

        ObjectPool<Projectile> arrows;
        ObjectPool<Projectile> fireArrows;
        Transform arrowHolder;
        CrewMember[] archers;
        int nextArcher;

        void Start()
        {
            post = transform.position;
            archers = GetComponentsInChildren<CrewMember>(true);

            if (arrowPrefab == null && fireArrowPrefab == null) return;
            // Kho tên đặt ở GỐC cảnh, không làm con của thuyền: tháp đứng yên nên
            // để kho làm con cũng được, còn thuyền soái đi lại — mũi tên đang bay
            // mà là con của thuyền thì trôi theo thuyền.
            arrowHolder = new GameObject("Thuyen soai — ten").transform;
            if (arrowPrefab != null) arrows = new ObjectPool<Projectile>(arrowPrefab, arrowHolder, 4);
            if (fireArrowPrefab != null) fireArrows = new ObjectPool<Projectile>(fireArrowPrefab, arrowHolder, 8);
        }

        /// <summary>
        /// Hỏa công: cung thủ trên boong phóng một loạt tên lửa, mỗi mũi bay vòng
        /// cung tới một điểm rồi bén lửa trong bán kính. Lửa chỉ bén lúc tên rơi
        /// xuống, không phải lúc bấm. Thuyền bị đánh chìm giữa loạt thì thôi bắn.
        /// </summary>
        public void LaunchFireVolley(IReadOnlyList<Vector3> points, float splashRadius,
                                     float travelSeconds, in ShotPayload shot)
        {
            if (points == null || points.Count == 0 || !IsAlive) return;

            if (fireArrows == null)
            {
                for (int i = 0; i < points.Count; i++) Scorch(points[i], splashRadius, shot);
                return;
            }

            StartCoroutine(FireVolley(new List<Vector3>(points), splashRadius, travelSeconds, shot));
        }

        IEnumerator FireVolley(List<Vector3> points, float splashRadius, float travelSeconds, ShotPayload shot)
        {
            var wait = volleyInterval > 0f ? new WaitForSeconds(volleyInterval) : null;

            for (int i = 0; i < points.Count; i++)
            {
                if (!IsAlive) yield break;

                var arrow = fireArrows.Get(NextArrowOrigin(), Quaternion.identity);
                arrow.transform.localScale = fireArrowPrefab.transform.localScale * arrowScale;
                arrow.LaunchAt(points[i], splashRadius, travelSeconds, shot, fireArrows.Release);
                GameAudio.Play(Sfx.BowShot, 0.5f);

                if (wait != null) yield return wait;
            }
        }

        /// <summary>Không có tên lửa thì bén lửa thẳng tại chỗ — như tháp không đạn.</summary>
        static void Scorch(Vector3 point, float radius, in ShotPayload shot)
        {
            float radiusSqr = radius * radius;
            var ships = EnemyRegistry.Active;

            for (int i = ships.Count - 1; i >= 0; i--)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;

                Vector3 flat = ship.transform.position - point;
                flat.y = 0f;
                if (flat.sqrMagnitude > radiusSqr) continue;

                ship.Health.TakeDamage(shot.Packet);
                if (shot.CausesBurn)
                    BurningStatus.Apply(ship.gameObject, shot.BurnDamagePerSecond, shot.BurnDuration, shot.Packet.Source);
            }
        }

        void OnDestroy()
        {
            if (arrowHolder != null) Destroy(arrowHolder.gameObject);
        }

        /// <summary>Chỗ tên bay ra: lần lượt từng lính trên boong, ngang ngực.</summary>
        Vector3 NextArrowOrigin()
        {
            if (archers == null || archers.Length == 0) return transform.position + Vector3.up * 2f;
            var archer = archers[nextArcher++ % archers.Length];
            return archer != null ? archer.transform.position + Vector3.up * archer.transform.lossyScale.y * 0.8f
                                  : transform.position + Vector3.up * 2f;
        }

        float rallyTimer;

        /// <summary>Trống thúc quân: hồi đầy máu, không bị đánh chìm trong một lúc — như thuyền ta.</summary>
        public void Rally(float duration)
        {
            if (!IsAlive) return;
            health.Heal(health.MaxHealth);
            rallyTimer = Mathf.Max(rallyTimer, duration);
            health.Floor = 1f;
        }

        void OnDamaged(float amount, DamagePacket packet) => lastHitTime = Time.time;

        void Update()
        {
            if (IsDown)
            {
                downTimer -= Time.deltaTime;
                if (downTimer <= 0f) Respawn();
                return;
            }

            if (rallyTimer > 0f)
            {
                rallyTimer -= Time.deltaTime;
                if (rallyTimer <= 0f) health.Floor = 0f;
            }

            if (!health.IsAlive)
            {
                GoDown();
                return;
            }

            Regenerate();

            if (motor.IsMoving)
            {
                // Lệnh tay luôn thắng: đang đi thì không giữ ai, chỉ bắn với theo.
                Release();
            }
            else if (engaged)
            {
                Hold();
            }
            else if (prey != null)
            {
                Approach();
            }
            else
            {
                prey = FindPrey();
                if (prey == null) ReturnToPost();
            }

            Shoot();
        }

        void Regenerate()
        {
            if (engaged) return;
            if (Time.time - lastHitTime < regenDelay) return;
            if (health.Normalized >= 1f) return;
            health.Heal(health.MaxHealth * regenFraction * Time.deltaTime);
        }

        EnemyShip FindPrey()
        {
            float radius = engageRadiusInCells * Cell;
            float radiusSqr = radius * radius;

            EnemyShip best = null;
            float bestProgress = float.NegativeInfinity;

            var ships = EnemyRegistry.Active;
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;
                if (Flat(ship.transform.position - post).sqrMagnitude > radiusSqr) continue;
                if (!ship.HasBerthFor(this)) continue;

                // Kỳ hạm trong tầm thì luôn nhắm nó trước: ghim nó trên bãi cọc lúc
                // nước rút là việc của chính ông trong cú kết. Còn lại chặn chiếc
                // đi xa nhất — nó gần phòng tuyến nhất.
                float score = ship.PathProgress + (ship.Flagship != null ? 10f : 0f);
                if (score <= bestProgress) continue;
                bestProgress = score;
                best = ship;
            }

            stuckTimer = 0f;
            return best;
        }

        /// <summary>Chèo tới chỗ đậu trống gần nhất bên mạn địch rồi áp vào.</summary>
        void Approach()
        {
            float leash = leashInCells * Cell;
            if (prey == null || !prey.IsAlive || Flat(prey.transform.position - post).sqrMagnitude > leash * leash)
            {
                Release();
                return;
            }

            int slot = prey.FindBerth(this, BesideOf(prey));
            if (slot < 0) { Release(); return; }

            Vector3 berth = prey.BerthPosition(slot, halfWidth, out _);
            Vector3 before = transform.position;
            StepToward(berth);

            // Chỗ đậu trên đất thì chỉ tới được mép nước — nới tầm áp thêm, như thuyền ta.
            float reach = WaterPathfinder.IsWater(berth) ? engageDistance : engageDistance + 1.5f;
            if (Flat(transform.position - berth).magnitude <= reach && prey.TryEngage(this, slot))
            {
                engaged = true;
                return;
            }

            // Bờ hay cồn chắn giữa đường: đừng chèo vào vách mãi.
            stuckTimer = Flat(transform.position - before).sqrMagnitude < 0.0001f ? stuckTimer + Time.deltaTime : 0f;
            if (stuckTimer > 1.5f) Release();
        }

        /// <summary>
        /// Điểm ngang mạn địch, về phía ông đang đứng. Hỏi chỗ đậu gần ĐIỂM NÀY thay
        /// vì gần chính thuyền soái, để ông áp ngang mạn chứ không chọn chỗ đuôi:
        /// chỗ đuôi tính cho thuyền nhỏ, thân 9 đơn vị đậu vào là mũi đè lên đuôi
        /// địch — trông như húc chứ không như giáp lá cà, và lính trên boong ở xa.
        /// </summary>
        Vector3 BesideOf(EnemyShip ship)
        {
            Vector3 right = ship.transform.right; right.y = 0f; right.Normalize();
            float side = Vector3.Dot(transform.position - ship.transform.position, right) >= 0f ? 1f : -1f;
            return ship.transform.position + right * side * 3f;
        }

        /// <summary>Đậu sát mạn, song song thân địch — địch vẫn nhấp nhô theo triều.</summary>
        void Hold()
        {
            if (prey == null || !prey.IsAlive) { Release(); return; }

            int slot = prey.FindBerth(this, transform.position);
            if (slot < 0) { Release(); return; }

            Vector3 berth = prey.BerthPosition(slot, halfWidth, out Vector3 facing);
            Vector3 moved = Vector3.MoveTowards(transform.position, berth, motor.speed * Time.deltaTime);
            if (WaterPathfinder.IsWater(moved)) transform.position = motor.OnSurface(moved);
            motor.Face(facing);
        }

        void ReturnToPost()
        {
            if (Flat(post - transform.position).sqrMagnitude > 0.5f * 0.5f) motor.MoveTo(post);
        }

        void StepToward(Vector3 point)
        {
            Vector3 to = Flat(point - transform.position);
            if (to.sqrMagnitude < 0.0001f) return;

            float len = Mathf.Min(motor.speed * Time.deltaTime, to.magnitude);
            Vector3 dir = to.normalized;
            Vector3 from = transform.position;

            Vector3 next = from + dir * len;
            if (!WaterPathfinder.IsWater(next))
            {
                Vector3 alongX = from + new Vector3(dir.x * len, 0f, 0f);
                Vector3 alongZ = from + new Vector3(0f, 0f, dir.z * len);
                if (WaterPathfinder.IsWater(alongX)) next = alongX;
                else if (WaterPathfinder.IsWater(alongZ)) next = alongZ;
                else return;
            }

            transform.position = motor.OnSurface(next);
            motor.Face(dir);
        }

        /// <summary>Cung thủ trên thuyền: bắn chiếc đang áp mạn, không thì chiếc gần nhất trong tầm.</summary>
        void Shoot()
        {
            bowTimer -= Time.deltaTime;
            if (bowTimer > 0f) return;

            var target = engaged && prey != null && prey.IsAlive ? prey : NearestInRange();
            if (target == null) return;

            bowTimer = bowInterval;
            var packet = new DamagePacket(bowDamage, DamageType.Pierce, this);

            if (arrows == null)
            {
                target.Health.TakeDamage(packet);
                ImpactVfx.Play(ImpactKind.ArrowHit, target.transform.position + Vector3.up * 0.5f);
                return;
            }

            // Mũi tên bám mục tiêu, sát thương tính lúc trúng — như tháp cung thủ.
            var arrow = arrows.Get(NextArrowOrigin(), Quaternion.identity);
            arrow.transform.localScale = arrowPrefab.transform.localScale * arrowScale;
            arrow.Launch(target, new ShotPayload(packet), arrows.Release);
            GameAudio.Play(Sfx.BowShot, 0.45f);
        }

        EnemyShip NearestInRange()
        {
            float range = bowRangeInCells * Cell;
            float bestSqr = range * range;
            EnemyShip best = null;

            var ships = EnemyRegistry.Active;
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;
                float d = Flat(ship.transform.position - transform.position).sqrMagnitude;
                if (d >= bestSqr) continue;
                bestSqr = d;
                best = ship;
            }
            return best;
        }

        void Release()
        {
            if (prey != null) prey.Disengage(this);
            prey = null;
            engaged = false;
            stuckTimer = 0f;
        }

        /// <summary>Thuyền chìm: ông rút về soái kỳ. Ẩn hình, tắt hào quang, bỏ chọn.</summary>
        void GoDown()
        {
            Release();
            IsDown = true;
            downTimer = respawnSeconds;

            motor.Stop();
            motor.enabled = false;
            if (aura != null) aura.enabled = false;

            var selection = GetComponent<CommanderSelection>();
            if (selection != null) selection.Deselect();

            hidden = System.Array.FindAll(GetComponentsInChildren<Renderer>(), r => r.enabled);
            foreach (var r in hidden) r.enabled = false;
        }

        void Respawn()
        {
            Vector3 spot = transform.position;
            var flag = GameObject.Find("SoaiKy");
            if (flag != null && CommanderMotor.TryNearestWater(flag.transform.position, out Vector3 water)) spot = water;

            transform.position = motor.OnSurface(spot);
            post = transform.position;

            health.ResetHealth();
            lastHitTime = -999f;
            IsDown = false;

            motor.enabled = true;
            if (aura != null) aura.enabled = true;

            if (hidden != null) foreach (var r in hidden) if (r != null) r.enabled = true;
            hidden = null;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        void OnDrawGizmosSelected()
        {
            float cell = GridManager.Instance != null ? GridManager.Instance.CellSize : 2f;
            Gizmos.color = new Color(0.85f, 0.35f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(Application.isPlaying ? post : transform.position, engageRadiusInCells * cell);
            Gizmos.color = new Color(0.9f, 0.8f, 0.4f, 0.4f);
            Gizmos.DrawWireSphere(transform.position, bowRangeInCells * cell);
        }
    }
}
