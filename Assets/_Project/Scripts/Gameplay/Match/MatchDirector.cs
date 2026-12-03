using System;
using BachDang.Core;
using UnityEngine;
using UnityEngine.Splines;

namespace BachDang.Gameplay
{
    public enum LoseReason
    {
        None,
        FlagsOut,            // hết cờ — phòng tuyến vỡ
        FlagshipBreached,    // kỳ hạm tới đài chỉ huy (luồng nó không có cọc)
        FlagshipNotTrapped,  // (luật cũ, không còn dùng) hết nước rút mà kỳ hạm chưa mắc cọc
        EbbExpired           // (luật cũ, không còn dùng) kỳ hạm mắc cọc nhưng không kịp đánh chìm
    }

    public enum MatchState
    {
        Preparing,
        Planting,     // nước cạn — bãi cọc cắm sẵn, chiếu phim đóng cọc (StakeCinematic)
        Rising,       // "Xong — triều lên": nước dâng phủ cọc
        Running,      // đợt 1–7
        BossPhase,    // đợt 8 — kỳ hạm vào sông, thả quân liên tục
        GreatEbb,     // kỳ hạm mắc cọc — TỔNG PHẢN CÔNG (tên cũ giữ để không lệch số enum)
        Won,
        Lost
    }

    /// <summary>
    /// Điều phối trận đấu — bám theo diễn biến trận Bạch Đằng năm 938
    /// (docs/PLAN-Gameplay-BamSu-TD.md, bản 2026-10-23).
    ///
    ///   Planting -> Rising -> Running -> BossPhase -> GreatEbb -> Won | Lost
    ///
    ///  · Planting: nước cạn, bãi cọc cắm sẵn (PrePlant) trồi lên trong phim đóng cọc
    ///    (StakeCinematic, 2026-10-27 — người chơi không tự cắm nữa). Hết phim triều tự lên.
    ///  · Rising: nước dâng phủ cọc trong TideProfile.floodRiseSeconds giây.
    ///  · Running: 7 đợt. Mực nước theo từng đợt (WaveData.tideAtEnd): triều rút DẦN
    ///    từ đợt 6, cọc trồi theo dải và mạnh dần. Lần đầu cọc lộ: phục binh lau sậy bật dậy.
    ///  · BossPhase: đợt 8 thả liên tục tới khi kỳ hạm chìm. Nước kiệt đúng lúc kỳ hạm
    ///    tới vùng hợp lưu (WaveRunner.ScriptedTideLevel theo tiến độ kỳ hạm).
    ///  · GreatEbb: kỳ hạm MẮC CỌC (Flagship.TrappedOnStakes) — mất giáp, Tổng phản
    ///    công ùa ra. Không còn đồng hồ nước rút cố định.
    ///
    /// THẮNG: kỳ hạm hết máu sau khi mắc cọc → phim chìm (FlagshipSinkCinematic) → CompleteFinale.
    /// THUA: hết cờ, hoặc kỳ hạm tới đài chỉ huy (luồng nó không có cọc giữ lại).
    /// Hạm đội KHÔNG quay đầu (docs/PLAN-NuocRut-KhongThaoChay.md).
    /// </summary>
    public sealed class MatchDirector : MonoBehaviour
    {
        public static MatchDirector Instance { get; private set; }

        /// <summary>Khung hình một đoạn phim vừa kết thúc / bị bỏ qua — cú bấm ấy đã dùng để bỏ qua.</summary>
        public static int CinematicEndedFrame { get; private set; } = -1;

        public static void MarkCinematicEnded() => CinematicEndedFrame = Time.frameCount;

        /// <summary>Đang chiếu phim (HUD ẩn, camera bị chiếm), hoặc phim vừa bị bỏ qua trong khung hình này.</summary>
        public static bool CinematicBusy =>
            (LureCinematic.Current != null && LureCinematic.Current.Playing)
            || (FlagshipSinkCinematic.Current != null && FlagshipSinkCinematic.Current.Playing)
            || (CounterattackCinematic.Current != null && CounterattackCinematic.Current.Playing)
            || (StakeCinematic.Current != null && StakeCinematic.Current.Playing)
            || StoryPlaying
            || CinematicEndedFrame == Time.frameCount;

