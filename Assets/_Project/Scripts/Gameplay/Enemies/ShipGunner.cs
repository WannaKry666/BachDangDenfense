using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Cung thủ trên Lâu thuyền. Bắn phá tháp bờ của người chơi —
    /// tháp bị hạ phải xây lại, nên Lâu thuyền là loại địch duy nhất
    /// khiến bạn mất quân lương chứ không chỉ mất máu.
    /// </summary>
    [RequireComponent(typeof(EnemyShip))]
    public sealed class ShipGunner : MonoBehaviour
    {
        [SerializeField] float damage = 12f;
        [SerializeField] float fireRate = 0.5f;
        [SerializeField] float rangeInCells = 4f;

        EnemyShip ship;
        float cooldown;

        void Awake() => ship = GetComponent<EnemyShip>();

        float RangeWorld =>
            rangeInCells * (GridManager.Instance != null ? GridManager.Instance.CellSize : 1f);

        void Update()
        {
            if (ship == null || !ship.IsAlive) return;

            cooldown -= Time.deltaTime;
            if (cooldown > 0f) return;

            var target = FindTower();
            if (target == null) return;

            target.TakeDamage(new DamagePacket(damage, DamageType.Arrow, this));
            cooldown = 1f / Mathf.Max(0.01f, fireRate);
        }

        Health FindTower()
        {
            float rangeSqr = RangeWorld * RangeWorld;
            Health best = null;
            float bestDistance = float.MaxValue;

            var structures = Structure.Active;
            for (int i = 0; i < structures.Count; i++)
            {
                var structure = structures[i];
                if (structure == null || !structure.IsAlive) continue;

                float d = (structure.transform.position - transform.position).sqrMagnitude;
                if (d > rangeSqr || d >= bestDistance) continue;

                bestDistance = d;
                best = structure.Health;
            }

            return best;
        }
    }
}
