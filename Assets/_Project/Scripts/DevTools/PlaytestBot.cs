using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BachDang.Core;
using BachDang.Gameplay;
using UnityEngine;
using UnityEngine.Splines;

namespace BachDang.DevTools
{
    /// <summary>
    /// Bot chơi thử để đo cân bằng. Chỉ có trong Editor (asmdef ràng UNITY_EDITOR),
    /// và chỉ xuất hiện khi gọi <see cref="Launch"/> lúc đang Play — chơi tay
    /// bình thường không bao giờ có nó.
    ///
    /// Bot xây/nâng tháp theo một kịch bản, tua nhanh, đếm cờ mất, vàng, giết/lọt
    /// theo từng đợt rồi ghi Logs/playtest-&lt;runId&gt;.json và log [Playtest].
    /// </summary>
    public sealed class PlaytestBot : MonoBehaviour
    {
        const float DecisionInterval = 0.5f;
        const float TimeoutSeconds = 900f;
        const int RouteSamples = 160;

        string strategy;
        string runId;
        float timeScale;

        TowerPlacer placer;
        WaveRunner waves;
        readonly Dictionary<string, TowerData> towers = new Dictionary<string, TowerData>();
        readonly List<Vector3> riverPoints = new List<Vector3>();

        List<string> opener;
        List<string> loop;
        int step;
        float decideTimer;
        float gameTime;
        bool finished;

        // ---- số liệu ----
        sealed class WaveStats
        {
            public int index;
            public float startTime;
            public int suppliesAtStart;
            public int flagsAtStart;
            public int flagsLost;
            public int spent;
            public int maxActive;
            public float frameSum;
            public int frames;
            public float worstFrame;
            public readonly Dictionary<string, int> spawned = new Dictionary<string, int>();
            public readonly Dictionary<string, int> killed = new Dictionary<string, int>();
            public readonly Dictionary<string, int> leaked = new Dictionary<string, int>();
        }

        sealed class Tracked
        {
            public EnemyShip ship;
            public string type;
            public int wave;
            public int flagCost;
            public bool dead;
            public bool fled;   // quay đầu lúc Nước Rút rồi ra biển — không phải lọt lưới
        }

        readonly List<WaveStats> stats = new List<WaveStats>();
        readonly List<Tracked> tracked = new List<Tracked>();
        readonly HashSet<EnemyShip> seen = new HashSet<EnemyShip>();
        readonly Dictionary<string, int> killers = new Dictionary<string, int>();
        readonly Dictionary<string, float> damageBy = new Dictionary<string, float>();
        readonly List<string> actions = new List<string>();
        int lastFlags;
        string flagshipAtEbb = "n/a";
        string result = "Running";
        float resultTime;

        WaveStats Current => stats.Count > 0 ? stats[stats.Count - 1] : null;

        public static void Launch(string strategy, float timeScale, string runId)
        {
            var existing = FindFirstObjectByType<PlaytestBot>();
            if (existing != null) Destroy(existing.gameObject);

            var go = new GameObject("[PlaytestBot]");
            var bot = go.AddComponent<PlaytestBot>();
            bot.strategy = strategy;
            bot.timeScale = timeScale;
            bot.runId = runId;
        }

        void Start()
        {
            placer = FindFirstObjectByType<TowerPlacer>();
            waves = FindFirstObjectByType<WaveRunner>();

            foreach (var t in Resources.FindObjectsOfTypeAll<TowerData>())
                towers[t.name.Replace("Tower_", "")] = t;

            for (int r = 0; r < 4; r++)
            {
                var route = waves != null ? waves.PickRiverRoute(r) : null;
                if (route == null) continue;
                for (int i = 0; i <= RouteSamples; i++)
                    riverPoints.Add((Vector3)route.EvaluatePosition(i / (float)RouteSamples));
            }

            BuildPlan();

            var eco = EconomySystem.Instance;
            lastFlags = eco != null ? eco.Flags : 0;
            if (eco != null) eco.FlagsChanged += OnFlags;
            if (waves != null) waves.WaveStarted += OnWaveStarted;
            if (MatchDirector.Instance != null) MatchDirector.Instance.StateChanged += OnState;

            // Đợt "0" = giai đoạn chờ trước đợt 1.
            stats.Add(new WaveStats { index = 0, suppliesAtStart = eco != null ? eco.Supplies : 0, flagsAtStart = lastFlags });

            GameSpeed.SetSpeed(timeScale);
            Debug.Log($"[Playtest] START run={runId} strategy={strategy} x{timeScale} towers={string.Join(",", towers.Keys)} pads={BuildPad.Active.Count} riverPts={riverPoints.Count}");
        }

