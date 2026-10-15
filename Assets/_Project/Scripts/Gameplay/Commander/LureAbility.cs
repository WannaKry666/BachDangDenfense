using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Kế nhử. Làm thuyền địch trong vùng đi NHANH HƠN.
    ///
    /// Một kỹ năng khiến kẻ địch mạnh lên — nghe như tự sát, nhưng đây chính
    /// là nước đi đúng khi bạn cần chúng vào sâu trước lúc nước rút. Đây là
    /// kế Ngô Quyền đã dùng: cho thuyền nhẹ ra khiêu chiến rồi giả thua.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Ability/Ke Nhu", fileName = "Ability_KeNhu")]
    public sealed class LureAbility : AbilityData
    {
        [Header("Kế nhử")]
        [Min(1f)] public float speedMultiplier = 1.6f;
        [Min(0.5f)] public float duration = 8f;

        public override void Execute(in AbilityContext context)
        {
            float radiusSqr = RadiusWorld * RadiusWorld;
            var ships = EnemyRegistry.Active;

            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;
                if ((ship.transform.position - context.Point).sqrMagnitude > radiusSqr) continue;

                ship.Hasten(speedMultiplier, duration);
            }
        }
    }
}
