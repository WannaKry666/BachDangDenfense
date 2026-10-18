using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Công trình có thể bị phá (tháp, máy bắn đá, doanh trại). Lâu thuyền bắn vào đây.
    /// Công trình bị hạ thì phải xây lại — đó là áp lực chính của Lâu thuyền.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public sealed class Structure : MonoBehaviour
    {
        static readonly List<Structure> active = new();

        /// <summary>Công trình còn đứng — ShipGunner quét ở đây thay vì GetComponent từng tháp.</summary>
        public static IReadOnlyList<Structure> Active => active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => active.Clear();

        Health health;

        public Health Health => health;
        public bool IsAlive => health != null && health.IsAlive;

        void Awake() => health = GetComponent<Health>();

        void OnEnable()
        {
            if (health != null) health.Died += OnDied;
            if (!active.Contains(this)) active.Add(this);
        }

        void OnDisable()
        {
            if (health != null) health.Died -= OnDied;
            active.Remove(this);
        }

        void OnDied(Object killer) => Destroy(gameObject);
    }
}
