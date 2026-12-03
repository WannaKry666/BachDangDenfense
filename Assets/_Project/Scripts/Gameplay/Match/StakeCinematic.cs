using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Phim đóng cọc mở màn (2026-10-27, người dùng yêu cầu: "thay vì để người chơi cắm cọc thì cọc
    /// được cắm sẵn, có animation"). Bãi cọc MatchDirector cắm sẵn trồi lên theo từng cụm lúc nước cạn,
    /// rồi triều lên phủ kín — thay cho pha người chơi tự cắm.
    ///
    /// Chạy theo GIỜ THẬT trong pha Planting (chưa có thuyền nào):
    ///   cảnh 1  máy bám lần lượt từng cụm dọc luồng, cụm trồi lên theo nhịp đóng (cc_01)
    ///   cảnh 2  cận Ô Nước Kiệt — nơi cọc chặn kỳ hạm (không lời)
    ///   cảnh 3  lùi rộng, triều lên che kín bãi cọc (không lời) — MatchDirector.FinishPlanting
    /// Bấm Enter, Esc hay chuột trái là bỏ qua: cọc về chỗ ngay, triều vẫn lên.
    /// </summary>
    public sealed class StakeCinematic : MonoBehaviour
    {
        public static StakeCinematic Current { get; private set; }

        /// <summary>Bỏ qua phim ngay (bot chơi thử, chạy không người xem).</summary>
        public static bool AutoSkip;

        [SerializeField] int groupCount = 5;
        [Tooltip("Giây giữa lúc hai cụm liền nhau bắt đầu trồi.")]
        [SerializeField] float groupStagger = 1.3f;
        [Tooltip("Mỗi cụm trồi bằng bấy nhiêu nhịp đóng.")]
        [Range(1, 5)][SerializeField] int strikes = 3;
        [SerializeField] float strikeSeconds = 0.28f;
        [Tooltip("Cụm cọc bắt đầu sâu hơn chỗ thật bấy nhiêu mét.")]
        [SerializeField] float sunkDepth = 1.4f;
        [SerializeField] float shotCell = 3f;
        [SerializeField] float shotWide = 3f;
        [SerializeField] float skipGrace = 0.4f;

        [Header("Camera")]
        [SerializeField] float pitch = 50f;
        [SerializeField] float distance = 30f;
        [Tooltip("Blend khi máy bám cụm cọc — ngắn hơn nhịp cụm (groupStagger), không thì máy tụt lại sau.")]
        [SerializeField] float followBlend = 0.6f;
        [SerializeField] float shotBlend = 1.4f;

        public bool Playing { get; private set; }

        /// <summary>Chú thích hiện tại (đã dịch) — CinematicOverlay đọc.</summary>
        public string Caption { get; private set; } = "";

        CameraRig rig;
        StakeField field;
        List<StakeField.RiseGroup> groups;
        int[] struck;            // số nhịp đã đóng của từng cụm
        Vector3 cellAt;
        float clock;
        float t1, t2, t3;
        int spoken;
        bool flooded;

        void Awake() => Current = this;

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        /// <summary>Chiếu phim. Trả về false khi không chiếu (AutoSkip, chưa có bãi cọc) — tự cho triều lên.</summary>
        public bool Play(StakeField stakes, UnityEngine.Splines.SplineContainer route, Vector3 lowWaterCell)
        {
            if (Playing) return true;
            field = stakes;
            cellAt = lowWaterCell;
            if (AutoSkip || field == null) return false;

            groups = field.BuildRiseGroups(groupCount, route);
            if (groups.Count == 0) { field.EndShowcase(); return false; }

            struck = new int[groups.Count];
            for (int i = 0; i < groups.Count; i++) SetSink(i, 0f);

            rig = Object.FindFirstObjectByType<CameraRig>();
            clock = 0f;
            spoken = 0;
            flooded = false;
            float rising = RiseStart(groups.Count - 1) + strikes * strikeSeconds + 0.6f;
            t1 = Mathf.Max(rising - 1.2f, Narration.Length("cc_01") + 0.3f);
            // Cảnh 2, 3 không lời (2026-10-27, người dùng bỏ cc_02/cc_03) — chỉ hình.
            t2 = t1 + shotCell;
            t3 = t2 + shotWide;
            Playing = true;
            Debug.Log("[StakeCinematic] Đóng cọc — phim.");
            return true;
        }

        float RiseStart(int group) => 0.5f + group * groupStagger;

        void Update()
        {
            if (!Playing) return;
            if (Time.timeScale == 0f) return;   // menu tạm dừng

            // Kẹp bước: khung giật lúc vừa nạp cảnh (hay dừng editor) không được nhảy cóc qua cả cảnh.
            clock += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // AutoSkip bật giữa phim (bot khởi động sau khi cảnh đã nạp): dừng ngay.
            if (AutoSkip || (clock > skipGrace && CinematicSkip.Pressed()) || clock >= t3) { Finish(); return; }

            AnimateGroups();

            if (clock < t1)
            {
                Speak(1, "cc_01");
                // Giây đầu: cắt gần như thẳng tới cụm đầu — đừng để khán giả nhìn bờ đất lúc máy còn trôi tới.
                Frame(FollowPoint(), pitch, distance, clock < 0.5f ? 0.15f : followBlend);
                return;
            }
            if (clock < t2)
            {
                Caption = "";
                Frame(cellAt, pitch - 6f, distance * 0.7f, shotBlend);
                return;
            }

            if (!flooded) Flood();
            float k = Mathf.Clamp01((clock - t2) / Mathf.Max(0.1f, t3 - t2));
            Frame(cellAt, pitch + 6f + 4f * k, distance * Mathf.Lerp(1.2f, 1.45f, k), shotBlend);
        }

        /// <summary>Cụm đang trồi (hoặc vừa trồi) — máy bám theo nó dọc luồng.</summary>
        Vector3 FollowPoint()
        {
            int g = Mathf.Clamp(Mathf.FloorToInt((clock - 0.5f) / groupStagger), 0, groups.Count - 1);
            float k = Mathf.Clamp01((clock - RiseStart(g)) / groupStagger);
            var next = groups[Mathf.Min(g + 1, groups.Count - 1)].Centre;
            return Vector3.Lerp(groups[g].Centre, next, Mathf.SmoothStep(0f, 1f, k) * 0.5f);
        }

        /// <summary>
        /// Mỗi cụm lún từ dưới lòng sông lên theo <see cref="strikes"/> nhịp đóng: mỗi nhịp vọt
        /// nhanh rồi khựng lại (ease-out), như vồ nện đầu cọc — kèm bụi nước và tiếng gỗ.
        /// </summary>
        void AnimateGroups()
        {
            for (int g = 0; g < groups.Count; g++)
            {
                float local = clock - RiseStart(g);
                if (local < 0f) continue;

                float beats = local / strikeSeconds;
                int beat = Mathf.Min(strikes, Mathf.FloorToInt(beats));
                if (beat >= strikes) { SetSink(g, 1f); Strike(g, strikes); continue; }

                float within = 1f - Mathf.Pow(1f - (beats - beat), 3f);
                SetSink(g, (beat + within) / strikes);
                Strike(g, beat + 1);
            }
        }

        /// <summary>Đặt cụm ở <paramref name="raised"/> (0 = còn chìm sâu, 1 = đúng chỗ thật).</summary>
        void SetSink(int g, float raised)
        {
            var root = groups[g].Root;
            if (root != null) root.localPosition = new Vector3(0f, -sunkDepth * (1f - raised), 0f);
        }

        /// <summary>Đủ <paramref name="beat"/> nhịp thì đóng nhịp kế: bụi nước ở vài ô, một tiếng gỗ.</summary>
        void Strike(int g, int beat)
        {
            if (struck[g] >= beat) return;
            struck[g] = beat;

            var spots = groups[g].Spots;
            var tide = TideSystem.Instance;
            float waterY = tide != null ? tide.WaterY : 0f;
            int splashes = Mathf.Min(3, spots.Count);
            for (int i = 0; i < splashes; i++)
            {
                var p = spots[(beat * 7 + i * 13 + g) % spots.Count];
                ImpactVfx.Play(i == 0 ? ImpactKind.StakeStrike : ImpactKind.WaterSplash,
                               new Vector3(p.x, waterY, p.z));
            }
            GameAudio.Play(Sfx.StakeStrike, 0.55f);
        }

        /// <summary>Hết cảnh cọc: trả bãi thật, cho triều lên (MatchDirector chuyển sang Rising).</summary>
        void Flood()
        {
            flooded = true;
            for (int g = 0; g < groups.Count; g++) SetSink(g, 1f);
            if (field != null) field.EndShowcase();
            if (MatchDirector.Instance != null) MatchDirector.Instance.FinishPlanting(force: true);
        }

        void Speak(int shot, string id)
        {
            if (spoken >= shot) return;
            spoken = shot;
            Caption = Narration.Text(id);
            Narration.Say(id);
        }

        void Frame(Vector3 at, float p, float d, float blendTime)
        {
            if (rig != null) rig.BeginCinematic(at, p, d, blendTime);
        }

        void Finish()
        {
            if (!flooded) Flood();
            if (rig != null) rig.EndCinematic(1.6f);
            Playing = false;
            Caption = "";
            Narration.Stop();
            MatchDirector.MarkCinematicEnded();
        }
    }
}
