using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;
using UnityEngine.Splines;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Tổng phản công lúc triều rút (docs/PLAN-Gameplay-BamSu-TD.md, mục 5–6).
    ///
    /// Sử chép: nước triều rút, Ngô Quyền tiến quân ra đánh, ai nấy liều chết;
    /// quân ta bắt được Hoằng Tháo và giết đi. Trong game đó là:
    ///
    ///  · TỰ ĐỘNG xuất kích một lần (MatchDirector.Launch): khi nước kiệt (kỳ hạm tới
    ///    điểm nước kiệt) hoặc khi kỳ hạm mắc cọc. Thủy quân thượng nguồn (counterBoats chiếc)
    ///    xuất phát từ cuối các lạch, đi xuôi, áp mạn thuyền giặc đang tiến —
    ///    ưu tiên kỳ hạm. Phục binh hai bờ bắn tên xuống thuyền sát bờ.
    ///  · Kỳ hạm vừa MẮC CỌC thì mọi thuyền phản công bỏ mục tiêu, lao vào áp mạn
    ///    nó. Thuyền doanh trại trong tầm cũng kéo tới.
    ///  · LUÔN có đường bắt: nếu không còn thuyền phản công nào (chưa ban lệnh,
    ///    hoặc đã bị diệt), một đội cận vệ tự xuất phát từ bến dưới đài chỉ huy.
    ///    Người chơi chỉ khác nhau ở tốc độ bắt được, không bao giờ bị kẹt.
    /// </summary>
    public sealed class Counterattack : MonoBehaviour
    {
        static Counterattack instance;

        public static Counterattack Instance
        {
            get
            {
                if (instance == null) instance = Object.FindFirstObjectByType<Counterattack>();
                if (instance == null) instance = new GameObject("Tong Phan Cong").AddComponent<Counterattack>();
                return instance;
            }
        }

        [Tooltip("Thuyền ta dùng cho đội phản công và đội cận vệ. Để trống thì lấy của doanh trại đầu tiên tìm thấy.")]
        [SerializeField] AlliedUnit boatPrefab;

        [Header("Thủy quân thượng nguồn")]
        [Min(1)] public int counterBoats = 14;
        [Tooltip("Máu thuyền phản công nhân bấy nhiêu lần — quân chủ lực, khoẻ hơn lính doanh trại.")]
        [Min(0.5f)] public float counterHealthScale = 1.5f;

        [Tooltip("Thuyền phản công ùa ra từng chiếc, cách nhau bấy nhiêu giây — thành dòng, không bật ra cùng lúc.")]
        [Min(0f)] public float launchStagger = 0.4f;

        [Tooltip("Suốt Hồi III, thuyền phản công đậu sẵn (chỉ để nhìn) sau tuyến cờ — người chơi biết " +
                 "quân ta đang chờ hiệu lệnh.")]
        public bool stageBeforeLaunch = false;

        readonly List<GameObject> staged = new();
        bool stagedDone;

        [Header("Đội cận vệ (dự phòng bắt Hoằng Tháo)")]
        [Min(1)] public int guardBoats = 3;
        [Tooltip("Thuyền doanh trại trong bấy nhiêu ô quanh kỳ hạm mắc cọc tự kéo tới áp mạn.")]
        [Min(0f)] public float barracksPullCells = 8f;

        [Header("Tên hai bờ")]
        [Min(0.2f)] public float bankVolleyInterval = 2f;
        [Min(0f)] public float bankVolleyDamage = 25f;
        [Tooltip("Thuyền giặc cách bờ trong bấy nhiêu ô thì trúng tên phục binh hai bờ.")]
        [Min(0.5f)] public float bankReachCells = 3f;

        [Min(0.1f)] public float retargetInterval = 0.5f;

        readonly List<AlliedUnit> squad = new();
        float volleyTimer, retargetTimer;
        bool guardsSent;

        /// <summary>Đã ban lệnh Tổng phản công trong trận này.</summary>
        public bool Launched { get; private set; }

        /// <summary>Hỏi không tạo: Instance tự dựng object khi chưa có, còn đây chỉ đọc.</summary>
        public static bool HasLaunched => instance != null && instance.Launched;

        /// <summary>Số thuyền phản công còn sống.</summary>
        public int AliveCount
        {
            get
            {
                squad.RemoveAll(u => u == null || !u.IsAlive);
                return squad.Count;
            }
        }

        /// <summary>Chiếc phản công đi đầu (ra trước nhất, còn sống) — phim Tổng phản công bám theo.</summary>
        public AlliedUnit Lead
        {
            get
            {
                for (int i = 0; i < squad.Count; i++)
                    if (squad[i] != null && squad[i].IsAlive) return squad[i];
                return null;
            }
        }

        /// <summary>Chỗ thủy quân phản công xuất phát (mép trái bản đồ); không có luồng thì <paramref name="fallback"/>.</summary>
        public Vector3 LaunchPoint(Vector3 fallback)
        {
            var runner = Object.FindFirstObjectByType<WaveRunner>();
            var route = runner != null ? runner.RiverRoute : null;
            return route != null ? (Vector3)route.EvaluatePosition(launchProgress) : fallback;
        }

        void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
        }

        void OnEnable() => Flagship.Wrecked += OnFlagshipWrecked;

        void OnDisable() => Flagship.Wrecked -= OnFlagshipWrecked;

        void OnDestroy()
        {
            if (instance == this) instance = null;
            ClearStaged();
        }

        /// <summary>Ban lệnh Tổng phản công — một lần, khi kỳ hạm mắc cọc (MatchDirector).</summary>
        public bool Launch()
        {
            if (Launched) return false;

            Launched = true;
            StartCoroutine(LaunchWaves());

            volleyTimer = 0.5f;
            GameAudio.Play(Sfx.WaveStart);
            Debug.Log("[Counterattack] TỔNG PHẢN CÔNG — thủy quân thượng nguồn xuất kích.");
            return true;
        }

        /// <summary>Từng chiếc rời chỗ đậu sau tuyến cờ, chia đều các lạch.</summary>
        System.Collections.IEnumerator LaunchWaves()
        {
            var runner = Object.FindFirstObjectByType<WaveRunner>();
            var route = runner != null ? runner.RiverRoute : null;
            var gap = launchStagger > 0f ? new WaitForSeconds(launchStagger) : null;
            for (int i = 0; i < counterBoats; i++)
            {
                if (i < staged.Count && staged[i] != null) Destroy(staged[i]);
                var unit = SpawnBoat(route, i, "Thuy quan phan cong " + (i + 1), counterHealthScale);
                if (unit != null) squad.Add(unit);
                Retarget();
                if (gap != null && i < counterBoats - 1) yield return gap;
            }
            ClearStaged();
        }

        /// <summary>
        /// Dàn thuyền phản công đậu sau tuyến cờ — bản sao chỉ để nhìn (tắt hết
        /// script và va chạm), cùng chỗ với nơi thuyền thật sẽ xuất phát.
        /// </summary>
        void StageBoats()
        {
            stagedDone = true;
            var prefab = ResolvePrefab();
            var runner = Object.FindFirstObjectByType<WaveRunner>();
            if (prefab == null || runner == null) return;
            var route = runner.RiverRoute;
            if (route == null) return;
            for (int i = 0; i < counterBoats; i++)
            {
                BerthPose(route, i, out var at, out var rot);
                var go = Instantiate(prefab.gameObject, at, rot);
                go.name = "Thuy quan cho lenh " + (i + 1);
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>()) mb.enabled = false;
                foreach (var col in go.GetComponentsInChildren<Collider>()) col.enabled = false;
                staged.Add(go);
            }
        }

        /// <summary>Thuyền đậu chờ đã tắt script nên không tự nổi — bám mặt nước, kẻo nước rút thì chúng lơ lửng.</summary>
        void FloatStaged()
        {
            if (staged.Count == 0) return;
            var tide = TideSystem.Instance;
            if (tide == null) return;
            for (int i = 0; i < staged.Count; i++)
            {
                var go = staged[i];
                if (go == null) continue;
                var p = go.transform.position;
                p.y = tide.WaterY;
                go.transform.position = p;
            }
        }

        void ClearStaged()
        {
            foreach (var go in staged) if (go != null) Destroy(go);
            staged.Clear();
        }

        [Tooltip("Đội hình đậu sau tuyến cờ: số thuyền mỗi hàng ngang, khoảng cách ngang (m) và dọc (phần luồng).")]
        [Min(1)] public int berthColumns = 4;
        [Min(0.5f)] public float berthSpacing = 3.2f;
        [Tooltip("Hàng đầu đậu ở bấy nhiêu phần luồng — lùi khỏi thuyền soái Ngô Quyền ở cuối lạch.")]
        [Range(0.5f, 1f)] public float berthStart = 0.95f;
        [Min(0.001f)] public float berthRowStep = 0.022f;

        [Tooltip("Thuyền phản công xuất hiện ở bấy nhiêu phần luồng — tận mép trái bản đồ, ngoài " +
                 "khung hình thường (cuối lạch là mép lưới, bên kia không có nước). Mỗi lượt " +
                 "launchStagger một hàng ngang, rồi chèo vào: 'quân ta ùa ra từ thượng nguồn'.")]
        [Range(0.9f, 1f)] public float launchProgress = 0.995f;

        /// <summary>
        /// Chỗ đậu thứ <paramref name="slot"/>: đội hình hàng ngang ở cuối lạch, mũi hướng ra
        /// cửa sông. Bốn lạch cùng dồn về một điểm ở phòng tuyến, nên xếp theo đội hình
        /// chứ không theo lạch — xếp theo lạch thì 14 chiếc chồng lên nhau.
        /// </summary>
        void BerthPose(SplineContainer route, int slot, out Vector3 at, out Quaternion rot) =>
            BerthPose(route, slot, berthStart, out at, out rot);

        void BerthPose(SplineContainer route, int slot, float start, out Vector3 at, out Quaternion rot)
        {
            int cols = Mathf.Max(1, berthColumns);
            int row = slot / cols, col = slot % cols;
            // Cuối lạch = phòng tuyến thượng nguồn. Lùi vào trong lạch một chút để khỏi sinh trên bờ.
            float t = start - berthRowStep * row;
            at = route.EvaluatePosition(t);
            Vector3 dir = -((Vector3)route.EvaluateTangent(t)).normalized;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, dir.normalized);
            float stagger = row % 2 == 0 ? 0f : 0.5f;
            at += side * ((col - (cols - 1) * 0.5f + stagger) * berthSpacing);
            var tide = TideSystem.Instance;
            if (tide != null) at.y = tide.WaterY;
            rot = Quaternion.LookRotation(dir, Vector3.up);
        }

        AlliedUnit SpawnBoat(SplineContainer route, int index, string name, float healthScale)
        {
            var prefab = ResolvePrefab();
            if (prefab == null) return null;

            Vector3 at = transform.position;
            Quaternion rot = Quaternion.identity;
            // Không dựng đội chờ thì xuất phát từ mép trái, mỗi lần một hàng (không chồng nhau
            // vì các hàng cách nhau launchStagger giây và đã chèo đi).
            if (route != null)
            {
                if (stageBeforeLaunch) BerthPose(route, index, out at, out rot);
                else BerthPose(route, index % Mathf.Max(1, berthColumns), launchProgress, out at, out rot);
            }

            var unit = Instantiate(prefab, at, rot);
            unit.name = name;
            unit.Deploy(null, at, at);
            if (unit.Health != null && healthScale != 1f)
            {
                unit.Health.SetMaxHealth(unit.Health.MaxHealth * healthScale);
                unit.Health.ResetHealth();
            }
            return unit;
        }

        /// <summary>Prefab thuyền ta — đoạn phim khiêu chiến cũng mượn để dựng thuyền nhẹ.</summary>
        public AlliedUnit BoatPrefab => ResolvePrefab();

        AlliedUnit ResolvePrefab()
        {
            if (boatPrefab != null) return boatPrefab;
            var barracks = Object.FindFirstObjectByType<Barracks>();
            if (barracks != null) boatPrefab = barracks.UnitPrefab;
            return boatPrefab;
        }

        void OnFlagshipWrecked(Flagship flagship)
        {
            if (flagship == null) return;

            // Thuyền doanh trại gần đó kéo tới.
            float pull = barracksPullCells * (GridManager.Instance != null ? GridManager.Instance.CellSize : 1f);
            var allies = AllyRegistry.Active;
            for (int i = 0; i < allies.Count; i++)
            {
                var a = allies[i];
                if (a == null || !a.IsAlive) continue;
                Vector3 d = a.transform.position - flagship.transform.position;
                d.y = 0f;
                if (d.sqrMagnitude <= pull * pull) a.Hunt(flagship.Ship);
            }

            // Đã tổng phản công mà không còn thuyền nào: cận vệ xuất phát ngay.
            // Chưa ban lệnh: chờ guardDelay giây — để Tổng phản công vẫn là cách
            // bắt NHANH hơn, nhưng không bao giờ là cách DUY NHẤT.
            if (Launched && AliveCount == 0) SendGuards(flagship);
            else if (!Launched) { pendingGuards = flagship; guardTimer = guardDelay; }
            Retarget();
        }

        [Tooltip("Kỳ hạm mắc cọc mà người chơi chưa ban Tổng phản công: đội cận vệ chờ bấy nhiêu giây rồi mới tự xuất phát.")]
        [Min(0f)] public float guardDelay = 12f;

        Flagship pendingGuards;
        float guardTimer;

        void TickPendingGuards()
        {
            // Đội phản công bị diệt sạch SAU khi kỳ hạm đã mắc cọc: cận vệ vẫn phải đi.
            if (pendingGuards == null && !guardsSent && Launched && squad.Count > 0 && AliveCount == 0)
            {
                var flagships = Flagship.Active;
                for (int i = 0; i < flagships.Count; i++)
                    if (flagships[i] != null && flagships[i].IsWrecked && !flagships[i].IsCaptured)
                    { SendGuards(flagships[i]); break; }
            }

            if (pendingGuards == null) return;
            if (pendingGuards.IsCaptured || (Launched && AliveCount > 0)) { pendingGuards = null; return; }
            guardTimer -= Time.deltaTime;
            if (guardTimer > 0f) return;
            var f = pendingGuards;
            pendingGuards = null;
            SendGuards(f);
        }

        void SendGuards(Flagship flagship)
        {
            if (guardsSent) return;
            guardsSent = true;

            var runner = Object.FindFirstObjectByType<WaveRunner>();
            var route = runner != null ? runner.RiverRoute : null;
            for (int i = 0; i < guardBoats; i++)
            {
                var unit = SpawnBoat(route, i, "Can ve Ngo Quyen " + (i + 1), 1.5f);
                if (unit == null) continue;
                squad.Add(unit);
                unit.Hunt(flagship.Ship);
            }
            Debug.Log("[Counterattack] Đội cận vệ xuất phát bắt Hoằng Tháo.");
        }

        void Update()
        {
            if (stageBeforeLaunch && !stagedDone && !Launched)
            {
                var director = MatchDirector.Instance;
                if (director != null && director.State == MatchState.BossPhase) StageBoats();
            }
            FloatStaged();

            TickPendingGuards();
            if (squad.Count == 0 && !Launched) return;

            retargetTimer -= Time.deltaTime;
            if (retargetTimer <= 0f)
            {
                retargetTimer = retargetInterval;
                Retarget();
            }

            if (!Launched) return;
            volleyTimer -= Time.deltaTime;
            if (volleyTimer > 0f) return;
            volleyTimer = bankVolleyInterval;
            BankVolley();
        }

        /// <summary>
        /// Kỳ hạm mắc cọc trước tiên; rồi kỳ hạm đang tiến; rồi thuyền gần phòng
        /// tuyến nhất — hạm đội không còn tháo chạy, nên việc của thủy quân là chặn mũi.
        /// </summary>
        void Retarget()
        {
            squad.RemoveAll(u => u == null || !u.IsAlive);
            if (squad.Count == 0) return;

            Flagship wrecked = null, advancing = null;
            var flagships = Flagship.Active;
            for (int i = 0; i < flagships.Count; i++)
            {
                var f = flagships[i];
                if (f == null || f.IsCaptured || f.IsSinking || f.Ship == null || !f.Ship.IsAlive) continue;
                if (f.IsWrecked) wrecked = f;
                else if (f.IsExposed) advancing = f;
            }

            // Kỳ hạm mắc cọc (Flagship.IsTrapped — luật chìm hiện tại) hay đã đắm (luật bắt cũ):
            // CẢ ĐỘI bỏ mục tiêu lao vào áp mạn nó, như mô tả ở đầu lớp. Bản trước chỉ thuyền
            // chẵn còn rảnh mới tới — đội phản công xuất kích từ lúc nước kiệt, nên khi kỳ hạm
            // mắc cọc hầu hết đang bận chỗ khác.
            var focus = wrecked != null ? wrecked : advancing;
            for (int i = 0; i < squad.Count; i++)
            {
                var u = squad[i];
                if (focus != null) { u.Hunt(focus.Ship); continue; }
                if (u.IsHunting || u.State == AlliedUnit.Mode.Engaged) continue;

                var prey = MostAdvanced();
                if (prey != null) u.Hunt(prey);
            }
        }

        static EnemyShip MostAdvanced()
        {
            EnemyShip best = null;
            float bestProgress = -1f;
            var ships = EnemyRegistry.Active;
            for (int i = 0; i < ships.Count; i++)
            {
                var s = ships[i];
                if (s == null || !s.IsAlive || s.Untargetable || s.Flagship != null) continue;
                if (s.PathProgress > bestProgress) { bestProgress = s.PathProgress; best = s; }
            }
            return best;
        }

        void BankVolley()
        {
            var grid = GridManager.Instance;
            if (grid == null) return;
            int reach = Mathf.CeilToInt(bankReachCells);

            // Duyệt ngược: thuyền chết giữa loạt tự rời danh sách, duyệt xuôi sẽ bỏ sót chiếc kế.
            var ships = EnemyRegistry.Active;
            for (int i = ships.Count - 1; i >= 0; i--)
            {
                if (i >= ships.Count) continue;
                var s = ships[i];
                if (s == null || !s.IsAlive || s.Untargetable) continue;
                if (!NearBank(grid, s.transform.position, reach)) continue;

                s.Health.TakeDamage(new DamagePacket(bankVolleyDamage, DamageType.Arrow, this));
                ImpactVfx.Play(ImpactKind.ArrowHit, s.transform.position + Vector3.up * 0.6f);
            }
            GameAudio.Play(Sfx.BowShot, 0.8f);
        }

        static bool NearBank(GridManager grid, Vector3 world, int reach)
        {
            var c = grid.WorldToCell(world);
            for (int y = -reach; y <= reach; y++)
            for (int x = -reach; x <= reach; x++)
            {
                var t = grid.GetTile(new Vector2Int(c.x + x, c.y + y));
                if (t == TileType.Bank || t == TileType.Reed || t == TileType.HighGround) return true;
            }
            return false;
        }
    }
}
