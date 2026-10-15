using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Nghi binh. Cắm cờ, gióng trống trong lau sậy giả thế có phục binh —
    /// thuyền địch quanh thuyền soái nghi ngại, chèo dè dặt.
    ///
    /// Thay cho Kế nhử. Kế nhử làm địch đi NHANH hơn: hợp với một trận đánh
    /// mà người chơi tự chọn lúc nước rút, nhưng ngược hẳn với lối chơi câu giờ
    /// hiện nay — dùng giữa trận là tự đẩy địch tới phòng tuyến sớm hơn.
    ///
    /// Nhắm kiểu Global: bấm là xong, tác dụng quanh chỗ ông đứng (bán kính
    /// <see cref="AbilityData.radiusInCells"/>). Ông đứng trên thuyền nên chỗ
    /// ấy luôn là giữa sông — không cần chọn vùng.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Ability/Nghi Binh", fileName = "Ability_NghiBinh")]
    public sealed class FeintAbility : AbilityData
    {
        [Header("Nghi binh")]
        [Tooltip("Tốc độ còn lại. 0.6 nghĩa là chậm đi 40%.")]
        [Range(0.1f, 1f)] public float speedMultiplier = 0.6f;
        [Min(0.5f)] public float duration = 6f;

        public override bool CanExecute(in AbilityContext context, out string reason)
        {
            reason = Count(context.Point) == 0 ? "Quanh thuyền soái không có thuyền địch nào" : null;
            return reason == null;
        }

        public override void Execute(in AbilityContext context)
        {
            float radiusSqr = RadiusWorld * RadiusWorld;
            var ships = EnemyRegistry.Active;

            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;
                if (Flat(ship.transform.position - context.Point).sqrMagnitude > radiusSqr) continue;

                ship.Slow(speedMultiplier, duration);
            }
        }

        int Count(Vector3 centre)
        {
            float radiusSqr = RadiusWorld * RadiusWorld;
            int n = 0;
            var ships = EnemyRegistry.Active;
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship != null && ship.IsAlive && Flat(ship.transform.position - centre).sqrMagnitude <= radiusSqr) n++;
            }
            return n;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