        /// <summary>Phim tranh kể sử đang chiếu (BachDang.UI.StoryPlayer tự báo — lớp UI nằm trên lớp này).</summary>
        public static bool StoryPlaying;

        /// <summary>Bỏ qua phim tranh ngay (bot chơi thử) — StoryPlayer đọc.</summary>
        public static bool StoryAutoSkip;

        /// <summary>
        /// Phím tắt gameplay (quân lệnh, cắm cọc…) không được làm gì: menu / màn kết
        /// thúc đang đè, đang chiếu phim, hoặc trận đã phân thắng thua.
        /// </summary>
        public static bool InputLocked =>
            GameSpeed.Held || CinematicBusy || (Instance != null && (Instance.IsOver || Instance.finale));

        [SerializeField] WaveRunner waves;
        [SerializeField] EconomySystem economy;

        [Header("Pha cắm cọc")]
        [Tooltip("Bật (bám sử): trận mở đầu lúc nước cạn, bãi cọc cắm sẵn trồi lên trong phim đóng cọc " +
                 "rồi triều lên.\nTắt: bãi cọc Perlin cắm sẵn, vào thẳng đợt 1 như bản cũ.")]
        [SerializeField] bool plantingPhase = true;

        [Tooltip("Luật cũ (captureMode của kỳ hạm): bắt được Hoằng Tháo thì chờ bấy nhiêu giây rồi báo THẮNG.")]
        [Min(0f)][SerializeField] float captureWinDelay = 2.5f;

        bool finale;
        float finaleTimer;

        [Tooltip("Phim kỳ hạm chìm không báo xong trong bấy nhiêu giây (giờ thật) thì tự kết trận.")]
        [Min(5f)][SerializeField] float finaleFailsafe = 25f;

        /// <summary>Kỳ hạm đang chìm (phim kết trận) — mọi điều kiện thua tạm dừng.</summary>
        public bool InFinale => finale;

        [Header("Diễn tập — đợt 1")]
        [Tooltip("Trong đợt đầu, cho nước rút ngắn một lần khi thuyền đầu tiên vào " +
                 "bãi cọc. TẮT mặc định (2026-09-25).")]
        [SerializeField] bool rehearsalEnabled = false;

        public bool RehearsalEnabled => rehearsalEnabled;

        [Min(1f)][SerializeField] float rehearsalMaxWait = 15f;
        [SerializeField] float rehearsalFall = 1.5f;
        [SerializeField] float rehearsalHold = 4f;
        [SerializeField] float rehearsalRise = 3f;
        [Range(0f, 0.35f)][SerializeField] float rehearsalLevel = 0.1f;

        [Tooltip("Luật cũ (allowFrontlineDefeat của kỳ hạm): bị bắn hết máu khi chưa mắc cọc thì " +
                 "chờ bấy nhiêu giây rồi báo THẮNG.")]
        [Min(0f)][SerializeField] float defeatWinDelay = 2.5f;

        float defeatTimer = -1f;
        float captureTimer = -1f;
        float riseTimer = -1f;
        bool flagshipBreached;
        bool ambushSignalled;

        /// <summary>Hiệu lệnh phục kích đã phát (triều rút lần đầu) — phục binh dựng sau đó bật dậy ngay.</summary>
        public bool AmbushSignalled => ambushSignalled;
        bool unguardedChecked;
        bool prePlanted;
        StakeField field;

        public MatchState State { get; private set; } = MatchState.Preparing;

        /// <summary>Trận đã phân thắng thua.</summary>
        public bool IsOver => State == MatchState.Won || State == MatchState.Lost;
        public WaveRunner Waves => waves;
        public bool PlantingPhase => plantingPhase;

        public event Action<MatchState> StateChanged;

