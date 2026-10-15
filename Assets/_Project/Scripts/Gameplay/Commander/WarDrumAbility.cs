using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Trống thúc quân. Trống đồng nổi lên, tướng sĩ quanh chủ tướng dốc sức.
    ///
    /// Bản đầu dồn nhịp bắn cho MỌI tháp trên bản đồ — nút duy nhất không cần
    /// ông đi đâu cả, lại nhân chồng lên hào quang. Nay:
    ///  · chỉ tác dụng trong <see cref="AbilityData.radiusInCells"/> quanh thuyền
    ///    soái (nhắm kiểu Global: bấm là xong, tâm là chỗ ông đứng);
    ///  · tháp lấy buff cao hơn giữa trống và hào quang, không nhân (Tower.EffectiveFireRate);
    ///  · thuyền ta trong vùng — kể cả thuyền soái — hồi đầy máu và không bị
    ///    đánh chìm trong lúc trống còn vang. Đây là phần CÂU GIỜ: thuyền đang áp
    ///    mạn giữ khúc sông lâu hơn hẳn, đúng lúc khúc ấy sắp vỡ.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Ability/Trong Thuc Quan", fileName = "Ability_TrongThucQuan")]
    public sealed class WarDrumAbility : AbilityData
    {
        [Header("Trống thúc quân")]
        [Range(0f, 2f)] public float fireRateBonus = 0.4f;
        [Min(0.5f)] public float duration = 8f;

        public override void Execute(in AbilityContext context)
        {
            float radiusSqr = RadiusWorld * RadiusWorld;

            var towers = TowerRegistry.Active;
            for (int i = 0; i < towers.Count; i++)
            {
                var tower = towers[i];
                if (tower == null || Flat(tower.transform.position - context.Point).sqrMagnitude > radiusSqr) continue;
                tower.ApplyRally(fireRateBonus, duration);
            }

            var allies = AllyRegistry.Active;
            for (int i = 0; i < allies.Count; i++)
            {
                var ally = allies[i];
                if (ally == null || Flat(ally.transform.position - context.Point).sqrMagnitude > radiusSqr) continue;
                ally.Rally(duration);
            }

            var flagship = CommanderCombat.Active;
            if (flagship != null && Flat(flagship.transform.position - context.Point).sqrMagnitude <= radiusSqr)
                flagship.Rally(duration);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
