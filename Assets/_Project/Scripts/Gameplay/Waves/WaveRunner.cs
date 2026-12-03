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

        /// <summary>Đường biển dẫn vào lạch <paramref name="river"/>, hoặc null. Đoạn phim khiêu chiến dùng.</summary>
        public SplineContainer SeaRouteOf(SplineContainer river) => SeaRouteFor(river);

        /// <summary>Lịch đợt — đoạn phim lấy hình thuyền lớn từ đây.</summary>
        public System.Collections.Generic.IReadOnlyList<WaveData> Waves => waves;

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

        [Header("Vòng lặp đợt cuối")]
        [Tooltip("Vòng lặp đợt 8 (thả tới khi kỳ hạm chìm) chờ khi trên sông đã có bấy nhiêu thuyền.")]
        [Min(10)] [SerializeField] int maxLoopShips = 80;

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
        int padsAtBegin;

        /// <summary>Đợt 1 đang chờ người chơi ra quân; đồng hồ đứng yên.</summary>
        public bool WaitingForPlayer { get; private set; }

        /// <summary>Người chơi vừa ra quân (đợt 1 hết chờ).</summary>
        public event Action Released;

        /// <summary>Đợt 1 đã ra quân (hoặc không phải chờ: holdFirstWave tắt) — ai nối muộn vào Released đọc cờ này.</summary>
        public bool HasReleased { get; private set; }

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
            HasReleased = true;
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
                // Đếm công trình dựng THÊM từ lúc vào lịch — dựng trong pha cắm cọc không tính,
                // không thì triều vừa lên là hạm đội ập tới ngay.
                if (releaseAfterBuildings > 0 && OccupiedPads() - padsAtBegin >= releaseAfterBuildings) Release();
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

        /// <summary>
        /// Như <see cref="PickRiverRoute(int)"/>, nhưng index &lt; 0 thì chọn ngẫu nhiên trong
        /// các lạch của <paramref name="mouth"/>. Cửa xác định bằng z điểm đầu lạch so với
        /// trung vị (camera nhìn về +Z nên z nhỏ là mép dưới) — không phụ thuộc thứ tự mảng.
        /// </summary>
        public SplineContainer PickRiverRoute(int index, RiverMouth mouth)
        {
            if (index >= 0 || mouth == RiverMouth.Any || riverRoutes == null || riverRoutes.Length < 2)
                return PickRiverRoute(index);

            var zs = new float[riverRoutes.Length];
            for (int i = 0; i < riverRoutes.Length; i++)
                zs[i] = riverRoutes[i] != null ? ((Vector3)riverRoutes[i].EvaluatePosition(0f)).z : 0f;
            var sorted = (float[])zs.Clone();
            System.Array.Sort(sorted);
            float median = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) * 0.5f;

            var pool = new System.Collections.Generic.List<int>();
            for (int i = 0; i < zs.Length; i++)
                if (riverRoutes[i] != null && (mouth == RiverMouth.Lower ? zs[i] < median : zs[i] >= median)) pool.Add(i);
            return pool.Count > 0 ? riverRoutes[pool[UnityEngine.Random.Range(0, pool.Count)]] : PickRiverRoute(-1);
        }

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

        // ------------------------------------------------------------ con nước 3 hồi

        /// <summary>Đồng hồ lịch đợt, giây kể từ lúc ra quân.</summary>
        public float Clock => clock;

        /// <summary>
        /// Hồi của con nước tại thời điểm hiện tại (1–3), và tiến độ trong hồi (0..1).
        /// Một hồi trải từ đầu thời gian xây của đợt đầu tiên thuộc hồi tới hết
        /// đợt cuối cùng thuộc hồi — nên nước dâng cả trong lúc xây.
        /// </summary>
        public int ActAt(float time, out float progress)
        {
            progress = 0f;
            if (waves == null || waves.Length == 0) return 1;

            int act = 1;
            float t = 0f;
            for (int i = 0; i < waves.Length; i++)
            {
                var w = waves[i];
                if (w == null) continue;
                float end = t + w.buildTime + w.phaseSeconds;
                act = w.act;
                if (time < end || i == waves.Length - 1) break;
                t = end;
            }

            // Biên của hồi `act` trên trục thời gian.
            float start = -1f, finish = 0f, cursor = 0f;
            for (int i = 0; i < waves.Length; i++)
            {
                var w = waves[i];
                if (w == null) continue;
                float end = cursor + w.buildTime + w.phaseSeconds;
                if (w.act == act)
                {
                    if (start < 0f) start = cursor;
                    finish = end;
                }
                cursor = end;
            }
            if (start < 0f) start = 0f;
            progress = finish > start ? Mathf.Clamp01((time - start) / (finish - start)) : 0f;
            return act;
        }

        /// <summary>Hồi hiện tại (1–3).</summary>
        public int CurrentAct => ActAt(clock, out _);

        /// <summary>
        /// Mực nước theo kịch bản cho thời điểm hiện tại — TideSystem đọc qua
        /// TideSystem.SetScript. Mỗi đợt tự khai mực nước lúc hết đợt (WaveData.tideAtEnd);
        /// nước đi mượt từ mực đợt trước tới mực đợt này trên suốt đợt (gồm cả lúc xây).
        /// Triều rút dần từ đợt 6 (2026-10-23) — cọc trồi và mạnh dần qua 3 đợt cuối.
        ///
        /// Đợt có tideFollowsFlagship (đợt 8): nước không chạy theo đồng hồ mà theo TIẾN
        /// ĐỘ KỲ HẠM — kiệt đúng lúc nó tới vùng hợp lưu, dù bị làm chậm bao nhiêu.
        /// </summary>
        public float ScriptedTideLevel(TideProfile profile)
        {
            if (profile == null) return 1f;
            if (waves == null || waves.Length == 0) return profile.highLevel;

            int index = WaveIndexAt(clock, out float start, out float end);
            var wave = waves[index];
            float from = index == 0 ? profile.floodStartLevel : PreviousTide(index, profile);
            if (wave == null) return from;

            if (wave.tideFollowsFlagship)
            {
                float to = wave.tideToPlantingLevel ? profile.plantingLevel : wave.tideAtEnd;
                lastFlagshipTide = FlagshipTide(from, to, lastFlagshipTide);
                return lastFlagshipTide;
            }

            float t = end > start ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, clock)) : 1f;
            return Mathf.Lerp(from, wave.tideAtEnd, t);
        }

        float lastFlagshipTide = -1f;

        float PreviousTide(int index, TideProfile profile)
        {
            for (int i = index - 1; i >= 0; i--)
                if (waves[i] != null) return waves[i].tideAtEnd;
            return profile.floodStartLevel;
        }

        /// <summary>Đợt chứa thời điểm <paramref name="time"/> và mốc đầu/cuối của nó trên đồng hồ chung.</summary>
        int WaveIndexAt(float time, out float start, out float end)
        {
            start = end = 0f;
            int last = 0;
            float cursor = 0f;
            for (int i = 0; i < waves.Length; i++)
            {
                if (waves[i] == null) continue;
                float e = cursor + waves[i].buildTime + waves[i].phaseSeconds;
                last = i;
                start = cursor;
                end = e;
                if (time < e) return i;
                cursor = e;
            }
            return last;
        }

        /// <summary>
        /// Nước theo kỳ hạm: giữ <paramref name="from"/> tới khi kỳ hạm vào sông, rồi kiệt dần
        /// về <paramref name="to"/> khi nó đi tới vùng hợp lưu. Kỳ hạm gục/mất thì giữ mực cũ.
        /// </summary>
        float FlagshipTide(float from, float to, float previous)
        {
            var flagships = Flagship.Active;
            for (int i = 0; i < flagships.Count; i++)
            {
                var f = flagships[i];
                if (f == null || f.Ship == null || !f.Ship.IsAlive || f.IsSinking) continue;
                if (f.Ship.IsApproaching) return from;
                float k = Mathf.InverseLerp(0f, Mathf.Max(0.05f, LowWaterProgress), f.Ship.PathProgress);
                // Mắc cọc sớm (cọc cắm ở cửa sông) thì nó lết rất chậm, có thể không bao giờ tới
                // hợp lưu — nước vẫn kiệt hẳn trong lowWaterAfterTrap giây kể từ lúc mắc cọc.
                if (f.IsTrapped)
                {
                    if (trappedAt < 0f) trappedAt = Time.time;
                    k = Mathf.Max(k, (Time.time - trappedAt) / Mathf.Max(0.1f, lowWaterAfterTrap));
                }
                if (k >= 1f && !LowWaterReached)
                {
                    LowWaterReached = true;
                    EndAllSurges();
                    Debug.Log($"[WaveRunner] Kỳ hạm tới điểm nước kiệt (tiến độ {f.Ship.PathProgress:0.00}) — nước về mực cắm cọc.");
                }
                float level = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, k));
                // Không bao giờ dâng lại giữa chừng (kỳ hạm không đi lùi, nhưng phòng hờ).
                return previous >= 0f ? Mathf.Min(previous, level) : level;
            }
            return previous >= 0f ? previous : from;
        }

        /// <summary>
        /// Mực nước (chuẩn hoá) đợt kỳ hạm sẽ có khi kỳ hạm tới <paramref name="progress"/> trên
        /// luồng của nó — cùng công thức FlagshipTide, bỏ phần "mắc cọc thì kiệt sau lowWaterAfterTrap"
        /// (đang hỏi chính chuyện nó có mắc hay không). Đợt kỳ hạm không theo tiến độ thì lấy
        /// mực thấp nhất của đợt — dự đoán lạc quan, không báo động nhầm.
        /// </summary>
        public float PredictedFlagshipTide(float progress, TideProfile profile)
        {
            if (profile == null || waves == null) return 1f;
            for (int i = waves.Length - 1; i >= 0; i--)
            {
                var wave = waves[i];
                if (wave == null || !wave.isBossWave) continue;
                float to = wave.tideToPlantingLevel ? profile.plantingLevel : wave.tideAtEnd;
                if (!wave.tideFollowsFlagship) return to;
                float from = i == 0 ? profile.floodStartLevel : PreviousTide(i, profile);
                float k = Mathf.InverseLerp(0f, Mathf.Max(0.05f, LowWaterProgress), progress);
                return Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, k));
            }
            return 1f;
        }

        [Header("Vùng hợp lưu")]
        [Tooltip("Tiến độ trên luồng kỳ hạm (lạch giữa) tại VÙNG HỢP LƯU — chỗ hai nhánh từ hai cửa " +
                 "sông gặp nhau. Đợt 8 nước kiệt đúng lúc kỳ hạm tới đây. Âm = tự đo lúc Begin.")]
        [SerializeField] float confluenceProgress = -1f;

        [Tooltip("Hai lạch cách nhau dưới bấy nhiêu mét thì coi như đã nhập dòng (đo tự động).")]
        [Min(0.5f)][SerializeField] float confluenceDistance = 6f;

        [Tooltip("Kỳ hạm mắc cọc trước khi tới hợp lưu: nước vẫn kiệt hẳn sau bấy nhiêu giây kể từ lúc mắc.")]
        [Min(1f)][SerializeField] float lowWaterAfterTrap = 20f;

        float trappedAt = -1f;

        [Tooltip("Điểm NƯỚC KIỆT đợt 8 (2026-10-23): kỳ hạm tới ngang điểm này thì nước về mực " +
                 "cắm cọc và phục binh xuất kích. Để trống thì dùng vùng hợp lưu.")]
        [SerializeField] Transform lowWaterMarker;

        float lowWaterProgress = -1f;

        /// <summary>Kỳ hạm đã tới điểm nước kiệt (hoặc mắc cọc đủ lâu) — MatchDirector tung phục binh.</summary>
        public bool LowWaterReached { get; private set; }

        /// <summary>Tiến độ điểm nước kiệt trên luồng kỳ hạm (0..1).</summary>
        public float LowWaterProgress
        {
            get
            {
                if (lowWaterMarker == null) return ConfluenceProgress;
                if (lowWaterProgress < 0f)
                {
                    var route = RiverRoute;
                    lowWaterProgress = route != null ? NearestProgress(route, lowWaterMarker.position) : ConfluenceProgress;
                }
                return lowWaterProgress;
            }
        }

        /// <summary>Ô Nước Kiệt trên mặt sông — kỳ hạm không máu mắc cọc ở đây.</summary>
        public Vector3 LowWaterCellPosition
        {
            get
            {
                var route = RiverRoute;
                if (route != null) return route.EvaluatePosition(LowWaterProgress);
                return lowWaterMarker != null ? lowWaterMarker.position : Vector3.zero;
            }
        }

        /// <summary>
        /// Kỳ hạm của lịch đợt dùng luật không máu (Flagship.NoHealth) — hỏi từ prefab, nên
        /// trả lời được từ pha cắm cọc, trước khi kỳ hạm vào trận.
        /// </summary>
        public bool FlagshipHasNoHealth
        {
            get
            {
                if (waves == null) return false;
                foreach (var w in waves)
                {
                    if (w == null || w.groups == null) continue;
                    foreach (var g in w.groups)
                    {
                        if (g == null || g.enemy == null || g.enemy.prefab == null) continue;
                        var f = g.enemy.prefab.GetComponent<Flagship>();
                        if (f != null) return f.NoHealth;
                    }
                }
                return false;
            }
        }

        static float NearestProgress(SplineContainer route, Vector3 point, int samples = 400)
        {
            float best = float.PositiveInfinity, bestT = 0f;
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                Vector3 p = route.EvaluatePosition(t);
                float dx = p.x - point.x, dz = p.z - point.z;
                float d = dx * dx + dz * dz;
                if (d < best) { best = d; bestT = t; }
            }
            return bestT;
        }

        /// <summary>Tiến độ vùng hợp lưu trên luồng kỳ hạm (0..1).</summary>
        public float ConfluenceProgress
        {
            get
            {
                if (confluenceProgress < 0f) confluenceProgress = MeasureConfluence();
                return confluenceProgress;
            }
        }

        /// <summary>
        /// Tiến độ đầu tiên trên luồng kỳ hạm mà một lạch của CỬA KIA đã sát nó (dưới
        /// confluenceDistance) — hai nhánh sông nhập làm một.
        /// </summary>
        float MeasureConfluence()
        {
            var main = RiverRoute;
            if (main == null || riverRoutes == null) return 0.5f;
            float mainZ = ((Vector3)main.EvaluatePosition(0f)).z;
            const int n = 200;
            var others = new System.Collections.Generic.List<Vector3>();
            foreach (var r in riverRoutes)
            {
                if (r == null || r == main) continue;
                // Chỉ lạch của cửa kia: điểm đầu cách cửa này xa.
                if (Mathf.Abs(((Vector3)r.EvaluatePosition(0f)).z - mainZ) < confluenceDistance * 2f) continue;
                for (int i = 0; i <= n; i++) others.Add(r.EvaluatePosition(i / (float)n));
            }
            if (others.Count == 0) return 0.5f;

            float limit = confluenceDistance * confluenceDistance;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                Vector3 p = main.EvaluatePosition(t);
                foreach (var q in others)
                {
                    float dx = q.x - p.x, dz = q.z - p.z;
                    if (dx * dx + dz * dz < limit) return t;
                }
            }
            return 0.5f;
        }

        /// <summary>Giây còn lại tới đầu đợt boss (đợt 8) — đồng hồ "NƯỚC KIỆT SAU".</summary>
        public float SecondsUntilBossWave
        {
            get
            {
                if (waves == null) return 0f;
                float t = 0f;
                for (int i = 0; i < waves.Length; i++)
                {
                    if (waves[i] == null) continue;
                    t += waves[i].buildTime;
                    if (waves[i].isBossWave) return Mathf.Max(0f, t - clock);
                    t += waves[i].phaseSeconds;
                }
                return 0f;
            }
        }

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
            startIndex = 0;
            totalSchedule = TotalScheduleSeconds;
            SecondsUntilLastWaveEnds = totalSchedule;
            WaitingForPlayer = holdFirstWave;
            HasReleased = !holdFirstWave;
            padsAtBegin = OccupiedPads();
            running = true;

            StartCoroutine(RunAll());
            StartCoroutine(SpawnSchedule());

            // Không chờ người chơi thì coi như ra quân ngay — doanh trại tặng và phim khiêu chiến
            // vẫn phải biết, không thì thuyền của doanh trại bị giữ mãi.
            if (HasReleased) Released?.Invoke();
        }

        // Đợt đầu tiên của lịch đang chạy — >0 khi tua (BeginAt): các đợt trước bị bỏ, không thả quân.
        int startIndex;

        /// <summary>
        /// Tua (phím demo F8, DebugControls): chạy lại lịch từ đầu thời gian xây của đợt
        /// <paramref name="index"/> — đồng hồ chung nhảy tới đó, nên mực nước, đồng hồ
        /// "nước kiệt sau" và các mốc sau vẫn đúng như ván thật. Các đợt trước bị bỏ hẳn
        /// (không thả quân, không trả quân lương). Gọi được cả khi lịch đang chạy.
        /// </summary>
        public void BeginAt(int index)
        {
            if (waves == null || waves.Length == 0) return;
            index = Mathf.Clamp(index, 0, waves.Length - 1);

            StopAllCoroutines();
            float t = 0f;
            for (int i = 0; i < index; i++)
                if (waves[i] != null) t += waves[i].buildTime + waves[i].phaseSeconds;

            clock = t;
            startIndex = index;
            CurrentWaveIndex = index - 1;
            AllWavesSpawned = false;
            totalSchedule = TotalScheduleSeconds;
            SecondsUntilLastWaveEnds = Mathf.Max(0f, totalSchedule - clock);
            WaitingForPlayer = false;
            padsAtBegin = OccupiedPads();
            running = true;

            StartCoroutine(RunAll());
            StartCoroutine(SpawnSchedule());

            if (!HasReleased)
            {
                HasReleased = true;
                Released?.Invoke();
            }
        }

        /// <summary>
        /// Dừng hẳn lịch đợt và mọi tốp đang thả — kỳ hạm đã gục (phim kết trận) hoặc
        /// trận đã phân thắng thua. Trước đây vòng lặp đợt 8 vẫn sinh tàu trong 10 s phim
        /// chìm, tàu lọt qua trừ cờ, có ván "thắng" với 0 lá cờ / 0 sao.
        /// Không bắn AllWavesFinished.
        /// </summary>
        public void Stop()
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
                if (i < startIndex) { mark += wave.buildTime + wave.phaseSeconds; continue; }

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

                // Đợt cuối thả liên tục tới khi kỳ hạm chìm (2026-10-23): không có đồng hồ
                // nước rút nữa — trận kết thúc bằng việc đánh chìm Hoằng Tháo.
                if (i == waves.Length - 1 && wave.loopUntilFlagshipDown)
                {
                    int loop = 1;
                    while (FlagshipStillFighting())
                    {
                        StartCoroutine(SpawnWave(wave, skipFlagship: true, healthMul: 1f + wave.loopHealthStep * loop));
                        loop++;
                        mark += wave.phaseSeconds;
                        while (clock < mark && FlagshipStillFighting()) yield return null;
                    }
                }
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
                if (i < startIndex) { waveStart += wave.buildTime + wave.phaseSeconds; continue; }
                waveStart += wave.buildTime;
                float launch = Mathf.Max(0f, waveStart - lead);
                while (clock < launch) yield return null;
                StartCoroutine(SpawnWave(wave));
                waveStart += wave.phaseSeconds;
            }
        }

        /// <summary>
        /// Nước kiệt: cả hạm đội hết đà xung phong — kể cả thuyền né được bãi cọc
        /// (bản trước chỉ cọc mới gỡ đà, thuyền đi lạch trống giữ giáp và tốc tới tận vạch cờ).
        /// Quét cả thuyền còn ngoài biển (chưa vào EnemyRegistry); chỉ chạy một lần.
        /// </summary>
        static void EndAllSurges()
        {
            var ships = FindObjectsByType<EnemyShip>(FindObjectsSortMode.None);
            for (int i = 0; i < ships.Length; i++)
                if (ships[i] != null) ships[i].EndSurge();
        }

        /// <summary>Còn kỳ hạm đang nổi và chưa gục — đợt cuối cứ thả tiếp.</summary>
        static bool FlagshipStillFighting()
        {
            var flagships = Flagship.Active;
            for (int i = 0; i < flagships.Count; i++)
            {
                var f = flagships[i];
                // Không máu: vẫn thả trong lúc áp mạn (2026-10-26) — đợt 8 phải giữ cờ tới khi kỳ hạm chìm.
                if (f != null && f.Ship != null && f.Ship.IsAlive && !f.IsSinking && !f.HasBreached) return true;
            }
            return false;
        }

        IEnumerator SpawnWave(WaveData wave, bool skipFlagship = false, float healthMul = 1f)
        {
            if (wave.groups == null) yield break;

            foreach (var group in wave.groups)
            {
                if (group == null || group.enemy == null) continue;
                if (skipFlagship && group.enemy.prefab != null && group.enemy.prefab.GetComponent<Flagship>() != null) continue;
                StartCoroutine(SpawnGroup(group, null, wave, healthMul, capped: skipFlagship));
            }
        }

        IEnumerator SpawnGroup(WaveGroup group, Action onDone, WaveData wave = null, float healthMul = 1f, bool capped = false)
        {
            if (group.startDelay > 0f) yield return new WaitForSeconds(group.startDelay);

            var gap = new WaitForSeconds(group.spacing * DifficultySettings.SpawnSpacing);   // một lần cho cả nhóm, không cấp phát mỗi thuyền
            for (int i = 0; i < group.count; i++)
            {
                // Vòng lặp đợt 8 không trần thì có thể dồn ~100 thuyền / phút lên sông: chờ bớt rồi thả tiếp.
                if (capped) while (EnemyRegistry.Active.Count >= maxLoopShips) yield return null;

                // Mỗi thuyền chọn lạch riêng, nên hạm đội tản ra khi vào cửa sông.
                var route = PickRiverRoute(group.routeIndex, group.mouth);
                var ship = Spawn(group.enemy, route, SeaRouteFor(route), ApproachLead);
                // Hệ số giai đoạn không áp cho kỳ hạm: máu nó đã chỉnh riêng (Enemy_KyHam, độ khó).
                bool isFlagship = ship != null && ship.Flagship != null;
                float hp = healthMul * (wave != null && !isFlagship ? wave.healthScale : 1f);
                if (ship != null && hp != 1f && ship.Health != null)
                {
                    ship.Health.SetMaxHealth(ship.Health.MaxHealth * hp);
                    ship.Health.ResetHealth();
                }
                if (ship != null && wave != null) ship.DamageMultiplier = wave.damageScale;
                if (ship != null && wave != null && wave.surge && !LowWaterReached) ship.Surge(wave.surgeDamageTaken, wave.surgeSpeed);
                if (i < group.count - 1) yield return gap;
            }

            onDone?.Invoke();
        }

        /// <summary>
        /// Quân cứu viện lúc thuyền ta áp mạn kỳ hạm (2026-10-26): từ ngoài biển chèo vào một
        /// cửa sông như thuyền đợt thường — không mọc giữa sông cạnh kỳ hạm (người dùng báo lỗi).
        /// Mang hệ số máu / sát thương của đợt đang chạy; sông đã đủ trần maxLoopShips thì bỏ lượt.
        /// </summary>
        public EnemyShip SpawnRelief(EnemyData data)
        {
            if (EnemyRegistry.Active.Count >= maxLoopShips) return null;
            var route = PickRiverRoute(-1);
            var ship = Spawn(data, route, SeaRouteFor(route), ApproachLead);
            if (ship == null) return null;
            var wave = CurrentWave;
            if (wave != null && ship.Health != null && wave.healthScale != 1f)
            {
                ship.Health.SetMaxHealth(ship.Health.MaxHealth * wave.healthScale);
                ship.Health.ResetHealth();
            }
            if (wave != null) ship.DamageMultiplier = wave.damageScale;
            // Đột phá cứu chủ tướng: mang đà xung phong của đợt (giáp + tốc) dù nước đã kiệt.
            if (wave != null && wave.surge) ship.Surge(wave.surgeDamageTaken, wave.surgeSpeed);
            return ship;
        }

        /// <summary>Sinh ngay trên luồng sông (hộ tống kỳ hạm, thử nghiệm) — không qua đoạn biển.</summary>
        public EnemyShip Spawn(EnemyData data, SplineContainer route) => Spawn(data, route, null, 0f);

        public EnemyShip Spawn(EnemyData data, SplineContainer route, SplineContainer seaRoute, float approachSeconds)
        {
            if (data == null || data.prefab == null || route == null) return null;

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
