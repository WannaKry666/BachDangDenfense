using UnityEngine;

namespace BachDang.Gameplay.Environment
{
    /// <summary>
    /// Thuyền trang trí (hạm đội nền ngoài vịnh): nổi theo mặt nước và dập
    /// dềnh chậm. Không có va chạm, không có logic trận — chỉ để cảnh biển có
    /// "cả đoàn thuyền Nam Hán kéo tới" như concept.
    ///
    /// Thuyền lớn lắc chậm và ít hơn thuyền nhỏ (grounded/weighty): chu kỳ và
    /// biên độ tính theo chiều dài thân.
    /// </summary>
    public sealed class EnvDecorBob : MonoBehaviour
    {
        [Tooltip("Chiều dài thân (đơn vị) — thuyền dài lắc chậm hơn.")]
        public float hullLength = 6f;
        [Tooltip("Mớn nước: đáy thân chìm dưới mặt nước bấy nhiêu.")]
        public float draft = 0.35f;

        float phase;
        Quaternion baseRot;
        Vector3 origin;

        void OnEnable()
        {
            phase = (transform.position.x * 0.37f + transform.position.z * 0.21f) % 6.2831f;
            baseRot = transform.rotation;
            origin = transform.position;
        }

        void Update()
        {
            // Chỉ chạy trong Play: ngoài Play mà ghi transform thì mỗi lần nạp lại
            // script góc lắc bị cộng dồn vào góc gốc.
            float water = BachDang.Core.TideSystem.Instance != null ? BachDang.Core.TideSystem.Instance.WaterY : 0f;
            float t = Application.isPlaying ? Time.time : 0f;
            float k = 1f / Mathf.Sqrt(Mathf.Max(hullLength, 1f));
            float heave = Mathf.Sin(t * 1.3f * k * 2f + phase) * 0.08f;
            float roll = Mathf.Sin(t * 1.1f * k * 2f + phase * 1.7f) * 2.5f * k * 2f;
            float pitch = Mathf.Sin(t * 0.8f * k * 2f + phase * 0.6f) * 1.2f * k * 2f;

            // Không trôi tới: trận dài 8–9 phút thì đoàn thuyền nền sẽ lấn vào vùng chơi.
            var p = origin;
            p.y = water - draft + heave;
            transform.SetPositionAndRotation(p, baseRot * Quaternion.Euler(pitch, 0, roll));
        }
    }
}
