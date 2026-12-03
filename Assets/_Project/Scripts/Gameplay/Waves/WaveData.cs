using System;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Cửa sông của một tốp. Bốn lạch vào bằng HAI cửa: cửa dưới (lạch 0–1, mép dưới
    /// màn hình) và cửa trên (lạch 2–3). Đầu trận mỗi đợt một cửa để người chơi làm
    /// quen từng mặt trận một (2026-10-23).
    /// </summary>
    public enum RiverMouth { Any, Lower, Upper }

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

        [Tooltip("routeIndex = -1 thì chọn ngẫu nhiên trong các lạch của cửa này. Any = cả bốn lạch.")]
        public RiverMouth mouth = RiverMouth.Any;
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

        [Tooltip("Hồi của con nước mà đợt này thuộc về (docs/PLAN-Gameplay-BamSu-TD.md):\n" +
                 "1 = Triều lên — tiền quân dò đường\n" +
                 "2 = Đỉnh triều — chủ lực vào sâu\n" +
                 "3 = Triều rút — kỳ hạm, Nước Rút Lớn\n" +
                 "Mực nước theo kịch bản đọc trường này (WaveRunner.ScriptedTideLevel).")]
        [Range(1, 3)] public int act = 1;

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

        [Header("Sức mạnh theo giai đoạn (2026-10-23)")]
        [Tooltip("Nhân máu mọi thuyền của đợt (trừ kỳ hạm) — qua mỗi giai đoạn giặc dày máu hơn.")]
        [Range(0.5f, 4f)] public float healthScale = 1f;

        [Tooltip("Nhân sát thương mọi thuyền của đợt gây ra (giáp lá cà, loạt tên, bắn tháp).")]
        [Range(0.5f, 4f)] public float damageScale = 1f;

        [Header("Con nước (2026-10-23)")]
        [Tooltip("Mực nước (0 = kiệt, 1 = đỉnh triều) lúc HẾT đợt này. Mực nước đi mượt từ mực " +
                 "cuối đợt trước tới mực này trên suốt đợt (gồm cả lúc xây). Triều rút dần từ " +
                 "đợt 6 (≤ 0,65 thì dải cọc đầu lộ ra và cọc bắt đầu có tác dụng).")]
        [Range(0f, 1f)] public float tideAtEnd = 1f;

        [Tooltip("Mực nước đợt này đi theo TIẾN ĐỘ KỲ HẠM thay vì đồng hồ: nước kiệt đúng lúc kỳ " +
                 "hạm tới vùng hợp lưu (WaveRunner.ConfluenceProgress), dù nó bị làm chậm bao nhiêu.")]
        public bool tideFollowsFlagship;

        [Tooltip("Nước kiệt xuống tận MỰC CẮM CỌC (TideProfile.plantingLevel) thay vì tideAtEnd — " +
                 "lòng sông lộ như lúc cắm cọc khi kỳ hạm tới điểm nước kiệt (2026-10-23).")]
        public bool tideToPlantingLevel;

        [Header("Boss")]
        public bool isBossWave;

        [Tooltip("Thả lại các tốp (trừ kỳ hạm) mỗi phaseSeconds cho tới khi kỳ hạm chìm. " +
                 "Mỗi lượt lặp máu +loopHealthStep — trận luôn đi tới kết cục.")]
        public bool loopUntilFlagshipDown;

        [Range(0f, 1f)] public float loopHealthStep = 0.1f;

        [Header("Đà xung phong (Hồi III)")]
        [Tooltip("Thuyền của đợt này hăng máu tiến lên: nhận ít sát thương và chạy nhanh hơn — tới " +
                 "khi Nước Rút Lớn. Tháp chỉ cầm chân được, BÃI CỌC mới là thứ quyết định.")]
        public bool surge;

        [Tooltip("Nhân sát thương thuyền xung phong phải nhận (0.65 = nhận ít hơn 35%).")]
        [Range(0.2f, 1f)] public float surgeDamageTaken = 0.65f;

        [Tooltip("Nhân tốc độ thuyền xung phong.")]
        [Range(1f, 2f)] public float surgeSpeed = 1.15f;
    }
}
