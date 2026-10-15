using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Hào quang của chủ tướng: căn cứ quanh Ngô Quyền bắn nhanh hơn.
    ///
    /// Đây là thứ biến việc di chuyển thành một quyết định LIÊN TỤC, không chỉ
    /// là chuyện lúc ra lệnh. Đứng ở cụm căn cứ nào cũng đồng nghĩa với việc
    /// đang bỏ rơi cụm khác — và người chơi phải trả lời câu hỏi đó mỗi giây,
    /// chứ không phải mỗi lần hồi chiêu xong.
    ///
    /// Đi qua Tower.ApplySupport, vốn lấy giá trị cao hơn chứ không cộng dồn —
    /// để sau này có thêm nguồn hỗ trợ thường trực nào thì chúng cũng không
    /// chồng nhau thành một cụm bất khả xâm phạm.
    /// </summary>
    public sealed class CommanderAura : MonoBehaviour
    {
        [Tooltip("Bán kính hào quang, tính bằng số ô lưới.")]
        [Min(1f)] public float radiusInCells = 5f;

        [Tooltip("Tăng nhịp bắn cho căn cứ trong tầm. 0.2 nghĩa là +20%.")]
        [Range(0f, 1f)] public float fireRateBonus = 0.2f;

        public float RadiusWorld =>
            radiusInCells * (GridManager.Instance != null ? GridManager.Instance.CellSize : 1f);

        // Thuyền soái bị đánh chìm thì CommanderCombat tắt hẳn component này,
        // nên không cần tự kiểm điều kiện tắt ở đây.
        void Update()
        {
            if (fireRateBonus <= 0f) return;

            float radiusSqr = RadiusWorld * RadiusWorld;
            var towers = TowerRegistry.Active;

            for (int i = 0; i < towers.Count; i++)
            {
                var tower = towers[i];
                if (tower == null) continue;
                if ((tower.transform.position - transform.position).sqrMagnitude > radiusSqr) continue;

                // Gia hạn ngắn, làm mới mỗi khung hình — ông đi khỏi là buff tắt ngay.
                tower.ApplySupport(fireRateBonus, 0.2f);
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.90f, 0.78f, 0.35f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, RadiusWorld);
        }
    }
}
