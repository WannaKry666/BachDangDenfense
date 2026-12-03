using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Máy phóng vò lửa — cỗ máy bắn đối trọng dựng sẵn trên bờ, phục vụ Hỏa công.
    ///
    /// Không phải tháp: không xây, không bán, không tự bắn. Mỗi lần ra Hỏa công,
    /// máy ngả ra sau lấy đà rồi bật tới, ném một loạt vò dầu cháy
    /// (<see cref="FirePotVolleyVfx"/>) tới vùng người chơi chỉ — bất kể xa gần.
    /// To và chi tiết hơn tháp để nhìn ra ngay đây là thứ của quân lệnh.
    ///
    /// Trong cảnh chỉ có một máy (<see cref="Current"/>). Dựng bằng menu
    /// "Bach Dang/Quan lenh/Dung may phong vo lua + trong tran".
    /// </summary>
    public sealed class FireLauncher : MonoBehaviour
    {
        public static FireLauncher Current { get; private set; }

        [SerializeField] GameObject potPrefab;
        [Tooltip("Phần hình của máy — ngả ra sau rồi bật tới lúc ném.")]
        [SerializeField] Transform model;
        [SerializeField, Min(1)] int pots = 5;
        [Tooltip("Giây lấy đà trước khi vò rời máy.")]
        [SerializeField, Min(0f)] float windup = 0.4f;
        [Tooltip("Chỗ vò rời máy, tính theo phần chiều cao máy.")]
        [SerializeField, Range(0.3f, 1.3f)] float releaseHeight = 1.05f;

        const float BackTilt = -5f;
        const float ForwardTilt = 7f;
        const float SettleSeconds = 1.4f;

        Quaternion restRotation = Quaternion.identity;
        float height = 6f;
        float kickAge = -1f;
        bool released;

        void Awake() => Current = this;

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        void Start()
        {
            SnapToGround(transform);
            if (model != null) restRotation = model.localRotation;

            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                height = Mathf.Max(1f, b.max.y - transform.position.y);
            }
        }

        /// <summary>
        /// Ném một loạt vò lửa vào vùng bán kính <paramref name="radius"/> quanh
        /// <paramref name="centre"/>. Trả về số giây tới lúc vò giữa chạm nước.
        /// </summary>
        public float Launch(Vector3 centre, float radius)
        {
            kickAge = 0f;
            released = false;
            Vector3 from = transform.position + Vector3.up * (height * releaseHeight);
            return FirePotVolleyVfx.Spawn(potPrefab, from, centre, radius, pots, windup);
        }

        void Update()
        {
            if (kickAge < 0f) return;
            kickAge += Time.deltaTime;

            if (!released && kickAge >= windup)
            {
                released = true;
                GameAudio.Play(Sfx.CatapultShot);
            }

            // Ngả ra sau lấy đà, bật mạnh tới lúc nhả, rồi lắc tắt dần về chỗ cũ.
            float tilt;
            if (kickAge < windup) tilt = BackTilt * Mathf.SmoothStep(0f, 1f, kickAge / windup);
            else
            {
                float t = kickAge - windup;
                if (t >= SettleSeconds) { tilt = 0f; kickAge = -1f; }
                else tilt = ForwardTilt * Mathf.Exp(-t * 3.5f) * Mathf.Cos(t * 11f);
            }
            if (model != null) model.localRotation = restRotation * Quaternion.Euler(tilt, 0f, 0f);
        }

        /// <summary>Đặt vật lên mặt đất (collider "Mat Dat" chỉ có lúc chơi).</summary>
        internal static void SnapToGround(Transform t)
        {
            var origin = t.position + Vector3.up * 60f;
            float best = float.MaxValue;
            Vector3 point = t.position;
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(t)) continue;
                if (hit.distance < best) { best = hit.distance; point = hit.point; }
            }
            if (best < float.MaxValue) t.position = point;
        }
    }
}
