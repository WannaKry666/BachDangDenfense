using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Xác thuyền chìm dần: nghiêng sang một mạn, chúi mũi, rồi tụt xuống nước.
    ///
    /// Trước đây thuyền hết máu là Destroy ngay khung hình đó — mảnh vỡ bay lên
    /// từ chỗ trống không. Người chơi không kịp thấy thuyền NÀO vừa chìm, và
    /// cú đâm của bãi cọc — khoảnh khắc đáng xem nhất game — trôi qua mất.
    ///
    /// Gắn lên chính thuyền lúc nó chết. Mọi hệ thống khác đã bỏ qua nó (hết máu,
    /// rời EnemyRegistry), nên đây thuần là hình ảnh; xong thì tự Destroy.
    /// </summary>
    public sealed class SinkingWreck : MonoBehaviour
    {
        const float Duration = 2.6f;

        Vector3 startPosition;
        Quaternion startRotation;
        Quaternion endRotation;
        float depth;
        float elapsed;

        void Start()
        {
            startPosition = transform.position;
            startRotation = transform.rotation;

            // Lật về một mạn ngẫu nhiên, chúi nhẹ mũi hoặc đuôi — mười thuyền
            // chìm cùng một kiểu thì trông như máy.
            float roll = Random.Range(18f, 32f) * (Random.value < 0.5f ? -1f : 1f);
            float pitch = Random.Range(-12f, 12f);
            endRotation = startRotation * Quaternion.Euler(pitch, 0f, roll);

            depth = 1.5f;
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                depth = Mathf.Max(1f, bounds.size.y * 1.3f);
            }
        }

        void Update()
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Duration);

            // Nghiêng nhanh lúc đầu (nước tràn vào), tụt chậm rồi nhanh dần (mất nổi).
            float tilt = 1f - (1f - t) * (1f - t);
            float sink = t * t;

            transform.SetPositionAndRotation(
                startPosition + Vector3.down * (depth * sink),
                Quaternion.Slerp(startRotation, endRotation, tilt));

            if (t >= 1f) Destroy(gameObject);
        }
    }
}