        /// <summary>Số thuyền từng bị bãi cọc xé (sa bẫy).</summary>
        public int TrappedCount => field != null ? field.TrappedCount : 0;

        /// <summary>Luật cũ (captureMode): kỳ hạm đang mắc cọc chờ bắt (null nếu chưa).</summary>
        public Flagship WreckedFlagship { get; private set; }

        /// <summary>Luật cũ (captureMode): bắt được Hoằng Tháo sau bấy nhiêu giây kể từ lúc mắc cọc.</summary>
        public float CaptureSeconds { get; private set; } = -1f;

        /// <summary>Giây còn lại tới đầu đợt 8 — "NƯỚC KIỆT SAU" trên đồng hồ.</summary>
        public float SecondsUntilLowWater =>
            State == MatchState.Running && waves != null ? waves.SecondsUntilBossWave : 0f;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // Trước mọi Start: bãi cọc dựng lưới ở Start của nó, và phải biết trước
            // là lòng sông để trống cho người chơi cắm hay cắm sẵn theo Perlin.
            field = UnityEngine.Object.FindFirstObjectByType<StakeField>();
            if (field != null) field.autoLayout = !plantingPhase;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            if (waves == null) waves = UnityEngine.Object.FindFirstObjectByType<WaveRunner>();
            if (economy == null) economy = UnityEngine.Object.FindFirstObjectByType<EconomySystem>();
            if (field == null) field = StakeField.Existing;

            if (waves == null)
            {
                Debug.LogError("[MatchDirector] Không có WaveRunner, trận đấu không chạy được.", this);
                return;
            }

            waves.WaveStarted += OnWaveStarted;

            // Đoạn phim khiêu chiến trước đợt 1 — tự gắn nếu cảnh chưa có.
            if (UnityEngine.Object.FindFirstObjectByType<LureCinematic>() == null)
                gameObject.AddComponent<LureCinematic>();
            // Doanh trại tặng đầu trận — thuyền khiêu chiến về nhập vào đây.
            if (UnityEngine.Object.FindFirstObjectByType<StarterBarracks>() == null)
                gameObject.AddComponent<StarterBarracks>();

            // Con nước kịch bản: mực nước theo từng đợt.
            var tide = TideSystem.Instance;
            if (tide != null) tide.SetScript(() => waves.ScriptedTideLevel(tide.Profile));

            if (plantingPhase)
            {
                // Nước cạn: bãi cọc cắm ở Update đầu tiên (lưới bãi cọc dựng ở Start của nó), rồi chiếu phim.
                tide?.HoldLow();
                SetState(MatchState.Planting);
                return;
            }

            SetState(MatchState.Running);
            waves.Begin();
        }

        /// <summary>
        /// Bãi cọc cắm sẵn (2026-10-27): cách bot cắm — 70% quanh chỗ hạm đội đợt 8 nằm lúc nước
        /// rút (EbbForecast), 30% dọc luồng kỳ hạm — và luôn có cọc ở Ô Nước Kiệt, chỗ kỳ hạm mắc.
        /// Tất định, trận nào cũng như nhau. Rồi chiếu phim đóng cọc; không chiếu được thì triều lên ngay.
        /// </summary>
        void PrePlant()
        {
            prePlanted = true;
            if (field != null)
            {
                field.AutoPlant(1f, 0.7f);
                if (!LowWaterCellStaked()) StakeLowWaterCell();
            }

            var cine = StakeCinematic.Current;
            if (cine == null) cine = gameObject.AddComponent<StakeCinematic>();
            if (!cine.Play(field, waves.RiverRoute, waves.LowWaterCellPosition)) FinishPlanting(force: true);
        }

