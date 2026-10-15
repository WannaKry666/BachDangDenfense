using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BachDang.Gameplay.Environment
{
    /// <summary>
    /// Biến shader toàn cục cho môi trường: gió và mực triều cao.
    ///
    /// Mực nước HIỆN TẠI đã có TideShaderBridge đẩy (_TideWaterY). Ở đây chỉ
    /// thêm mực triều cao — ranh giới "bãi bồi ngày nào cũng ngập", để bùn và
    /// chân đá dưới mức đó luôn ẩm dù nước đang lên hay xuống.
    ///
    /// Gió: hướng cố định (gió chướng từ biển thổi vào, hướng Tây), cường độ
    /// dao động chậm theo cơn giật. Cây cỏ đọc chung một giá trị nên nghiêng
    /// cùng một phía — thứ làm cảnh thấy "có gió" chứ không chỉ "cây rung".
    /// </summary>
    [ExecuteAlways]
    public sealed class EnvironmentGlobals : MonoBehaviour
    {
        static readonly int HighTideId = Shader.PropertyToID("_EnvHighTideY");
        static readonly int WindId = Shader.PropertyToID("_EnvWind");
        static readonly int FocusId = Shader.PropertyToID("_EnvFocus");

        [Tooltip("Bán kính vùng làm mờ cây che tầm nhìn khi camera gần / xa nhất.")]
        public Vector2 occluderRadius = new(4.5f, 11f);

        [Tooltip("Cao độ mặt nước khi triều cao nhất (khớp TideProfile.waterYAtHigh).")]
        public float highTideY = 0f;

        [Tooltip("Hướng gió trên mặt đất (XZ). Mặc định từ biển (Đông) thổi vào.")]
        public Vector2 windDirection = new(-1f, 0.25f);
        [Range(0f, 2f)] public float windStrength = 0.8f;
        [Range(0.1f, 3f)] public float windSpeed = 1f;
        [Tooltip("Biên độ cơn giật (0 = gió đều).")]
        [Range(0f, 1f)] public float gustiness = 0.35f;

        [Tooltip("Tốc độ trôi bóng mây (đơn vị/giây) theo hướng gió. Cần cookie trên nắng.")]
        public float cloudDrift = 1.6f;

        [Header("Sương theo độ cao camera")]
        [Tooltip("Camera càng cao thì sương càng mỏng: zoom xa nhìn trận cho rõ, hạ thấp thì giữ sương chân trời.")]
        public Vector2 fogFadeHeight = new(25f, 120f);
        [Tooltip("Tỉ lệ mật độ sương còn lại khi camera ở độ cao trên.")]
        [Range(0f, 1f)] public float fogAtHeight = 0.3f;

        UniversalAdditionalLightData sunData;
        float baseFogDensity = -1f;

        void OnEnable() => Push();

        void OnDisable()
        {
            // Trả mật độ gốc: không để giá trị đã giảm dính vào cảnh sau khi thoát Play.
            if (baseFogDensity >= 0f) RenderSettings.fogDensity = baseFogDensity;
            baseFogDensity = -1f;
        }

        void Update()
        {
            Push();
            DriftClouds();
            FadeFogWithHeight();
        }

        void FadeFogWithHeight()
        {
            if (!Application.isPlaying || !RenderSettings.fog) return;
            if (baseFogDensity < 0f) baseFogDensity = RenderSettings.fogDensity;
            var cam = Camera.main;
            if (cam == null) return;
            float t = Mathf.InverseLerp(fogFadeHeight.x, fogFadeHeight.y, cam.transform.position.y);
            RenderSettings.fogDensity = baseFogDensity * Mathf.Lerp(1f, fogAtHeight, t * t * (3f - 2f * t));
        }

        void DriftClouds()
        {
            if (!Application.isPlaying) return;
            if (sunData == null)
            {
                var sun = RenderSettings.sun;
                if (sun == null || sun.cookie == null || !sun.TryGetComponent(out sunData)) return;
            }
            Vector2 d = windDirection.sqrMagnitude > 1e-4f ? windDirection.normalized : Vector2.left;
            sunData.lightCookieOffset += d * (cloudDrift * Time.deltaTime);
        }

        void Push()
        {
            var tide = BachDang.Core.TideSystem.Instance;
            float high = tide != null && tide.Profile != null ? tide.Profile.waterYAtHigh : highTideY;
            Shader.SetGlobalFloat(HighTideId, high);

            float t = Application.isPlaying ? Time.time : (float)(System.DateTime.Now.TimeOfDay.TotalSeconds % 3600.0);
            float gust = 1f + gustiness * (Mathf.PerlinNoise(t * 0.07f, 0.3f) * 2f - 1f);
            Vector2 d = windDirection.sqrMagnitude > 1e-4f ? windDirection.normalized : Vector2.left;
            Shader.SetGlobalVector(WindId, new Vector4(d.x, d.y, windStrength * gust, windSpeed));

            // Điểm camera chơi đang nhìn: giao tia giữa khung hình với mặt nước y = 0.
            var cam = Camera.main;
            if (cam != null && cam.transform.forward.y < -0.05f)
            {
                var o = cam.transform.position; var f = cam.transform.forward;
                float dist = -o.y / f.y;
                var focus = o + f * dist;
                float r = Mathf.Lerp(occluderRadius.x, occluderRadius.y, Mathf.InverseLerp(18f, 105f, dist));
                Shader.SetGlobalVector(FocusId, new Vector4(focus.x, focus.y, focus.z, r));
            }
            else Shader.SetGlobalVector(FocusId, Vector4.zero);
        }
    }
}
