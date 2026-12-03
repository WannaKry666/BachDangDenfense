using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Đạn. Hai kiểu bay, và khác biệt giữa chúng là một quyết định thiết kế
    /// chứ không phải chuyện kỹ thuật:
    ///
    ///  · BÁM MỤC TIÊU (mũi tên, hoả tiễn) — đuổi tới khi trúng. Không bao giờ
    ///    trượt, nên tháp bắn đơn mục tiêu đáng tin ở mọi tốc độ địch.
    ///  · BAY TỚI MỘT ĐIỂM (máy bắn đá) — nhắm vào chỗ ĐOÁN TRƯỚC rồi nổ ở đó,
    ///    trúng ai thì trúng. Đạn bay hơn một giây nên thuyền nhanh chạy mất,
    ///    thuyền lớn chậm thì ăn đủ. Đó là điểm yếu của máy bắn đá, và nó sinh
    ///    ra từ hình học chứ không từ một dòng luật viết cho người chơi đọc.
    ///
    /// Luôn lấy từ pool, không Instantiate trực tiếp.
    /// </summary>
    public sealed class Projectile : MonoBehaviour
    {
        [SerializeField] float speed = 22f;
        [SerializeField] float hitRadius = 0.35f;
        [SerializeField] float maxLifetime = 4f;

        [Tooltip("Đạn bám mục tiêu nhắm cao hơn gốc thuyền bấy nhiêu — ngang mạn, trên mặt nước.")]
        [SerializeField] float aimHeight = 0.6f;

        [Tooltip("Độ cao vồng lên giữa đường bay của đạn ném. 0 là bay thẳng.")]
        [SerializeField] float arcHeight = 3.5f;

        EnemyShip target;
        ShotPayload payload;
        float age;
        System.Action<Projectile> onFinished;

        // Chế độ bay tới một điểm
        bool ballistic;
        Vector3 origin;
        Vector3 destination;
        float flightTime;
        float splashRadius;

        /// <summary>Bắn kiểu bám mục tiêu.</summary>
        public void Launch(EnemyShip enemy, in ShotPayload shot, System.Action<Projectile> finished)
        {
            target = enemy;
            payload = shot;
            age = 0f;
            onFinished = finished;
            ballistic = false;
        }

        /// <summary>
        /// Bắn kiểu ném: bay tới một điểm cố định rồi nổ trong bán kính.
        /// Mục tiêu không được ghi nhớ — bay tới đâu nổ ở đó.
        /// </summary>
        public void LaunchAt(Vector3 point, float radius, float travelSeconds,
                             in ShotPayload shot, System.Action<Projectile> finished)
        {
            payload = shot;
            age = 0f;
            onFinished = finished;

            ballistic = true;
            target = null;
            origin = transform.position;
            destination = point;
            splashRadius = radius;
            flightTime = Mathf.Max(0.05f, travelSeconds);
        }

        void Update()
        {
            age += Time.deltaTime;

            if (ballistic) UpdateBallistic();
            else UpdateHoming();
        }

        void UpdateHoming()
        {
            if (age >= maxLifetime || target == null || !target.IsAlive)
            {
                Finish();
                return;
            }

            // Nhắm vào mạn thuyền, không vào gốc toạ độ: gốc prefab thuyền địch nằm ở
            // ĐÁY thân, dưới mặt nước — nhắm thẳng vào đó thì đoạn cuối mũi tên lặn
            // xuống nước rồi mới trúng. Lộ rõ nhất với thuyền soái, vì nó bắn ngang
            // từ boong chứ không bắn chúc xuống từ trên tháp.
            Vector3 aim = target.transform.position + Vector3.up * aimHeight;
            Vector3 to = aim - transform.position;
            float step = speed * Time.deltaTime;

            if (to.sqrMagnitude <= (hitRadius + step) * (hitRadius + step))
            {
                ImpactVfx.Play(ImpactKind.ArrowHit, aim);
                HitSingle(target);
                Finish();
                return;
            }

            transform.position += to.normalized * step;
            transform.rotation = Quaternion.LookRotation(to, Vector3.up);
        }

        void UpdateBallistic()
        {
            float t = age / flightTime;

            if (t >= 1f)
            {
                Explode();
                Finish();
                return;
            }

            // Đường vòng cung: nội suy thẳng rồi cộng thêm một parabol.
            Vector3 flat = Vector3.Lerp(origin, destination, t);
            flat.y += arcHeight * 4f * t * (1f - t);

            Vector3 delta = flat - transform.position;
            transform.position = flat;

            if (delta.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(delta, Vector3.up);
        }

        /// <summary>Nổ tại chỗ, quét mọi thuyền trong bán kính.</summary>
        void Explode()
        {
            var ships = EnemyRegistry.Active;
            float radiusSqr = splashRadius * splashRadius;
            int hits = 0;

            // Duyệt ngược: HitSingle có thể giết và làm thuyền tự gỡ khỏi sổ.
            for (int i = ships.Count - 1; i >= 0; i--)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive || ship.Untargetable) continue;   // kỳ hạm đắm / đang chìm

                Vector3 flat = ship.transform.position - destination;
                flat.y = 0f;
                if (flat.sqrMagnitude > radiusSqr) continue;

                HitSingle(ship);
                hits++;
            }

            // Trúng thì tung bụi gỗ; trượt thì chỉ là một cột nước — người chơi
            // thấy ngay máy bắn đá của mình vừa ném hụt.
            var tide = TideSystem.Instance;
            Vector3 at = destination;
            if (tide != null) at.y = Mathf.Max(at.y, tide.WaterY);
            ImpactVfx.Play(hits > 0 ? ImpactKind.StoneHit : ImpactKind.WaterSplash, at);
        }

        void HitSingle(EnemyShip ship)
        {
            ship.Health.TakeDamage(payload.Packet);

            if (payload.CausesBurn)
                BurningStatus.Apply(
                    ship.gameObject,
                    payload.BurnDamagePerSecond,
                    payload.BurnDuration,
                    payload.Packet.Source);
        }

        void Finish()
        {
            var callback = onFinished;
            onFinished = null;
            target = null;
            callback?.Invoke(this);
        }
    }
}