        /// <summary>Cắm kín các ô sông trong bán kính Ô Nước Kiệt.</summary>
        void StakeLowWaterCell()
        {
            var grid = GridManager.Instance;
            if (grid == null) return;
            var centre = grid.WorldToCell(waves.LowWaterCellPosition);
            int r = Mathf.CeilToInt(lowWaterCellRadius);
            for (int y = -r; y <= r; y++)
            for (int x = -r; x <= r; x++)
            {
                if (x * x + y * y > lowWaterCellRadius * lowWaterCellRadius) continue;
                var c = new Vector2Int(centre.x + x, centre.y + y);
                if (grid.GetTile(c) == TileType.River) field.ForcePlant(c);
            }
        }

        /// <summary>
        /// Triều lên: khoá bãi cọc, nước dâng phủ cọc, rồi vào hồi I. Phim đóng cọc gọi khi sang
        /// cảnh triều lên. Gọi lại khi không ở pha cắm cọc thì không làm gì.
        ///
        /// Không <paramref name="force"/> thì vẫn đòi luồng kỳ hạm có cọc (<see cref="FlagshipLaneGuarded"/>)
        /// — bãi cắm sẵn luôn qua cổng này.
        /// </summary>
        public bool FinishPlanting(bool force = false)
        {
            if (State != MatchState.Planting) return false;
            if (!force && !FlagshipLaneGuarded()) return false;

            if (field != null) field.PlantingOpen = false;

            var tide = TideSystem.Instance;
            float seconds = tide != null && tide.Profile != null ? tide.Profile.floodRiseSeconds : 0f;
            tide?.ReleaseLow(seconds);

            riseTimer = seconds;
            SetState(MatchState.Rising);
            if (riseTimer <= 0f) BeginWaves();
            return true;
        }

        void BeginWaves()
        {
            riseTimer = -1f;
            SetState(MatchState.Running);
            if (pendingJump >= 0) { JumpNow(pendingJump); pendingJump = -1; }
            else waves.Begin();
        }

        int pendingJump = -1;

        /// <summary>
        /// Phím demo (DebugControls F8): tua thẳng tới đợt <paramref name="index"/> (0-based).
        /// Còn đang chiếu phim đóng cọc / triều lên thì hẹn lại, vào lịch là tua ngay.
        /// Đợt kỳ hạm đã tới, đang phản công hay trận đã xong thì không làm gì.
        /// </summary>
        /// <returns>false nếu không tua được.</returns>
        public bool DemoJumpTo(int index)
        {
            if (waves == null || IsOver || finale) return false;
            if (State == MatchState.BossPhase || State == MatchState.GreatEbb) return false;
            if (State == MatchState.Planting || State == MatchState.Rising || State == MatchState.Preparing)
            {
                pendingJump = index;
                return true;
            }
            JumpNow(index);
            return true;
        }

        void JumpNow(int index)
        {
            // Phim khiêu chiến chỉ dành cho đợt 1 — tua qua thì bỏ, doanh trại tặng tự thả thuyền.
            var lure = LureCinematic.Current;
            if (lure != null) lure.Cancel();

            // Giặc của các đợt bị bỏ qua (cả chiếc còn ngoài biển) rút khỏi bàn cờ.
            var ships = UnityEngine.Object.FindObjectsByType<EnemyShip>(FindObjectsSortMode.None);
            for (int i = 0; i < ships.Length; i++)
                if (ships[i] != null && ships[i].Flagship == null) ships[i].Retire();

            waves.BeginAt(index);
            Debug.Log($"[MatchDirector] DEMO — tua tới đợt {index + 1}.");
        }

        void OnEnable()
        {
            Flagship.Breached += OnFlagshipBreached;
            Flagship.Defeated += OnFlagshipDefeated;
            Flagship.Wrecked += OnFlagshipWrecked;
            Flagship.Captured += OnFlagshipCaptured;
            Flagship.Sinking += OnFlagshipSinking;
            Flagship.TrappedOnStakes += OnFlagshipTrapped;
        }

        void OnDisable()
        {
            Flagship.Breached -= OnFlagshipBreached;
            Flagship.Defeated -= OnFlagshipDefeated;
            Flagship.Wrecked -= OnFlagshipWrecked;
            Flagship.Captured -= OnFlagshipCaptured;
            Flagship.Sinking -= OnFlagshipSinking;
            Flagship.TrappedOnStakes -= OnFlagshipTrapped;

            if (waves == null) return;
            waves.WaveStarted -= OnWaveStarted;
        }

