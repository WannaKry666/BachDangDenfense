using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Một chiếc thuyền nhỏ của thuỷ quân ta.
    ///
    /// Việc của nó KHÔNG phải là giết. 14 sát thương mỗi giây không giết nổi
    /// thứ gì đáng kể. Việc của nó là làm thuyền địch ĐỨNG LẠI.
    ///
    /// Trong một game mà điều kiện thắng là cầm cự tới khi nước rút, thời gian
    /// chính là thứ duy nhất đáng mua. Và có một khoản lãi thứ hai ít ai để ý:
    /// thuyền bị chặn là thuyền VẪN CÒN TRONG SÔNG lúc nước rút, còn thuyền đã
    /// lọt qua phòng tuyến thì biến mất và bãi cọc không với tới nữa. Chặn giỏi
    /// nghĩa là để dành địch cho cú đánh cuối.
    ///
    /// Chỉ đi trên nước. Bản đầu đi thẳng và tin vào dây xích ngắn để không cắt
    /// qua bờ — đúng khi canh quanh điểm tập kết, sai khi người chơi ra lệnh tay
    /// sang khúc sông khác hay khi giữa đường có cồn. Nay đường thẳng bị chắn
    /// thì theo A* của WaterPathfinder, và mỗi bước đều kiểm là ô nước.
    ///
    /// Vây theo CHỖ áp mạn của thuyền địch (EnemyShip.BerthPosition): hai mạn,
    /// thuyền dài thêm chỗ đuôi. Đậu song song thân địch, không lao vào tâm.
    /// Đánh theo nhát, không rút lui — giữ tới khi chìm; không bị đánh một lúc thì tự hồi máu.
    ///
    /// MÁU NẰM TRONG COMPONENT HEALTH, không phải một biến float riêng. Bản đầu
    /// giữ máu riêng, và cái giá phải trả là thuỷ quân đứng ngoài mọi thứ khác:
    /// thanh máu không gắn được, quân lệnh không chạm tới được, cọc không xét
    /// tới được. Một đơn vị có máu mà hệ máu chung không biết thì nó chỉ có vẻ
    /// như có máu.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public sealed class AlliedUnit : MonoBehaviour, IShipBlocker
    {
        public enum Mode { Idle, Chasing, Engaged, Ordered }

        [Header("Chiến đấu")]
        [Min(0f)] public float damagePerSecond = 7f;

        [Header("Nổi trên nước")]
        [Tooltip("Phần thân chìm dưới mặt nước, tính bằng đơn vị thế giới. " +
                 "Đo từ ĐÁY THÂN chứ không từ gốc toạ độ: gốc của prefab thuyền ta " +
                 "nằm giữa thân, còn prefab thuyền địch thì nằm ở đáy. Lấy thẳng gốc " +
                 "làm mốc thì thuyền ta chìm sâu hơn thuyền địch đúng nửa thân.")]
        [Min(0f)] public float draft = 0.18f;

        [Header("Di chuyển")]
        [Min(0.5f)] public float speed = 5f;
        [Min(0.2f)] public float engageDistance = 1.2f;

        [Header("Giãn cách")]
        [Tooltip("Hai thuyền ta gần hơn bấy nhiêu đơn vị thì đẩy nhau ra. Thuyền rộng ~1,5.")]
        [Min(0.5f)] public float separationRadius = 1.8f;
        [Min(0f)] public float separationStrength = 1.5f;

        [Header("Chọn mục tiêu")]
        [Tooltip("Trọng số độ nguy hiểm (máu tối đa / 500) so với độ gần phòng tuyến (0–1).")]
        [Min(0f)] public float threatWeight = 0.6f;
        [Tooltip("Trừ điểm cho MỖI đồng đội đang vây con địch ấy. Việc của doanh trại là CHẶN: " +
                 "con đã bị giữ đứng im thì thêm thuyền vây cũng không chặn thêm được ai, nên " +
                 "luôn ưu tiên con chưa ai chặn. 1 là đủ lớn để thắng mọi chênh lệch khác (tổng tối đa ~1,6).")]
        [Min(0f)] public float crowdPenalty = 1f;
        [Tooltip("Đang vây chung một con thì cứ bấy nhiêu giây nhìn quanh một lần: có địch tự do đi ngang là tách ra chặn.")]
        [Min(0.1f)] public float retargetInterval = 0.4f;
        [Tooltip("Địch còn ít máu hơn thế thì bỏ qua — để tháp kết liễu.")]
        [Min(0f)] public float skipPreyBelowHealth = 20f;

        [Header("Đánh")]
        [Tooltip("Mỗi nhát cách nhau bấy nhiêu giây. Sát thương mỗi nhát = damagePerSecond × khoảng này, " +
                 "nên đổi nhịp không đổi sức đánh. Kiểu lính tower defense: thấy từng cú chém, không phải " +
                 "một dòng máu trừ đều mỗi khung hình.")]
        [Min(0.1f)] public float attackInterval = 1f;

        [Header("Hồi máu")]
        [Tooltip("Không bị đánh bấy nhiêu giây thì bắt đầu hồi máu.")]
        [Min(0f)] public float regenDelay = 4f;
        [Tooltip("Mỗi giây hồi bấy nhiêu phần máu tối đa.")]
        [Range(0f, 1f)] public float regenFraction = 0.15f;

        [Header("Hiển thị")]
        [Tooltip("Hiện lên khi người chơi đang chọn chiếc này. Có thể bỏ trống.")]
        [SerializeField] GameObject selectionMarker;

        Barracks home;
        Vector3 station;
        Vector3 guardFacing = Vector3.forward;
        EnemyShip prey;
        Health health;
        float hullRise;              // gốc toạ độ cao hơn đáy thân bao nhiêu
        float halfWidth = 0.75f;     // nửa bề ngang thân — để tính chỗ đậu sát mạn địch
        float lastHitTime = -999f;
        readonly System.Collections.Generic.List<Vector3> path = new();
        Vector3 pathGoal;
        float repathTimer;
        float retargetTimer;
        float attackTimer;

        public Mode State { get; private set; } = Mode.Idle;
        public bool IsAlive => health != null && health.IsAlive;
        public float HealthNormalized => health != null ? health.Normalized : 0f;
        public Health Health => health;

        /// <summary>Thuyền địch đang áp mạn (chỉ có nghĩa khi State == Engaged). Lính trên boong nhìn theo.</summary>
        public EnemyShip Prey => prey;

        /// <summary>Người chơi đang chọn chiếc này.</summary>
        public bool IsSelected { get; private set; }

        /// <summary>Doanh trại chủ quản. Dùng để hỏi hướng canh và báo tử trận.</summary>
        public Barracks Home => home;

        void Awake()
        {
            health = GetComponent<Health>();
            hullRise = MeasureHullRise();
            WarnIfModelIsSideways();
            SetMarker(false);
        }

        void OnEnable()
        {
            AllyRegistry.Register(this);
            if (health != null) health.Damaged += OnDamaged;
        }

        void OnDisable()
        {
            AllyRegistry.Unregister(this);
            if (health != null) health.Damaged -= OnDamaged;
        }

        void OnDamaged(float amount, DamagePacket packet) => lastHitTime = Time.time;

        void OnDestroy()
        {
            if (prey != null) prey.Disengage(this);
        }

        /// <summary>
        /// Hạ thuỷ. Có <paramref name="launchPoint"/> thì xuất hiện ở đó — mặt nước sát
        /// doanh trại — rồi tự chèo ra chỗ canh, như lính tower defense bước ra từ cổng
        /// trại. Dọc đường gặp địch vẫn xông vào chặn.
        /// </summary>
        public void Deploy(Barracks barracks, Vector3 stationPoint, Vector3? launchPoint = null)
        {
            home = barracks;
            station = stationPoint;

            health?.ResetHealth();
            State = Mode.Idle;

            guardFacing = barracks != null ? barracks.GuardFacing(stationPoint) : Vector3.forward;

            Vector3 start = launchPoint ?? stationPoint;
            transform.position = Floating(start);
            Vector3 heading = Flat(stationPoint - start);
            SnapFacing(heading.sqrMagnitude > 0.01f ? heading : guardFacing);
        }

        /// <summary>Điểm tập kết đổi — quân ta bỏ mục tiêu cũ và kéo sang chỗ mới.</summary>
        public void Restation(Vector3 stationPoint)
        {
            station = stationPoint;

            if (home != null) guardFacing = home.GuardFacing(stationPoint);

            Release();
        }

        /// <summary>
        /// Người chơi tự sai chiếc này tới một chỗ.
        ///
        /// Khác Restation ở chỗ nó là LỆNH TAY: chiếc thuyền bỏ mục tiêu đang
        /// bám và đi thẳng tới đó, kể cả khi dọc đường có địch ngon hơn. Người
        /// chơi vừa bấm vào một chỗ cụ thể thì họ có lý do; tự ý đổi ý giúp họ
        /// là cách nhanh nhất làm một hệ điều khiển trở nên khó tin.
        /// </summary>
        public void OrderTo(Vector3 point)
        {
            station = point;

            if (home != null) guardFacing = home.GuardFacing(point);

            Release();
            State = Mode.Ordered;
        }

        bool hunting;

        /// <summary>Đang được sai bám riết một chiếc cụ thể (Hunt) — bỏ qua dây xích và dàn quân.</summary>
        public bool IsHunting => hunting && prey != null;

        /// <summary>
        /// Sai bám riết <paramref name="target"/> tới khi áp mạn được, bất kể xa
        /// doanh trại bao nhiêu — đội Tổng phản công và đội cận vệ dùng để lao vào
        /// kỳ hạm đã mắc cọc mà bắt Hoằng Tháo.
        /// </summary>
        public void Hunt(EnemyShip target)
        {
            if (target == null || !target.IsAlive) return;
            if (prey == target && hunting) return;
            Release();
            prey = target;
            hunting = true;
            station = target.transform.position;
            State = Mode.Chasing;
        }

        public void SetSelected(bool selected)
        {
            IsSelected = selected;
            SetMarker(selected);
        }

        void SetMarker(bool visible)
        {
            if (selectionMarker != null) selectionMarker.SetActive(visible);
        }

        float rallyTimer;

        /// <summary>
        /// Quân lệnh "Trống thúc quân": hồi đầy máu và không bị đánh chìm trong
        /// <paramref name="duration"/> giây. Thuyền đang áp mạn giữ được khúc
        /// sông lâu hơn hẳn — đúng thứ cần mua khi một khúc sắp vỡ.
        /// </summary>
        public void Rally(float duration)
        {
            if (!IsAlive) return;
            health.Heal(health.MaxHealth);
            rallyTimer = Mathf.Max(rallyTimer, duration);
            health.Floor = 1f;
        }

        void Update()
        {
            if (rallyTimer > 0f)
            {
                rallyTimer -= Time.deltaTime;
                if (rallyTimer <= 0f) health.Floor = 0f;
            }

            if (!IsAlive) { Die(); return; }

            Regenerate();

            // Không rút lui: như lính doanh trại trong tower defense, đã chặn là
            // giữ tới khi chìm, rồi doanh trại thả chiếc mới.
            switch (State)
            {
                case Mode.Idle: Idle(); break;
                case Mode.Ordered: Ordered(); break;
                case Mode.Chasing: Chase(); break;
                case Mode.Engaged: Fight(); break;
            }
        }

        /// <summary>
        /// Không bị đánh trong <see cref="regenDelay"/> giây thì hồi máu dần. Đang
        /// áp mạn thì không hồi — kể cả khi địch chưa kịp đánh trúng khung này.
        /// </summary>
        void Regenerate()
        {
            if (State == Mode.Engaged) return;
            if (Time.time - lastHitTime < regenDelay) return;
            if (health.Normalized >= 1f) return;

            health.Heal(health.MaxHealth * regenFraction * Time.deltaTime);
        }

        const float IdleScanInterval = 0.2f;
        float idleScanTimer;

        void Idle()
        {
            MoveToward(station, 0.05f);

            // FindPrey quét mọi thuyền giặc và đếm đồng đội trên từng chiếc — không cần mỗi khung hình.
            idleScanTimer -= Time.deltaTime;
            if (idleScanTimer > 0f) return;
            idleScanTimer = IdleScanInterval;

            var found = FindPrey();
            if (found == null) return;

            prey = found;
            State = Mode.Chasing;
        }

        /// <summary>
        /// Đang đi theo lệnh tay: cứ đi, tới nơi rồi mới lại tự tìm địch.
        /// </summary>
        void Ordered()
        {
            if (!MoveToward(station, 0.3f)) return;
            State = Mode.Idle;
        }

        void Chase()
        {
            if (prey == null || !prey.IsAlive || (!hunting && OutOfLeash(prey.transform.position)))
            {
                Release();
                return;
            }

            if (!hunting && TrySpreadOut()) return;

            // Nhắm vào CHỖ áp mạn trống gần nhất, không vào tâm thân địch.
            int slot = prey.FindBerth(this, transform.position);
            if (slot < 0)
            {
                // Chiếc khác vừa chiếm chỗ cuối — tìm con khác.
                Release();
                return;
            }

            Vector3 berth = prey.BerthPosition(slot, halfWidth, out _);
            MoveToward(berth, 0.05f);

            // Chỗ đậu trên đất thì chỉ tới được mép nước gần nhất — nới tầm cặp
            // mạn thêm một ô, không thì đuổi mãi mà không bao giờ áp được.
            float reach = WaterPathfinder.IsWater(berth) ? engageDistance : engageDistance + 1.5f;
            if (Flat(transform.position - berth).magnitude > reach) return;

            if (!prey.TryEngage(this, slot)) return;   // chỗ vừa bị chiếm — khung sau chọn chỗ khác
            State = Mode.Engaged;
            attackTimer = 0.3f;   // khựng một nhịp ngắn lúc cặp mạn rồi mới chém
        }

        void Fight()
        {
            if (prey == null || !prey.IsAlive)
            {
                Release();
                return;
            }

            if (!hunting && TrySpreadOut()) return;

            // Địch vùng ra (khiêu chiến nhả hết chỗ áp mạn): mất chỗ thì thôi đánh, đuổi lại
            // từ đầu. Bản trước cứ đứng Engaged chém từ xa mà không giữ chân được nó.
            if (!prey.IsBerthedBy(this)) { Release(); return; }

            int slot = prey.FindBerth(this, transform.position);
            if (slot < 0) { Release(); return; }

            // Đậu sát MẠN, song song thân địch — thuyền địch vẫn nhấp nhô theo
            // triều nên chỗ đậu phải tính lại mỗi khung hình.
            // Địch đi sát bờ thì chỗ đậu một mạn có thể nằm trên đất. Bản trước
            // cứ kéo thẳng tới đó, thuyền ta bị lôi lên bờ rồi kẹt luôn.
            Vector3 berth = prey.BerthPosition(slot, halfWidth, out Vector3 facing);
            Vector3 moved = Vector3.MoveTowards(transform.position, berth, speed * Time.deltaTime);
            if (WaterPathfinder.IsWater(moved)) transform.position = Floating(moved);
            Face(facing);

            // Đánh theo NHÁT có nhịp, như lính tower defense. Đòn đánh trả nằm ở
            // EnemyShip (nó chọn đánh ai), không tự trừ máu mình ở đây nữa.
            attackTimer -= Time.deltaTime;
            if (attackTimer > 0f) return;
            attackTimer = attackInterval;

            prey.Health.TakeDamage(new DamagePacket(damagePerSecond * attackInterval, DamageType.Pierce, this));
            ImpactVfx.Play(ImpactKind.ArrowHit,
                Vector3.Lerp(transform.position, prey.transform.position, 0.6f) + Vector3.up * 0.6f);
        }

        void Die()
        {
            if (prey != null) prey.Disengage(this);
            prey = null;

            // Doanh trại thả lại sau một lúc, miễn phí. Người chơi mất thời gian
            // chứ không mất tiền — nếu mất tiền thì việc chặn thành một thứ
            // xa xỉ và cả căn cứ này mất lý do tồn tại.
            home?.ReportLost(this);
            Destroy(gameObject);
        }

        void Release()
        {
            if (prey != null) prey.Disengage(this);
            prey = null;
            hunting = false;
            State = Mode.Idle;
            path.Clear();
        }

        /// <summary>
        /// Số thuyền ta KHÁC đã nhận con này: đang vây, hoặc đang đuổi tới. Chỉ đếm
        /// chiếc đã áp mạn thì cả đội cùng thấy một con địch lúc xuất phát, cùng
        /// đuổi nó, và mất ~2 giây mới tách ra (đo được với đoàn 5 thuyền).
        /// </summary>
        int OthersOn(EnemyShip ship)
        {
            int n = ship.EngagerCount;
            if (ship == prey && State == Mode.Engaged) n--;

            var allies = AllyRegistry.Active;
            for (int i = 0; i < allies.Count; i++)
            {
                var other = allies[i];
                if (other != null && other != this && other.State == Mode.Chasing && other.prey == ship) n++;
            }
            return Mathf.Max(0, n);
        }

        /// <summary>
        /// Đang đuổi hoặc vây một con mà đồng đội cũng đang vây, trong khi có địch
        /// TỰ DO đi ngang: bỏ con cũ, sang chặn con mới. Luôn còn ít nhất một chiếc
        /// giữ con cũ, vì chỉ tách khi con ấy còn đồng đội khác vây — và các chiếc
        /// cập nhật lần lượt, nên chiếc sau thấy số đồng đội đã giảm mà ở lại.
        /// Nhìn quanh theo nhịp chứ không mỗi khung hình: quét cả hạm đội 60 lần
        /// một giây cho mỗi thuyền là phí.
        /// </summary>
        bool TrySpreadOut()
        {
            retargetTimer -= Time.deltaTime;
            if (retargetTimer > 0f) return false;
            retargetTimer = retargetInterval;

            // Một mình giữ con này (hoặc đang đuổi con chưa ai vây): ở lại.
            if (OthersOn(prey) == 0) return false;

            var better = FindPrey();
            if (better == null || better == prey || OthersOn(better) > 0) return false;

            Release();
            prey = better;
            State = Mode.Chasing;
            return true;
        }

        bool OutOfLeash(Vector3 point) =>
            home != null && Flat(point - station).magnitude > home.LeashWorld + home.FormationSpread;

        /// <summary>
        /// Chọn mục tiêu bằng điểm số, thay vì luôn nhắm chiếc đi xa nhất:
        /// - gần phòng tuyến (PathProgress) — vẫn là tiêu chí chính;
        /// - nguy hiểm: thuyền to máu dày (Lâu thuyền, Kỳ hạm) đáng giữ chân hơn Mông đồng;
        /// - DÀN QUÂN: mỗi đồng đội đang vây con ấy trừ <see cref="crowdPenalty"/>. Bản trước làm
        ///   ngược — cộng điểm để dồn quân — và gặp một đoàn thuyền thì cả ba chiếc bu vào một
        ///   con, phần còn lại đi lướt qua. Nay chỉ nhập vây chung khi không còn con nào tự do;
        /// - bỏ qua chiếc sắp chìm — tháp sẽ kết liễu nó, đừng phí một chuyến chèo.
        /// Hết chỗ áp mạn thì không tính.
        /// </summary>
        EnemyShip FindPrey()
        {
            float spread = home != null ? home.FormationSpread : 0f;
            float radius = (home != null ? home.EngageRadiusWorld : 4f) + spread;
            // Nhập vây chung được xa hơn — tới tầm dây xích.
            float joinRadius = (home != null ? home.LeashWorld : 6f) + spread;

            EnemyShip best = null;
            float bestScore = float.NegativeInfinity;

            var ships = EnemyRegistry.Active;
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;
                float reach = ship.IsEngaged ? joinRadius : radius;
                if (Flat(ship.transform.position - station).sqrMagnitude > reach * reach) continue;
                if (ship.Health.Current < skipPreyBelowHealth) continue;
                if (!ship.HasBerthFor(this)) continue;

                float threat = ship.Data != null ? Mathf.Clamp01(ship.Data.maxHealth / 500f) : 0f;
                float score = ship.PathProgress
                            + threatWeight * threat
                            - crowdPenalty * OthersOn(ship);

                if (score <= bestScore) continue;
                bestScore = score;
                best = ship;
            }

            return best;
        }

        /// <summary>
        /// Đi về phía <paramref name="point"/> TRÊN NƯỚC: đường thẳng bị bờ hay
        /// cồn chắn thì theo đường A* của WaterPathfinder; dọc đường tự giãn ra
        /// khỏi thuyền ta khác. Trả về true khi đã tới trong <paramref name="arrive"/>.
        /// </summary>
        bool MoveToward(Vector3 point, float arrive)
        {
            Vector3 flat = Flat(point - transform.position);
            if (flat.magnitude <= Mathf.Max(0.05f, arrive))
            {
                // Đẩy giãn cũng phải ở trên nước — bản đầu quên, và một chiếc bị
                // đồng đội đẩy lên bờ.
                Vector3 nudged = transform.position + Separation() * Time.deltaTime;
                transform.position = Floating(WaterPathfinder.IsWater(nudged) ? nudged : transform.position);

                // Đứng yên thì quay mũi về phía địch sẽ tới. Bỏ dòng này thì
                // thuyền giữ nguyên hướng của lần đi cuối — hoặc tệ hơn, hướng
                // mặc định lúc sinh ra — và cả đội đỗ quay ngang giữa sông.
                if (State != Mode.Chasing) Face(guardFacing);
                path.Clear();
                return true;
            }

            Vector3 steer = SteerTarget(point) - transform.position;
            steer.y = 0f;
            Vector3 dir = steer.sqrMagnitude > 0.0001f ? steer.normalized : flat.normalized;
            dir = (dir + Separation() * 0.35f).normalized;

            float stepLen = Mathf.Min(speed * Time.deltaTime, flat.magnitude);
            Vector3 next = transform.position + dir * stepLen;

            // Chỉ đi trên nước. Mũi vướng bờ thì trượt dọc theo một trục.
            // Riêng khi ĐANG mắc cạn thì cho đi qua đất để thoát ra: bước nào
            // cũng còn trong ô đất, chặn lại thì thuyền đứng im vĩnh viễn. A*
            // xuất phát từ nút nước gần nhất nên hướng đi luôn là ra sông.
            bool stranded = !WaterPathfinder.IsWater(transform.position);
            if (!stranded && !WaterPathfinder.IsWater(next))
            {
                Vector3 alongX = transform.position + new Vector3(dir.x * stepLen, 0f, 0f);
                Vector3 alongZ = transform.position + new Vector3(0f, 0f, dir.z * stepLen);
                if (WaterPathfinder.IsWater(alongX)) next = alongX;
                else if (WaterPathfinder.IsWater(alongZ)) next = alongZ;
                else next = transform.position;
            }

            transform.position = Floating(next);
            Face(dir);
            return false;
        }

        /// <summary>
        /// Điểm cần lái tới ngay lúc này: chính đích nếu nhìn thấy nó qua mặt
        /// nước, không thì điểm kế tiếp trên đường vòng. Đường chỉ tính lại khi
        /// đích dời xa hoặc sau một nhịp ngắn — đuổi thuyền đang chạy mà tính
        /// A* mỗi khung hình là phí.
        /// </summary>
        Vector3 SteerTarget(Vector3 point)
        {
            Vector3 here = transform.position;
            if (WaterPathfinder.Clear(here, point)) { path.Clear(); return point; }

            repathTimer -= Time.deltaTime;
            if (path.Count == 0 || repathTimer <= 0f || Flat(point - pathGoal).magnitude > 1.5f)
            {
                WaterPathfinder.TryFind(here, point, path);
                pathGoal = point;
                repathTimer = 0.5f;
            }

            while (path.Count > 1 && Flat(path[0] - here).magnitude < 0.4f) path.RemoveAt(0);
            return path.Count > 0 ? path[0] : point;
        }

        /// <summary>Lực đẩy ra khỏi thuyền ta đứng quá gần. Đang áp mạn thì chỗ đậu đã tách sẵn.</summary>
        Vector3 Separation()
        {
            if (State == Mode.Engaged) return Vector3.zero;

            Vector3 push = Vector3.zero;
            var allies = AllyRegistry.Active;
            for (int i = 0; i < allies.Count; i++)
            {
                var other = allies[i];
                if (other == null || other == this) continue;
                Vector3 away = Flat(transform.position - other.transform.position);
                float d = away.magnitude;
                if (d >= separationRadius) continue;
                if (d < 0.001f) away = new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f);
                push += away.normalized * (separationRadius - d) / separationRadius;
            }
            return push * separationStrength;
        }

        void Face(Vector3 direction)
        {
            Vector3 flat = Flat(direction);
            if (flat.sqrMagnitude < 0.0001f) return;

            transform.rotation = Quaternion.Slerp(
                transform.rotation, Quaternion.LookRotation(flat, Vector3.up),
                10f * Time.deltaTime);
        }

        /// <summary>Quay tức thì — dùng lúc vừa hạ thuỷ, không để thấy nó xoay.</summary>
        void SnapFacing(Vector3 direction)
        {
            Vector3 flat = Flat(direction);
            if (flat.sqrMagnitude < 0.0001f) return;

            transform.rotation = Quaternion.LookRotation(flat, Vector3.up);
        }

        /// <summary>
        /// Đặt thuyền lên mặt nước, chìm đúng bằng `draft`.
        ///
        /// Bản đầu viết thẳng `y = WaterY - 0.15` và thuyền chìm mất ba phần tư
        /// thân — chỉ nhô lên 0,16 trên tổng cao 0,61. Lý do là con số 0,15 ấy
        /// ngầm giả định gốc toạ độ nằm ở ĐÁY thân, đúng với prefab thuyền địch
        /// nhưng sai với thuyền ta, nơi gốc nằm giữa thân.
        ///
        /// Đo lấy độ lệch ấy một lần lúc khởi tạo thì con số `draft` mang đúng
        /// nghĩa của nó với mọi prefab, chứ không phải một số ma phải dò lại mỗi
        /// lần đổi mô hình.
        /// </summary>
        Vector3 Floating(Vector3 point)
        {
            var tide = TideSystem.Instance;
            point.y = (tide != null ? tide.WaterY : 0f) - draft + hullRise;
            return point;
        }

        /// <summary>Gốc toạ độ nằm cao hơn đáy thân bao nhiêu. Đo một lần.</summary>
        float MeasureHullRise()
        {
            float lowest = float.PositiveInfinity;

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;

                // Thanh máu và vòng chọn không phải thân thuyền.
                if (r.name == "Nen" || r.name == "Mau" || r.name == "Vong Chon") continue;

                lowest = Mathf.Min(lowest, r.bounds.min.y);
            }

            return float.IsPositiveInfinity(lowest) ? 0f : transform.position.y - lowest;
        }

        /// <summary>
        /// Kêu lên nếu mô hình gắn lệch trục so với hướng đi.
        ///
        /// Mọi mã quay mặt đều dùng Quaternion.LookRotation, tức hướng trục +Z về
        /// phía cần nhìn. Nếu cạnh dài của thân thuyền lại nằm theo trục X thì con
        /// thuyền RẼ NƯỚC BẰNG MẠN — và nó đã như thế suốt một thời gian dài mà
        /// không ai biết.
        ///
        /// Cái đáng sợ là phép đo cũ của tôi XÁC NHẬN nó đúng: tôi so
        /// `transform.forward` với hướng canh và được 0 độ. Đúng — nhưng
        /// `transform.forward` là CÁI TRỤC, không phải CON THUYỀN. Trục quay đúng,
        /// mô hình gắn lệch 90 độ so với trục, và không phép so trục nào bắt được.
        ///
        /// Nên phải đo chính KHỐI HÌNH. Một dòng cảnh báo lúc khởi tạo rẻ hơn
        /// nhiều so với việc lại phải nhìn ảnh mới phát hiện ra.
        /// </summary>
        void WarnIfModelIsSideways()
        {
            // Đo trong hệ toạ độ của CHÍNH con thuyền, không phải của thế giới.
            // Doanh trại thả thuyền ra với mũi đã quay theo luồng sông, nên hộp
            // bao thế giới (Renderer.bounds) của một con thuyền gắn đúng vẫn có
            // thể dài theo X — và cảnh báo này từng kêu oan đúng vì thế.
            Bounds hull = default;
            bool has = false;
            Matrix4x4 toLocal = transform.worldToLocalMatrix;

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                if (r.name == "Nen" || r.name == "Mau" || r.name == "Vong Chon") continue;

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

            if (has) halfWidth = Mathf.Max(0.3f, Mathf.Min(hull.extents.x, hull.extents.z) * transform.lossyScale.x);

            if (!has || hull.size.z >= hull.size.x) return;

            Debug.LogWarning($"[AlliedUnit] {name}: than thuyen dai theo truc X "
                           + $"({hull.size.x:0.00}) hon truc Z ({hull.size.z:0.00}), "
                           + "nen no se di ngang. Xoay mo hinh trong prefab de mui ve +Z "
                           + "(quy uoc FaceForward: mui thuyen huong +Z).", this);
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
