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
            target.Health.TakeDamage(new DamagePacket(data.meleeDps * meleeInterval * DamageMultiplier, DamageType.Melee, this));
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
            if (Unblockable) return -1;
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
            if (IsLured) return false;   // đang hăng đuổi thuyền nhẹ — không ai giữ chân được
            if (Unblockable) return false;
            if (!ShipBlocker.Gone(b[slot]) && b[slot] != unit) return false;

            bool wasEngaged = IsEngaged;
            Disengage(unit);          // đổi chỗ thì nhả chỗ cũ
            b[slot] = unit;
            engageOrder.Add(unit);
            if (!wasEngaged) meleeCooldown = meleeInterval * 0.5f;   // vừa bị chặn: khựng nửa nhịp rồi mới chém
            return true;
        }

        /// <summary><paramref name="unit"/> đang giữ một chỗ áp mạn trên thuyền này.</summary>
        public bool IsBerthedBy(IShipBlocker unit)
        {
            if (berths == null || ShipBlocker.Gone(unit)) return false;
            for (int i = 0; i < berths.Length; i++)
                if (berths[i] == unit) return true;
            return false;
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

            if (target == null) return;

            target.Health.TakeDamage(new DamagePacket(data.volleyDamage * DamageMultiplier, DamageType.Arrow, this));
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
            // Đang hăng máu đuổi thuyền nhẹ (Lure): ngoài biển cũng căng buồm nhanh hơn.
            approachTime += Time.deltaTime * (IsLured ? lureSpeedMul : 1f);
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

        float haltTimer;

        /// <summary>Đang dừng hẳn (Halt).</summary>
        public bool IsHalted => haltTimer > 0f;

        /// <summary>
        /// Dừng HẲN trong <paramref name="seconds"/> giây — cả lúc còn trên đường biển, nơi
        /// Ground không có tác dụng (đường biển chạy theo đồng hồ). Phim khiêu chiến dùng để
        /// tiền quân giặc khựng lại giao chiến với thuyền nhẹ thay vì lướt qua.
        /// </summary>
        public void Halt(float seconds)
        {
            if (seconds > haltTimer) haltTimer = seconds;
        }

        /// <summary>
        /// Một script khác đang giữ thuyền này (kỳ hạm lúc mắc cọc). Thuyền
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
        /// ngắm đón đầu đúng chỗ — kỳ hạm mắc cọc đứng yên (0).
        /// </summary>
        public float ExternalSpeed { get; set; }

        /// <summary>Nhân sát thương thuyền này gây ra (giáp lá cà, loạt tên, bắn tháp) — đợt sau mạnh hơn (WaveData.damageScale).</summary>
        public float DamageMultiplier { get; set; } = 1f;

        /// <summary>Độ dài luồng sông, đo một lần lúc Spawn.</summary>
        public float RouteLength => routeLength;

        /// <summary>Nửa chiều dài thân (mũi tới tâm) — bãi cọc dò theo thân kỳ hạm chứ không chỉ một điểm.</summary>
        public float HullHalfLength => hullHalf.y;

        /// <summary>
        /// Nước Rút Lớn bắt đầu mà thuyền còn ngoài biển: cửa sông đã quá cạn để
        /// vào. Rút khỏi trận — nó ở trong mù, người chơi không thấy, và không
        /// làm mất cờ. Thuyền đã trong sông thì KHÔNG quay đầu (2026-10-22,
        /// docs/PLAN-NuocRut-KhongThaoChay.md): chúng cứ tiến, và bãi cọc chắn đường.
        /// </summary>
        public void HoldAtSea()
        {
            if (IsAlive && approach != null) Retire();
        }

        [Header("Triều rút — không tháo chạy")]
        [Tooltip("Nước kiệt hẳn thì cả sông chậm còn bấy nhiêu phần (thuyền nặng chạm đáy). " +
                 "Triều rút dần nên sông chậm dần theo độ cạn (TideSystem.StakeSeverity).")]
        [Range(0.2f, 1f)] [SerializeField] float shallowSpeedFactor = 0.7f;

        [Tooltip("Tốc độ không bao giờ dưới bấy nhiêu phần tốc độ gốc. Cọc làm chậm chứ " +
                 "KHÔNG ghim: thuyền đứng im thì không bao giờ lọt, và triều rút thành thắng chắc.")]
        [Range(0.05f, 1f)] [SerializeField] float minSpeedFraction = 0.25f;

        float CurrentSpeed
        {
            get
            {
                float lure = IsLured && PathProgress < lureTarget ? lureSpeedMul : 1f;
                var tide = TideSystem.Instance;
                float severity = tide != null ? tide.StakeSeverity : 0f;
                float speed = data.speed * surgeSpeedMul * SpeedFactor(IsGrounded, data.groundedSpeedFactor, lure,
                                                severity, shallowSpeedFactor, minSpeedFraction);
                // Đội hình hộ giá (đợt 8): không vượt kỳ hạm quá FormationLead — cả hạm đội
                // cùng Hoằng Tháo tới vùng hợp lưu đúng lúc nước kiệt.
                if (IsSurging && Flagship == null && PathProgress > FlagshipAnchor() + FormationLead)
                    speed *= FormationHoldFactor;
                return speed;
            }
        }

        /// <summary>Hạm đội xung phong không vượt kỳ hạm quá bấy nhiêu phần luồng (EbbForecast cũng dùng).</summary>
        public const float FormationLead = 0.15f;

        /// <summary>Vượt quá đội hình thì chỉ nhích bấy nhiêu phần tốc độ — dồn cụm chờ soái hạm.</summary>
        const float FormationHoldFactor = 0.15f;

        /// <summary>
        /// Tiến độ của kỳ hạm làm mốc đội hình: còn ngoài biển thì 0 (hạm đội chờ ở cửa sông),
        /// không còn kỳ hạm nào chiến đấu thì 1 (hết đội hình, cứ thế lao lên).
        /// </summary>
        static float FlagshipAnchor()
        {
            var flagships = BachDang.Gameplay.Flagship.Active;
            for (int i = 0; i < flagships.Count; i++)
            {
                var f = flagships[i];
                if (f == null || f.Ship == null || !f.Ship.IsAlive || f.IsSinking) continue;
                // Kỳ hạm không máu đã mắc cọc: hết đội hình — cứu viện lao thẳng về tuyến cờ.
                if (f.NoHealth && f.IsWrecked) return 1f;
                return f.Ship.IsApproaching ? 0f : f.Ship.PathProgress;
            }
            return 1f;
        }

        /// <summary>
        /// Hệ số tốc độ theo độ cạn <paramref name="severity"/> (0 = nước còn che cọc, 1 = nước
        /// kiệt). Triều càng rút: cả sông càng chậm, cọc dưới thân càng giữ chặt — nhưng không
        /// bao giờ dưới <paramref name="minFraction"/>: cọc làm chậm, không ghim.
        /// </summary>
        public static float SpeedFactor(bool grounded, float groundedFactor, float lure,
                                        float severity, float shallowFactor, float minFraction)
        {
            severity = Mathf.Clamp01(severity);
            float ground = grounded ? Mathf.Lerp(1f, groundedFactor, severity) : 1f;
            float shallow = Mathf.Lerp(1f, shallowFactor, severity);
            float mul = ground * shallow * lure;
            return severity > 0f ? Mathf.Max(minFraction, mul) : mul;
        }

        // ---- Khiêu chiến — giả thua / sa bẫy (docs/PLAN-Gameplay-BamSu-TD.md, mục 4) ----

        /// <summary>
        /// Tháp và quân lệnh bỏ qua thuyền này — kỳ hạm đã mắc cọc: Hoằng Tháo
        /// phải bị BẮT, không phải bắn chết.
        /// </summary>
        public bool Untargetable { get; set; }

        /// <summary>
        /// Không thuyền ta nào áp mạn giữ chân được — kỳ hạm không máu trước khi tới Ô Nước
        /// Kiệt (Flagship.noHealth): bị giữ thì tiến độ đứng yên và triều không bao giờ cạn.
        /// </summary>
        public bool Unblockable { get; set; }

        float lureTimer, lureSpeedMul = 1f, lureTarget = 1f;
        float lureDamageMul = 1f;

        /// <summary>Đang đuổi theo thuyền nhẹ khiêu chiến.</summary>
        public bool IsLured => lureTimer > 0f;

        /// <summary>
        /// Mắc cọc trong Nước Rút Lớn: bãi cọc đã xé thuyền này ít nhất một lần
        /// (StakeField.Tear). Chết sau đó bởi cọc là "chết đuối"; giết được thì
        /// thưởng gấp đôi.
        /// </summary>
        public bool Trapped { get; set; }

        /// <summary>
        /// Khiêu chiến: đuổi theo thuyền nhẹ trong <paramref name="duration"/> giây.
        /// Thuyền còn ở PHÍA SAU điểm thả (<paramref name="targetProgress"/>) tăng tốc
        /// <paramref name="speedMul"/> lần để đuổi kịp — nên cả tốp DỒN CỤM về phía
        /// điểm thả. Hăng đuổi thì lộ sườn: nhận <paramref name="damageTakenMul"/> lần
        /// sát thương (kỳ hạm thì không — trước nước rút nó vẫn là bức tường).
        /// </summary>
        public void Lure(float duration, float speedMul, float damageTakenMul, float targetProgress)
        {
            if (!IsAlive || DrivenExternally) return;

            // Bị cặp mạn thì vùng ra mà đuổi.
            if (IsEngaged) ReleaseAllBerths();

            lureTimer = Mathf.Max(lureTimer, duration);
            lureSpeedMul = Mathf.Max(1f, speedMul);
            lureTarget = Mathf.Clamp01(targetProgress);
            lureDamageMul = Mathf.Max(0f, damageTakenMul);
            ApplyDamageScale();
        }

        // ---- Đà xung phong (Hồi III) ----

        float surgeSpeedMul = 1f;
        float surgeDamageMul = 1f;

        /// <summary>Đang hăng máu xung phong (đợt 8 trước Nước Rút Lớn).</summary>
        public bool IsSurging => surgeSpeedMul > 1f || surgeDamageMul < 1f;

        /// <summary>
        /// Đà xung phong: nhận <paramref name="damageTakenMul"/> lần sát thương, chạy
        /// nhanh <paramref name="speedMul"/> lần — tới khi Nước Rút Lớn (EndSurge).
        /// Kỳ hạm tự lo giáp trận tiền nên không nhận.
        /// </summary>
        public void Surge(float damageTakenMul, float speedMul)
        {
            if (Flagship != null || health == null) return;
            surgeSpeedMul = Mathf.Max(1f, speedMul);
            surgeDamageMul = Mathf.Clamp01(damageTakenMul);
            ApplyDamageScale();
        }

        /// <summary>Nước rút: hết đà, mắc cạn giữa sông.</summary>
        public void EndSurge()
        {
            if (!IsSurging) return;
            surgeSpeedMul = 1f;
            surgeDamageMul = 1f;
            ApplyDamageScale();
        }

        void TickLure()
        {
            if (lureTimer <= 0f) return;
            lureTimer -= Time.deltaTime;
            if (lureTimer > 0f) return;
            lureDamageMul = 1f;
            ApplyDamageScale();
        }

        /// <summary>
        /// Hệ số nhận sát thương = khiêu chiến × xung phong, tính lại từ đầu mỗi lần đổi.
        /// Bản trước mỗi hiệu ứng tự lưu / trả DamageScale: khiêu chiến hết thì xoá mất
        /// phần xung phong, rồi EndSurge chia thêm lần nữa — thuyền nhận ×1.54 vĩnh viễn.
        /// Kỳ hạm tự lo DamageScale (Flagship) nên không đụng.
        /// </summary>
        void ApplyDamageScale()
        {
            if (Flagship != null || health == null) return;
            health.DamageScale = (IsLured ? lureDamageMul : 1f) * surgeDamageMul;
        }

        void ReleaseAllBerths()
        {
            if (berths == null) return;
            for (int i = 0; i < berths.Length; i++) berths[i] = null;
            engageOrder.Clear();
        }

        void Update()
        {
            if (route == null || data == null || !IsAlive) return;

            if (approach != null)
            {
                if (haltTimer > 0f)
                {
                    haltTimer -= Time.deltaTime;
                    PlaceOnApproach();
                    return;
                }
                TickLure();
                Approach();
                return;
            }

            if (groundedTimer > 0f) groundedTimer -= Time.deltaTime;
            TickLure();

            // Dừng hẳn (phim khiêu chiến): giáp trận với thuyền nhẹ, vẫn bắn như thường.
            if (haltTimer > 0f && !DrivenExternally)
            {
                haltTimer -= Time.deltaTime;
                PlaceOnRoute();
                Volley();
                return;
            }

            // Kỳ hạm mắc cọc tự giữ chỗ (Flagship.Wallow). Lính trên boong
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

            Volley();

            distanceTravelled += CurrentSpeed * Time.deltaTime;

            if (distanceTravelled >= routeLength)
            {
                Leak();
                return;
            }

            PlaceOnRoute();
        }

        /// <summary>Đặt lại vị trí theo tiến độ hiện tại.</summary>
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
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }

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
                : CurrentSpeed;

            float t = Mathf.Clamp01((distanceTravelled + speed * secondsAhead) / routeLength);
            Vector3 position = route.EvaluatePosition(t);

            if (data != null && TideSystem.Instance != null)
                position.y = TideSystem.Instance.WaterY - data.draft;

            return position;
        }

        /// <summary>Đặt thẳng tiến độ trên luồng — kỳ hạm thả hộ tống ngay cạnh mình.</summary>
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

        /// <summary>Một thuyền vừa lọt tuyến cờ (khác Retire — rời trận không mất cờ). Bot chơi thử đếm ở đây.</summary>
        public static event System.Action<EnemyShip> AnyLeaked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLeakEvent() => AnyLeaked = null;

        void Leak()
        {
            AnyLeaked?.Invoke(this);
            if (Flagship != null) Flagship.NotifyBreached();
            EconomySystem.Instance?.RegisterLeak(this);
            Destroy(gameObject);
        }
    }
}