        // Kỳ hạm tới đài chỉ huy: thua — trừ khi theo luật cũ nó đã bị đánh bại.
        void OnFlagshipBreached(Flagship f)
        {
            if (f != null && (f.IsDefeated || f.IsCaptured || f.IsSinking)) return;
            flagshipBreached = true;
        }

        void OnFlagshipDefeated(Flagship _)
        {
            if (IsOver) return;
            if (defeatTimer < 0f) defeatTimer = defeatWinDelay;
        }

        void OnFlagshipWrecked(Flagship f)
        {
            WreckedFlagship = f;
            // Không máu: không lia camera (2026-10-23) — phim duy nhất là phim chìm.
            if (f != null && f.NoHealth) return;
            CameraDirector.Focus(f != null ? f.transform.position : Vector3.zero);
        }

        /// <summary>
        /// Kỳ hạm mắc cọc: TỔNG PHẢN CÔNG. Sử chép nước triều rút, thuyền giặc mắc
        /// cọc, Ngô Quyền tung quân ra đánh. Không còn đồng hồ đếm — đúng lúc nó mắc.
        /// </summary>
        void OnFlagshipTrapped(Flagship f)
        {
            if (IsOver || State == MatchState.GreatEbb) return;
            SetState(MatchState.GreatEbb);
            LaunchCounterattack(f);
            if (!ambushSignalled) SignalAmbush();
        }

        /// <summary>
        /// Ban Tổng phản công (một lần) và chiếu phim của nó (2026-10-26, người dùng yêu cầu —
        /// thay luật "không lia camera" 2026-10-23). Kỳ hạm chưa rõ thì tìm chiếc đang mắc / còn sống.
        /// </summary>
        void LaunchCounterattack(Flagship f)
        {
            if (!Counterattack.Instance.Launch() || finale) return;
            if (f == null)
            {
                var all = Flagship.Active;
                for (int i = 0; i < all.Count; i++)
                    if (all[i] != null && !all[i].IsSinking) { f = all[i]; break; }
            }
            var cine = CounterattackCinematic.Current;
            if (cine == null) cine = gameObject.AddComponent<CounterattackCinematic>();
            cine.Play(f, waves != null ? waves.LowWaterCellPosition : Vector3.zero);
        }

        /// <summary>
        /// Kỳ hạm hết máu giữa bãi cọc (Flagship.Sinking): bật phim kết trận. Từ giờ
        /// không còn điều kiện thua nào — phim báo xong qua CompleteFinale.
        /// </summary>
        void OnFlagshipSinking(Flagship f)
        {
            if (IsOver || finale) return;
            finale = true;
            finaleTimer = 0f;
            if (f != null && f.NoHealth) CaptureSeconds = f.SecondsSinceWrecked;
            GameAudio.Play(Sfx.Victory);
            // Thắng đã định: thôi thả quân, không thì tàu đợt 8 lọt qua trừ cờ trong lúc chiếu phim.
            if (waves != null) waves.Stop();

            var counterFilm = CounterattackCinematic.Current;
            if (counterFilm != null) counterFilm.Stop();   // phim chìm giành camera
            var cine = FlagshipSinkCinematic.Current;
            if (cine == null) cine = gameObject.AddComponent<FlagshipSinkCinematic>();
            cine.Play(f);
        }

        /// <summary>
        /// Phim kỳ hạm chìm đã xong (hoặc bị bỏ qua): giặc còn lại tan, báo THẮNG.
        /// </summary>
        public void CompleteFinale()
        {
            if (IsOver) return;
            finale = false;

            var ships = UnityEngine.Object.FindObjectsByType<EnemyShip>(FindObjectsSortMode.None);
            for (int i = 0; i < ships.Length; i++)
                if (ships[i] != null && ships[i].enabled && ships[i].Flagship == null) ships[i].Retire();

            SetState(MatchState.Won);
        }

