using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Pháo thủ trên thuyền lớn (Lâu thuyền, thuyền bọc đá, kỳ hạm). Bắn phá tháp
    /// bờ của người chơi — tháp bị hạ phải xây lại, nên thuyền lớn khiến bạn mất
    /// quân lương chứ không chỉ mất máu.
    ///
    /// 2026-10-23: đạn bay thấy được (tên lửa thẳng hoặc đá ném vồng) và chỉ gây
    /// sát thương khi tới nơi — trước đây trừ máu tức thì, người chơi không biết
    /// tháp mình đang bị bắn. DOANH TRẠI KHÔNG BỊ BẮN (yêu cầu người chơi): quân
    /// lính là thứ người chơi dựa vào để chặn, mất doanh trại là mất cả lối chơi.
    /// </summary>
    [RequireComponent(typeof(EnemyShip))]
    public sealed class ShipGunner : MonoBehaviour
    {
        [SerializeField] float damage = 12f;
        [SerializeField] float fireRate = 0.5f;
        [SerializeField] float rangeInCells = 4f;

        [Tooltip("Bật: ném đá vồng cao, bay chậm (thuyền bọc đá). Tắt: tên bay thẳng.")]
        [SerializeField] bool lobbed;

        [Tooltip("Thời gian đạn bay tới tháp (giây).")]
        [Min(0.05f)][SerializeField] float flightSeconds = 0.6f;

        EnemyShip ship;
        float cooldown;

        void Awake() => ship = GetComponent<EnemyShip>();

        float RangeWorld =>
            rangeInCells * (GridManager.Instance != null ? GridManager.Instance.CellSize : 1f);

        void Update()
        {
            if (ship == null || !ship.IsAlive || ship.Untargetable) return;

            cooldown -= Time.deltaTime;
            if (cooldown > 0f) return;

            var target = FindTower();
            if (target == null) return;

            ShipShot.Fire(transform.position + Vector3.up * 1.2f, target,
                damage * ship.DamageMultiplier, flightSeconds, lobbed, this);
            GameAudio.Play(lobbed ? Sfx.CatapultShot : Sfx.BowShot, 0.6f);
            cooldown = 1f / Mathf.Max(0.01f, fireRate);
        }

        Structure FindTower()
        {
            float rangeSqr = RangeWorld * RangeWorld;
            Structure best = null;
            float bestDistance = float.MaxValue;

            var structures = Structure.Active;
            for (int i = 0; i < structures.Count; i++)
            {
                var structure = structures[i];
                if (structure == null || !structure.IsAlive || !structure.Targetable) continue;

                float d = (structure.transform.position - transform.position).sqrMagnitude;
                if (d > rangeSqr || d >= bestDistance) continue;

                bestDistance = d;
                best = structure;
            }

            return best;
        }
    }

    /// <summary>Một phát đạn của ShipGunner: bay tới tháp rồi mới trừ máu. Lấy từ pool.</summary>
    sealed class ShipShot : MonoBehaviour
    {
        static readonly Stack<ShipShot> pool = new();
        static Material arrowMat, stoneMat, trailMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => pool.Clear();

        Structure target;
        Vector3 from, to;
        float damage, flight, age;
        bool lobbed;
        Object source;
        Renderer body;
        TrailRenderer trail;

        public static void Fire(Vector3 from, Structure target, float damage, float flight, bool lobbed, Object source)
        {
            ShipShot shot = null;
            while (pool.Count > 0 && shot == null) shot = pool.Pop();
            if (shot == null) shot = Create();

            shot.target = target;
            shot.from = from;
            shot.to = AimPoint(target);
            shot.damage = damage;
            shot.flight = Mathf.Max(0.05f, flight);
            shot.age = 0f;
            shot.lobbed = lobbed;
            shot.source = source;
            shot.transform.position = from;
            shot.transform.localScale = Vector3.one * (lobbed ? 0.45f : 0.18f);
            shot.body.sharedMaterial = lobbed ? stoneMat : arrowMat;
            shot.trail.Clear();
            shot.trail.widthMultiplier = lobbed ? 0.25f : 0.1f;
            shot.gameObject.SetActive(true);
        }

        static Vector3 AimPoint(Structure s) => s.transform.position + Vector3.up * 1.2f;

        static ShipShot Create()
        {
            if (arrowMat == null)
            {
                arrowMat = VfxMaterials.Overlay(new Color(1f, 0.55f, 0.2f, 1f));
                stoneMat = VfxMaterials.Overlay(new Color(0.35f, 0.32f, 0.3f, 1f));
                trailMat = VfxMaterials.Particle(new Color(1f, 0.7f, 0.35f, 0.7f), true);
            }

            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ShipShot";
            Object.Destroy(go.GetComponent<Collider>());
            var shot = go.AddComponent<ShipShot>();
            shot.body = go.GetComponent<Renderer>();
            shot.body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            shot.trail = go.AddComponent<TrailRenderer>();
            shot.trail.sharedMaterial = trailMat;
            shot.trail.time = 0.25f;
            shot.trail.minVertexDistance = 0.1f;
            shot.trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            shot.trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return shot;
        }

        void Update()
        {
            // Tháp còn đứng thì bám theo nó (tháp không chạy, nhưng có thể bị nâng cấp/thay).
            if (target != null) to = AimPoint(target);

            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / flight);
            Vector3 p = Vector3.Lerp(from, to, t);
            float arc = lobbed ? 4f : 0.8f;
            p.y += arc * 4f * t * (1f - t);
            transform.position = p;

            if (t < 1f) return;

            if (target != null && target.IsAlive)
            {
                target.Health.TakeDamage(new DamagePacket(damage, lobbed ? DamageType.Impact : DamageType.Arrow, source));
                ImpactVfx.Play(lobbed ? ImpactKind.StoneHit : ImpactKind.ArrowHit, to);
            }
            Recycle();
        }

        void Recycle()
        {
            target = null;
            source = null;
            gameObject.SetActive(false);
            pool.Push(this);
        }
    }
}
