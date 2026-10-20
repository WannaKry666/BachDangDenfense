using System;
using System.Collections;
using BachDang.Core;
using UnityEngine;
using UnityEngine.Splines;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Thả từng wave theo kịch bản. Thay hẳn TestSpawner của tuần 1.
    /// </summary>
    public sealed class WaveRunner : MonoBehaviour
    {
        [SerializeField] WaveData[] waves;
        [Tooltip("Các lạch sông, đánh số từ 0 theo thứ tự trong mảng (cảnh hiện " +
                 "có 4). Lạch nào cũng chạy từ cửa sông, qua vụng hợp lưu, xuyên " +
                 "điểm thắt rồi tới phòng tuyến — nên thuyền không cần đổi luồng giữa đường.")]
        [SerializeField] SplineContainer[] riverRoutes;

        [Header("Vào từ biển")]
        [Tooltip("Đường biển cho từng lạch (cùng thứ tự với riverRoutes), chạy từ ngoài " +
                 "khơi — trong dải mù chân trời — tới ĐÚNG điểm đầu lạch. Để trống thì " +
                 "thuyền sinh ngay ở cửa sông như cũ.")]
        [SerializeField] SplineContainer[] seaRoutes;

        [Tooltip("Mỗi thuyền chạy hết đường biển trong bấy nhiêu giây. Cả đợt được thả " +
                 "SỚM đúng bằng chừng này, nên thuyền vẫn tới cửa sông đúng giây như lịch " +
                 "— đồng hồ nước rút không đổi. Dài hơn buildTime của đợt 1 (18 s) thì đợt 1 " +
                 "tới cửa sông trễ phần dư sau khi ra quân. Điểm sinh x = 285 → 18 s.")]
        [Min(0f)] [SerializeField] float seaApproachSeconds = 18f;

        SplineContainer SeaRouteFor(SplineContainer river)
        {
            if (seaRoutes == null || riverRoutes == null) return null;
            int i = System.Array.IndexOf(riverRoutes, river);
            return i >= 0 && i < seaRoutes.Length ? seaRoutes[i] : null;
        }

        [Header("Bắt đầu trận")]
        [Tooltip("Đợt 1 chờ người chơi: đồng hồ đứng yên cho tới khi họ bấm Ra quân " +
                 "hoặc dựng đủ số công trình bên dưới. Trước đây trận tự chạy sau 18 s — " +
                 "người chưa kịp đọc hướng dẫn đã mất nửa số cờ.")]
        [SerializeField] bool holdFirstWave = true;

        [Tooltip("Dựng đủ bấy nhiêu công trình thì tự ra quân (đúng lúc hướng dẫn " +
                 "xong Bước 2). 0 = chỉ ra quân khi bấm nút.")]
        [Min(0)] [SerializeField] int releaseAfterBuildings = 2;

        [Header("Gọi đợt sớm")]
        [Tooltip("Quân lương thưởng cho mỗi giây xây bị bỏ qua khi gọi đợt sớm.")]
        [Min(0f)] [SerializeField] float earlyCallSuppliesPerSecond = 2f;

        float ApproachLead => seaRoutes != null && seaRoutes.Length > 0 ? seaApproachSeconds : 0f;

        // Một đồng hồ chung cho cả lịch đợt (RunAll) lẫn lịch thả quân
        // (SpawnSchedule). Hai coroutine từng tự cộng deltaTime riêng — thì không
        // thể dừng (chờ người chơi) hay nhảy cóc (gọi đợt sớm) mà không lệch nhau.
        float clock;
        float totalSchedule;
        bool running;

        /// <summary>Đợt 1 đang chờ người chơi ra quân; đồng hồ đứng yên.</summary>
        public bool WaitingForPlayer { get; private set; }

        /// <summary>Người chơi vừa ra quân (đợt 1 hết chờ).</summary>
        public event Action Released;

        /// <summary>Gọi đợt sớm xong, kèm số quân lương thưởng.</summary>
        public event Action<int> CalledEarly;

        /// <summary>
        /// Gọi sớm được trong lúc còn thời gian xây. Gọi là bỏ qua phần xây còn
        /// lại: cả lịch (đợt kế, đồng hồ nước rút, các lần thả quân sau) tiến lên
        /// đúng chừng ấy. Thuyền đã ra biển thì vẫn chạy đúng tốc độ của nó — từ
        /// đợt 2, thời gian xây (8–10 s) ngắn hơn đường biển (16 s) nên thuyền
        /// của đợt kế luôn đang trên đường lúc người chơi bấm.
        /// </summary>
        public bool CanCallEarly =>
            WaitingForPlayer || (running && !AllWavesSpawned && SkippableSeconds >= 1f);

        float SkippableSeconds => Mathf.Max(0f, BuildTimeRemaining);

        /// <summary>Quân lương nhận được nếu gọi đợt sớm ngay lúc này.</summary>
        public int EarlyCallReward =>
            WaitingForPlayer ? 0 : Mathf.RoundToInt(SkippableSeconds * earlyCallSuppliesPerSecond);

        /// <summary>Ra quân đợt 1 nếu đang chờ, hoặc gọi đợt kế tới sớm.</summary>
        public void CallNextWave()
        {
            if (WaitingForPlayer) { Release(); return; }
            if (!CanCallEarly) return;

            int reward = EarlyCallReward;
            clock += SkippableSeconds;
            SecondsUntilLastWaveEnds = Mathf.Max(0f, totalSchedule - clock);

            if (reward > 0) EconomySystem.Instance?.Refund(reward);
            CalledEarly?.Invoke(reward);
        }

        void Release()
        {
            if (!WaitingForPlayer) return;
            WaitingForPlayer = false;
            Released?.Invoke();
        }

        static int OccupiedPads()
        {
            int count = 0;
            var pads = BuildPad.Active;
            for (int i = 0; i < pads.Count; i++)
                if (pads[i] != null && !pads[i].IsFree) count++;
            return count;
        }

        void Update()
        {
            if (!running || AllWavesSpawned) return;

            if (WaitingForPlayer)
            {
                if (releaseAfterBuildings > 0 && OccupiedPads() >= releaseAfterBuildings) Release();
                return;
            }

            clock += Time.deltaTime;
            SecondsUntilLastWaveEnds = Mathf.Max(0f, totalSchedule - clock);
        }

        /// <summary>Lạch chính giữa — dùng cho kỳ hạm.</summary>
        public SplineContainer RiverRoute => PickRiverRoute(1);

        /// <summary>index &lt; 0 thì chọn ngẫu nhiên.</summary>
        public SplineContainer PickRiverRoute(int index)
        {
            if (riverRoutes == null || riverRoutes.Length == 0) return null;
            if (index < 0) index = UnityEngine.Random.Range(0, riverRoutes.Length);
            return riverRoutes[Mathf.Clamp(index, 0, riverRoutes.Length - 1)];
        }

        public int RiverRouteCount => riverRoutes != null ? riverRoutes.Length : 0;

        public int WaveCount => waves != null ? waves.Length : 0;
        public int CurrentWaveIndex { get; private set; } = -1;
        public WaveData CurrentWave =>
            waves != null && CurrentWaveIndex >= 0 && CurrentWaveIndex < waves.Length
                ? waves[CurrentWaveIndex]
                : null;

        public bool AllWavesSpawned { get; private set; }
        public float BuildTimeRemaining { get; private set; }

        /// <summary>
        /// Giây còn lại cho tới khi đợt cuối kết thúc — tức là tới NƯỚC RÚT LỚN.
        ///
        /// Đây là con số quan trọng nhất trên màn hình. Nó cộng dồn từ lịch đã
        /// soạn sẵn (buildTime + phaseSeconds của từng đợt) chứ không ước lượng,
        /// nên nó luôn đúng. Đồng hồ nói dối một lần là người chơi hết tin.
        /// </summary>
        public float SecondsUntilLastWaveEnds { get; private set; }

        public event Action<int, WaveData> WaveStarted;
        public event Action<float> BuildTimeTicked;
        public event Action AllWavesFinished;

        /// <summary>Tổng thời lượng cả lịch, tính từ đầu trận.</summary>
        public float TotalScheduleSeconds
        {
            get
            {
                if (waves == null) return 0f;

                float total = 0f;
                for (int i = 0; i < waves.Length; i++)
                    if (waves[i] != null) total += waves[i].buildTime + waves[i].phaseSeconds;

                return total;
            }
        }

        public void Begin()
        {
            if (waves == null || waves.Length == 0)
            {
                Debug.LogError("[WaveRunner] Chưa gán wave nào.", this);
                return;
            }
            clock = 0f;
            totalSchedule = TotalScheduleSeconds;
            SecondsUntilLastWaveEnds = totalSchedule;
            WaitingForPlayer = holdFirstWave;
            running = true;

            StartCoroutine(RunAll());
            StartCoroutine(SpawnSchedule());
        }

        /// <summary>
        /// Dừng lịch ngay — Nước Rút Lớn đã tới sớm (phím thử T).
        /// Không bắn AllWavesFinished: MatchDirector là bên gọi hàm này và đã
        /// tự chuyển trận sang GreatEbb, bắn thêm lần nữa là gọi nước rút hai lần.
        /// </summary>
        public void EndEarly()
        {
            StopAllCoroutines();
            running = false;
            WaitingForPlayer = false;
            AllWavesSpawned = true;
            BuildTimeRemaining = 0f;
            SecondsUntilLastWaveEnds = 0f;
        }

        /// <summary>
        /// Chạy hết lịch theo ĐỒNG HỒ, không theo việc thả xong quân.
        ///
        /// Bản cũ chờ "thả hết tốp rồi mới sang đợt sau", nên độ dài mỗi đợt là
        /// hệ quả tình cờ của số lượng và giãn cách — không ai biết trước trận
        /// dài bao lâu. Vòng lặp mới lấy việc CẦM CỰ làm điều kiện thắng, nên
        /// thời gian phải là thứ soạn sẵn chứ không phải thứ nảy sinh.
        /// </summary>
        IEnumerator RunAll()
        {
            float mark = 0f;

            for (int i = 0; i < waves.Length; i++)
            {
                var wave = waves[i];
                if (wave == null) continue;

                mark += wave.buildTime;
                yield return CountDownBuildTime(mark);

                CurrentWaveIndex = i;
                WaveStarted?.Invoke(i, wave);

                // Quân lương của đợt trả ngay khi đợt bắt đầu. Ở vòng lặp cầm
                // cự, đây là nguồn thu chính — xem ghi chú trong WaveData.
                if (wave.supplyGrant > 0) EconomySystem.Instance?.Refund(wave.supplyGrant);

                // Thả quân do SpawnSchedule lo (sớm hơn mốc này đúng thời gian chạy biển).
                mark += wave.phaseSeconds;
                while (clock < mark) yield return null;
            }

            AllWavesSpawned = true;
            running = false;
            SecondsUntilLastWaveEnds = 0f;
            AllWavesFinished?.Invoke();
        }

        /// <summary>Đếm ngược thời gian xây tới mốc <paramref name="buildEnd"/> trên đồng hồ chung.</summary>
        IEnumerator CountDownBuildTime(float buildEnd)
        {
            BuildTimeRemaining = buildEnd - clock;
            while (clock < buildEnd)
            {
                BuildTimeRemaining = buildEnd - clock;
                BuildTimeTicked?.Invoke(BuildTimeRemaining);
                yield return null;
            }
            BuildTimeRemaining = 0f;
        }

        /// <summary>
        /// Lịch thả quân chạy song song với RunAll, trên cùng một trục thời gian,
        /// nhưng mỗi đợt thả SỚM hơn mốc bắt đầu đợt đúng ApproachLead giây: thuyền
        /// ra khỏi mù ngoài khơi trong lúc người chơi còn đang xây, và chạm cửa sông
        /// đúng lúc đợt bắt đầu — như lịch cũ khi thuyền sinh ngay ở cửa sông.
        /// </summary>
        IEnumerator SpawnSchedule()
        {
            float waveStart = 0f, lead = ApproachLead;

            // Đồng hồ đứng ở 0 lúc chờ lệnh, nên đường biển dài bằng buildTime đợt 1
            // (launch = 0) sẽ thả đợt 1 ngay khi trận mở. Hạm đội phải chờ ra quân.
            while (WaitingForPlayer) yield return null;

            for (int i = 0; i < waves.Length; i++)
            {
                var wave = waves[i];
                if (wave == null) continue;
                waveStart += wave.buildTime;
                float launch = Mathf.Max(0f, waveStart - lead);
                while (clock < launch) yield return null;
                StartCoroutine(SpawnWave(wave));
                waveStart += wave.phaseSeconds;
            }
        }

        IEnumerator SpawnWave(WaveData wave)
        {
            if (wave.groups == null) yield break;

            foreach (var group in wave.groups)
            {
                if (group == null || group.enemy == null) continue;
                StartCoroutine(SpawnGroup(group, null));
            }
        }

        IEnumerator SpawnGroup(WaveGroup group, Action onDone)
        {
            if (group.startDelay > 0f) yield return new WaitForSeconds(group.startDelay);

            var gap = new WaitForSeconds(group.spacing * DifficultySettings.SpawnSpacing);   // một lần cho cả nhóm, không cấp phát mỗi thuyền
            for (int i = 0; i < group.count; i++)
            {
                // Mỗi thuyền chọn lạch riêng, nên hạm đội tản ra khi vào cửa sông.
                var route = PickRiverRoute(group.routeIndex);
                Spawn(group.enemy, route, SeaRouteFor(route), ApproachLead);
                if (i < group.count - 1) yield return gap;
            }

            onDone?.Invoke();
        }

        /// <summary>Sinh ngay trên luồng sông (hộ tống kỳ hạm, thử nghiệm) — không qua đoạn biển.</summary>
        public EnemyShip Spawn(EnemyData data, SplineContainer route) => Spawn(data, route, null, 0f);

        public EnemyShip Spawn(EnemyData data, SplineContainer route, SplineContainer seaRoute, float approachSeconds)
        {
            if (data == null || data.prefab == null || route == null) return null;

            // Nước Rút Lớn: hạm đội đang tháo chạy, không thả thêm thuyền vào sông.
            if (TideSystem.Instance != null && TideSystem.Instance.IsGreatEbb) return null;

            var go = Instantiate(data.prefab);
            go.name = data.displayName;

            if (go.GetComponent<Health>() == null) go.AddComponent<Health>();

            var ship = go.GetComponent<EnemyShip>();
            if (ship == null) ship = go.AddComponent<EnemyShip>();

            ship.Spawn(data, route, seaRoute, approachSeconds);
            return ship;
        }
    }
}
