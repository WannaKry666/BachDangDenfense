using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Splines;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Đoạn phim "Khiêu chiến — giả thua" ở đầu trận (docs/PLAN-Gameplay-BamSu-TD.md).
    ///
    /// Sử chép Ngô Quyền sai thuyền nhẹ ra khiêu chiến lúc triều lên, giả thua
    /// chạy để Hoằng Tháo đuổi vào sâu. Kịch bản, không phải thao tác:
    ///
    ///  · CHỜ: bấm RA QUÂN (WaveRunner.Released) thì ba thuyền nhẹ ra đậu dàn hàng
    ///    ngoài CỬA BIỂN, mũi hướng ra khơi. Camera chưa bị chiếm — người chơi vẫn xây.
    ///  · Tiền quân giặc ló khỏi mù, tới gần chỗ thuyền ta thì phim bật (~12 s, giờ thật):
    ///      0–2.5 s  khung rộng cửa biển: tiền quân ập vào, Lâu thuyền Nam Hán dồn lên sau
    ///               (thuyền lớn chỉ để nhìn — không vào lịch đợt, tháp không bắn)
    ///      2.5–7 s  GIAO CHIẾN: hai bên bắn tên qua lại, giặc DỪNG HẲN đánh nhau (EnemyShip.Halt,
    ///               cả thuyền còn ngoài biển) — mỗi cửa sông một tốp thuyền nhẹ chặn,
    ///               một thuyền ta trúng tên bốc khói
    ///      7–12 s   GIẢ THUA: thuyền ta quay đầu chạy ngược dòng, giặc đuổi theo
    ///  · Tên trong phim không gây sát thương thật. Game vẫn chạy (ở ×1): tháp vẫn bắn.
    ///  · Giặc không bao giờ vượt thuyền ta: đứng đánh thì Halt, đuổi theo thì HoldPursuers.
    ///
    /// Bấm Enter, Esc hay chuột trái là bỏ qua (CinematicSkip).
    /// </summary>
    public sealed class LureCinematic : MonoBehaviour
    {
        public static LureCinematic Current { get; private set; }

        enum Phase { Idle, Waiting, Playing, Done }

        [Tooltip("Tắt để bỏ hẳn đoạn phim (thử nghiệm).")]
        [SerializeField] bool playCinematic = true;

        [Tooltip("Thuyền nhẹ khiêu chiến (chỉ để nhìn). Để trống thì lấy thuyền của Tổng phản công / doanh trại.")]
        [SerializeField] GameObject decoyPrefab;
        [Range(1, 6)][SerializeField] int decoyCount = 3;

        [Header("Chờ giặc")]
        [Tooltip("Thuyền nhẹ đậu ở tiến độ này trên luồng kỳ hạm. 0 = cửa sông; ÂM = ra hẳn ngoài " +
                 "biển (tính theo phần chiều dài luồng, kéo dài theo hướng ra khơi).")]
        [SerializeField] float holdProgress = -0.025f;
        [Tooltip("Thuyền giặc (kể cả còn ngoài biển) tới gần chỗ thuyền ta đậu trong bấy nhiêu đơn vị thì phim bật.")]
        [SerializeField] float triggerDistance = 38f;

        [Header("Thuyền lớn Nam Hán (chỉ để nhìn)")]
        [Tooltip("Số Lâu thuyền dồn lên sau tiền quân.")]
        [Range(0, 4)][SerializeField] int bigShips = 2;
        [Tooltip("Số Thuyền chiến đi kèm.")]
        [Range(0, 4)][SerializeField] int warJunks = 1;
        [Tooltip("Thuyền lớn tiến trên đường biển của lạch giữa từ tiến độ này…")]
        [SerializeField] float fleetFrom = 0.72f;
        [Tooltip("…tới tiến độ này rồi dừng, ngay ngoài cửa sông (1 = mép cửa sông).")]
        [SerializeField] float fleetTo = 0.9f;
        [Tooltip("Chờ quá bấy nhiêu giây (thật) mà giặc chưa tới thì bỏ phim.")]
        [SerializeField] float maxWait = 35f;

        [Header("Nhịp (giây thật)")]
        [SerializeField] float shotArrive = 2.5f;
        [SerializeField] float shotSkirmish = 4.5f;
        [SerializeField] float shotRetreat = 5f;
        [Tooltip("Bỏ qua cú bấm trong bấy nhiêu giây đầu phim.")]
        [SerializeField] float skipGrace = 0.4f;

        [Header("Cửa sông thứ hai")]
        [Tooltip("Bốn lạch vào bằng HAI cửa sông cách nhau ~40 m (lạch 0–1 và 2–3), đường biển song " +
                 "song không chụm. Một tốp thuyền nhẹ chỉ chắn được một cửa — giặc đi cửa kia lướt " +
                 "qua không đánh (chơi thử 2026-10-23). Tốp thứ hai chắn cửa của lạch này.")]
        [SerializeField] int flankLane = 2;
        [Range(0, 4)][SerializeField] int flankCount = 0;   // đợt 1 nay chỉ đi luồng dưới (2026-10-23)

        [Header("Giao chiến")]
        [SerializeField] float volleyInterval = 0.5f;
        [SerializeField] float arrowFlight = 0.35f;
        [Tooltip("Thuyền giặc đã vào sông mà tiến độ dưới mức này bị ghìm lại đánh nhau.")]
        [SerializeField] float skirmishSpan = 0.12f;
        [Tooltip("Thuyền giặc (kể cả còn ngoài biển) tới cách một tốp thuyền nhẹ bấy nhiêu đơn vị thì DỪNG HẲN giao chiến.")]
        [SerializeField] float engageRadius = 14f;
        [Tooltip("Thuyền tới sau dừng lùi lại thêm bấy nhiêu đơn vị mỗi chiếc — dồn hàng, không chồng lên nhau.")]
        [SerializeField] float queueSpacing = 5f;
        [Tooltip("Lúc thuyền ta giả thua, giặc đang giao chiến tăng tốc bấy nhiêu lần đuổi theo.")]
        [SerializeField] float chaseSpeed = 1.6f;
        [Tooltip("Lúc giả thua, giặc đuổi theo bị ghìm cách thuyền ta chạy chậm nhất ít nhất bấy nhiêu " +
                 "đơn vị — bản trước chúng đuổi kịp rồi lướt xuyên qua thuyền ta (chơi thử 2026-10-23).")]
        [SerializeField] float leadGap = 7f;

        [Header("Rút lui")]
        [Tooltip("Thuyền ta chạy về tới đây lúc hết phim.")]
        [SerializeField] float retreatTo = 0.35f;

        [Header("Khung hình")]
        [SerializeField] float pitch = 38f;
        [SerializeField] float distance = 24f;
        [SerializeField] float blend = 0.9f;

        /// <summary>Đang chiếu phim (camera đang bị chiếm).</summary>
        public bool Playing => phase == Phase.Playing;

        /// <summary>Chú thích hiện tại (đã dịch) — CinematicOverlay đọc.</summary>
        public string Caption { get; private set; } = "";

        /// <summary>Đã chiếu, bỏ qua, hoặc huỷ trong trận này.</summary>
        public bool Done => phase == Phase.Done;

        Phase phase = Phase.Idle;
        WaveRunner waves;
        CameraRig rig;
        SplineContainer lane, sea;
        float laneLength = 1f;
        float clock, waited, volleyTimer, scanTimer;
        bool wounded;
        readonly List<GameObject> decoys = new();
        readonly List<GameObject> flankDecoys = new();
        SplineContainer flank;
        float flankLength = 1f;
        readonly List<EnemyShip> allShips = new();
        readonly HashSet<EnemyShip> engaged = new();
        bool chased;
        readonly List<GameObject> leaving = new();
        float leaveTimer;
        readonly List<GameObject> fleet = new();
        readonly List<float> fleetLag = new();
        float fleetT, fleetLeaveTimer = -1f;
        EnemyShip nearest;   // chiếc giặc gần chỗ thuyền ta nhất (kể cả còn ngoài biển)

        float Total => shotArrive + shotSkirmish + shotRetreat;

        void Awake() => Current = this;

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (waves != null) waves.Released -= OnReleased;
            if (gameObject.scene.isLoaded) ReleaseBoats();
            Clear(decoys);
            Clear(flankDecoys);
            Clear(leaving);
            Clear(fleet);
            foreach (var a in arrows) if (a.line != null) Destroy(a.line.gameObject);
        }

        // ------------------------------------------------------------ toạ độ trên luồng

        /// <summary>
        /// Điểm theo "tiến độ" trên luồng kỳ hạm. Tiến độ âm thì kéo dài ra biển
        /// theo hướng ngược tiếp tuyến ở cửa sông — chỗ giao tranh ngoài cửa biển.
        /// </summary>
        Vector3 PointAt(float s) => PointOn(lane, laneLength, s);

        Vector3 TangentAt(float s) => TangentOn(lane, s);

        static Vector3 PointOn(SplineContainer l, float length, float s)
        {
            if (s >= 0f) return l.EvaluatePosition(Mathf.Clamp01(s));
            Vector3 mouth = l.EvaluatePosition(0f);
            return mouth - TangentOn(l, 0f) * (-s * length);
        }

        static Vector3 TangentOn(SplineContainer l, float s)
        {
            Vector3 t = ((Vector3)l.EvaluateTangent(Mathf.Clamp01(s))).normalized;
            t.y = 0f;
            return t.sqrMagnitude < 0.01f ? Vector3.forward : t.normalized;
        }

        void Start()
        {
            waves = Object.FindFirstObjectByType<WaveRunner>();
            if (waves != null)
            {
                waves.Released += OnReleased;
                if (waves.HasReleased) OnReleased();   // trận đã ra quân trước khi phim kịp nối
            }
        }

        // ------------------------------------------------------------ chờ giặc

        void OnReleased()
        {
            if (phase != Phase.Idle) return;
            lane = waves != null ? waves.RiverRoute : null;
            rig = Object.FindFirstObjectByType<CameraRig>();
            if (!playCinematic || lane == null || rig == null) { phase = Phase.Done; ReleaseBoats(); return; }
            laneLength = Mathf.Max(1f, lane.CalculateLength());
            sea = waves.SeaRouteOf(lane);

            // Cửa thứ hai: chỉ chắn khi nó thật sự là một cửa khác (xa hơn tầm giao chiến).
            flank = null;
            var other = flankCount > 0 && flankLane >= 0 && flankLane < waves.RiverRouteCount ? waves.PickRiverRoute(flankLane) : null;
            if (other != null && other != lane
                && Vector3.Distance(other.EvaluatePosition(0f), lane.EvaluatePosition(0f)) > engageRadius)
            {
                flank = other;
                flankLength = Mathf.Max(1f, flank.CalculateLength());
            }

            if (!SpawnDecoys()) { phase = Phase.Done; ReleaseBoats(); return; }
            waited = 0f;
            phase = Phase.Waiting;
            Debug.Log("[LureCinematic] Thuyền nhẹ ra cửa sông chờ giặc.");
        }

        void Update()
        {
            UpdateArrows();
            UpdateLeaving();
            UpdateFleetLeaving();

            switch (phase)
            {
                case Phase.Waiting: Wait(); break;
                case Phase.Playing: Play(); break;
            }
        }

        void Wait()
        {
            // Đếm giờ chờ khi game chạy thôi — tạm dừng lâu không được huỷ phim.
            if (Time.timeScale > 0f) waited += Time.unscaledDeltaTime;
            var tide = TideSystem.Instance;
            if (waited > maxWait) { Abort(); return; }

            PlaceHolding();
            ScanNearest();
            if (nearest == null) return;
            if (DistanceToHold(nearest.transform.position) > triggerDistance * triggerDistance) return;

            clock = 0f;
            volleyTimer = 0f;
            heldGameSeconds = 0f;
            spoken = 0;
            // Mỗi cảnh dài ít nhất bằng lời thuyết minh của nó — không cắt lời giữa câu.
            shotArrive = Mathf.Max(shotArrive, Narration.Length("lure_01") + 0.3f);
            shotSkirmish = Mathf.Max(shotSkirmish, Narration.Length("lure_02") + 0.3f);
            shotRetreat = Mathf.Max(shotRetreat, Narration.Length("lure_03") + 0.3f);
            phase = Phase.Playing;
            // Phim chiếu ở ×1: phim chạy giờ thật, giặc chạy giờ game — ở ×2/×4 giặc đuổi kịp
            // rồi lướt xuyên qua thuyền ta. Đi qua GameSpeed để menu tạm dừng vẫn đè được.
            GameSpeed.SetCinematicScale(1f);
            SpawnFleet();
            Debug.Log("[LureCinematic] Giặc tới cửa biển — khiêu chiến.");
        }

        /// <summary>
        /// Chiếc giặc gần chỗ thuyền ta nhất, KỂ CẢ còn ngoài biển (chưa vào
        /// EnemyRegistry). Quét cả cảnh nên chỉ làm 4 lần mỗi giây.
        /// </summary>
        void ScanNearest()
        {
            scanTimer -= Time.unscaledDeltaTime;
            if (scanTimer > 0f && nearest != null) return;
            scanTimer = 0.25f;

            float best = float.PositiveInfinity;
            nearest = null;
            allShips.Clear();
            foreach (var s in Object.FindObjectsByType<EnemyShip>(FindObjectsSortMode.None))
            {
                if (s == null || !s.IsAlive || !s.enabled) continue;
                allShips.Add(s);
                float d = DistanceToHold(s.transform.position);
                if (d < best) { best = d; nearest = s; }
            }
        }

        /// <summary>Bình phương khoảng cách (mặt phẳng) tới chỗ đậu gần nhất — cửa chính hoặc cửa thứ hai.</summary>
        float DistanceToHold(Vector3 p)
        {
            float d = Flat(p - PointAt(holdProgress));
            if (flank != null) d = Mathf.Min(d, Flat(p - PointOn(flank, flankLength, holdProgress)));
            return d;
        }

        /// <summary>Bỏ hẳn phim (phím demo tua tới đợt 8): chưa chiếu thì thôi không chiếu, đang chiếu thì kết luôn.</summary>
        public void Cancel()
        {
            if (phase == Phase.Playing) Finish();
            else if (phase != Phase.Done) Abort();
        }

        void Abort()
        {
            phase = Phase.Done;
            Clear(decoys);
            Clear(flankDecoys);
            Caption = "";
            ReleaseBoats();
        }

        /// <summary>Phim không chạy trọn: doanh trại tặng tự thả lứa đầu, không chờ thuyền nhẹ nữa.</summary>
        static void ReleaseBoats()
        {
            var starter = StarterBarracks.Current;
            if (starter != null) starter.ReleaseBoats();
        }

        // ------------------------------------------------------------ phim

        void Play()
        {
            // Tạm dừng / menu: phim đứng theo.
            if (Time.timeScale == 0f) return;
            clock += Time.unscaledDeltaTime;
            if (clock > skipGrace && CinematicSkip.Pressed()) { Finish(); return; }
            if (clock >= Total) { Finish(); return; }

            ScanNearest();
            float t1 = shotArrive, t2 = t1 + shotSkirmish;
            MoveFleet(Mathf.Clamp01(clock / t2));

            if (clock < t1)
            {
                // Khung rộng ngoài cửa biển: thuyền ta chặn đầu, thuyền lớn Nam Hán lừng lững phía sau.
                Speak(1, "lure_01");
                PlaceHolding();
                EngageEnemies();
                // Khung rộng lấy cả hai cửa sông — mỗi cửa một tốp thuyền nhẹ chặn đầu.
                Vector3 front = flankDecoys.Count > 0
                    ? Vector3.Lerp(GroupCentre(decoys), GroupCentre(flankDecoys), 0.5f)
                    : PointAt(holdProgress);
                float wide = flankDecoys.Count > 0
                    ? Mathf.Max(distance * 1.5f, Vector3.Distance(GroupCentre(decoys), GroupCentre(flankDecoys)) * 1.2f)
                    : distance * 1.5f;
                rig.BeginCinematic(Vector3.Lerp(front, FleetCentre(), 0.3f), pitch + 6f, wide, blend);
                return;
            }

            if (clock < t2)
            {
                Speak(2, "lure_02");
                PlaceHolding();
                EngageEnemies();
                Skirmish();
                if (!wounded && clock > t1 + shotSkirmish * 0.45f) wounded = true;
                rig.BeginCinematic(Between(nearest), pitch + 2f, distance * 1.15f, blend);
                return;
            }

            Speak(3, "lure_03");
            Chase();
            LureLatecomers(Mathf.Max(0.5f, Total - clock));
            float r = Mathf.SmoothStep(0f, 1f, (clock - t2) / shotRetreat);
            float t = Mathf.Lerp(holdProgress, retreatTo, r);
            PlaceAt(t, fleeing: true);
            HoldPursuers(wounded ? Mathf.Lerp(holdProgress, t, 0.75f) : t);
            if (clock - t2 < 1.2f) Skirmish();   // vài loạt tên đuổi theo lúc vừa quay đầu
            rig.BeginCinematic(Between(nearest), pitch + 2f, distance * 1.3f, blend);
        }

        int spoken;   // số cảnh đã đọc lời

        /// <summary>Vào cảnh thứ <paramref name="shot"/>: đọc lời một lần, giữ phụ đề.</summary>
        void Speak(int shot, string id)
        {
            if (spoken >= shot) return;
            spoken = shot;
            Caption = Narration.Text(id);
            Narration.Say(id);
        }

        void Finish()
        {
            phase = Phase.Done;
            Caption = "";
            Narration.Stop();
            if (rig != null) rig.EndCinematic(0.8f);
            GameSpeed.SetCinematicScale(null);   // trả lại tốc độ người chơi chọn
            MatchDirector.MarkCinematicEnded();
            Chase();   // bỏ qua phim giữa chừng thì giặc vẫn hăng máu đuổi theo

            // Thuyền nhẹ về nhập doanh trại tặng: thay ngay tại chỗ bằng thuyền thật của
            // doanh trại, thuyền thật tự chèo về vị trí đội hình và đánh được ngay nếu giặc
            // đuổi kịp. Bản trước cho chúng trôi thẳng một đoạn rồi chìm mất — vô lý.
            var starter = StarterBarracks.Current;
            var barracks = starter != null ? starter.Barracks : null;
            int slot = 0;
            foreach (var group in new[] { decoys, flankDecoys })
            {
                foreach (var d in group)
                {
                    if (d == null) continue;
                    if (barracks != null && slot < barracks.SlotCount && barracks.AdoptAt(d.transform.position, slot) != null)
                    {
                        slot++;
                        Destroy(d);
                    }
                    else leaving.Add(d);   // thừa chỗ (hay không có doanh trại): chạy tiếp vào trong rồi khuất
                }
                group.Clear();
            }
            ReleaseBoats();   // chỗ nào chưa có ai về thì doanh trại tự thả
            leaveTimer = 2.5f;
            // Thuyền lớn lùi ra khơi, chìm vào mù — chủ lực sẽ vào ở các đợt sau.
            fleetLeaveTimer = 3f;
        }

        // ------------------------------------------------------------ thuyền lớn Nam Hán

        /// <summary>
        /// Lâu thuyền và Thuyền chiến dồn lên ngoài cửa biển sau tiền quân — chỉ để
        /// nhìn: tắt mọi script nên không vào EnemyRegistry, tháp không bắn, không
        /// tính vào lịch đợt. Hình lấy từ chính dữ liệu đợt.
        /// </summary>
        void SpawnFleet()
        {
            if (sea == null) return;
            EnemyData big = null, mid = null;
            if (waves.Waves != null)
                foreach (var w in waves.Waves)
                {
                    if (w == null || w.groups == null) continue;
                    foreach (var g in w.groups)
                    {
                        var e = g != null ? g.enemy : null;
                        if (e == null || e.prefab == null || e.prefab.GetComponent<Flagship>() != null) continue;
                        if (big == null || e.maxHealth > big.maxHealth) big = e;
                        if (e.displayName == "Thuyền chiến") mid = e;
                    }
                }
            if (big == null) return;

            for (int i = 0; i < bigShips + warJunks; i++)
            {
                var data = i < bigShips ? big : (mid != null ? mid : big);
                var go = Instantiate(data.prefab);
                go.name = "Ham Doi Nam Han (phim)";
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>()) mb.enabled = false;
                foreach (var col in go.GetComponentsInChildren<Collider>()) col.enabled = false;
                fleet.Add(go);
                fleetLag.Add(i * 0.035f);
            }
            MoveFleet(0f);
        }

        /// <summary>Tiến dần dọc đường biển từ fleetFrom tới fleetTo theo tỷ lệ <paramref name="k"/> (0..1).</summary>
        void MoveFleet(float k)
        {
            fleetT = Mathf.Lerp(fleetFrom, fleetTo, Mathf.SmoothStep(0f, 1f, k));
            PlaceFleet(fleetT, 0f);
        }

        void PlaceFleet(float t, float sink)
        {
            if (sea == null) return;
            var tide = TideSystem.Instance;
            for (int i = 0; i < fleet.Count; i++)
            {
                var go = fleet[i];
                if (go == null) continue;
                float ti = Mathf.Clamp01(t - fleetLag[i]);
                Vector3 p = sea.EvaluatePosition(ti);
                Vector3 fwd = ((Vector3)sea.EvaluateTangent(ti)).normalized;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                Vector3 side = Vector3.Cross(Vector3.up, fwd.normalized);
                p += side * ((i % 2 == 0 ? 1f : -1f) * 3.5f * ((i + 1) / 2));
                if (tide != null) p.y = tide.WaterY - 0.5f - sink;
                go.transform.position = p;
                go.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            }
        }

        void UpdateFleetLeaving()
        {
            if (fleetLeaveTimer < 0f) return;
            fleetLeaveTimer -= Time.unscaledDeltaTime;
            float k = 1f - Mathf.Clamp01(fleetLeaveTimer / 3f);
            PlaceFleet(fleetT - 0.12f * k, 2.5f * k * k);
            if (fleetLeaveTimer > 0f) return;
            fleetLeaveTimer = -1f;
            Clear(fleet);
            fleetLag.Clear();
        }

        Vector3 FleetCentre()
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var f in fleet) if (f != null) { sum += f.transform.position; n++; }
            return n > 0 ? sum / n : PointAt(holdProgress);
        }

        float heldGameSeconds;

        /// <summary>
        /// Giặc tới gần một tốp thuyền nhẹ thì DỪNG HẲN giao chiến — kể cả còn trên đường
        /// biển (Halt; Ground không có tác dụng ở đó vì đường biển chạy theo đồng hồ). Thuyền
        /// đi sau tới lượt cũng dừng, dồn cụm phía sau. Bản cũ chỉ làm chậm thuyền đã vào
        /// sông của MỘT cửa — giặc đi cửa kia, hay còn ngoài biển, lướt qua không đánh.
        ///
        /// Phim chạy giờ thật, nhưng thời gian dừng có trần theo giờ trong game — không thì
        /// tua ×4 giặc bị giữ gấp bốn, và kết quả chơi thử đổi theo tốc độ tua.
        /// </summary>
        void EngageEnemies()
        {
            heldGameSeconds += Time.deltaTime;
            if (heldGameSeconds > shotArrive + shotSkirmish + 3f)
            {
                // Hết trần giữ chân (tua nhanh): giả thua ngay — bản trước thôi Halt mà phim
                // còn giao chiến, giặc đi thẳng xuyên qua thuyền ta đang đứng bắn.
                if (phase == Phase.Playing && clock < shotArrive + shotSkirmish) clock = shotArrive + shotSkirmish;
                return;
            }

            Vector3 a = GroupCentre(decoys);
            Vector3 b = flankDecoys.Count > 0 ? GroupCentre(flankDecoys) : a;
            for (int i = 0; i < allShips.Count; i++)
            {
                var s = allShips[i];
                if (s == null || !s.IsAlive || !s.enabled) continue;
                Vector3 p = s.transform.position;
                bool toA = Flat(p - a) <= Flat(p - b);
                float d = Mathf.Sqrt(Flat(p - (toA ? a : b)));

                // Mỗi chiếc giữ chỗ dừng của nó: chiếc tới sau dừng lùi lại một quãng.
                if (!stopAt.TryGetValue(s, out float stop))
                {
                    stop = engageRadius + queueSpacing * (toA ? queuedA : queuedB);
                    bool riverVanguard = !s.IsApproaching && s.PathProgress <= skirmishSpan;
                    if (riverVanguard && s.Route == lane && s.PathProgress > holdProgress)
                    {
                        // Đã vào sông, ở PHÍA TRONG thuyền ta: ghìm lại thì lúc giả thua thuyền ta
                        // phải chạy xuyên qua nó. Cho nó đi tiếp vào trong, không giữ.
                        s.Lure(shotRetreat, chaseSpeed, 1f, retreatTo);
                        continue;
                    }
                    if (d > stop && !riverVanguard) continue;
                    stopAt[s] = stop;
                    if (toA) queuedA++; else queuedB++;
                }
                s.Halt(0.3f);
                engaged.Add(s);
            }
        }

        readonly Dictionary<EnemyShip, float> stopAt = new();
        int queuedA, queuedB;

        static float Flat(Vector3 d) => d.x * d.x + d.z * d.z;

        /// <summary>
        /// Thuyền ta giả thua quay đầu: giặc đang giao chiến thôi dừng và tăng tốc đuổi
        /// theo tới chỗ thuyền ta chạy về (EnemyShip.Lure) — cả chiếc còn ngoài biển.
        /// </summary>
        /// <summary>
        /// Giặc đuổi theo không được vượt thuyền ta: chiếc nào tới sát sau chiếc chạy chậm nhất
        /// (tiến độ <paramref name="slowest"/>) thì khựng lại một nhịp. Chiếc còn ngoài biển
        /// tính tiến độ âm theo khoảng cách tới cửa sông — như chỗ thuyền ta đậu (PointOn).
        /// </summary>
        void HoldPursuers(float slowest)
        {
            float limit = slowest - leadGap / laneLength;
            Vector3 mouth = lane.EvaluatePosition(0f);
            for (int i = 0; i < allShips.Count; i++)
            {
                var s = allShips[i];
                if (s == null || !s.IsAlive || !s.enabled || s.Route != lane) continue;
                if (!stopAt.ContainsKey(s) && !s.IsLured) continue;
                float p = s.IsApproaching ? -Mathf.Sqrt(Flat(s.transform.position - mouth)) / laneLength : s.PathProgress;
                if (p >= retreatTo) continue;   // lọt vào trong từ trước phim — không đuổi ai
                if (p > limit) s.Halt(0.15f);
            }
        }

        void Chase()
        {
            if (chased) return;
            chased = true;
            foreach (var s in engaged)
                if (s != null && s.IsAlive) s.Lure(shotRetreat, chaseSpeed, 1f, retreatTo);
            engaged.Clear();
        }

        /// <summary>
        /// Thuyền tới cửa sông khi thuyền ta đã quay đầu: không dừng giao chiến nữa mà
        /// lao theo luôn — không có chiếc nào lướt qua thờ ơ như thuyền ta không có ở đó.
        /// </summary>
        void LureLatecomers(float seconds)
        {
            float reach = engageRadius + 2f * queueSpacing;
            Vector3 a = GroupCentre(decoys);
            Vector3 b = flankDecoys.Count > 0 ? GroupCentre(flankDecoys) : a;
            for (int i = 0; i < allShips.Count; i++)
            {
                var s = allShips[i];
                if (s == null || !s.IsAlive || !s.enabled || s.IsLured) continue;
                Vector3 p = s.transform.position;
                if (Mathf.Min(Flat(p - a), Flat(p - b)) > reach * reach) continue;
                s.Lure(seconds, chaseSpeed, 1f, retreatTo);
            }
        }

        void Skirmish()
        {
            volleyTimer -= Time.unscaledDeltaTime;
            if (volleyTimer > 0f) return;
            volleyTimer = volleyInterval;

            if (decoys.Count == 0) return;

            // Thuyền lớn ngoài khơi bắn trước một loạt dày — tầm xa, phần lớn rơi xuống nước.
            foreach (var f in fleet)
            {
                if (f == null) continue;
                for (int k = 0; k < 2; k++)
                {
                    var d = decoys[Random.Range(0, decoys.Count)];
                    if (d == null) continue;
                    bool hit = Random.value < 0.3f;
                    Shoot(f.transform.position + Vector3.up * 2f,
                          d.transform.position + (hit ? Vector3.zero : Random.insideUnitSphere * 3f), hit);
                }
            }

            // Hai cửa sông, hai trận giao tranh — mỗi tốp thuyền nhẹ đấu với giặc trước mặt nó.
            int fought = Exchange(decoys, true) + Exchange(flankDecoys, false);
            GameAudio.Play(Sfx.BowShot, fought > 0 ? 0.9f : 0.7f);
            if (fought >= 3) GameAudio.Play(Sfx.MeleeClash, 0.5f);

            // Thuyền trúng tên: vụn gỗ, khói lửa trên mạn.
            if (wounded && decoys[0] != null)
                ImpactVfx.Play(ImpactKind.ArrowHit, decoys[0].transform.position + Vector3.up * 0.6f);
        }

        /// <summary>
        /// Một loạt tên qua lại giữa một tốp thuyền nhẹ và giặc đang dừng trước mặt nó.
        /// MỌI thuyền giặc trong tầm đều bắn trả (bản cũ chỉ 4 chiếc) — giặc đông hơn,
        /// một nửa tên rơi xuống nước. Trả về số thuyền giặc tham chiến.
        /// </summary>
        int Exchange(List<GameObject> group, bool main)
        {
            if (group.Count == 0) return 0;
            var targets = NearEnemies(GroupCentre(group), main, 12);
            if (targets.Count == 0) return 0;

            // Thuyền ta bắn trước…
            for (int i = 0; i < group.Count; i++)
            {
                if (group[i] == null) continue;
                var target = targets[Random.Range(0, targets.Count)];
                Shoot(group[i].transform.position, target.transform.position, true);
            }
            // …giặc bắn trả dày hơn.
            for (int i = 0; i < targets.Count; i++)
            {
                var d = group[Random.Range(0, group.Count)];
                if (d == null) continue;
                bool hit = Random.value < 0.5f || (main && wounded && d == group[0]);
                Vector3 aim = d.transform.position + (hit ? Vector3.zero : Random.insideUnitSphere * 2.5f);
                Shoot(targets[i].transform.position, aim, hit);
            }
            return targets.Count;
        }

        // ------------------------------------------------------------ thuyền nhẹ

        bool SpawnDecoys()
        {
            var prefab = decoyPrefab;
            if (prefab == null)
            {
                var boat = Counterattack.Instance.BoatPrefab;
                if (boat != null) prefab = boat.gameObject;
            }
            if (prefab == null)
            {
                Debug.LogWarning("[LureCinematic] Không có prefab thuyền nhẹ (gán decoyPrefab hoặc " +
                                 "Counterattack.boatPrefab) — bỏ đoạn phim khiêu chiến.", this);
                return false;
            }

            Spawn(prefab, decoyCount, decoys);
            if (flank != null) Spawn(prefab, flankCount, flankDecoys);
            PlaceHolding(snap: true);
            return true;
        }

        static void Spawn(GameObject prefab, int count, List<GameObject> into)
        {
            for (int i = 0; i < count; i++)
            {
                var go = Instantiate(prefab);
                go.name = "Thuyen Nhe Khieu Chien";
                // Chỉ giữ hình: tắt mọi script (rời AllyRegistry) và va chạm — giặc không đánh được.
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>()) mb.enabled = false;
                foreach (var col in go.GetComponentsInChildren<Collider>()) col.enabled = false;
                into.Add(go);
            }
        }

        void PlaceHolding(bool snap = false) => PlaceAt(holdProgress, fleeing: false, snap);

        /// <summary>
        /// Đặt mỗi tốp dàn hàng NGANG chặn luồng của nó tại tiến độ <paramref name="t"/>.
        /// Đậu thì mũi hướng ra biển; chạy thì mũi hướng vào trong. Chiếc trúng tên tụt lại sau.
        /// </summary>
        void PlaceAt(float t, bool fleeing, bool snap = false)
        {
            PlaceGroup(decoys, lane, laneLength, t, fleeing, snap, true);
            if (flank != null) PlaceGroup(flankDecoys, flank, flankLength, t, fleeing, snap, false);
        }

        void PlaceGroup(List<GameObject> group, SplineContainer l, float length, float t, bool fleeing, bool snap, bool main)
        {
            var tide = TideSystem.Instance;
            float bob = Mathf.Sin(Time.unscaledTime * 1.7f) * 0.05f;

            for (int i = 0; i < group.Count; i++)
            {
                var go = group[i];
                if (go == null) continue;

                float ti = t;
                if (main && fleeing && wounded && i == 0) ti = Mathf.Lerp(holdProgress, t, 0.75f);   // chiếc bị thương chạy chậm

                Vector3 p = PointOn(l, length, ti);
                Vector3 fwd = TangentOn(l, ti);
                Vector3 side = Vector3.Cross(Vector3.up, fwd);
                p += side * ((i - (group.Count - 1) * 0.5f) * 2.2f);
                if (tide != null) p.y = tide.WaterY - 0.15f + bob;
                go.transform.position = p;

                Quaternion look = Quaternion.LookRotation(fleeing ? fwd : -fwd, Vector3.up);
                go.transform.rotation = snap ? look
                    : Quaternion.RotateTowards(go.transform.rotation, look, 160f * Time.unscaledDeltaTime);
            }
        }

        void UpdateLeaving()
        {
            if (leaving.Count == 0) return;
            leaveTimer -= Time.unscaledDeltaTime;
            foreach (var go in leaving)
            {
                if (go == null) continue;
                go.transform.position += go.transform.forward * 6f * Time.unscaledDeltaTime
                                         + Vector3.down * (leaveTimer < 1f ? 1.2f * Time.unscaledDeltaTime : 0f);
            }
            if (leaveTimer <= 0f) Clear(leaving);
        }

        static void Clear(List<GameObject> list)
        {
            foreach (var d in list) if (d != null) Destroy(d);
            list.Clear();
        }

        // ------------------------------------------------------------ giặc

        readonly List<EnemyShip> near = new();

        /// <summary>
        /// Giặc quanh <paramref name="centre"/> — quét danh sách cả scene (ScanNearest), nên
        /// tiền quân còn ngoài biển (chưa vào EnemyRegistry) cũng là đích bắn.
        /// </summary>
        List<EnemyShip> NearEnemies(Vector3 centre, bool main, int max)
        {
            near.Clear();
            float reach = Mathf.Max(30f, engageRadius + 6f);
            if (main && nearest != null && nearest.IsAlive && Flat(nearest.transform.position - centre) < reach * reach)
                near.Add(nearest);
            for (int i = 0; i < allShips.Count && near.Count < max; i++)
            {
                var s = allShips[i];
                if (s == null || !s.IsAlive || s == nearest) continue;
                if (Flat(s.transform.position - centre) < reach * reach) near.Add(s);
            }
            return near;
        }

        Vector3 DecoyCentre() => GroupCentre(decoys);

        Vector3 GroupCentre(List<GameObject> group)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var d in group) if (d != null) { sum += d.transform.position; n++; }
            return n > 0 ? sum / n : PointAt(holdProgress);
        }

        Vector3 Between(EnemyShip lead)
        {
            Vector3 c = DecoyCentre();
            return lead != null ? Vector3.Lerp(c, lead.transform.position, 0.45f) : c;
        }

        // ------------------------------------------------------------ vệt tên

        struct Arrow
        {
            public LineRenderer line;
            public Vector3 from, to;
            public float t;
            public bool hit, live;
        }

        readonly List<Arrow> arrows = new();

        /// <summary>Một mũi tên bay vòng cung từ <paramref name="from"/> tới <paramref name="to"/>. Chỉ để nhìn.</summary>
        void Shoot(Vector3 from, Vector3 to, bool hit)
        {
            from += Vector3.up * 0.8f;
            to += Vector3.up * 0.5f;

            int slot = arrows.FindIndex(a => !a.live);
            if (slot < 0)
            {
                if (arrows.Count >= 48) return;   // hai trận giao tranh cùng lúc
                var go = new GameObject("Ten Phim");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 2;
                lr.widthMultiplier = 0.09f;
                lr.sharedMaterial = VfxMaterials.Overlay(new Color(0.95f, 0.85f, 0.6f, 0.95f));
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                arrows.Add(new Arrow { line = lr });
                slot = arrows.Count - 1;
            }

            var a = arrows[slot];
            a.from = from;
            a.to = to;
            a.t = 0f;
            a.hit = hit;
            a.live = true;
            a.line.enabled = true;
            arrows[slot] = a;
        }

        void UpdateArrows()
        {
            for (int i = 0; i < arrows.Count; i++)
            {
                var a = arrows[i];
                if (!a.live) continue;

                a.t += Time.unscaledDeltaTime / Mathf.Max(0.05f, arrowFlight);
                if (a.t >= 1f)
                {
                    a.live = false;
                    a.line.enabled = false;
                    ImpactVfx.Play(a.hit ? ImpactKind.ArrowHit : ImpactKind.WaterSplash, a.to);
                    arrows[i] = a;
                    continue;
                }

                a.line.SetPosition(0, Arc(a.from, a.to, Mathf.Max(0f, a.t - 0.12f)));
                a.line.SetPosition(1, Arc(a.from, a.to, a.t));
                arrows[i] = a;
            }
        }

        static Vector3 Arc(Vector3 a, Vector3 b, float t) =>
            Vector3.Lerp(a, b, t) + Vector3.up * (4f * t * (1f - t) * Mathf.Min(4f, Vector3.Distance(a, b) * 0.15f));
    }
}
