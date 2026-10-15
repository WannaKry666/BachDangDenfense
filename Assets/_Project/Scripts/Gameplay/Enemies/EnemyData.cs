using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>Thông số một loại thuyền hoặc bộ binh Nam Hán.</summary>
    [CreateAssetMenu(menuName = "Bach Dang/Enemy", fileName = "Enemy")]
    public sealed class EnemyData : ScriptableObject
    {
        [Header("Nhận dạng")]
        public string displayName = "Thuyền chiến";

        [Header("Sức chống chịu")]
        [Min(1f)] public float maxHealth = 180f;
        [Min(0f)] public float armor = 10f;
        [Range(0f, 1f)] public float fireResistance;

        [Header("Di chuyển")]
        [Tooltip("Đơn vị thế giới mỗi giây dọc theo luồng sông.")]
        [Min(0.1f)] public float speed = 3f;

        [Tooltip("Phần thân thuyền chìm dưới mặt nước. " +
                 "Prefab phải dựng sao cho ĐÁY thân nằm ở local y = 0, " +
                 "nếu không cả con thuyền sẽ chìm nghỉm.")]
        [Min(0f)] public float draft = 0.18f;

        [Tooltip("Hệ số tốc độ khi mắc cạn trên bãi cọc. 0.5 nghĩa là còn một nửa.")]
        [Range(0.05f, 1f)] public float groundedSpeedFactor = 0.5f;

        [Header("Cận chiến")]
        [Tooltip("Sát thương mỗi giây khi bị quân ta cặp mạn.\n\n" +
                 "Đây là con số làm nên đường cong leo thang của cả trận: đợt đầu " +
                 "một chiếc thuyền nhỏ bị chặn tới chết, tới Lâu thuyền (25) thì quân ta " +
                 "chỉ cầm chân được 3,6 giây rồi tan. Người chơi CẢM được mình đuối " +
                 "qua việc quân mình chết nhanh dần, rõ hơn bất cứ thanh máu nào.")]
        [Min(0f)] public float meleeDps = 10f;

        [Header("Bắn thuyền ta khi đang đi")]
        [Tooltip("Sát thương mỗi loạt tên bắn vào thuyền nhỏ quân ta trong tầm, trong lúc thuyền " +
                 "địch VẪN ĐI (không dừng lại). 0 là không bắn. Bị cặp mạn rồi thì chuyển sang " +
                 "cận chiến (meleeDps) và thôi bắn.\n\nKhông có nó, thuyền ta chỉ mất máu khi tự lao " +
                 "vào áp mạn — một đoàn địch đi ngang điểm tập kết mà không chiếc nào đáp trả.")]
        [Min(0f)] public float volleyDamage;

        [Tooltip("Số loạt mỗi giây.")]
        [Min(0.05f)] public float volleyRate = 0.8f;

        [Tooltip("Tầm bắn thuyền ta, tính bằng ô.")]
        [Min(0f)] public float volleyRangeInCells = 3f;

        [Header("Phần thưởng và thiệt hại")]
        [Min(0)] public int bounty = 15;

        [Tooltip("Số lá cờ mất đi nếu đơn vị này lọt qua phòng tuyến.")]
        [Min(1)] public int flagCost = 2;

        [Header("Hiển thị")]
        public GameObject prefab;
    }
}
