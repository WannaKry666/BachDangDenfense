using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Công trình vừa dựng / vừa nâng cấp nảy lên một nhịp: phồng quá cỡ một
    /// chút rồi về đúng cỡ. Không có nó, công trình hiện ra cái bụp như bị
    /// dán vào cảnh, và người chơi bấm nâng cấp xong phải dò xem có gì đổi không.
    ///
    /// Chạy theo giờ thật: người chơi tạm dừng (Space) vẫn xây được, và cú nảy
    /// vẫn phải thấy. Tự gỡ mình khi xong.
    /// </summary>
    public sealed class BuildPop : MonoBehaviour
    {
        const float Duration = 0.38f;

        Vector3 baseScale;
        float elapsed;

        /// <summary>Cho <paramref name="target"/> nảy. Đang nảy thì chạy lại từ đầu.</summary>
        public static void Play(GameObject target)
        {
            if (target == null) return;
            var pop = target.GetComponent<BuildPop>();
            if (pop != null) { pop.elapsed = 0f; return; }
            target.AddComponent<BuildPop>();
        }

        void Awake() => baseScale = transform.localScale;

        void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / Duration);

            // 0.7 → 1.08 → 1: phồng nhanh, lắng chậm.
            float s = t < 0.55f
                ? Mathf.Lerp(0.7f, 1.08f, Mathf.SmoothStep(0f, 1f, t / 0.55f))
                : Mathf.Lerp(1.08f, 1f, Mathf.SmoothStep(0f, 1f, (t - 0.55f) / 0.45f));
            transform.localScale = baseScale * s;

            if (t >= 1f)
            {
                transform.localScale = baseScale;
                Destroy(this);
            }
        }
    }
}