        void OnDestroy()
        {
            var eco = EconomySystem.Instance;
            if (eco != null) eco.FlagsChanged -= OnFlags;
            if (waves != null) waves.WaveStarted -= OnWaveStarted;
            if (MatchDirector.Instance != null) MatchDirector.Instance.StateChanged -= OnState;
        }

        // ---------------------------------------------------------------- kịch bản

        void BuildPlan()
        {
            switch (strategy)
            {
                case "archer":
                    opener = new List<string> { "B:CungThu", "B:CungThu", "B:CungThu", "U:CungThu", "U:CungThu", "B:CungThu", "U:CungThu", "U:CungThu" };
                    loop = new List<string> { "U:CungThu", "B:CungThu", "U:CungThu" };
                    break;
                case "fire_barracks":
                    // Lửa + thuỷ quân, nhưng có một Nỏ liên châu khắc chế trước đợt 5:
                    // Thuyền bọc đá kháng lửa 80%, giáp 30 — thiếu nó là thua vì thiếu
                    // khắc chế, không phải vì game lệch, và bot đo sai thứ cần đo.
                    opener = new List<string> { "B:HoaTien", "B:DoanhTrai", "B:HoaTien", "B:DoanhTrai", "U:HoaTien", "B:CungThu", "U:CungThu", "U:CungThu", "B:HoaTien", "U:DoanhTrai" };
                    loop = new List<string> { "U:HoaTien", "B:HoaTien", "U:DoanhTrai", "B:CungThu", "U:CungThu", "B:DoanhTrai" };
                    break;
                case "minimal": // mốc dưới: người chơi gần như không làm gì
                    opener = new List<string> { "B:CungThu", "B:CungThu", "B:DoanhTrai" };
                    loop = new List<string>();
                    break;
                default: // balanced
                    opener = new List<string> { "B:CungThu", "B:CungThu", "B:DoanhTrai", "B:MayBanDa", "U:CungThu", "U:CungThu", "B:HoaTien", "U:CungThu", "B:MayBanDa", "U:MayBanDa" };
                    loop = new List<string> { "B:CungThu", "U:CungThu", "B:MayBanDa", "U:MayBanDa", "U:CungThu", "B:HoaTien", "U:HoaTien", "U:DoanhTrai" };
                    break;
            }
        }

        string NextAction() =>
            step < opener.Count ? opener[step] : loop[(step - opener.Count) % loop.Count];

        void Decide()
        {
            var eco = EconomySystem.Instance;
            if (eco == null || placer == null) return;
            if (step >= opener.Count && loop.Count == 0) return;

            // Thử tối đa một vòng loop; bước nào không làm được nữa (hết ô / đã max) thì bỏ qua.
            for (int guard = 0; guard < loop.Count + 1; guard++)
            {
                string a = NextAction();
                var outcome = TryAction(a, eco);
                if (outcome == Outcome.Done) { step++; return; }
                if (outcome == Outcome.Wait) return;
                step++; // Impossible
            }
        }

        enum Outcome { Done, Wait, Impossible }

        Outcome TryAction(string action, EconomySystem eco)
        {
            bool build = action[0] == 'B';
            string key = action.Substring(2);
            if (!towers.TryGetValue(key, out var data)) return Outcome.Impossible;

            if (build)
            {
                var pad = BestPad(data);
                if (pad == null) return Outcome.Impossible;
                if (!eco.CanAfford(data.cost)) return Outcome.Wait;
                int before = eco.Supplies;
                if (!placer.Build(pad, data)) return Outcome.Impossible;
                Record(action, before - eco.Supplies);
                return Outcome.Done;
            }

            // Nâng tháp bậc thấp nhất cùng loại.
            BuildPad target = null;
            TowerUpgrade next = null;
            foreach (var pad in BuildPad.Active)
            {
                if (pad.IsFree || pad.OccupantData != data) continue;
                var up = pad.Occupant.GetComponent<IUpgradeable>();
                if (up?.NextUpgrade == null) continue;
                if (target == null || pad.UpgradeLevel < target.UpgradeLevel) { target = pad; next = up.NextUpgrade; }
            }
            if (target == null) return Outcome.Impossible;
            if (!eco.CanAfford(next.cost)) return Outcome.Wait;
            int had = eco.Supplies;
            if (placer.Upgrade(target) == null) return Outcome.Impossible;
            Record(action + "→" + next.label, had - eco.Supplies);
            return Outcome.Done;
        }

