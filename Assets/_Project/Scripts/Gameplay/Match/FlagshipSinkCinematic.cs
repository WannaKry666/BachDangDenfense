using BachDang.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Đoạn phim kết trận: kỳ hạm Hoằng Tháo chìm giữa bãi cọc (Hồi III bản
    /// 2026-10-22). Sử chép quân ta bắt được Hoằng Tháo và giết đi.
    ///
    /// Bật khi kỳ hạm gục (Flagship.Sinking — hết máu
    /// sau khi đã mắc cọc). Chạy theo GIỜ THẬT, game chậm lại còn slowScale:
    ///   0–2.5 s   camera lao tới kỳ hạm mắc cọc, lửa bốc, thuyền ta áp mạn
    ///   2.5–5.5 s cận cảnh: cờ soái đổ, Hoằng Tháo trúng tên
    ///   5.5–8.5 s thân thuyền nghiêng rồi chìm (Scuttle → SinkingWreck)
    ///   8.5–10 s  kéo lên toàn cảnh sông
    /// rồi MatchDirector.CompleteFinale báo THẮNG. Bấm Enter, Esc hay chuột trái là bỏ
    /// qua: nhảy thẳng tới kỳ hạm chìm và bảng thắng.
    /// </summary>
    public sealed class FlagshipSinkCinematic : MonoBehaviour
    {
        public static FlagshipSinkCinematic Current { get; private set; }

        [SerializeField] float shotClose = 2.5f;
        [SerializeField] float shotFlag = 3f;
        [SerializeField] float shotSink = 3f;
        [SerializeField] float shotWide = 1.5f;
        [SerializeField] float skipGrace = 0.4f;

        [Tooltip("Game chậm lại còn bấy nhiêu trong lúc chiếu — thuyền khác vẫn động, không đứng hình.")]
        [Range(0.05f, 1f)][SerializeField] float slowScale = 0.4f;

        [Header("Camera")]
        [SerializeField] float pitch = 34f;
        [SerializeField] float distance = 20f;
        [SerializeField] float blend = 0.7f;

        /// <summary>Bỏ qua phim ngay (bot chơi thử, chạy không người xem).</summary>
        public static bool AutoSkip;

        /// <summary>Đang chiếu.</summary>
        public bool Playing { get; private set; }

        /// <summary>Chú thích hiện tại (đã dịch) — CinematicOverlay đọc.</summary>
        public string Caption { get; private set; } = "";

        Flagship target;
        CameraRig rig;
        float clock;
        bool scuttled;
        Quaternion baseRot;
        Vector3 lastAt;
        float tilt;
        int spoken;   // số cảnh đã đọc lời

        // Mỗi cảnh có lời dài ít nhất bằng lời thuyết minh của nó (Narration).
        float t1, t2, t3, t4;

        float Total => t4;

        void Awake() => Current = this;

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        public void Play(Flagship flagship)
        {
            target = flagship;
            rig = Object.FindFirstObjectByType<CameraRig>();
            if (target == null || AutoSkip) { Finish(); return; }

            clock = 0f;
            spoken = 0;
            t1 = Mathf.Max(shotClose, Narration.Length("sink_01") + 0.3f);
            t2 = t1 + Mathf.Max(shotFlag, Narration.Length("sink_02") + 0.3f);
            t3 = t2 + shotSink;
            t4 = t3 + Mathf.Max(shotWide, Narration.Length("sink_03") + 0.5f);
            scuttled = false;
            mastBroken = false;
            tilt = 0f;
            baseRot = target.transform.rotation;
            Playing = true;
            lastAt = target.transform.position;
            GameSpeed.SetCinematicScale(GameSpeed.Speed * slowScale);
            // Chỉ để có lửa (ShipVfx): kỳ hạm đã thôi nhận sát thương từ lúc gục.
            BurningStatus.Apply(target.gameObject, 0.01f, Total + 5f, this);
            Debug.Log("[FlagshipSinkCinematic] Kỳ hạm Hoằng Tháo gục — phim kết trận.");
        }

        void Update()
        {
            if (!Playing) return;

            // Menu tạm dừng / người chơi tự dừng: phim đứng theo, không chạy hết sau lưng menu.
            if (Time.timeScale == 0f) return;

            clock += Time.unscaledDeltaTime;
            if (clock > skipGrace && CinematicSkip.Pressed()) { Finish(); return; }
            if (clock >= Total) { Finish(); return; }

            // Xác tàu tự huỷ khi chìm xong (SinkingWreck) — giữ khung ở chỗ nó chìm, đừng lia về gốc bản đồ.
            if (target != null) lastAt = target.transform.position;
            Vector3 at = lastAt;

            if (clock < t1)
            {
                Speak(1, "sink_01");
                Lean(6f);
                Frame(at, pitch, distance * 1.2f);
                return;
            }
            if (clock < t2)
            {
                // Cột buồm soái gãy — một lần, lúc vào cảnh.
                if (!mastBroken) { mastBroken = true; GameAudio.Play(Sfx.ShipSink, 1f); GameAudio.Play(Sfx.MeleeClash, 0.6f); }
                Speak(2, "sink_02");
                Lean(16f);
                Frame(at, pitch - 8f, distance * 0.75f);
                return;
            }
            if (clock < t3)
            {
                Caption = "";
                if (!scuttled) Scuttle();   // SinkingWreck lo phần chìm, máu về 0 → Flagship.Sunk
                Frame(at, pitch - 4f, distance * 0.9f);
                return;
            }

            Speak(4, "sink_03");
            Frame(at, pitch + 18f, distance * 2.2f);
        }

        /// <summary>Vào cảnh thứ <paramref name="shot"/>: đọc lời một lần, giữ phụ đề.</summary>
        void Speak(int shot, string id)
        {
            if (spoken >= shot) return;
            spoken = shot;
            Caption = Narration.Text(id);
            Narration.Say(id);
        }

        /// <summary>Kỳ hạm nghiêng dần về một mạn trước khi chìm.</summary>
        void Lean(float degrees)
        {
            if (target == null || scuttled) return;
            tilt = Mathf.MoveTowards(tilt, degrees, 12f * Time.unscaledDeltaTime);
            target.transform.rotation = baseRot * Quaternion.Euler(0f, 0f, tilt);
        }

        void Frame(Vector3 at, float p, float d)
        {
            if (rig != null) rig.BeginCinematic(at, p, d, blend);
        }

        void Scuttle()
        {
            scuttled = true;
            if (target != null) target.Scuttle();
            GameAudio.Play(Sfx.Splash, 1f);
            GameAudio.Play(Sfx.ShipSink, 0.8f);
        }

        bool mastBroken;

        /// <summary>Kết phim ngay (MatchDirector hết giờ dự phòng): trả camera, tốc độ, rồi báo THẮNG.</summary>
        public void Skip()
        {
            if (Playing) Finish();
        }

        void Finish()
        {
            if (Playing) Narration.Stop();
            Playing = false;
            Caption = "";
            if (!scuttled) Scuttle();
            if (rig != null) rig.EndCinematic(0.8f);
            GameSpeed.SetCinematicScale(null);
            MatchDirector.MarkCinematicEnded();
            MatchDirector.Instance?.CompleteFinale();
        }
    }
}
