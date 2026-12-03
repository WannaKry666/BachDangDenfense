using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Vật liệu dựng bằng code cho mọi hiệu ứng: lửa, mảnh vỡ, bụi nước, vòng
    /// trên mặt đất.
    ///
    /// Dựng bằng code chứ không làm asset vì cả bộ hiệu ứng của game cũng dựng
    /// bằng code — một thư mục material chỉ để chứa bốn cái màu thì phiền hơn
    /// là được. Cái gì dựng một lần thì giữ lại trong trường tĩnh.
    /// </summary>
    public static class VfxMaterials
    {
        static Texture2D softDot;

        /// <summary>
        /// Vật liệu cho hạt. Cộng màu (additive) cho thứ phát sáng như lửa, tia
        /// lửa: nó phải sáng lên trên nền sông tối, pha thường thì chìm nghỉm
        /// vào màu nước. Còn lại pha alpha thường.
        /// </summary>
        public static Material Particle(Color color, bool additive)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                         ?? Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Sprites/Default");

            var material = new Material(shader);
            material.SetColor("_BaseColor", color);
            material.SetColor("_Color", color);

            // Chấm tròn mềm thay cho ô vuông mặc định: không có texture thì mỗi
            // hạt là một hình vuông sắc cạnh, nhìn ra ngay là đồ giả.
            material.SetTexture("_BaseMap", SoftDot);
            material.SetTexture("_MainTex", SoftDot);

            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", additive ? 2f : 0f);
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", additive
                ? (int)UnityEngine.Rendering.BlendMode.One
                : (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            // Sau mặt nước (BachDang/Water, hàng 3000). Cùng hàng thì Unity xếp theo
            // khoảng cách tâm vật, mà mặt nước phủ cả bản đồ nên hay được vẽ SAU —
            // đè mất lửa giữa lòng sông, chỉ còn khói đen trồi lên (2026-10-23).
            material.renderQueue = 3010;
            return material;
        }

        /// <summary>
        /// Vật liệu trong suốt không chịu ánh sáng, cho vòng tầm và vòng nguy
        /// hiểm vẽ trên mặt đất. Mỗi vòng nhận một bản riêng để tự đổi màu.
        /// </summary>
        public static Material Overlay(Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Sprites/Default");

            var material = new Material(shader);
            material.SetColor("_BaseColor", color);
            material.SetColor("_Color", color);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_Cull", 0f);
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = 3050;
            return material;
        }

        public static void SetColor(Material material, Color color)
        {
            if (material == null) return;
            material.SetColor("_BaseColor", color);
            material.SetColor("_Color", color);
        }

        /// <summary>Chấm tròn trắng, mờ dần ra mép.</summary>
        public static Texture2D SoftDot
        {
            get
            {
                if (softDot != null) return softDot;

                const int size = 32;
                softDot = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "SoftDot",
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave
                };

                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                    float a = Mathf.Clamp01(1f - d);
                    softDot.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }

                softDot.Apply();
                return softDot;
            }
        }
    }
}
