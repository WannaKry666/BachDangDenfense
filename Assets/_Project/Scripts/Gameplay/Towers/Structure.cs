using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Công trình có thể bị phá. Lâu thuyền và bộ binh Nam Hán bắn vào đây.
    /// Tháp bị hạ thì phải xây lại — đó là áp lực chính của hai loại địch đó.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public sealed class Structure : MonoBehaviour
    {
        Health health;

        public Health Health => health;
        public bool IsAlive => health != null && health.IsAlive;

        void Awake() => health = GetComponent<Health>();

        void OnEnable()
        {
            if (health != null) health.Died += OnDied;
        }

        void OnDisable()
        {
            if (health != null) health.Died -= OnDied;
        }

        void OnDied(Object killer) => Destroy(gameObject);
    }
}
