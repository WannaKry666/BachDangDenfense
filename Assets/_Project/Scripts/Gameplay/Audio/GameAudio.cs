using UnityEngine;
using UnityEngine.SceneManagement;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Âm thanh của cả game: nhạc nền và tiếng hiệu ứng.
    ///
    /// Tự dựng khi game chạy, sống qua các cảnh, tự nạp kho tiếng từ
    /// Resources/GameAudioBank — cảnh không phải gắn gì. Cảnh trận đấu trước
    /// đây còn không có AudioListener, nên kể cả có tiếng cũng không ai nghe;
    /// lớp này gắn một cái vào camera nếu thiếu.
    ///
    /// Tiếng phát 2D, không định vị trong không gian. Camera nhìn cả khúc sông
    /// từ trên cao; tiếng 3D thì mọi thứ ngoài giữa màn hình đều nhỏ đi và
    /// người chơi mất luôn tiếng cọc đâm ở mép bản đồ — đúng thứ họ cần nghe.
    /// </summary>
    public sealed class GameAudio : MonoBehaviour
    {
        const string BankPath = "GameAudioBank";
        const int VoiceCount = 12;

        const string MasterKey = "BachDang.Volume.Master";
        const string MusicKey = "BachDang.Volume.Music";
        const string SfxKey = "BachDang.Volume.Sfx";
        const string AmbientKey = "BachDang.Volume.Ambient";

        static GameAudio instance;

        GameAudioBank bank;
        AudioSource music;
        AudioSource ambient;
        AudioSource narration;
        bool narrationPaused;
        float duck = 1f;
        bool inMatch;
        AudioSource[] voices;
        int nextVoice;
        readonly float[] lastPlayed = new float[System.Enum.GetValues(typeof(Sfx)).Length];

        float musicTarget = 1f;
        float musicPitchTarget = 1f;

        MatchDirector boundDirector;
        WaveRunner boundWaves;
        EconomySystem boundEconomy;
        CommanderAbilities boundAbilities;
        int lastFlags = -1;

        // ---- âm lượng: lưu qua các lần chơi, menu cài đặt đọc/ghi ở đây ----

        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(MasterKey, 1f);
            set { PlayerPrefs.SetFloat(MasterKey, Mathf.Clamp01(value)); ApplyVolumes(); }
        }

        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat(MusicKey, 1f);
            set { PlayerPrefs.SetFloat(MusicKey, Mathf.Clamp01(value)); ApplyVolumes(); }
        }

        public static float SfxVolume
        {
            get => PlayerPrefs.GetFloat(SfxKey, 1f);
            set { PlayerPrefs.SetFloat(SfxKey, Mathf.Clamp01(value)); ApplyVolumes(); }
        }

        public static float AmbientVolume
        {
            get => PlayerPrefs.GetFloat(AmbientKey, 1f);
            set { PlayerPrefs.SetFloat(AmbientKey, Mathf.Clamp01(value)); ApplyVolumes(); }
        }

        static void ApplyVolumes() => AudioListener.volume = MasterVolume;

        // ---- lời thuyết minh (Narration gọi): một nguồn riêng, nhạc hạ xuống khi đang đọc ----

        /// <summary>Nhạc còn bấy nhiêu phần trong lúc đọc thuyết minh.</summary>
        const float NarrationDuck = 0.35f;

        internal static bool NarrationPlaying =>
            instance != null && instance.narration != null && (instance.narration.isPlaying || instance.narrationPaused);

        internal static void ApplyNarrationVolume()
        {
            if (instance != null && instance.narration != null) instance.narration.volume = Narration.Volume;
        }

        /// <summary>Đọc <paramref name="clip"/> (null = thôi đọc). Câu mới cắt câu đang dở.</summary>
        internal static void PlayNarration(AudioClip clip)
        {
            if (instance == null || instance.narration == null) return;
            var n = instance.narration;
            n.Stop();
            instance.narrationPaused = false;
            if (clip == null || Narration.Volume <= 0f) return;
            n.clip = clip;
            n.volume = Narration.Volume;
            n.Play();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;

            var go = new GameObject("Am Thanh");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<GameAudio>();
        }

        void Awake()
        {
            bank = Resources.Load<GameAudioBank>(BankPath);

            music = gameObject.AddComponent<AudioSource>();
            music.loop = true;
            music.playOnAwake = false;
            music.spatialBlend = 0f;

            ambient = gameObject.AddComponent<AudioSource>();
            ambient.loop = true;
            ambient.playOnAwake = false;
            ambient.spatialBlend = 0f;
            ambient.volume = 0f;

            narration = gameObject.AddComponent<AudioSource>();
            narration.playOnAwake = false;
            narration.spatialBlend = 0f;

            voices = new AudioSource[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                var v = gameObject.AddComponent<AudioSource>();
                v.playOnAwake = false;
                v.spatialBlend = 0f;
                voices[i] = v;
            }

            for (int i = 0; i < lastPlayed.Length; i++) lastPlayed[i] = -10f;

            ApplyVolumes();
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Unbind();
            if (instance == this) instance = null;
        }

        /// <summary>Phát một tiếng hiệu ứng. Không có clip thì im lặng, không báo lỗi.</summary>
        public static void Play(Sfx id, float volumeScale = 1f)
        {
            if (instance != null) instance.PlayInternal(id, volumeScale);
        }

        void PlayInternal(Sfx id, float volumeScale)
        {
            if (bank == null) return;

            var entry = bank.Find(id);
            if (entry == null || entry.clips == null || entry.clips.Length == 0) return;

            int slot = (int)id;
            float now = Time.unscaledTime;
            if (now - lastPlayed[slot] < entry.minInterval) return;
            lastPlayed[slot] = now;

            var clip = entry.clips[Random.Range(0, entry.clips.Length)];
            if (clip == null) return;

            var voice = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;

            voice.pitch = 1f + Random.Range(-entry.pitchJitter, entry.pitchJitter);
            voice.PlayOneShot(clip, entry.volume * volumeScale * SfxVolume);
        }

        void Update()
        {
            if (music == null || bank == null) return;

            UpdateNarration();
            float blend = 1f - Mathf.Exp(-2.5f * Time.unscaledDeltaTime);
            duck = Mathf.Lerp(duck, NarrationPlaying ? NarrationDuck : 1f, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
            float target = bank.musicVolume * MusicVolume * musicTarget * duck;
            music.volume = Mathf.Lerp(music.volume, target, blend);
            music.pitch = Mathf.Lerp(music.pitch, musicPitchTarget, blend);

            if (ambient != null)
            {
                float ambientTarget = inMatch ? bank.ambientVolume * AmbientVolume : 0f;
                ambient.volume = Mathf.Lerp(ambient.volume, ambientTarget, blend);
                if (!inMatch && ambient.isPlaying && ambient.volume < 0.01f) ambient.Stop();
            }
        }

        /// <summary>Menu tạm dừng (timeScale 0): lời dừng theo phim, chạy tiếp khi game chạy lại.</summary>
        void UpdateNarration()
        {
            if (narration == null) return;
            bool hold = Narration.PausesWithGame && Time.timeScale == 0f;
            if (hold && narration.isPlaying) { narration.Pause(); narrationPaused = true; }
            else if (!hold && narrationPaused) { narration.UnPause(); narrationPaused = false; }
        }

        // ---- nối vào trận đấu ----

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureListener();
            Unbind();
            PlayNarration(null);   // lời cảnh cũ không đọc tràn sang cảnh mới

            musicTarget = 1f;
            musicPitchTarget = 1f;

            boundDirector = MatchDirector.Instance != null
                ? MatchDirector.Instance
                : Object.FindFirstObjectByType<MatchDirector>();

            // Không có MatchDirector là đang ở menu: nhạc menu (nếu có), không âm nền.
            inMatch = boundDirector != null;
            AudioClip opening = bank == null ? null
                : !inMatch && bank.musicMenu != null ? bank.musicMenu
                : bank.musicHold;
            StartMusic(opening);
            if (inMatch && bank != null && bank.ambientRiver != null && ambient != null)
            {
                ambient.clip = bank.ambientRiver;
                if (!ambient.isPlaying) ambient.Play();
            }
            if (boundDirector != null)
            {
                boundDirector.StateChanged += OnStateChanged;
                boundWaves = boundDirector.Waves != null
                    ? boundDirector.Waves
                    : Object.FindFirstObjectByType<WaveRunner>();
            }

            if (boundWaves != null) boundWaves.WaveStarted += OnWaveStarted;

            boundEconomy = Object.FindFirstObjectByType<EconomySystem>();
            if (boundEconomy != null)
            {
                lastFlags = -1;
                boundEconomy.FlagsChanged += OnFlagsChanged;
            }

            boundAbilities = Object.FindFirstObjectByType<CommanderAbilities>();
            if (boundAbilities != null)
            {
                boundAbilities.Cast += OnCast;
                boundAbilities.CastRejected += OnRejected;
            }
        }

        void Unbind()
        {
            if (boundDirector != null) boundDirector.StateChanged -= OnStateChanged;
            if (boundWaves != null) boundWaves.WaveStarted -= OnWaveStarted;
            if (boundEconomy != null) boundEconomy.FlagsChanged -= OnFlagsChanged;
            if (boundAbilities != null)
            {
                boundAbilities.Cast -= OnCast;
                boundAbilities.CastRejected -= OnRejected;
            }

            boundDirector = null;
            boundWaves = null;
            boundEconomy = null;
            boundAbilities = null;
        }

        static void EnsureListener()
        {
            if (Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length > 0) return;

            var cam = Camera.main;
            if (cam != null) cam.gameObject.AddComponent<AudioListener>();
        }

        void StartMusic(AudioClip clip)
        {
            if (music == null) return;
            if (clip == null) { music.Stop(); return; }
            if (music.clip == clip && music.isPlaying) return;

            music.clip = clip;
            music.volume = 0f;
            music.Play();
        }

        void OnStateChanged(MatchState state)
        {
            switch (state)
            {
                case MatchState.BossPhase:
                    if (bank != null && bank.musicBoss != null) StartMusic(bank.musicBoss);
                    break;

                case MatchState.GreatEbb:
                    PlayInternal(Sfx.GreatEbb, 1f);
                    if (bank != null && bank.musicEbb != null) StartMusic(bank.musicEbb);
                    else musicPitchTarget = 1.08f;   // không có nhạc riêng thì dồn nhịp
                    break;

                case MatchState.Won:
                    PlayInternal(Sfx.Victory, 1f);
                    musicTarget = 0.45f;
                    musicPitchTarget = 1f;
                    break;

                case MatchState.Lost:
                    PlayInternal(Sfx.Defeat, 1f);
                    musicTarget = 0.3f;
                    musicPitchTarget = 0.94f;
                    break;
            }
        }

        void OnWaveStarted(int index, WaveData wave) => PlayInternal(Sfx.WaveStart, 1f);

        void OnFlagsChanged(int flags)
        {
            if (lastFlags >= 0 && flags < lastFlags) PlayInternal(Sfx.FlagLost, 1f);
            lastFlags = flags;
        }

        void OnCast(int index) => PlayInternal(Sfx.AbilityCast, 1f);

        void OnRejected(int index, string reason) => PlayInternal(Sfx.Rejected, 0.7f);
    }
}
