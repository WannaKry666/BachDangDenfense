using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Đẩy mực nước xuống shader.
    ///
    /// Shader BachDang/WetLine cần biết mặt nước đang ở cao độ nào để vẽ vệt
    /// ướt trên cọc. Đặt làm biến TOÀN CỤC chứ không phải thuộc tính từng vật
    /// liệu: cọc, bờ, thân thuyền đều phải khớp cùng một mực nước, mà đi cập
    /// nhật từng vật liệu thì sớm muộn cũng sót một cái rồi lệch.
    ///
    /// Chạy cả ngoài play mode để chỉnh vật liệu trong Scene view thấy ngay.
    /// </summary>
    [ExecuteAlways]
    public sealed class TideShaderBridge : MonoBehaviour
    {
        static readonly int WaterYId = Shader.PropertyToID("_TideWaterY");
        static readonly int TideFlowId = Shader.PropertyToID("_TideFlow");

        // Dòng chảy mặt nước (BachDang/Water): sông luôn có dòng xuôi ra biển; triều
        // lên đủ nhanh thì nước bị đẩy ngược vào, triều rút thì xuôi mạnh hơn.
        const float BaseFlow = 0.45f, RateGain = 25f;
        float lastY = float.NaN, flow = BaseFlow;

        void LateUpdate()
        {
            var tide = TideSystem.Instance;
            if (tide == null) return;

            float y = tide.WaterY;
            Shader.SetGlobalFloat(WaterYId, y);

            float dt = Application.isPlaying ? Time.deltaTime : 0f;
            float target = BaseFlow;
            if (dt > 0f && !float.IsNaN(lastY))
                target = Mathf.Clamp(BaseFlow - (y - lastY) / dt * RateGain, -0.7f, 1.2f);
            lastY = y;
            flow = dt > 0f ? Mathf.Lerp(flow, target, 1f - Mathf.Exp(-dt * 0.5f)) : target;
            Shader.SetGlobalFloat(TideFlowId, flow);
        }

        void OnDisable()
        {
            // Trả về 0 khi tắt, không thì vật liệu giữ mực nước cũ và cọc
            // trông như đang ướt vĩnh viễn ở một cao độ vô nghĩa.
            Shader.SetGlobalFloat(WaterYId, 0f);
            Shader.SetGlobalFloat(TideFlowId, 0f);
        }
    }
}
