using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Đoạn phim Tổng phản công (2026-10-26, người dùng yêu cầu): kỳ hạm vừa mắc cọc ở
    /// Ô Nước Kiệt, Ngô Quyền hạ lệnh, thủy quân thượng nguồn ùa ra, phục binh hai bờ bắn tên.
    ///
    /// Bật khi Counterattack.Launch thành công (MatchDirector.LaunchCounterattack). Chạy theo
    /// GIỜ THẬT, game chậm lại còn slowScale — thuyền vẫn động, không đứng hình:
    ///   cảnh 1  cận kỳ hạm mắc cọc giữa bãi cọc (ca_01)
    ///   cảnh 2  bám đầu đoàn thuyền phản công, trống trận; Ngô Quyền truyền lệnh hiện bằng KHUNG
    ///           THÔNG BÁO SỰ KIỆN có chân dung (Notice — CinematicOverlay vẽ), không chiếm cả màn (ca_02)
    ///   cảnh 3  lùi vừa phải ôm kỳ hạm và hai bờ, máy lướt chậm (ca_03)
    /// Mỗi cảnh dài ít nhất bằng lời đọc. Chuyển cảnh blend chậm (người dùng 2026-10-27: bản cũ
    /// lùi gấp đôi trong 0,7 s, camera "tự nhiên zoom rộng ra").
    /// rồi trả camera cho người chơi. Không kết trận — việc áp mạn còn ở phía trước.
    /// Bấm Enter, Esc hay chuột trái là bỏ qua.
    /// </summary>
    public sealed class CounterattackCinematic : MonoBehaviour
    {
        public static CounterattackCinematic Current { get; private set; }

        [SerializeField] float shotTrapped = 2.5f;
        [SerializeField] float shotFleet = 3f;
        [SerializeField] float shotWide = 2f;
        [SerializeField] float skipGrace = 0.4f;

        [Tooltip("Game chậm lại còn bấy nhiêu trong lúc chiếu — thuyền khác vẫn động, không đứng hình.")]
        [Range(0.05f, 1f)][SerializeField] float slowScale = 0.4f;

        [Header("Camera")]
        [SerializeField] float pitch = 34f;
        [SerializeField] float distance = 20f;
        [SerializeField] float blend = 0.7f;
        [Tooltip("Blend khi chuyển sang cảnh 2 / 3 — chậm, máy lướt chứ không giật.")]
        [SerializeField] float shotBlend = 1.8f;

        /// <summary>Bỏ qua phim ngay (bot chơi thử, chạy không người xem).</summary>
        public static bool AutoSkip;

        /// <summary>Đang chiếu.</summary>
        public bool Playing { get; private set; }

        /// <summary>Chú thích hiện tại (đã dịch) — CinematicOverlay đọc.</summary>
        public string Caption { get; private set; } = "";

        /// <summary>
        /// Khung thông báo sự kiện đang hiện (id lời trong Narration; "" = không có). CinematicOverlay
        /// vẽ chân dung <see cref="NoticePortrait"/> + tên <see cref="NoticeSpeaker"/> + câu, thay cho dải chú thích.
        /// </summary>
        public string Notice { get; private set; } = "";
        public const string NoticeSpeaker = "NGÔ QUYỀN";
        /// <summary>Tranh lấy chân dung (Resources/Story) và vùng cắt uv (x, y, w, h).</summary>
        public const string NoticePortrait = "ca_cmd";
        public static readonly Rect NoticePortraitUv = new(0.12f, 0.46f, 0.34f, 0.52f);

        CameraRig rig;
        Flagship target;
        Vector3 trapAt;
        float clock;
        bool drummed;
        int spoken;   // số cảnh đã đọc lời

        // Mỗi cảnh dài ít nhất bằng lời thuyết minh của nó (Narration) — không cắt lời giữa câu.
        float t1, t2, t3;

        float Total => t3;

        void Awake() => Current = this;

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        /// <param name="flagship">Kỳ hạm vừa mắc cọc; null thì quay Ô Nước Kiệt (<paramref name="fallback"/>).</param>
        public void Play(Flagship flagship, Vector3 fallback)
        {
            if (AutoSkip || Playing) return;
            target = flagship;
            trapAt = flagship != null ? flagship.transform.position : fallback;
            rig = Object.FindFirstObjectByType<CameraRig>();
            clock = 0f;
            drummed = false;
            spoken = 0;
            t1 = Mathf.Max(shotTrapped, Narration.Length("ca_01") + 0.3f);
            t2 = t1 + Mathf.Max(shotFleet, Narration.Length("ca_02") + 0.3f);
            t3 = t2 + Mathf.Max(shotWide, Narration.Length("ca_03") + 0.3f);
            Playing = true;
            Notice = "";
            // Chậm tuyệt đối, không nhân tốc độ tua: ở ×4 bản cũ chạy game ×1,6 — áp mạn xong trước khi
            // phim hết, phim chìm cắt ngang cảnh phục binh.
            GameSpeed.SetCinematicScale(slowScale);
            Debug.Log("[CounterattackCinematic] Tổng phản công — phim.");
        }

        /// <summary>Nhường chỗ (phim chìm bắt đầu khi phim này còn chạy).</summary>
        public void Stop()
        {
            if (!Playing) return;
            Playing = false;
            Caption = "";
            Notice = "";
            Narration.Stop();
            GameSpeed.SetCinematicScale(null);
            MatchDirector.MarkCinematicEnded();
        }

        void Update()
        {
            if (!Playing) return;

            // Menu tạm dừng / người chơi tự dừng: phim đứng theo.
            if (Time.timeScale == 0f) return;

            clock += Time.unscaledDeltaTime;
            if ((clock > skipGrace && CinematicSkip.Pressed()) || clock >= Total) { Finish(); return; }

            if (target != null) trapAt = target.transform.position;

            if (clock < t1)
            {
                Speak(1, "ca_01");
                Frame(trapAt, pitch - 6f, distance * 0.8f, blend);
                return;
            }
            if (clock < t2)
            {
                if (!drummed) { drummed = true; GameAudio.Play(Sfx.WaveStart, 1f); }
                // Lệnh của Ngô Quyền: khung thông báo có chân dung, dải chú thích để trống.
                if (spoken < 2) { Speak(2, "ca_02"); Caption = ""; Notice = "ca_02"; }
                // Giữa kỳ hạm và đầu đoàn thuyền: thấy cả thuyền ta ùa tới lẫn mục tiêu, không lia vọt ra mép bản đồ.
                Frame(Vector3.Lerp(trapAt, FleetHead(), 0.55f), pitch + 4f, distance * 1.15f, shotBlend);
                return;
            }

            if (spoken < 3) { Notice = ""; Speak(3, "ca_03"); }
            // Lùi vừa phải và lướt chậm qua bãi cọc — bản cũ lùi gấp đôi + ngẩng 18° trong 0,7 s.
            float k = Mathf.Clamp01((clock - t2) / Mathf.Max(0.1f, t3 - t2));
            Frame(trapAt, pitch + 8f + 4f * k, distance * Mathf.Lerp(1.2f, 1.4f, k), shotBlend);
        }

        /// <summary>Vào cảnh thứ <paramref name="shot"/>: đọc lời một lần, giữ phụ đề.</summary>
        void Speak(int shot, string id)
        {
            if (spoken >= shot) return;
            spoken = shot;
            Caption = Narration.Text(id);
            Narration.Say(id);
        }

        /// <summary>Chiếc phản công đi đầu; chưa có thì chỗ đoàn thuyền xuất phát.</summary>
        Vector3 FleetHead()
        {
            var ca = Counterattack.Instance;
            var lead = ca.Lead;
            if (lead != null) return lead.transform.position;
            return ca.LaunchPoint(trapAt);
        }

        void Frame(Vector3 at, float p, float d, float blendTime)
        {
            if (rig != null) rig.BeginCinematic(at, p, d, blendTime);
        }

        void Finish()
        {
            // Trả camera chậm — về chỗ người chơi để bằng một cú lướt, không giật.
            if (rig != null) rig.EndCinematic(1.6f);
            Stop();
        }
    }
}
