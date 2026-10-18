using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Hỏa công. Cung thủ trên thuyền soái phóng một loạt tên lửa xuống một
    /// khúc sông — thuyền địch trúng tên thì bốc cháy.
    ///
    /// Ông giỏi chặn, dở giết; Trống thúc quân lo phần trụ, còn đây là đòn
    /// diệt của ông. Hợp nhất khi thuyền ta đang áp mạn giữ một tốp địch đứng
    /// im: lửa có đủ thời gian cháy hết.
    ///
    /// Mỗi thuyền trong vùng nhận một mũi, ngắm đón đầu như máy bắn đá
    /// (<see cref="EnemyShip.PredictPosition"/>). Ít thuyền thì phần tên còn lại
    /// rơi rải trong vùng — loạt bắn luôn trông như mưa lửa, và thuyền nào lọt
    /// vào chỗ tên rơi thì cũng cháy luôn.
    ///
    /// Sát thương kiểu Fire, nên thuyền bọc da gần như miễn nhiễm — người chơi
    /// phải chọn đúng tốp mà đốt. Đi qua <see cref="BurningStatus"/>, nên trúng
    /// hai mũi cũng không cháy gấp đôi, chỉ lấy mức cao hơn và gia hạn.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Ability/Hoa Cong", fileName = "Ability_HoaCong")]
    public sealed class FireAttackAbility : AbilityData
    {
        [Header("Hỏa công")]
        [Min(0f)] public float impactDamage = 10f;
        [Min(1f)] public float burnDps = 15f;
        [Min(0.5f)] public float burnDuration = 6f;
        [Tooltip("Biển lửa cháy trên mặt sông bấy nhiêu giây. Thuyền địch nào đi vào vùng " +
                 "trong lúc còn cháy cũng bén lửa.")]
        [Min(0.5f)] public float fieldDuration = 6f;

        [Header("Loạt tên")]
        [Tooltip("Mỗi mũi bén lửa trong bấy nhiêu ô quanh chỗ rơi.")]
        [Min(0.2f)] public float splashRadiusInCells = 1f;
        [Min(0.1f)] public float travelSeconds = 0.8f;
        [Tooltip("Loạt bắn ít nhất bấy nhiêu mũi, kể cả khi trong vùng chỉ có một thuyền.")]
        [Min(1)] public int minArrows = 4;
        [Tooltip("Mỗi thuyền một mũi, nhưng không quá bấy nhiêu mũi.")]
        [Min(1)] public int maxArrows = 8;

        readonly List<Vector3> points = new();

        // Không chặn khi vùng trống: bắn vào khúc sông không có địch vẫn được —
        // biển lửa đứng đó chờ thuyền địch đi vào.

        public override void Execute(in AbilityContext context)
        {
            float cell = GridManager.Instance != null ? GridManager.Instance.CellSize : 1f;
            var shot = new ShotPayload(
                new DamagePacket(impactDamage, DamageType.Fire, this), burnDps, burnDuration);

            var flagship = CommanderCombat.Active;
            if (flagship == null)
            {
                // Không có thuyền soái thì không có ai bắn — lửa bén thẳng như bản đầu.
                WaterFireVfx.Spawn(context.Point, RadiusWorld, fieldDuration)
                    ?.Burns(burnDps, burnDuration, this);
                IgniteArea(context.Point);
                return;
            }

            // Biển lửa bùng lên đúng lúc mũi đầu tiên rơi xuống, và đốt cả
            // thuyền đi vào sau — thả trước vào khúc sông trống vẫn có ích.
            WaterFireVfx.Spawn(context.Point, RadiusWorld, fieldDuration, travelSeconds)
                ?.Burns(burnDps, burnDuration, this);

            float radiusSqr = RadiusWorld * RadiusWorld;
            var ships = EnemyRegistry.Active;
            points.Clear();

            for (int i = 0; i < ships.Count && points.Count < maxArrows; i++)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;
                if (Flat(ship.transform.position - context.Point).sqrMagnitude > radiusSqr) continue;

                points.Add(ship.PredictPosition(travelSeconds));
            }

            while (points.Count < Mathf.Min(minArrows, maxArrows))
            {
                Vector2 offset = Random.insideUnitCircle * RadiusWorld;
                points.Add(context.Point + new Vector3(offset.x, 0f, offset.y));
            }

            flagship.LaunchFireVolley(points, splashRadiusInCells * cell, travelSeconds, shot);
        }

        void IgniteArea(Vector3 centre)
        {
            float radiusSqr = RadiusWorld * RadiusWorld;
            var ships = EnemyRegistry.Active;

            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;
                if (Flat(ship.transform.position - centre).sqrMagnitude > radiusSqr) continue;

                BurningStatus.Apply(ship.gameObject, burnDps, burnDuration, this);
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
