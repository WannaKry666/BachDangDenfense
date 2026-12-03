using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Huy hiệu sao của màn kết thúc: ngôi sao nhiều cánh giữa mặt trống đồng
    /// Đông Sơn, có vòng viền bao quanh.
    ///
    /// Vẽ bằng lưới thay vì ký tự ★ (font Be Vietnam Pro không có glyph đó, TMP
    /// sẽ hiện ô vuông) và thay vì sprite (chưa có ảnh sao nào trong bộ da).
    /// Màu lấy từ <see cref="Graphic.color"/> như mọi Image.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DrumStar : MaskableGraphic
    {
        [Tooltip("Mặt trống Ngọc Lũ có sao 14 cánh.")]
        [Min(3)] public int points = 14;
        [Range(0.05f, 0.95f)] public float innerRatio = 0.42f;
        [Tooltip("Bán kính đầu cánh so với nửa cạnh khung — phần còn lại dành cho vòng viền.")]
        [Range(0.3f, 1f)] public float starRatio = 0.78f;
        [Range(0f, 0.3f)] public float ringWidth = 0.07f;

        const int RingSegments = 56;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            Vector2 c = r.center;
            float half = Mathf.Min(r.width, r.height) * 0.5f;
            Color32 col = color;

            // Sao: quạt tam giác quanh tâm, đầu cánh và chân cánh xen kẽ.
            float outer = half * starRatio, inner = outer * innerRatio;
            vh.AddVert(c, col, Vector2.zero);
            int n = points * 2;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.PI * 0.5f + i * Mathf.PI / points;
                float rad = (i & 1) == 0 ? outer : inner;
                vh.AddVert(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad, col, Vector2.zero);
            }
            for (int i = 0; i < n; i++)
                vh.AddTriangle(0, 1 + i, 1 + (i + 1) % n);

            // Vòng viền mặt trống.
            if (ringWidth <= 0f) return;
            int start = vh.currentVertCount;
            float ro = half, ri = half * (1f - ringWidth);
            for (int i = 0; i < RingSegments; i++)
            {
                float a = i * Mathf.PI * 2f / RingSegments;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                vh.AddVert(c + dir * ro, col, Vector2.zero);
                vh.AddVert(c + dir * ri, col, Vector2.zero);
            }
            for (int i = 0; i < RingSegments; i++)
            {
                int a0 = start + i * 2, a1 = start + (i + 1) % RingSegments * 2;
                vh.AddTriangle(a0, a1, a0 + 1);
                vh.AddTriangle(a1, a1 + 1, a0 + 1);
            }
        }
    }
}