        void Record(string action, int cost)
        {
            if (Current != null) Current.spent += cost;
            actions.Add($"{gameTime:0}s W{(waves != null ? waves.CurrentWaveIndex + 1 : 0)} {action} (-{cost})");
        }

        BuildPad BestPad(TowerData data)
        {
            float cell = GridManager.Instance != null ? GridManager.Instance.CellSize : 1f;
            float range = data.rangeInCells * cell;
            // Doanh trại: tầm là bán kính tập kết — cần sát sông.
            if (data.kind == TowerKind.Barracks) range = Mathf.Max(range, 4f * cell);
            float r2 = range * range;

            BuildPad best = null;
            int bestScore = 0;
            foreach (var pad in BuildPad.Active)
            {
                if (!pad.IsFree || !pad.AvailableFor(data)) continue;
                var p = pad.AnchorPosition;
                int score = 0;
                foreach (var q in riverPoints)
                {
                    float dx = q.x - p.x, dz = q.z - p.z;
                    if (dx * dx + dz * dz <= r2) score++;
                }
                if (score > bestScore) { bestScore = score; best = pad; }
            }
            return best;
        }

        // ---------------------------------------------------------------- đo đạc

        void Update()
        {
            if (finished) return;
            gameTime += Time.deltaTime;

            var w = Current;
            if (w != null)
            {
                w.frames++;
                w.frameSum += Time.unscaledDeltaTime;
                w.worstFrame = Mathf.Max(w.worstFrame, Time.unscaledDeltaTime);
                w.maxActive = Mathf.Max(w.maxActive, EnemyRegistry.Active.Count);
            }

            TrackEnemies();

            decideTimer -= Time.deltaTime;
            if (decideTimer <= 0f)
            {
                decideTimer = DecisionInterval;
                Decide();
            }

            if (gameTime > TimeoutSeconds) Finish("Timeout");
        }

        void TrackEnemies()
        {
            int wave = waves != null ? Mathf.Max(0, waves.CurrentWaveIndex + 1) : 0;
            foreach (var ship in EnemyRegistry.Active)
            {
                if (ship == null || !seen.Add(ship)) continue;
                var t = new Tracked
                {
                    ship = ship,
                    type = ship.Data != null ? ship.Data.displayName : ship.name,
                    wave = wave,
                    flagCost = ship.Data != null ? ship.Data.flagCost : 1
                };
                tracked.Add(t);
                Inc(StatsFor(wave).spawned, t.type);
                if (ship.Health != null)
                {
                    ship.Health.Died += killer => OnDied(t, killer);
                    ship.Health.Damaged += (amount, packet) => AddDamage(KillerName(packet.Source), amount);
                }
            }

            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                var t = tracked[i];
                if (t.ship != null)
                {
                    if (t.ship.IsFleeing || (t.ship.Flagship != null && t.ship.Flagship.IsRetreating)) t.fled = true;
                    continue;
                }

                // Cờ mất tính cho ĐỢT SINH RA thuyền, cùng chỗ với số thuyền lọt.
                // Bản trước cộng cờ vào đợt đang chạy lúc cờ tụt: thuyền chậm của
                // đợt 5 tới phòng tuyến giữa đợt 6, và đợt 6 trông như bức tường.
                if (!t.dead && !t.fled)
                {
                    var waveStats = StatsFor(t.wave);
                    Inc(waveStats.leaked, t.type);
                    waveStats.flagsLost += t.flagCost;
                }
                tracked.RemoveAt(i);
            }
        }

        void OnDied(Tracked t, Object killer)
        {
            if (t.dead) return;
            t.dead = true;
            Inc(StatsFor(t.wave).killed, t.type);
            Inc(killers, KillerName(killer));
        }

        void AddDamage(string source, float amount) =>
            damageBy[source] = (damageBy.TryGetValue(source, out var v) ? v : 0f) + amount;

        // Bỏ bậc nâng cấp: gộp sát thương theo loại tháp.
        static string KillerName(Object killer) => SourceName(killer);

        static string SourceName(Object killer)
        {
            if (killer == null) return "unknown";
            var go = killer is Component c ? c.gameObject : killer as GameObject;
            if (go != null)
            {
                var tower = go.GetComponentInParent<Tower>();
                if (tower != null && tower.Data != null)
                    return "Tower:" + tower.Data.displayName;
            }
            return killer.GetType().Name;
        }

        WaveStats StatsFor(int wave)
        {
            foreach (var s in stats) if (s.index == wave) return s;
            return Current;
        }

        // Chỉ theo dõi số cờ còn lại; cờ mất được tính theo đợt sinh ra thuyền trong TrackEnemies.
        void OnFlags(int flags) => lastFlags = flags;

