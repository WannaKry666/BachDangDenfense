using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Vệt cháy trên thân thuyền. Hoả tiễn gắn lên mục tiêu khi trúng.
    /// Sát thương kiểu Fire, nên thuyền bọc da gần như miễn nhiễm.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public sealed class BurningStatus : MonoBehaviour
    {
        Health health;
        float remaining;
        float damagePerSecond;
        Object source;

        public bool IsBurning => remaining > 0f;

        void Awake() => health = GetComponent<Health>();

        /// <summary>Gắn hoặc làm mới vệt cháy. Không cộng dồn sát thương, chỉ gia hạn.</summary>
        public static void Apply(GameObject target, float dps, float duration, Object src)
        {
            if (target == null || dps <= 0f || duration <= 0f) return;

            var status = target.GetComponent<BurningStatus>();
            if (status == null)
            {
                status = target.AddComponent<BurningStatus>();
                // Báo cho lửa trên thân thuyền, để ShipVfx khỏi GetComponent mỗi khung hình.
                if (target.TryGetComponent(out ShipVfx vfx)) vfx.Bind(status);
            }

            status.damagePerSecond = Mathf.Max(status.damagePerSecond, dps);
            status.remaining = Mathf.Max(status.remaining, duration);
            status.source = src;
        }

        void Update()
        {
            if (remaining <= 0f) return;
            if (health == null || !health.IsAlive)
            {
                remaining = 0f;
                return;
            }

            float step = Mathf.Min(Time.deltaTime, remaining);
            remaining -= step;

            health.TakeDamage(new DamagePacket(
                damagePerSecond * step, DamageType.Fire, source, continuous: true));

            if (remaining <= 0f) damagePerSecond = 0f;
        }
    }
}
