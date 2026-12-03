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
        const float NoviceDecisionInterval = 1.5f;
        const float TimeoutSeconds = 900f;
        const int RouteSamples = 160;

        string strategy;
        string runId;
        float timeScale;

        // "novice": người mới — ô xây ngẫu nhiên (seed theo runId), nửa số gỗ cắm cọc, xây chậm.
        bool Novice => strategy == "novice";
        System.Random rng;

        // ---- cho PlayMode test đọc ----
        public static PlaytestBot Instance { get; private set; }
        public bool Finished => finished;
        public string Result => result;
        public int FlagsLeft { get; private set; } = -1;
        public int WaveReached => waves != null ? waves.CurrentWaveIndex + 1 : 0;
        public int StakeKills => killers.TryGetValue("StakeField", out var n) ? n : 0;
        public int Kills { get { int n = 0; foreach (var kv in killers) n += kv.Value; return n; } }

        TowerPlacer placer;
        WaveRunner waves;
        readonly Dictionary<string, TowerData> towers = new Dictionary<string, TowerData>();
        readonly List<Vector3> riverPoints = new List<Vector3>();
        readonly List<int> riverPointRoute = new List<int>();   // lạch của từng điểm — ghi độ phủ ô xây theo lạch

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
            public bool leaked;
        }

        void OnShipLeaked(EnemyShip ship)
        {
            foreach (var t in tracked)
                if (t.ship == ship) { t.leaked = true; return; }
        }

        readonly List<WaveStats> stats = new List<WaveStats>();
        readonly List<Tracked> tracked = new List<Tracked>();
        readonly HashSet<EnemyShip> seen = new HashSet<EnemyShip>();
        readonly Dictionary<string, int> killers = new Dictionary<string, int>();
        readonly Dictionary<string, float> damageBy = new Dictionary<string, float>();
        readonly List<string> actions = new List<string>();
        int lastFlags;
        string flagshipAtEbb = "n/a";
        float ebbAt = -1f;
        int flagsAtEbb;
        string result = "Running";
        float resultTime;

        WaveStats Current => stats.Count > 0 ? stats[stats.Count - 1] : null;
        bool stakesLogged;

        public static void Launch(string strategy, float timeScale, string runId)
        {
            var existing = FindFirstObjectByType<PlaytestBot>();
            if (existing != null) Destroy(existing.gameObject);

            var go = new GameObject("[PlaytestBot]");
            var bot = go.AddComponent<PlaytestBot>();
            // "+watch": chiếu phim kết trận như người chơi thật (để chụp hình); mặc định bỏ qua.
            bool watch = strategy.EndsWith("+watch");
            bot.strategy = watch ? strategy.Substring(0, strategy.Length - "+watch".Length) : strategy;
            FlagshipSinkCinematic.AutoSkip = !watch;
            CounterattackCinematic.AutoSkip = !watch;
            StakeCinematic.AutoSkip = !watch;
            MatchDirector.StoryAutoSkip = !watch;
            ScoreStore.Suspended = true;   // ván của bot không đè kỷ lục người chơi
            // Trần ×4: trên đó nhịp khung hình thô quá, kết quả đo lệch theo tốc độ tua.
            bot.timeScale = Mathf.Min(timeScale, MaxTimeScale);
            bot.runId = runId;
            bot.rng = new System.Random(runId.GetHashCode());
            Instance = bot;
        }

        const float MaxTimeScale = 4f;

        /// <summary>
        /// Chạy không hình (test tự động): tắt camera và khoá mỗi khung đúng 1/60 s giờ thật
        /// (<c>Time.captureDeltaTime</c>), nên bước thời gian mỗi khung y như ×4 ở 60 khung/s —
        /// kết quả đo không đổi — nhưng không còn chờ đồng hồ thật: khung rẻ bao nhiêu thì
        /// trận trôi nhanh bấy nhiêu. Đặt trước <see cref="Launch"/>.
        /// </summary>
        public static bool Headless;
        readonly List<Camera> hiddenCameras = new List<Camera>();
        int savedFrameRate, savedVSync;
        bool headlessOn;

        void BeginHeadless()
        {
            headlessOn = true;
            Time.captureDeltaTime = 1f / 60f;
            savedFrameRate = Application.targetFrameRate; savedVSync = QualitySettings.vSyncCount;
            Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            foreach (var cam in Camera.allCameras)
                if (cam.enabled) { cam.enabled = false; hiddenCameras.Add(cam); }
        }

        void EndHeadless()
        {
            if (!headlessOn) return;
            headlessOn = false;
            Time.captureDeltaTime = 0f;
            Application.targetFrameRate = savedFrameRate; QualitySettings.vSyncCount = savedVSync;
            foreach (var cam in hiddenCameras) if (cam != null) cam.enabled = true;
            hiddenCameras.Clear();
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
                {
                    riverPoints.Add((Vector3)route.EvaluatePosition(i / (float)RouteSamples));
                    riverPointRoute.Add(r);
                }
            }

            BuildPlan();

            var eco = EconomySystem.Instance;
            lastFlags = eco != null ? eco.Flags : 0;
            if (eco != null) eco.FlagsChanged += OnFlags;
            if (waves != null) waves.WaveStarted += OnWaveStarted;
            if (MatchDirector.Instance != null) MatchDirector.Instance.StateChanged += OnState;
            EnemyShip.AnyLeaked += OnShipLeaked;

            // Đợt "0" = giai đoạn chờ trước đợt 1.
            stats.Add(new WaveStats { index = 0, suppliesAtStart = eco != null ? eco.Supplies : 0, flagsAtStart = lastFlags });

            GameSpeed.SetSpeed(timeScale);
            if (Headless) BeginHeadless();
            Debug.Log($"[Playtest] START run={runId} strategy={strategy} x{timeScale} towers={string.Join(",", towers.Keys)} pads={BuildPad.Active.Count} riverPts={riverPoints.Count} routeStartZ={RouteStarts()}");
        }

        void OnDestroy()
        {
            EndHeadless();
            // Bot bị huỷ giữa chừng (thoát Play, nạp cảnh) cũng không được để lại cờ tĩnh:
            // ván tay sau đó sẽ mất phim kết trận và không ghi kỷ lục.
            // (Launch huỷ bot cũ SAU khi bot mới đã đặt cờ — bot cũ không được gỡ cờ của bot mới.)
            if (Instance == this || Instance == null)
            {
                FlagshipSinkCinematic.AutoSkip = false;
                CounterattackCinematic.AutoSkip = false;
                StakeCinematic.AutoSkip = false;
                ScoreStore.Suspended = false;
                Instance = null;
            }

            var eco = EconomySystem.Instance;
            if (eco != null) eco.FlagsChanged -= OnFlags;
            if (waves != null) waves.WaveStarted -= OnWaveStarted;
            if (MatchDirector.Instance != null) MatchDirector.Instance.StateChanged -= OnState;
            EnemyShip.AnyLeaked -= OnShipLeaked;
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
                    // Hai lượt nâng máy bắn đá / hoả tiễn mỗi vòng: một lượt cho tháp mới,
                    // một lượt đẩy tháp cũ lên bậc 3 — trước đây tháp mới luôn giành lượt
                    // nâng nên Đòn bẩy dài và Tên lửa kép không bao giờ được đo.
                    loop = new List<string> { "B:CungThu", "U:CungThu", "B:MayBanDa", "U:MayBanDa", "U:CungThu", "B:HoaTien", "U:HoaTien", "U:DoanhTrai", "U:MayBanDa", "U:HoaTien" };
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
                Record(action + " @" + Coverage(pad, data), before - eco.Supplies);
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

        // ---------------------------------------------------------------- quân lệnh

        // Người chơi vững tay dùng hai quân lệnh khi hồi xong; người mới và "minimal" quên hẳn.
        bool UsesAbilities => !Novice && strategy != "minimal";
        const int FireMinTargets = 4;
        const int DrumMinActive = 15;
        int abilityCasts;

        void UseAbilities()
        {
            if (!UsesAbilities) return;
            var commander = CommanderAbilities.Current;
            if (commander == null || commander.Abilities == null) return;

            for (int i = 0; i < commander.Abilities.Count; i++)
            {
                var ability = commander.Abilities[i];
                if (ability == null || !commander.IsReady(i)) continue;

                if (ability is FireAttackAbility)
                {
                    if (!DensestCluster(ability.RadiusWorld, out var point, out int hits) || hits < FireMinTargets) continue;
                    var grid = GridManager.Instance;
                    var cell = grid != null ? grid.WorldToCell(point) : default;
                    if (commander.TryCastAt(i, new AbilityContext(point, cell, grid != null)))
                        RecordCast(ability, hits);
                }
                else if (ability.targeting == AbilityTargeting.Global)
                {
                    int active = EnemyRegistry.Active.Count;
                    if (active < DrumMinActive) continue;
                    if (commander.TryCastAt(i, new AbilityContext(commander.transform.position, default, false)))
                        RecordCast(ability, active);
                }
            }
        }

        void RecordCast(AbilityData ability, int targets)
        {
            abilityCasts++;
            actions.Add($"{gameTime:0}s W{(waves != null ? waves.CurrentWaveIndex + 1 : 0)} K:{ability.name} ({targets})");
        }

        // Tâm là thuyền địch có nhiều thuyền cháy được nhất quanh nó (bọc đá kháng lửa tính ít).
        static bool DensestCluster(float radius, out Vector3 point, out int hits)
        {
            point = default;
            hits = 0;
            float best = 0f, r2 = radius * radius;
            var ships = EnemyRegistry.Active;
            for (int i = 0; i < ships.Count; i++)
            {
                var a = ships[i];
                if (a == null || !a.IsAlive) continue;
                float score = 0f;
                int n = 0;
                Vector3 pa = a.transform.position;
                for (int j = 0; j < ships.Count; j++)
                {
                    var b = ships[j];
                    if (b == null || !b.IsAlive) continue;
                    Vector3 d = b.transform.position - pa;
                    if (d.x * d.x + d.z * d.z > r2) continue;
                    n++;
                    score += b.Data != null ? 1f - b.Data.fireResistance : 1f;
                }
                if (score > best) { best = score; point = pa; hits = n; }
            }
            return best > 0f;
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
            var usable = Novice ? new List<(BuildPad pad, int score)>() : null;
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
                if (score > 0) usable?.Add((pad, score));
                if (score > bestScore) { bestScore = score; best = pad; }
            }
            // Người mới: chọn đại một ô "trông được" (nửa trên về độ phủ sông), không dò ô tốt nhất.
            if (Novice && usable.Count > 0)
            {
                usable.RemoveAll(u => u.score * 2 < bestScore);
                return usable[rng.Next(usable.Count)].pad;
            }
            return best;
        }

        /// <summary>z điểm đầu từng lạch — z nhỏ là cửa dưới (WaveRunner.PickRiverRoute theo cửa).</summary>
        string RouteStarts()
        {
            var parts = new List<string>();
            for (int r = 0; r < 4; r++)
            {
                int i = riverPointRoute.IndexOf(r);
                if (i >= 0) parts.Add($"r{r}:{riverPoints[i].z:0}");
            }
            return string.Join(",", parts);
        }

        /// <summary>Số điểm mỗi lạch nằm trong tầm ô xây — "r0=12 r1=0 …", để đọc bot bỏ trống cửa nào.</summary>
        string Coverage(BuildPad pad, TowerData data)
        {
            float cell = GridManager.Instance != null ? GridManager.Instance.CellSize : 1f;
            float range = data.rangeInCells * cell;
            if (data.kind == TowerKind.Barracks) range = Mathf.Max(range, 4f * cell);
            float r2 = range * range;
            var counts = new int[4];
            var p = pad.AnchorPosition;
            for (int i = 0; i < riverPoints.Count; i++)
            {
                float dx = riverPoints[i].x - p.x, dz = riverPoints[i].z - p.z;
                if (dx * dx + dz * dz <= r2) counts[riverPointRoute[i]]++;
            }
            return $"({p.x:0},{p.z:0}) r0={counts[0]} r1={counts[1]} r2={counts[2]} r3={counts[3]}";
        }

        // ---------------------------------------------------------------- đo đạc

        void Update()
        {
            if (finished) return;

            // Pha đóng cọc: bãi cọc cắm sẵn (MatchDirector.PrePlant), phim tự chạy hoặc bị bỏ qua — chỉ chờ.
            var director = MatchDirector.Instance;
            if (director != null && director.State == MatchState.Planting) return;
            if (!stakesLogged && director != null)
            {
                stakesLogged = true;
                var field = StakeField.Existing;
                // "nostakes": nhổ sạch bãi cắm sẵn — đo xem thiếu bãi cọc thì Hồi III có giữ nổi không.
                if (field != null && strategy == "nostakes") field.UprootAll(force: true);
                Debug.Log($"[Playtest] bãi cọc {(field != null ? field.Count : 0)} ô · lạch kỳ hạm: có cọc={director.FlagshipLaneHasStakes()} chặn được={director.FlagshipLaneGuarded()}");
            }

            // Hạm đội chờ lệnh "Ra quân" — người chơi bấm, bot cũng phải bấm.
            if (waves != null && waves.WaitingForPlayer) waves.CallNextWave();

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
                decideTimer = Novice ? NoviceDecisionInterval : DecisionInterval;
                Decide();
                UseAbilities();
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
                if (t.ship != null) continue;

                // Cờ mất tính cho ĐỢT SINH RA thuyền, cùng chỗ với số thuyền lọt.
                // Bản trước cộng cờ vào đợt đang chạy lúc cờ tụt: thuyền chậm của
                // đợt 5 tới phòng tuyến giữa đợt 6, và đợt 6 trông như bức tường.
                // Chỉ thuyền LỌT TUYẾN CỜ mới là "leaked" — thuyền bị Retire (phim kết
                // trận, kẹt ngoài biển lúc nước rút) rời trận mà không mất cờ.
                if (!t.dead && t.leaked)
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
                ebbAt = gameTime;
                var eco = EconomySystem.Instance;
                flagsAtEbb = eco != null ? eco.Flags : -1;
                Debug.Log($"[Playtest] GREAT EBB at {gameTime:0}s flagship={flagshipAtEbb} " +
                          $"progress={(flag != null && flag.Ship != null ? flag.Ship.PathProgress : -1f):0.00} onRiver={EnemyRegistry.Active.Count}");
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
            FlagsLeft = flags;

            string json = BuildJson(flags, supplies);
            string dir = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, $"playtest-{runId}.json"), json);

            var director = MatchDirector.Instance;
            int trapped = director != null ? director.TrappedCount : 0;
            int drowned = eco != null ? eco.TrappedStakeKills : 0;
            string ebb = ebbAt < 0f ? "none"
                : $"{resultTime - ebbAt:0}s flagsLost={flagsAtEbb - flags} trapped={trapped} drowned={drowned}";
            Debug.Log($"[Playtest] EBB {ebb}");

            Debug.Log($"[Playtest] DONE run={runId} strategy={strategy} result={outcome} t={resultTime:0}s flags={flags} supplies={supplies} flagshipAtEbb={flagshipAtEbb} killers={Join(killers)} damage={{{string.Join(", ", damageBy.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key}:{kv.Value:0}"))}}}");
            FlagshipSinkCinematic.AutoSkip = false;
            CounterattackCinematic.AutoSkip = false;
            StakeCinematic.AutoSkip = false;
            EndHeadless();
            // Thắng/thua: màn tổng kết đã dừng game (timeScale 0) — bật lại tốc độ ở
            // đây là thả cả thế giới chạy tiếp sau bảng tổng kết. Chỉ trả tốc độ khi hết giờ.
            if (outcome != "Won" && outcome != "Lost") GameSpeed.Reset();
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
            // Máy đặt locale vi-VN in số thập phân bằng dấu phẩy, làm hỏng JSON. Chỉ đổi
            // trong lúc dựng chuỗi rồi trả lại — bản cũ đổi hẳn culture của cả game.
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            try { return BuildJsonInvariant(flags, supplies); }
            finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
        }

        string BuildJsonInvariant(int flags, int supplies)
        {
            var sb = new StringBuilder();
            sb.Append('{');
            sb.Append($"\"runId\":\"{Esc(runId)}\",\"strategy\":\"{Esc(strategy)}\",\"timeScale\":{timeScale},");
            sb.Append($"\"result\":\"{result}\",\"time\":{resultTime:0},\"flags\":{flags},\"supplies\":{supplies},");
            sb.Append($"\"flagshipAtEbb\":\"{flagshipAtEbb}\",\"abilityCasts\":{abilityCasts},\"killers\":{JsonDict(killers)},");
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
