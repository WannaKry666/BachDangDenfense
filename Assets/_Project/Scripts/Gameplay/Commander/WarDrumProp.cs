using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Trống trận đặt cạnh soái kỳ. Ra Trống thúc quân thì trống đập theo nhịp
    /// suốt thời gian buff, và sóng trống (<see cref="WarDrumVfx"/>) lan ra từ đây.
    ///
    /// Chỉ là hình: luật buff nằm ở <see cref="WarDrumAbility"/>. Trong cảnh chỉ
    /// có một trống (<see cref="Current"/>).
    /// </summary>
    public sealed class WarDrumProp : MonoBehaviour
    {
        public static WarDrumProp Current { get; private set; }

        [Tooltip("Phần hình của trống — phồng lên mỗi tiếng trống.")]
        [SerializeField] Transform model;

        Vector3 restScale = Vector3.one;
        float beatLeft;
        float age;

        void Awake() => Current = this;

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        void Start()
        {
            FireLauncher.SnapToGround(transform);
            if (model != null) restScale = model.localScale;
        }

        /// <summary>Đập trống trong <paramref name="duration"/> giây.</summary>
        public void Beat(float duration)
        {
            if (beatLeft <= 0f) age = 0f;
            beatLeft = Mathf.Max(beatLeft, duration);
            DrumRallyAura.Attach(this, duration);
        }

        void Update()
        {
            if (beatLeft <= 0f || model == null) return;
            beatLeft -= Time.deltaTime;
            age += Time.deltaTime;

            // Cùng nhịp với hào quang trên tháp: phồng mạnh lúc dùi rơi rồi xẹp dần.
            float phase = Mathf.Repeat(age, DrumRallyAura.BeatPeriod) / DrumRallyAura.BeatPeriod;
            float thump = beatLeft > 0f ? Mathf.Exp(-phase * 7f) : 0f;
            model.localScale = Vector3.Scale(restScale, new Vector3(1f + 0.07f * thump, 1f - 0.05f * thump, 1f + 0.07f * thump));
        }
    }
}