        void OnWaveStarted(int index, WaveData data)
        {
            var eco = EconomySystem.Instance;
            if (Current != null) LogWave(Current);
            stats.Add(new WaveStats
            {
                index = index + 1,
                startTime = gameTime,
                suppliesAtStart = eco != null ? eco.Supplies : 0,
                flagsAtStart = eco != null ? eco.Flags : 0,
            });
        }

        void OnState(MatchState state)
        {
            if (state == MatchState.GreatEbb)
            {
                var flag = FindFirstObjectByType<Flagship>();
                var h = flag != null ? flag.GetComponent<Health>() : null;
                flagshipAtEbb = h != null ? $"{h.Current:0}/{h.MaxHealth:0}" : "absent";
                Debug.Log($"[Playtest] GREAT EBB at {gameTime:0}s flagship={flagshipAtEbb}");
            }
            if (state == MatchState.Won || state == MatchState.Lost) Finish(state.ToString());
        }

        void Finish(string outcome)
        {
            if (finished) return;
            finished = true;
            result = outcome;
            resultTime = gameTime;
            TrackEnemies();
            if (Current != null) LogWave(Current);

            var eco = EconomySystem.Instance;
            int flags = eco != null ? eco.Flags : -1;
            int supplies = eco != null ? eco.Supplies : -1;

            string json = BuildJson(flags, supplies);
            string dir = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, $"playtest-{runId}.json"), json);

            Debug.Log($"[Playtest] DONE run={runId} strategy={strategy} result={outcome} t={resultTime:0}s flags={flags} supplies={supplies} flagshipAtEbb={flagshipAtEbb} killers={Join(killers)} damage={{{string.Join(", ", damageBy.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key}:{kv.Value:0}"))}}}");
            GameSpeed.Reset();
        }

        void LogWave(WaveStats w)
        {
            float avgMs = w.frames > 0 ? w.frameSum / w.frames * 1000f : 0f;
            Debug.Log($"[Playtest] WAVE {w.index} supplies={w.suppliesAtStart} spent={w.spent} flagsLost={w.flagsLost} maxActive={w.maxActive} frame={avgMs:0.0}ms worst={w.worstFrame * 1000f:0}ms spawned={Join(w.spawned)} killed={Join(w.killed)} leaked={Join(w.leaked)}");
        }

        static void Inc(Dictionary<string, int> d, string key) =>
            d[key] = d.TryGetValue(key, out var v) ? v + 1 : 1;

        static string Join(Dictionary<string, int> d) =>
            "{" + string.Join(", ", d.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + ":" + kv.Value)) + "}";

        static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

        static string JsonDict(Dictionary<string, int> d) =>
            "{" + string.Join(",", d.Select(kv => $"\"{Esc(kv.Key)}\":{kv.Value}")) + "}";

        string BuildJson(int flags, int supplies)
        {
            // Máy đặt locale vi-VN in số thập phân bằng dấu phẩy, làm hỏng JSON.
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append('{');
            sb.Append($"\"runId\":\"{Esc(runId)}\",\"strategy\":\"{Esc(strategy)}\",\"timeScale\":{timeScale},");
            sb.Append($"\"result\":\"{result}\",\"time\":{resultTime:0},\"flags\":{flags},\"supplies\":{supplies},");
            sb.Append($"\"flagshipAtEbb\":\"{flagshipAtEbb}\",\"killers\":{JsonDict(killers)},");
            sb.Append("\"damage\":{" + string.Join(",", damageBy.Select(kv => $"\"{Esc(kv.Key)}\":{kv.Value:0}")) + "},\"waves\":[");
            for (int i = 0; i < stats.Count; i++)
            {
                var w = stats[i];
                if (i > 0) sb.Append(',');
                float avgMs = w.frames > 0 ? w.frameSum / w.frames * 1000f : 0f;
                sb.Append($"{{\"wave\":{w.index},\"start\":{w.startTime:0},\"supplies\":{w.suppliesAtStart},\"spent\":{w.spent},");
                sb.Append($"\"flagsLost\":{w.flagsLost},\"maxActive\":{w.maxActive},\"avgFrameMs\":{avgMs:0.0},\"worstFrameMs\":{w.worstFrame * 1000f:0},");
                sb.Append($"\"spawned\":{JsonDict(w.spawned)},\"killed\":{JsonDict(w.killed)},\"leaked\":{JsonDict(w.leaked)}}}");
            }
            sb.Append("],\"actions\":[");
            sb.Append(string.Join(",", actions.Select(a => $"\"{Esc(a)}\"")));
            sb.Append("]}");
            return sb.ToString();
        }
    }
}
