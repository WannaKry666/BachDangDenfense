using System;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Uy tín — nguồn lực riêng của quân lệnh, không dùng chung quân lương.
    ///
    /// Hồi nhanh gấp đôi mỗi khi cọc giết được địch. Nhờ vậy chơi đúng cơ chế
    /// triều được thưởng hai lần: tiền nhiều hơn, và quân lệnh về nhanh hơn.
    /// Người chơi nào hiểu bãi cọc sẽ thấy cả hệ thống mở ra cùng lúc.
    /// </summary>
    public sealed class PrestigeSystem : MonoBehaviour
    {
        public static PrestigeSystem Instance { get; private set; }

        [Header("Thông số")]
        [Min(1f)] public float maximum = 100f;
        [Min(0f)] public float regenPerSecond = 2f;

        [Header("Thưởng khi cọc giết địch")]
        [Min(1f)] public float stakeBoostMultiplier = 2f;
        [Min(0.5f)] public float stakeBoostSeconds = 5f;

        float boostTimer;

        public float Current { get; private set; }
        public float Normalized => maximum <= 0f ? 0f : Current / maximum;
        public bool IsBoosted => boostTimer > 0f;

        public event Action<float> Changed;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (boostTimer > 0f) boostTimer -= Time.deltaTime;

            float rate = regenPerSecond * (IsBoosted ? stakeBoostMultiplier : 1f);
            float next = Mathf.Min(maximum, Current + rate * Time.deltaTime);

            if (!Mathf.Approximately(next, Current))
            {
                Current = next;
                Changed?.Invoke(Current);
            }
        }

        public bool CanAfford(int cost) => Current >= cost;

        public bool TrySpend(int cost)
        {
            if (!CanAfford(cost)) return false;
            Current -= cost;
            Changed?.Invoke(Current);
            return true;
        }

        /// <summary>EconomySystem gọi khi một cọc hạ được thuyền.</summary>
        public void GrantStakeBoost() => boostTimer = stakeBoostSeconds;

        /// <summary>Cộng thẳng uy tín. Dùng cho thưởng đặc biệt và cho kịch bản thử.</summary>
        public void Grant(float amount)
        {
            if (amount <= 0f) return;
            Current = Mathf.Min(maximum, Current + amount);
            Changed?.Invoke(Current);
        }

        // Luật TRẤN ÁP (địch áp sát là khoá quân lệnh, mất sạch uy tín) đã bỏ
        // khi Ngô Quyền lên thuyền soái — ông ở giữa dòng địch suốt, luật ấy
        // thành phạt liên tục. Thay bằng máu: xem CommanderCombat.
    }
}
