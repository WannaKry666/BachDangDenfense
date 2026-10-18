using BachDang.Core;
using UnityEngine;

namespace BachDang.UI
{
    /// <summary>
    /// Thanh máu nổi trên đầu địch, dựng bằng hai mảnh hình học chứ không phải Canvas.
    ///
    /// Một Canvas world-space cho mỗi con thuyền là quá đắt: có lúc hơn chục
    /// đơn vị trên bản đồ, mà mỗi Canvas là một lần dựng lại lưới UI. Hai quad
    /// với vật liệu unlit thì chỉ là hai lần vẽ, và xoay theo camera bằng một
    /// phép gán góc.
    ///
    /// ẨN KHI CÒN ĐẦY MÁU. Hạm đội mười mấy chiếc mà chiếc nào cũng đeo thanh
    /// xanh thì bản đồ thành cái bảng biểu. Chỉ hiện khi đã ăn đòn — lúc đó
    /// thông tin mới có giá trị.
    /// </summary>
    public sealed class HealthBar : MonoBehaviour
    {
        [SerializeField] Health health;
        [SerializeField] Transform pivot;
        [SerializeField] Transform fill;
        [SerializeField] Renderer fillRenderer;

        [Tooltip("Cao hơn đỉnh thân bao nhiêu.")]
        [SerializeField] float headroom = 0.5f;

        [Header("Màu")]
        [SerializeField] Color healthy = new(0.45f, 0.72f, 0.38f);
        [SerializeField] Color hurt = new(0.85f, 0.68f, 0.24f);
        [SerializeField] Color critical = new(0.82f, 0.28f, 0.22f);

        Camera view;
        MaterialPropertyBlock block;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        float fullWidth;
        float topY;

        void Awake()
        {
            if (health == null) health = GetComponent<Health>();
            if (pivot == null || fill == null) { enabled = false; return; }

            block = new MaterialPropertyBlock();
            fullWidth = fill.localScale.x;

            // Đo chiều cao thân MỘT LẦN lúc khởi tạo. Đo mỗi khung hình thì
            // thanh máu nhấp nhô theo sóng của ShipBob.
            topY = MeasureTop();
        }

        void OnEnable() => view = Camera.main;

        void LateUpdate()
        {
            if (view == null) view = Camera.main;
            if (view == null) return;

            // Tìm muộn: WaveRunner có thể gắn Health SAU khi Awake chạy xong,
            // với những prefab chưa khai báo sẵn.
            if (health == null)
            {
                health = GetComponent<Health>();
                if (health == null) return;
            }

            float ratio = health.Normalized;
            bool show = health.IsAlive && ratio < 0.999f;

            if (pivot.gameObject.activeSelf != show) pivot.gameObject.SetActive(show);
            if (!show) return;

            pivot.position = transform.position + Vector3.up * topY;
            pivot.rotation = view.transform.rotation;

            var scale = fill.localScale;
            scale.x = fullWidth * ratio;
            fill.localScale = scale;

            // Neo mép trái: co từ giữa thì thanh máu teo về tâm, mắt đọc ra
            // "nhỏ lại" chứ không ra "vơi đi".
            fill.localPosition = new Vector3(-(fullWidth - scale.x) * 0.5f, 0f, 0f);

            if (fillRenderer == null) return;
            fillRenderer.GetPropertyBlock(block);
            block.SetColor(BaseColorId, ratio > 0.6f ? healthy : ratio > 0.3f ? hurt : critical);
            fillRenderer.SetPropertyBlock(block);
        }

        float MeasureTop()
        {
            var renderers = GetComponentsInChildren<Renderer>();
            float best = 0f;

            foreach (var renderer in renderers)
            {
                if (renderer.transform.IsChildOf(pivot)) continue;
                best = Mathf.Max(best, renderer.bounds.max.y - transform.position.y);
            }

            return best + headroom;
        }
    }
}