        void OnFlagshipCaptured(Flagship f)
        {
            if (IsOver) return;
            CaptureSeconds = f != null ? f.SecondsSinceWrecked : 0f;
            captureTimer = captureWinDelay;
            GameAudio.Play(Sfx.Victory);
            if (f != null) f.Scuttle();   // Hoằng Tháo bị giết; kỳ hạm chìm giữa bãi cọc
        }

        void OnWaveStarted(int index, WaveData wave)
        {
            if (wave != null && wave.isBossWave) SetState(MatchState.BossPhase);
            if (index == 0 && rehearsalEnabled) StartCoroutine(Rehearsal());
        }

        System.Collections.IEnumerator Rehearsal()
        {
            float waited = 0f;

            while (waited < rehearsalMaxWait)
            {
                if (State != MatchState.Running) yield break;
                if (ShipOverStakes()) break;

                waited += Time.deltaTime;
                yield return null;
            }

            TideSystem.Instance?.TriggerRehearsalEbb(
                rehearsalFall, rehearsalHold, rehearsalRise, rehearsalLevel);
        }

        static bool ShipOverStakes()
        {
            var stakes = StakeField.Existing;
            if (stakes == null) return false;

            var ships = EnemyRegistry.Active;
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship != null && ship.IsAlive && stakes.HasStakeAt(ship.transform.position))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Phím thử T (DebugControls): giả như kỳ hạm vừa mắc cọc — vào Tổng phản công ngay.
        /// </summary>
        /// <returns>false nếu chưa vào trận, đã phản công, hoặc trận đã xong.</returns>
        public bool BeginGreatEbb()
        {
            if (State == MatchState.GreatEbb || IsOver
                || State == MatchState.Planting || State == MatchState.Rising)
                return false;
            OnFlagshipTrapped(null);
            return true;
        }

        /// <summary>
        /// Hiệu lệnh phục kích: phục binh lau sậy bật dậy LẦN LƯỢT theo dải, cùng
        /// nhịp với cọc lộ — gần cửa sông trước, thượng nguồn sau. Gọi lần đầu khi
        /// triều rút tới mức dải cọc đầu tiên lộ ra (đợt 6).
        /// </summary>
        void SignalAmbush()
        {
            ambushSignalled = true;
            var tide = TideSystem.Instance;
            float spread = tide != null && tide.Profile != null ? tide.Profile.greatEbbFall : 8f;
            var route = waves != null ? waves.RiverRoute : null;

            var towers = TowerRegistry.Active;
            for (int i = 0; i < towers.Count; i++)
            {
                var t = towers[i];
                if (t == null || !t.IsAmbush || t.AmbushStruck) continue;
                float progress = route != null ? NearestProgress(route, t.transform.position) : 0f;
                t.RevealAmbush(progress * spread);
            }
            Debug.Log("[MatchDirector] Triều rút — cọc trồi, phục binh lau sậy bật dậy.");
        }

