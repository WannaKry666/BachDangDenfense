using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;
using UnityEngine.Splines;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Thuyền địch đi theo spline luồng sông. Không dùng NavMesh —
    /// luồng sông là đường cố định, spline rẻ hơn và mượt hơn nhiều.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public sealed class EnemyShip : MonoBehaviour
    {
        [SerializeField] EnemyData data;

        SplineContainer route;
        Health health;
        float distanceTravelled;
        float routeLength = 1f;
        float groundedTimer;

        public EnemyData Data => data;
        public Health Health => health;
        public SplineContainer Route => route;

        /// <summary>Tiến độ dọc luồng sông, 0 ở cửa sông và 1 ở phòng tuyến.</summary>
        public float PathProgress => routeLength <= 0f ? 0f : distanceTravelled / routeLength;

        public bool IsAlive => health != null && health.IsAlive;

        /// <summary>Đang mắc cạn trên bãi cọc.</summary>
        public bool IsGrounded => groundedTimer > 0f;

        // ---- áp mạn: mỗi thuyền địch có vài CHỖ, mỗi chỗ một thuyền ta ----
        //
        // Bản đầu chỉ cho MỘT thuyền ta chiếm cả con, và chiếc thứ hai phải đi
        // tìm con khác. Hậu quả: gặp một Lâu thuyền đơn độc thì hai chiếc còn
        // lại của doanh trại đứng nhìn. Nay thuyền nhỏ có hai chỗ (hai mạn),
        // thuyền dài có thêm chỗ đuôi. Mỗi chỗ là một VỊ TRÍ ĐẬU song song thân
        // địch — không còn cảnh thuyền ta lao vào giữa thân rồi lồng hình vào nhau.

        const int SlotRight = 0, SlotLeft = 1, SlotStern = 2;

        [Tooltip("Thân dài hơn bấy nhiêu đơn vị thì có thêm chỗ áp đuôi (3 chỗ thay vì 2).")]
        [SerializeField] float sternSlotMinLength = 3.5f;

        IShipBlocker[] berths;
        Vector2 hullHalf;            // x = nửa bề ngang, y = nửa chiều dài, đo trong hệ của thuyền
        Vector3 hullCentre;          // tâm thân trong hệ của thuyền

        /// <summary>Đang bị quân ta cặp mạn — thuyền đứng im, không nhích được mét nào.</summary>
        public bool IsEngaged => EngagerCount > 0;

        /// <summary>
        /// Thuyền ta mà lính trên boong đang đánh: chiếc chặn ĐẦU TIÊN còn trụ lại.
        /// Như tower defense: kẻ bị chặn dồn đòn vào một lính tới khi lính ấy ngã,
        /// rồi mới quay sang lính kế — không rải đều cho mọi chiếc đang vây.
        /// </summary>
        public IShipBlocker EngagedBy
        {
            get
            {
                engageOrder.RemoveAll(u => ShipBlocker.Gone(u) || !u.IsAlive);
                return engageOrder.Count > 0 ? engageOrder[0] : null;
            }
        }

        readonly List<IShipBlocker> engageOrder = new();
        float meleeCooldown;

        [Tooltip("Lính trên boong chém thuyền ta đang chặn cứ bấy nhiêu giây một nhát. " +
                 "Sát thương mỗi nhát = meleeDps × khoảng này.")]
        [SerializeField] float meleeInterval = 1f;

        /// <summary>Bị cặp mạn: chém chiếc chặn đầu tiên theo nhịp.</summary>
        void Melee()
        {
            meleeCooldown -= Time.deltaTime;
            if (meleeCooldown > 0f) return;

            var target = EngagedBy;
            if (target == null || data == null) return;

            meleeCooldown = meleeInterval;
            target.Health.TakeDamage(new DamagePacket(data.meleeDps * meleeInterval, DamageType.Melee, this));
            ImpactVfx.Play(ImpactKind.ArrowHit,
                Vector3.Lerp(transform.position, target.transform.position, 0.6f) + Vector3.up * 0.6f);
        }

        public int EngagerCount
        {
            get
            {
                if (berths == null) return 0;
                int n = 0;
                foreach (var b in berths) if (!ShipBlocker.Gone(b)) n++;
                return n;
            }
        }

        public int BerthCount => Berths.Length;

        /// <summary>Còn chỗ áp mạn trống (hoặc <paramref name="unit"/> đã có chỗ).</summary>
        public bool HasBerthFor(IShipBlocker unit) =>
            FindBerth(unit, !ShipBlocker.Gone(unit) ? unit.transform.position : transform.position) >= 0;

        IShipBlocker[] Berths
        {
            get
            {
                if (berths == null) MeasureHull();
                return berths;
            }
        }

        /// <summary>
        /// Chỗ áp mạn cho <paramref name="unit"/>: chỗ nó đang giữ, hoặc chỗ trống
        /// gần <paramref name="from"/> nhất. -1 nếu hết chỗ.
        /// </summary>
        public int FindBerth(IShipBlocker unit, Vector3 from)
        {
            var b = Berths;
            for (int i = 0; i < b.Length; i++) if (!ShipBlocker.Gone(b[i]) && b[i] == unit) return i;

            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < b.Length; i++)
            {
                if (!ShipBlocker.Gone(b[i])) continue;
                float d = (BerthPosition(i, 0.75f, out _) - from).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }

        /// <summary>
        /// Vị trí đậu của chỗ <paramref name="slot"/> cho một thuyền rộng
        /// 2×<paramref name="allyHalfWidth"/>, và hướng mũi nên quay khi đậu:
        /// hai mạn thì song song thân địch, chỗ đuôi thì mũi chĩa vào đuôi.
        /// </summary>
        public Vector3 BerthPosition(int slot, float allyHalfWidth, out Vector3 facing)
        {
            if (berths == null) MeasureHull();
            const float gap = 0.15f;
            Vector3 centre = transform.TransformPoint(hullCentre);
            Vector3 fwd = transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);

            switch (slot)
            {
                case SlotRight:
                    facing = fwd;
                    return centre + right * (hullHalf.x + allyHalfWidth + gap);
                case SlotLeft:
                    facing = fwd;
                    return centre - right * (hullHalf.x + allyHalfWidth + gap);
                default:
                    facing = fwd;
                    return centre - fwd * (hullHalf.y + allyHalfWidth * 2.5f + gap);
            }
        }

        /// <summary>
        /// Quân ta cặp mạn vào chỗ <paramref name="slot"/>. Chỗ đã có chiếc khác
        /// thì trượt — chiếc tới sau phải chọn chỗ khác hoặc mục tiêu khác.
        /// </summary>
        public bool TryEngage(IShipBlocker unit, int slot)
        {
            var b = Berths;
            if (ShipBlocker.Gone(unit) || slot < 0 || slot >= b.Length) return false;
            if (!ShipBlocker.Gone(b[slot]) && b[slot] != unit) return false;

            bool wasEngaged = IsEngaged;
            Disengage(unit);          // đổi chỗ thì nhả chỗ cũ
            b[slot] = unit;
            engageOrder.Add(unit);
            if (!wasEngaged) meleeCooldown = meleeInterval * 0.5f;   // vừa bị chặn: khựng nửa nhịp rồi mới chém
            return true;
        }

        public void Disengage(IShipBlocker unit)
        {
            if (berths == null || unit == null) return;
            for (int i = 0; i < berths.Length; i++)
                if (berths[i] == unit) berths[i] = null;
            engageOrder.Remove(unit);
        }

        float volleyCooldown;

        /// <summary>
        /// Bắn một loạt tên vào thuyền ta gần nhất trong tầm — trong lúc vẫn đi.
        /// Chỉ gọi khi chưa bị cặp mạn: đã bị giữ thì lính chuyển sang đánh giáp lá cà.
        /// Mỗi loạt là một PHÁT (không phải sát thương liên tục), nên để Health
        /// tính giáp và sàn tối thiểu như mọi phát bắn khác.
        /// </summary>
        void Volley()
        {
            if (data.volleyDamage <= 0f) return;

            volleyCooldown -= Time.deltaTime;
            if (volleyCooldown > 0f) return;

            float cell = GridManager.Instance != null ? GridManager.Instance.CellSize : 1f;
            float range = data.volleyRangeInCells * cell;
            float bestSqr = range * range;
            IShipBlocker target = null;

            var allies = AllyRegistry.Active;
            for (int i = 0; i < allies.Count; i++)
            {
                var ally = allies[i];
                if (ally == null || !ally.IsAlive) continue;
                Vector3 d = ally.transform.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude >= bestSqr) continue;
                bestSqr = d.sqrMagnitude;
                target = ally;
            }

            // Thuyền soái cũng là thuyền ta trên sông — địch bắn được ông.
            var flagship = CommanderCombat.Active;
            if (flagship != null && flagship.IsAlive)
            {
                Vector3 d = flagship.transform.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude < bestSqr) target = flagship;
            }

            if (target == null) return;

            target.Health.TakeDamage(new DamagePacket(data.volleyDamage, DamageType.Arrow, this));
            ImpactVfx.Play(ImpactKind.ArrowHit, target.transform.position + Vector3.up * 0.5f);
            volleyCooldown = 1f / Mathf.Max(0.05f, data.volleyRate);
        }

        /// <summary>
        /// Đo thân một lần, trong hệ toạ độ của CHÍNH con thuyền — đo hộp bao
        /// thế giới thì thuyền đang quay ngang sẽ ra bề ngang bằng chiều dài.
        /// </summary>
        void MeasureHull()
        {
            Bounds hull = default;
            bool has = false;
            Matrix4x4 toLocal = transform.worldToLocalMatrix;

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r.name == "Nen" || r.name == "Mau") continue;

                Bounds lb = r.localBounds;
                Matrix4x4 m = toLocal * r.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = lb.center + Vector3.Scale(lb.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(corner);
                    if (!has) { hull = new Bounds(p, Vector3.zero); has = true; }
                    else hull.Encapsulate(p);
                }
            }

            if (!has) hull = new Bounds(Vector3.zero, new Vector3(1.5f, 1f, 3f));

            // Bề ngang lấy theo trục X cục bộ, chiều dài theo Z (quy ước mũi +Z).
            hullHalf = new Vector2(hull.extents.x * transform.lossyScale.x, hull.extents.z * transform.lossyScale.z);
            hullCentre = new Vector3(hull.center.x, 0f, hull.center.z);
            berths = new IShipBlocker[hullHalf.y * 2f >= sternSlotMinLength ? 3 : 2];
        }

        /// <summary>Thành phần kỳ hạm nếu đây là kỳ hạm — cache để cọc và tướng khỏi GetComponent mỗi khung.</summary>
        public Flagship Flagship { get; private set; }

        void Awake()
        {
            health = GetComponent<Health>();
            Flagship = GetComponent<Flagship>();
        }

        void OnEnable()
        {
            EnemyRegistry.Register(this);
            if (health != null) health.Died += OnDied;
        }

        void OnDisable()
        {
            EnemyRegistry.Unregister(this);
            if (health != null) health.Died -= OnDied;
        }

        // ---- vào từ biển ----
        //
        // Thuyền sinh ra ngoài khơi (trong dải mù chân trời) rồi tự chạy vào cửa
        // sông theo một đường biển riêng. Luồng sông giữ nguyên, nên PathProgress
        // vẫn là 0 ở cửa sông: tháp, cọc, quân ta, kinh tế không phải biết gì về
        // đoạn biển. Trên biển thuyền CHƯA vào trận — không có trong EnemyRegistry
        // nên không ai ngắm được — tới cửa sông mới vào, đúng giây như lịch cũ
        // (WaveRunner thả sớm đúng bằng thời gian chạy biển).

        SplineContainer approach;
        float approachLength;
        float approachDuration;
        float approachTime;

        /// <summary>Đang chạy ngoài biển, chưa tới cửa sông.</summary>
        public bool IsApproaching => approach != null;

        public void Spawn(EnemyData enemyData, SplineContainer spline) => Spawn(enemyData, spline, null, 0f);

        /// <param name="seaApproach">Đường biển dẫn vào điểm đầu <paramref name="spline"/>; null thì sinh ngay ở cửa sông.</param>
        /// <param name="approachSeconds">Chạy hết đường biển trong đúng bấy nhiêu giây.</param>
        public void Spawn(EnemyData enemyData, SplineContainer spline, SplineContainer seaApproach, float approachSeconds)
        {
            data = enemyData;
            route = spline;
            distanceTravelled = 0f;
            groundedTimer = 0f;

            routeLength = route != null ? route.CalculateLength() : 1f;
            if (routeLength <= 0f) routeLength = 1f;

            // Prefab thiếu Health thì WaveRunner AddComponent SAU Awake/OnEnable —
            // lấy lại ở đây và đăng ký Died, không thì thuyền không bao giờ chìm.
            if (health == null)
            {
                health = GetComponent<Health>();
                if (health != null && isActiveAndEnabled) health.Died += OnDied;
            }
            float healthScale = Flagship != null
                ? DifficultySettings.FlagshipHealth
                : DifficultySettings.EnemyHealth;
            health.Configure(data.maxHealth * healthScale, data.armor, data.fireResistance);

            approach = null;
            if (seaApproach != null && approachSeconds > 0f)
            {
                approachLength = seaApproach.CalculateLength();
                if (approachLength > 1f)
                {
                    approach = seaApproach;
                    approachDuration = approachSeconds;
                    approachTime = 0f;
                    EnemyRegistry.Unregister(this);   // OnEnable đã đăng ký lúc Instantiate
                    PlaceOnApproach();
                    return;
                }
            }
            PlaceOnRoute();
        }

        void Approach()
        {
            approachTime += Time.deltaTime;
            if (approachTime >= approachDuration)
            {
                EnterRiver();
                PlaceOnRoute();
                return;
            }
            PlaceOnApproach();
        }

        void EnterRiver()
        {
            if (approach == null) return;
            approach = null;
            if (isActiveAndEnabled) EnemyRegistry.Register(this);
        }

        /// <summary>
        /// Quãng đường s(τ) = aτ + bτ²: hết đúng approachDuration giây và tới cửa
        /// sông với ĐÚNG tốc độ đi sông, nên lúc chuyển sang luồng sông không giật.
        /// Ngoài khơi thuyền chạy nhanh hơn (căng buồm, đang khuất trong mù) rồi
        /// chậm dần khi vào gần.
        /// </summary>
        void PlaceOnApproach()
        {
            float d = approachDuration, l = approachLength, v = data.speed;
            float b = (v * d - l) / (d * d);
            float a = v - 2f * b * d;
            float tau = Mathf.Min(approachTime, d);
            float t = Mathf.Clamp01((a * tau + b * tau * tau) / l);

            Vector3 position = approach.EvaluatePosition(t);
            Vector3 forward = ((Vector3)approach.EvaluateTangent(t)).normalized;
            if (TideSystem.Instance != null) position.y = TideSystem.Instance.WaterY - data.draft;

            transform.position = position;
            if (forward.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }

        /// <summary>Cọc gọi mỗi khi chạm — giữ thuyền ở trạng thái mắc cạn.</summary>
        public void Ground(float duration)
        {
            if (duration > groundedTimer) groundedTimer = duration;
        }

        /// <summary>
        /// Một script khác đang lái thuyền này (kỳ hạm lúc tháo chạy). Thuyền
        /// vẫn BẬT — vẫn ở trong EnemyRegistry — để cọc, tháp và thuyền ta còn
        /// thấy nó.
        ///
        /// Bản trước tắt hẳn component (enabled = false). OnDisable gỡ thuyền
        /// khỏi EnemyRegistry, nên đúng lúc Nước Rút Lớn — lúc DUY NHẤT kỳ hạm
        /// chết được — cả bãi cọc lẫn tháp đều không còn nhìn thấy nó: kỳ hạm
        /// nằm trên cọc suốt 45 giây không mất máu, rồi thoát ra biển.
        /// </summary>
        public bool DrivenExternally { get; set; }

        /// <summary>
        /// Vận tốc dọc luồng (đơn vị/giây, âm là đi ngược về biển) khi
        /// DrivenExternally. Kẻ lái ngoài đặt giá trị này để PredictPosition
        /// ngắm đón đầu đúng hướng — kỳ hạm tháo chạy đi lùi theo spline.
        /// </summary>
        public float ExternalSpeed { get; set; }

        /// <summary>Độ dài luồng sông, đo một lần lúc Spawn.</summary>
        public float RouteLength => routeLength;

        /// <summary>Nửa chiều dài thân (mũi tới tâm) — bãi cọc dò theo thân kỳ hạm chứ không chỉ một điểm.</summary>
        public float HullHalfLength => hullHalf.y;

        /// <summary>Đang quay đầu chạy ra biển lúc Nước Rút Lớn.</summary>
        public bool IsFleeing { get; private set; }

        /// <summary>
        /// Nước cạn — quay đầu chạy ngược luồng, qua chính bãi cọc vừa đi qua.
        /// Thuyền còn ngoài biển (chưa vào sông) thì rút luôn khỏi trận: nó ở
        /// trong mù, người chơi không thấy, và không còn gì để làm ở đó.
        /// Kỳ hạm không dùng hàm này — nó có đường tháo chạy riêng (Flagship).
        /// </summary>
        public void BeginFlee()
        {
            if (!IsAlive || IsFleeing || DrivenExternally) return;
            if (approach != null) { Retire(); return; }
            IsFleeing = true;
            FacingBack = true;
        }

        float CurrentSpeed => data.speed * (IsGrounded ? data.groundedSpeedFactor : 1f);

        void Update()
        {
            if (route == null || data == null || !IsAlive) return;

            if (approach != null)
            {
                Approach();
                return;
            }

            if (groundedTimer > 0f) groundedTimer -= Time.deltaTime;

            // Kỳ hạm đang tháo chạy tự lái (Flagship.Retreat). Lính trên boong
            // vẫn đánh trả kẻ đang áp mạn, nhưng không đi theo luồng ở đây.
            if (DrivenExternally)
            {
                if (IsEngaged) Melee();
                return;
            }

            // Bị cặp mạn thì đứng im hẳn. Tái dùng đúng chỗ đã xử lý mắc cạn,
            // không cần đường đi riêng — thuyền vẫn nổi theo triều như thường.
            if (IsEngaged)
            {
                PlaceOnRoute();
                Melee();
                return;
            }

            // Tháo chạy: lùi về cửa sông, không bắn nữa. Mắc cọc thì chậm lại
            // như lúc tiến — đó là lúc bãi cọc xé được nhiều nhất.
            if (IsFleeing)
            {
                distanceTravelled -= CurrentSpeed * Time.deltaTime;
                if (distanceTravelled <= 0f) { Retire(); return; }
                PlaceOnRoute();
                return;
            }

            Volley();

            distanceTravelled += CurrentSpeed * Time.deltaTime;

            if (distanceTravelled >= routeLength)
            {
                Leak();
                return;
            }

            PlaceOnRoute();
        }

        /// <summary>
        /// Đặt lại vị trí theo tiến độ hiện tại. Công khai vì kỳ hạm tự điều khiển
        /// chuyển động của mình trong giai đoạn tháo chạy.
        /// </summary>
        public void PlaceOnRoute()
        {
            if (route == null) return;

            float t = Mathf.Clamp01(PathProgress);
            Vector3 position = route.EvaluatePosition(t);
            Vector3 forward = ((Vector3)route.EvaluateTangent(t)).normalized;

            // draft là phần thân chìm; prefab dựng với đáy thân ở local y = 0.
            if (data != null && TideSystem.Instance != null)
                position.y = TideSystem.Instance.WaterY - data.draft;

            transform.position = position;
            if (forward.sqrMagnitude < 0.0001f) return;

            if (FacingBack)
            {
                // Đi ngược luồng thì mũi hướng ngược tiếp tuyến. Xoay dần chứ
                // không lật tức thì, để người chơi thấy thuyền quay đầu.
                Quaternion look = Quaternion.LookRotation(-forward, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, look, turnAroundSpeed * Time.deltaTime);
            }
            else
            {
                transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            }
        }

        /// <summary>
        /// Thuyền đang đi ngược luồng (kỳ hạm tháo chạy): PlaceOnRoute quay mũi
        /// về phía cửa sông thay vì phía thượng lưu.
        /// </summary>
        public bool FacingBack { get; set; }

        [Tooltip("Tốc độ quay đầu (độ/giây) khi chuyển sang đi ngược luồng.")]
        [SerializeField] float turnAroundSpeed = 90f;

        /// <summary>
        /// Thuyền sẽ ở đâu sau bấy nhiêu giây nữa, nếu nó cứ đi như hiện tại.
        ///
        /// Máy bắn đá cần hàm này để ngắm đón đầu. Tính được chính xác vì thuyền
        /// chạy trên spline cố định — chỉ cần tiến thêm một đoạn dọc đường cong,
        /// không phải ngoại suy tuyến tính rồi sai ở mọi khúc quanh.
        /// </summary>
        public Vector3 PredictPosition(float secondsAhead)
        {
            if (route == null) return transform.position;

            float speed = DrivenExternally ? ExternalSpeed
                : data == null ? 0f
                : IsFleeing ? -CurrentSpeed
                : CurrentSpeed;

            float t = Mathf.Clamp01((distanceTravelled + speed * secondsAhead) / routeLength);
            Vector3 position = route.EvaluatePosition(t);

            if (data != null && TideSystem.Instance != null)
                position.y = TideSystem.Instance.WaterY - data.draft;

            return position;
        }

        /// <summary>Đặt lại tiến độ — dùng khi kỳ hạm quay đầu tháo chạy.</summary>
        public void SetProgress(float normalized)
        {
            EnterRiver();   // đặt thẳng lên luồng sông (hộ tống kỳ hạm) thì bỏ đoạn biển
            distanceTravelled = Mathf.Clamp01(normalized) * routeLength;
        }

        /// <summary>Rời trận mà không mất lá cờ — thuyền chở quân thả lính xong thì quay đầu.</summary>
        public void Retire() => Destroy(gameObject);

        void OnDied(Object killer)
        {
            EconomySystem.Instance?.RegisterKill(this, killer);
            BeginSinking();
        }

        /// <summary>
        /// Hết máu: rút khỏi trận ngay (tắt component → rời EnemyRegistry, tháp
        /// và cọc thôi nhắm), nhưng để thân thuyền lại chìm dần cho người chơi thấy.
        /// Lắc nổi và va chạm tắt luôn, không thì xác thuyền vừa chìm vừa nhấp nhô
        /// và vẫn bấm chọn được.
        /// </summary>
        void BeginSinking()
        {
            enabled = false;
            foreach (var bob in GetComponentsInChildren<ShipBob>()) bob.enabled = false;
            foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
            if (GetComponent<SinkingWreck>() == null) gameObject.AddComponent<SinkingWreck>();
        }

        void Leak()
        {
            EconomySystem.Instance?.RegisterLeak(this);
            Destroy(gameObject);
        }
    }
}
