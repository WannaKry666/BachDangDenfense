using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>Thông số một loại tháp. Mọi con số cân bằng nằm ở đây, không hardcode.</summary>
    [CreateAssetMenu(menuName = "Bach Dang/Tower", fileName = "Tower")]
    public sealed class TowerData : ScriptableObject
    {
        [Header("Nhận dạng")]
        public string displayName = "Cung thủ";
        [TextArea(2, 4)] public string description;
        public TowerKind kind = TowerKind.Turret;

        [Header("Chi phí")]
        [Min(0)] public int cost = 50;
        [Range(0f, 1f)] public float sellRefund = 0.7f;

        [Header("Hoả lực")]
        [Min(0f)] public float damage = 8f;
        public DamageType damageType = DamageType.Arrow;

        [Tooltip("Số phát mỗi giây. Doanh trại không dùng trường này.")]
        [Min(0.01f)] public float fireRate = 1.2f;

        [Tooltip("Tầm bắn tính bằng số ô lưới.")]
        [Min(0.5f)] public float rangeInCells = 5f;

        [Header("Máy bắn đá — nổ diện rộng")]
        [Tooltip("Bán kính nổ, tính bằng số ô. Để 0 thì đạn chỉ trúng một mục tiêu.")]
        [Min(0f)] public float splashRadiusInCells;

        [Tooltip("Đạn bay tới MỘT ĐIỂM đoán trước rồi nổ, thay vì bám theo mục tiêu.\n\n" +
                 "Đây là điểm yếu tự nhiên của máy bắn đá, không cần luật riêng: đạn bay " +
                 "hơn một giây, nên Mông đồng (tốc độ 4.5) thường chạy khỏi chỗ nổ, còn " +
                 "Lâu thuyền (1.4) thì gần như không trượt bao giờ.")]
        public bool ballistic;

        [Tooltip("Tốc độ đạn. Càng chậm càng dễ trượt mục tiêu nhanh.")]
        [Min(1f)] public float projectileSpeed = 22f;

        public float SplashRadiusWorld =>
            splashRadiusInCells * (GridManager.Instance != null ? GridManager.Instance.CellSize : 1f);

        [Header("Hoả tiễn — sát thương theo thời gian")]
        [Tooltip("Sát thương cháy mỗi giây. Để 0 nếu tháp không gây cháy.")]
        [Min(0f)] public float burnDamagePerSecond;
        [Min(0f)] public float burnDuration = 4f;

        [Header("Nâng cấp")]
        public TowerUpgrade[] upgrades;

        [Header("Hiển thị")]
        public GameObject prefab;
        public Projectile projectilePrefab;
    }
}