        static float NearestProgress(SplineContainer route, Vector3 point, int samples = 64)
        {
            float best = float.PositiveInfinity, bestT = 0f;
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                Vector3 p = route.EvaluatePosition(t);
                p.y = point.y;
                float d = (p - point).sqrMagnitude;
                if (d < best) { best = d; bestT = t; }
            }
            return bestT;
        }

        void Update()
        {
            if (IsOver) return;

            // Phim kỳ hạm chìm: thắng đã định, chỉ chờ phim. Không xét thua.
            if (finale)
            {
                finaleTimer += Time.unscaledDeltaTime;
                if (finaleTimer >= finaleFailsafe)
                {
                    // Qua phim để nó trả camera và tốc độ phim — gọi thẳng CompleteFinale thì
                    // game giữ mãi tốc độ chậm của phim và camera kẹt ở cận cảnh.
                    var film = FlagshipSinkCinematic.Current;
                    if (film != null && film.Playing) film.Skip();
                    else CompleteFinale();
                }
                return;
            }

            if (State == MatchState.Rising)
            {
                riseTimer -= Time.deltaTime;
                if (riseTimer <= 0f) BeginWaves();
                return;
            }
            if (State == MatchState.Planting)
            {
                if (!prePlanted && (field == null || field.Built)) PrePlant();
                return;
            }

            // Luật cũ (captureMode): đã bắt được Hoằng Tháo, chỉ chờ hết nhịp.
            if (captureTimer >= 0f)
            {
                captureTimer -= Time.deltaTime;
                if (captureTimer <= 0f) SetState(MatchState.Won);
                return;
            }

            // Luật cũ: kỳ hạm bị bắn hết máu khi chưa mắc cọc và rút quân.
            if (defeatTimer >= 0f)
            {
                defeatTimer -= Time.deltaTime;
                if (defeatTimer <= 0f) SetState(MatchState.Won);
                return;
            }

            if (flagshipBreached || (economy != null && economy.OutOfFlags))
            {
                Lose(flagshipBreached ? LoseReason.FlagshipBreached : LoseReason.FlagsOut);
                return;
            }

            // Lần đầu cọc lộ ra (triều rút tới dải đầu tiên): phục binh bật dậy.
            var tide = TideSystem.Instance;
            if (!ambushSignalled && tide != null && !tide.IsHoldingLow && tide.StakesActive) SignalAmbush();

            // Nước kiệt về mực cắm cọc (kỳ hạm tới điểm nước kiệt, 2026-10-23): thủy quân
            // mai phục xuất kích ngay, không chờ kỳ hạm mắc cọc.
            if (waves != null && waves.LowWaterReached && !Counterattack.HasLaunched)
            {
                LaunchCounterattack(null);
                if (!ambushSignalled) SignalAmbush();
            }

            // Kỳ hạm vừa vào sông: luồng phía trước nó có cọc không — báo ngay nếu không.
            if (!unguardedChecked && State == MatchState.BossPhase && FlagshipInRiver())
            {
                unguardedChecked = true;
                FlagshipUnguarded = ComputeFlagshipUnguarded();
                if (FlagshipUnguarded) Debug.Log("[MatchDirector] Kỳ hạm vào sông — không cọc nào kịp trồi trên luồng nó.");
            }
        }

        static bool FlagshipInRiver()
        {
            var flagships = Flagship.Active;
            for (int i = 0; i < flagships.Count; i++)
            {
                var f = flagships[i];
                if (f != null && f.Ship != null && f.Ship.IsAlive && !f.Ship.IsApproaching) return true;
            }
            return false;
        }

        /// <summary>Vì sao thua — màn tổng kết nói "lần sau…" theo lý do này.</summary>
        public LoseReason LoseReason { get; private set; } = LoseReason.None;

        void Lose(LoseReason reason)
        {
            LoseReason = reason;
            SetState(MatchState.Lost);
        }

        /// <summary>
        /// Luồng kỳ hạm, từ chỗ nó đang đứng trở lên, không có ô cọc nào KỊP TRỒI khi nó
        /// đi qua: nó sẽ không mắc cọc, nên không chìm được và sẽ tới đài chỉ huy — báo
        /// ngay khi nó vào sông.
        /// </summary>
        public bool FlagshipUnguarded { get; private set; }

        bool ComputeFlagshipUnguarded()
        {
            var flagships = Flagship.Active;
            for (int i = 0; i < flagships.Count; i++)
            {
                var f = flagships[i];
                if (f == null || f.Ship == null || !f.Ship.IsAlive || f.Ship.Route == null) continue;
                return !LaneTrapsFlagship(f.Ship.Route, f.Ship.PathProgress);
            }
            return false;
        }

        /// <summary>
        /// Bãi cọc hiện tại có làm kỳ hạm mắc cọc trên luồng của nó không (lạch giữa,
        /// WaveRunner.RiverRoute) — hỏi được từ pha cắm cọc, trước khi kỳ hạm tồn tại.
        /// "Xong — triều lên" hỏi đây để cảnh báo trước khi khoá bãi cọc.
        /// </summary>
        public bool FlagshipLaneGuarded() => LaneTrapsFlagship(waves != null ? waves.RiverRoute : null, 0f);

        [Tooltip("Kỳ hạm không máu: trong bán kính bấy nhiêu ô quanh Ô Nước Kiệt phải có cọc mới cho triều lên.")]
        [Min(0.5f)][SerializeField] float lowWaterCellRadius = 2.5f;

        /// <summary>Bán kính Ô Nước Kiệt (ô lưới) — vòng đánh dấu trên mặt sông dùng chung.</summary>
        public float LowWaterCellRadius => lowWaterCellRadius;

        /// <summary>Kỳ hạm không máu: quanh Ô Nước Kiệt có ít nhất một ô cọc — chỗ nó sẽ mắc.</summary>
        public bool LowWaterCellStaked()
        {
            var stakes = StakeField.Existing;
            var grid = GridManager.Instance;
            if (stakes == null || waves == null) return false;
            float cell = grid != null ? grid.CellSize : 1f;
            Vector3 centre = waves.LowWaterCellPosition;
            int r = Mathf.CeilToInt(lowWaterCellRadius);
            for (int y = -r; y <= r; y++)
            for (int x = -r; x <= r; x++)
            {
                if (x * x + y * y > lowWaterCellRadius * lowWaterCellRadius) continue;
                if (stakes.HasStakeAt(centre + new Vector3(x * cell, 0f, y * cell))) return true;
            }
            return false;
        }

        bool LaneTrapsFlagship(SplineContainer route, float from)
        {
            if (waves != null && waves.FlagshipHasNoHealth) return LowWaterCellStaked();
            var stakes = StakeField.Existing;
            var profile = TideSystem.Instance != null ? TideSystem.Instance.Profile : null;
            if (stakes == null || route == null) return false;
            if (profile == null || waves == null) return stakes.FirstStakeProgress(route, from) < 1f;
            return stakes.FirstBitingStakeProgress(route, from,
                       p => waves.PredictedFlagshipTide(p, profile), profile) < 1f;
        }

        /// <summary>Lạch giữa có ô cọc nào không (kể cả chỗ nước còn sâu, cọc không kịp trồi).</summary>
        public bool FlagshipLaneHasStakes()
        {
            var stakes = StakeField.Existing;
            var route = waves != null ? waves.RiverRoute : null;
            return stakes != null && route != null && stakes.FirstStakeProgress(route, 0f) < 1f;
        }

        void SetState(MatchState next)
        {
            if (State == next) return;
            State = next;
            // Phân thắng thua: ghim con nước TRƯỚC khi báo ra ngoài — màn tổng kết đọc nó.
            if (IsOver)
            {
                TideSystem.Instance?.FreezeLevel();
                if (waves != null) waves.Stop();   // vòng lặp đợt 8 không sinh tàu sau lưng bảng kết
            }
            StateChanged?.Invoke(State);

            switch (next)
            {
                case MatchState.Planting:
                    Debug.Log("[MatchDirector] Nước cạn — đóng cọc.");
                    break;
                case MatchState.Rising:
                    Debug.Log("[MatchDirector] Triều lên — cọc chìm.");
                    break;
                case MatchState.BossPhase:
                    Debug.Log("[MatchDirector] Đợt 8 — Hoằng Tháo dẫn hạm đội vào sông.");
                    break;
                case MatchState.GreatEbb:
                    Debug.Log("[MatchDirector] KỲ HẠM MẮC CỌC — TỔNG PHẢN CÔNG.");
                    break;
                case MatchState.Won:
                    Debug.Log("[MatchDirector] THẮNG — Hoằng Tháo tử trận, hạm đội Nam Hán tan trên sông Bạch Đằng.");
                    break;
                case MatchState.Lost:
                    Debug.Log("[MatchDirector] THUA.");
                    break;
            }
        }
    }
}
