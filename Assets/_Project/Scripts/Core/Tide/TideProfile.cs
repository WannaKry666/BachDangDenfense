using UnityEngine;

namespace BachDang.Core
{
    /// <summary>
    /// Tham số chu kỳ triều. Để trong ScriptableObject để chỉnh cân bằng
    /// mà không phải chờ Unity biên dịch lại.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Tide Profile", fileName = "TideProfile")]
    public sealed class TideProfile : ScriptableObject
    {
        [Header("Chu kỳ")]
        [Tooltip("Độ dài một chu kỳ triều đầy đủ, tính bằng giây.")]
        [Min(1f)] public float cycleSeconds = 90f;

        [Tooltip("Vị trí bắt đầu trong chu kỳ, 0 = đỉnh triều.")]
        [Range(0f, 1f)] public float startPhase = 0f;

        [Header("Con nước kịch bản — một con nước cho cả trận")]
        [Tooltip("Bật: mực nước đi theo lịch đợt (3 hồi: triều lên → đỉnh triều → triều rút) " +
                 "thay vì dập dềnh theo chu kỳ. Xem docs/PLAN-Gameplay-BamSu-TD.md.")]
        public bool scripted = true;

        [Tooltip("Mực nước lúc cắm cọc trước trận — đủ cạn để thấy cả lòng sông. Được phép " +
                 "âm: mặt nước khi ấy thấp hơn waterYAtLow (TideSystem.WaterY không kẹp). " +
                 "Đừng để thấp hơn chân cọc (StakeField.stakeBaseY) hay lòng sông.")]
        [Range(-0.5f, 0.4f)] public float plantingLevel = 0.05f;

        [Tooltip("Bấm 'Xong — triều lên' thì nước dâng từ mức cắm cọc lên đầu hồi I trong bấy nhiêu giây.")]
        [Min(0.5f)] public float floodRiseSeconds = 6f;

        [Tooltip("Hồi I (triều lên) bắt đầu ở mức này. Phải TRÊN stakeThreshold: cọc đã chìm.")]
        [Range(0f, 1f)] public float floodStartLevel = 0.5f;

        [Tooltip("Hồi I kết thúc ở mức này.")]
        [Range(0f, 1f)] public float floodEndLevel = 0.9f;

        [Tooltip("Hồi II (đỉnh triều) đứng ở mức này.")]
        [Range(0f, 1f)] public float highLevel = 1f;

        [Tooltip("Hồi III: nước đứng rồi nhích xuống tới mức này trước khi Nước Rút Lớn tới.")]
        [Range(0f, 1f)] public float slackLevel = 0.85f;

        [Header("Kịch bản — Nước Rút Lớn")]
        [Tooltip("Đáy triều lúc bình thường. Phải LUÔN TRÊN stakeThreshold: " +
                 "suốt 8 đợt cọc phải ngủ, nó là lời hứa chứ không phải công cụ.")]
        [Range(0f, 1f)] public float idleFloor = 0.55f;

        [Tooltip("Nước rút từ mực hiện tại (idleFloor ở chế độ chu kỳ) xuống 0 trong bao lâu. " +
                 "Phải đủ chậm để người chơi NHÌN THẤY nó đang xảy ra.")]
        [Min(1f)] public float greatEbbFall = 8f;

        [Tooltip("Giữ ở mức nước kiệt bao lâu — đây là độ dài của cao trào.")]
        [Min(5f)] public float greatEbbHold = 45f;

        [Header("Ngưỡng")]
        [Tooltip("Dưới mực này thì cọc lộ ra và bắt đầu gây sát thương.")]
        [Range(0f, 1f)] public float stakeThreshold = 0.40f;

        [Tooltip("Trên mực này thì coi là pha triều cao.")]
        [Range(0f, 1f)] public float highThreshold = 0.85f;

        [Header("Cao độ mặt nước")]
        public float waterYAtLow = -1.8f;
        public float waterYAtHigh = 0.6f;
    }
}
