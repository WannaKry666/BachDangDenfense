using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Công trình có thể bị phá (tháp, máy bắn đá). Thuyền lớn bắn vào đây (ShipGunner).
    /// Công trình bị hạ thì phải xây lại — đó là áp lực chính của thuyền lớn.
    ///
    /// Doanh trại (có Barracks) KHÔNG bị bắn (2026-10-23, yêu cầu người chơi):
    /// Targetable = false và miễn sát thương.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public sealed class Structure : MonoBehaviour
    {
        static readonly List<Structure> active = new();

        /// <summary>Công trình còn đứng — ShipGunner quét ở đây thay vì GetComponent từng tháp.</summary>
        public static IReadOnlyList<Structure> Active => active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            active.Clear();
            Lost = 0;
        }

        /// <summary>Số công trình bị thuyền giặc phá từ đầu phiên — bảng tổng kết, bot thử.</summary>
        public static int Lost { get; private set; }

        Health health;

        public Health Health => health;
        public bool IsAlive => health != null && health.IsAlive;

        /// <summary>Thuyền giặc có được bắn công trình này không — doanh trại thì không.</summary>
        public bool Targetable { get; private set; } = true;

        void Awake()
        {
            health = GetComponent<Health>();
            if (TryGetComponent<Barracks>(out _))
            {
                Targetable = false;
                if (health != null) health.DamageScale = 0f;
            }
        }

        void OnEnable()
        {
            if (health != null)
            {
                health.Died += OnDied;
                health.Damaged += OnDamaged;
            }
            if (!active.Contains(this)) active.Add(this);
        }

        void OnDisable()
        {
            if (health != null)
            {
                health.Died -= OnDied;
                health.Damaged -= OnDamaged;
            }
            active.Remove(this);
        }

        void OnDamaged(float amount, DamagePacket packet)
        {
            // Rung nhẹ để người chơi thấy tháp đang ăn đòn.
            shake = 0.25f;
        }

        float shake;
        Vector3 restPosition;
        bool rested;

        void LateUpdate()
        {
            if (shake <= 0f) return;
            if (!rested) { restPosition = transform.position; rested = true; }
            shake -= Time.deltaTime;
            transform.position = shake > 0f
                ? restPosition + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * 0.06f
                : restPosition;
        }

        void OnDied(Object killer)
        {
            var at = rested ? restPosition : transform.position;
            ImpactVfx.Play(ImpactKind.StoneHit, at + Vector3.up * 0.8f);
            ImpactVfx.Play(ImpactKind.StoneHit, at + Vector3.up * 1.6f);
            GameAudio.Play(Sfx.StoneHit);
            Lost++;
            Debug.Log($"[Structure] {name} bị thuyền giặc phá — ô xây trống lại.");
            Destroy(gameObject);
        }
    }
}
