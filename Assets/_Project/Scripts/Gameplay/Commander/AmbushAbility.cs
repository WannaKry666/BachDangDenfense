using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Lệnh mai phục. Quân trong lau sậy đồng loạt xông ra một khúc bờ.
    /// Câu trả lời khẩn cấp khi một khúc sông sắp vỡ.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Ability/Lenh Mai Phuc", fileName = "Ability_LenhMaiPhuc")]
    public sealed class AmbushAbility : AbilityData
    {
        [Header("Lệnh mai phục")]
        [Min(1f)] public float damage = 60f;

        public override void Execute(in AbilityContext context)
        {
            float radiusSqr = RadiusWorld * RadiusWorld;
            var units = EnemyRegistry.Active;

            // Duyệt ngược: đòn này giết được, mà chết thì đơn vị tự rời danh sách.
            for (int i = units.Count - 1; i >= 0; i--)
            {
                var unit = units[i];
                if (unit == null || !unit.IsAlive) continue;
                if ((unit.transform.position - context.Point).sqrMagnitude > radiusSqr) continue;

                unit.Health.TakeDamage(new DamagePacket(damage, DamageType.Melee, this));
            }
        }
    }
}
