using System;
using UnityEngine;

namespace BachDang.Core
{
    /// <summary>
    /// Máu, giáp và kháng tính. Giáp trừ thẳng vào sát thương thường;
    /// Pierce và Impact bỏ qua giáp hoàn toàn.
    /// </summary>
    public sealed class Health : MonoBehaviour, IDamageable
    {
        [SerializeField] float maxHealth = 100f;
        [SerializeField] float armor;

        [Tooltip("Tỷ lệ sát thương cháy bị chặn. 0.8 nghĩa là chỉ ăn 20%.")]
        [Range(0f, 1f)][SerializeField] float fireResistance;

        [Tooltip("Sát thương tối thiểu mỗi đòn, để giáp cao không hoá bất tử.")]
        [SerializeField] float minimumDamage = 1f;

        public float MaxHealth => maxHealth;
        public float Current { get; private set; }
        public float Normalized => maxHealth <= 0f ? 0f : Current / maxHealth;
        public bool IsAlive => Current > 0f;

        /// <summary>Tham số gồm lượng máu mất và gói sát thương đã gây ra.</summary>
        public event Action<float, DamagePacket> Damaged;

        /// <summary>Tham số là nguồn gây phát đòn kết liễu — dùng để tính thưởng.</summary>
        public event Action<UnityEngine.Object> Died;

        void Awake() => Current = maxHealth;

        public void Configure(float newMaxHealth, float newArmor, float newFireResistance)
        {
            maxHealth = Mathf.Max(1f, newMaxHealth);
            armor = Mathf.Max(0f, newArmor);
            fireResistance = Mathf.Clamp01(newFireResistance);
            Current = maxHealth;
        }

        public void ResetHealth() => Current = maxHealth;

        /// <summary>Hồi máu, không vượt máu tối đa. Không hồi cho kẻ đã chết.</summary>
        public void Heal(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            Current = Mathf.Min(maxHealth, Current + amount);
        }

        /// <summary>Đổi máu tối đa, giữ nguyên tỷ lệ máu còn lại. Nâng cấp "dày máu" dùng.</summary>
        public void SetMaxHealth(float newMaxHealth)
        {
            float t = Normalized;
            maxHealth = Mathf.Max(1f, newMaxHealth);
            Current = t * maxHealth;
        }

        /// <summary>
        /// Đặt máu theo tỷ lệ 0–1. Dùng khi một công trình được dựng lại ở dạng
        /// mới (nâng cấp đổi hình) — giữ nguyên phần máu đã mất, không thì nâng
        /// cấp thành cách hồi máu miễn phí. Không dùng để giết: 0 được nâng lên 1 máu.
        /// </summary>
        public void SetNormalized(float t) =>
            Current = Mathf.Max(Mathf.Min(1f, maxHealth), Mathf.Clamp01(t) * maxHealth);

        /// <summary>
        /// Hệ số nhân lên mọi sát thương nhận vào. 1 là bình thường.
        ///
        /// Dựng cho kỳ hạm: nó phải SỐNG SÓT qua cả đợt boss để còn chết trên
        /// bãi cọc lúc nước rút. Chơi thử cho thấy nếu không có cái này thì tháp
        /// bắn chết nó ngay trong đợt boss, và cao trào của cả ván — hạm đội
        /// quay đầu lao qua bãi cọc — bị bỏ qua sạch.
        ///
        /// Đặt ở đây chứ không nhân sẵn vào lúc gây sát thương, vì nó là thuộc
        /// tính của NGƯỜI NHẬN chứ không phải của đòn đánh.
        /// </summary>
        public float DamageScale { get; set; } = 1f;

        /// <summary>
        /// Máu không bao giờ tụt dưới mức này. 0 là bình thường — chết được.
        ///
        /// Kỳ hạm đặt lên 1 trước nước rút: DamageScale chỉ làm nó CHẬM chết,
        /// đợt boss đủ dài thì tháp vẫn bắn chết được, và ván thắng ngay lúc
        /// nước vừa rút mà bãi cọc chưa kịp làm gì.
        /// </summary>
        public float Floor { get; set; }

        public void TakeDamage(in DamagePacket packet)
        {
            if (!IsAlive) return;

            float amount = packet.Amount;

            if (packet.Continuous)
            {
                // Lát của sát thương liên tục: chỉ kháng lửa, không giáp, không
                // sàn tối thiểu. Xem DamagePacket.Continuous vì sao.
                if (packet.Type == DamageType.Fire) amount *= 1f - fireResistance;
                ApplyDamage(Mathf.Max(0f, amount) * DamageScale, packet);
                return;
            }

            switch (packet.Type)
            {
                case DamageType.Fire:
                    amount *= 1f - fireResistance;
                    amount -= armor;
                    break;

                case DamageType.Pierce:
                case DamageType.Impact:
                    break; // bỏ qua giáp

                default:
                    amount -= armor;
                    break;
            }

            ApplyDamage(Mathf.Max(minimumDamage, amount) * DamageScale, packet);
        }

        void ApplyDamage(float amount, in DamagePacket packet)
        {
            if (amount <= 0f) return;
            Current = Mathf.Max(Mathf.Max(0f, Floor), Current - amount);

            Damaged?.Invoke(amount, packet);

            if (Current <= 0f) Died?.Invoke(packet.Source);
        }
    }
}
