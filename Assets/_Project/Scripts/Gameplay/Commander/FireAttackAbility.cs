using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Hỏa công — quân lệnh toàn trận. Một biển lửa bùng trên khúc sông được chọn:
    /// thuyền địch trong vùng bốc cháy ngay, thuyền đi vào sau trong lúc lửa còn
    /// cháy cũng bén lửa.
    ///
    /// Máy phóng trên bờ (<see cref="FireLauncher"/>) ném loạt vò lửa; không có
    /// máy thì phục binh phóng loạt tên lửa (<see cref="FireArrowVolleyVfx"/>).
    /// Lửa bùng và thuyền trúng đòn khi vò/tên chạm nước, không phải lúc bấm.
    ///
    /// Sát thương kiểu Fire, nên thuyền bọc da gần như miễn nhiễm — người chơi
    /// phải chọn đúng tốp mà đốt. Đi qua <see cref="BurningStatus"/>, nên trúng
    /// hai lần cũng không cháy gấp đôi, chỉ lấy mức cao hơn và gia hạn.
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

        // Không chặn khi vùng trống: bắn vào khúc sông không có địch vẫn được —
        // biển lửa đứng đó chờ thuyền địch đi vào.

        public override void Execute(in AbilityContext context)
        {
            // Vò (hay tên) bay mất một nhịp; biển lửa và cú đánh đầu chờ nó chạm nước.
            // Có máy phóng trong cảnh thì ném vò lửa, không thì phục binh bắn tên.
            var launcher = FireLauncher.Current;
            float travel = launcher != null
                ? launcher.Launch(context.Point, RadiusWorld)
                : FireArrowVolleyVfx.Spawn(context.Point, RadiusWorld);
            var field = WaterFireVfx.Spawn(context.Point, RadiusWorld, fieldDuration, travel);
            if (field != null) field.Burns(burnDps, burnDuration, this).Strikes(impactDamage);
            else IgniteArea(context.Point);   // ngoài Play (thử nghiệm) thì đốt luôn
        }

        public override void AppendStats(System.Collections.Generic.List<string> lines)
        {
            lines.Add(L.F("Chọn chỗ bất kỳ trên bản đồ — vùng lửa bán kính {0} ô", radiusInCells.ToString("0.#")));
            lines.Add(L.F("Vò lửa chạm nước: {0} sát thương lửa", impactDamage.ToString("0")));
            lines.Add(L.F("Cháy: {0} sát thương/giây trong {1} giây", burnDps.ToString("0"), burnDuration.ToString("0.#")));
            lines.Add(L.F("Biển lửa giữ {0} giây — thuyền đi vào sau cũng bén lửa", fieldDuration.ToString("0.#")));
            base.AppendStats(lines);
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

                if (impactDamage > 0f && ship.Health != null)
                    ship.Health.TakeDamage(new DamagePacket(impactDamage, DamageType.Fire, this));
                BurningStatus.Apply(ship.gameObject, burnDps, burnDuration, this);
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
