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

        void LateUpdate()
        {
            var tide = TideSystem.Instance;
            if (tide == null) return;

            Shader.SetGlobalFloat(WaterYId, tide.WaterY);
        }

        void OnDisable()
        {
            // Trả về 0 khi tắt, không thì vật liệu giữ mực nước cũ và cọc
            // trông như đang ướt vĩnh viễn ở một cao độ vô nghĩa.
            Shader.SetGlobalFloat(WaterYId, 0f);
        }
    }
}
