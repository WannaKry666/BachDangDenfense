using System;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>Một tốp địch trong wave.</summary>
    [Serializable]
    public sealed class WaveGroup
    {
        public EnemyData enemy;
        [Min(1)] public int count = 4;

        [Tooltip("Giãn cách giữa hai đơn vị trong tốp, tính bằng giây.")]
        [Min(0.05f)] public float spacing = 1.2f;

        [Tooltip("Chờ bao lâu sau khi wave bắt đầu mới thả tốp này.")]
        [Min(0f)] public float startDelay;

        [Tooltip("Lạch nào, theo thứ tự trong WaveRunner (cảnh hiện có 4 lạch, 0–3). " +
                 "Để -1 thì mỗi thuyền tự chọn ngẫu nhiên — hạm đội tản ra vào cửa sông.")]
        public int routeIndex = -1;
    }

    /// <summary>
    /// Một wave. Pha triều lúc wave xuất hiện là do thiết kế, không ngẫu nhiên —
    /// mỗi wave dạy đúng một điều.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Wave", fileName = "Wave")]
    public sealed class WaveData : ScriptableObject
    {
        [Header("Nhận dạng")]
        public string label = "Wave 1";

        [TextArea(2, 3)]
        [Tooltip("Wave này dạy người chơi điều gì. Ghi để về sau còn nhớ vì sao đặt vậy.")]
        public string teaches;

        [Header("Nhịp")]
        [Tooltip("Thời gian xây dựng trước khi đợt bắt đầu.")]
        [Min(0f)] public float buildTime = 20f;

        [Tooltip("Đợt này kéo dài bao lâu kể từ lúc bắt đầu thả quân.\n\n" +
                 "Đây là con số làm nên ĐỒNG HỒ THẮNG CUỘC: tổng thời lượng các " +
                 "đợt còn lại chính là 'còn bao lâu nữa nước rút'. Không có nó thì " +
                 "đồng hồ phải đoán, mà đoán sai một lần là người chơi hết tin nó.\n\n" +
                 "Đợt chạy đủ bấy nhiêu giây rồi sang đợt sau, kể cả khi địch chưa chết hết.")]
        [Min(5f)] public float phaseSeconds = 45f;

        [Tooltip("Thưởng quân lương ngay khi đợt bắt đầu, không phụ thuộc giết chóc.\n\n" +
                 "Ở vòng lặp cầm cự, càng về cuối người chơi càng không giết nổi địch. " +
                 "Nếu tiền chỉ đến từ việc giết thì họ hết tiền đúng lúc cần nhất.")]
        [Min(0)] public int supplyGrant = 120;

        // KHÔNG DÙNG: ba trường dưới đây thuộc vòng lặp cũ, khi đợt còn chờ đúng
        // pha triều mới thả. WaveRunner nay chạy theo đồng hồ và không đọc chúng.
        // Giữ lại (ẩn đi) để các asset cũ đọc lại không báo lỗi trường thiếu.
        [HideInInspector] public bool waitForTide;
        [HideInInspector] public TidePhase requiredPhase = TidePhase.Low;
        [HideInInspector] public float maxTideWait = 45f;

        [Header("Thành phần")]
        public WaveGroup[] groups;

        [Header("Boss")]
        public bool isBossWave;
    }
}
