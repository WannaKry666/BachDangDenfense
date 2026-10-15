using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Lính đứng trên tháp / boong thuyền — chỉ là hình, không có logic trận.
    ///
    /// Trên tháp: quay mặt theo hướng ngắm của Turret (Tower.AimAt xoay Turret
    /// về phía thuyền địch) và ngả người ra sau một nhịp mềm khi tháp bắn. Nhận
    /// biết phát bắn bằng cách đọc chính cú giật của Turret (góc ngửa vượt ngưỡng).
    ///
    /// Trên thuyền: bình thường đứng lắc lư, ngoái nhìn. Khi thuyền áp mạn giáp
    /// lá cà (AlliedUnit.State == Engaged, EnemyShip.IsEngaged, hay thuyền soái
    /// đang giữ một chiếc — CommanderCombat.Prey) thì quay về
    /// phía thuyền kia và đâm giáo theo nhịp: lùi lấy đà — lao tới — thu về.
    /// Nhịp chậm, có trọng lượng (grounded/weighty); mỗi người lệch pha để cả
    /// boong không đâm đồng loạt như múa. Người đầu tiên toé tia lửa lúc chạm.
    /// </summary>
    public sealed class CrewMember : MonoBehaviour
    {
        [Tooltip("Turret của tháp. Để trống với lính trên thuyền.")]
        public Transform aim;
        [Tooltip("Lệch hướng riêng của người này so với hướng ngắm (độ).")]
        public float yawOffset;
        [Tooltip("Tốc độ quay người (độ/giây) — người thật không xoay tức thì.")]
        public float turnSpeed = 160f;
        [Tooltip("Góc ngả người khi bắn (độ).")]
        public float recoilLean = 9f;
        [Tooltip("Thời gian một nhịp bắn: ngả ra rồi trở lại (giây).")]
        public float recoilTime = 0.45f;

        [Header("Giáp lá cà (trên thuyền)")]
        [Tooltip("Một nhịp đâm (giây).")]
        public float thrustPeriod = 0.95f;
        [Tooltip("Tầm lao người tới trước, tính theo chiều cao người.")]
        public float lungeReach = 0.28f;

        float yaw;
        float recoil = 1f;
        bool wasKicked;
        float idlePhase;
        Quaternion restLocal;
        Vector3 restLocalPos;

        AlliedUnit ally;
        EnemyShip enemy;
        CommanderCombat flagship;
        int index;
        float lastSpark = -1f;

        void OnEnable()
        {
            yaw = transform.eulerAngles.y;
            restLocal = transform.localRotation;
            restLocalPos = transform.localPosition;
            idlePhase = (transform.position.x * 1.7f + transform.position.z * 2.3f) % 6.2831f;
            ally = GetComponentInParent<AlliedUnit>();
            enemy = GetComponentInParent<EnemyShip>();
            flagship = GetComponentInParent<CommanderCombat>();
            index = transform.GetSiblingIndex();
        }

        void LateUpdate()
        {
            if (aim != null) { TowerPose(); return; }

            Vector3? foe = Foe();
            if (foe.HasValue) { Fight(foe.Value); return; }

            // Đứng trên boong: lắc lư theo thân và ngoái nhìn chậm.
            float t = Time.time + idlePhase;
            float look = Mathf.Sin(t * 0.23f) * 25f * Mathf.Clamp01(Mathf.Sin(t * 0.11f) * 2f);
            transform.localPosition = Vector3.Lerp(transform.localPosition, restLocalPos, 1f - Mathf.Exp(-8f * Time.deltaTime));
            transform.localRotation = Quaternion.Slerp(transform.localRotation,
                restLocal * Quaternion.Euler(Mathf.Sin(t * 0.9f) * 1.5f, look, 0f), 1f - Mathf.Exp(-6f * Time.deltaTime));
        }

        Vector3? Foe()
        {
            if (ally != null && ally.State == AlliedUnit.Mode.Engaged && ally.Prey != null) return ally.Prey.transform.position;
            if (enemy != null && enemy.IsEngaged && enemy.EngagedBy != null) return enemy.EngagedBy.transform.position;
            if (flagship != null && flagship.Prey != null) return flagship.Prey.transform.position;
            return null;
        }

        void Fight(Vector3 foe)
        {
            float dt = Time.deltaTime;
            Vector3 to = foe - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 1e-4f) return;
            Vector3 dir = to.normalized;
            float targetYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg + yawOffset * 0.5f;
            yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, turnSpeed * 1.5f * dt);

            // Nhịp đâm: 0–0,45 lùi lấy đà (chậm), 0,45–0,6 lao (nhanh), 0,6–1 thu về.
            float phase = Mathf.Repeat(Time.time / thrustPeriod + index * 0.37f + idlePhase * 0.1f, 1f);
            float drive;
            if (phase < 0.45f) drive = -Mathf.SmoothStep(0f, 1f, phase / 0.45f) * 0.35f;
            else if (phase < 0.6f) drive = Mathf.Lerp(-0.35f, 1f, EaseOut((phase - 0.45f) / 0.15f));
            else drive = Mathf.Lerp(1f, 0f, Mathf.SmoothStep(0f, 1f, (phase - 0.6f) / 0.4f));

            float h = transform.lossyScale.y;
            Vector3 worldOffset = dir * (drive * lungeReach * h);
            // Hạ trọng tâm khi lao (khuỵu gối), đứng lên khi thu về.
            worldOffset.y = -Mathf.Max(0f, drive) * 0.06f * h;
            var parent = transform.parent;
            Vector3 localOffset = parent != null ? parent.InverseTransformVector(worldOffset) : worldOffset;
            transform.localPosition = restLocalPos + localOffset;
            transform.rotation = Quaternion.Euler(drive * 16f, yaw, Mathf.Sin(phase * 6.2831f) * 3f);

            // Tia lửa và tiếng giáo va lúc mũi giáo chạm: một người mỗi thuyền, không
            // quá dày. Nhiều cặp thuyền cùng giáp lá cà thì GameAudio tự chặn bằng
            // minInterval của ô MeleeClash, không thành một tràng lách cách.
            if (index == 0 && phase > 0.55f && phase < 0.62f && Time.time - lastSpark > thrustPeriod * 0.8f)
            {
                lastSpark = Time.time;
                ImpactVfx.Play(ImpactKind.ArrowHit, Vector3.Lerp(transform.position, foe, 0.5f) + Vector3.up * h * 0.6f);
                GameAudio.Play(Sfx.MeleeClash, 0.7f);
            }
        }

        static float EaseOut(float x) => 1f - (1f - x) * (1f - x) * (1f - x);

        void TowerPose()
        {
            float dt = Time.deltaTime;
            Vector3 f = aim.forward;
            Vector3 flat = new Vector3(f.x, 0f, f.z);
            if (flat.sqrMagnitude > 1e-4f)
            {
                float target = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg + yawOffset;
                yaw = Mathf.MoveTowardsAngle(yaw, target, turnSpeed * dt);
            }

            // Cú giật của Turret là ngửa lên (forward.y dương). Qua ngưỡng = vừa bắn.
            bool kicked = f.y > 0.08f;
            if (kicked && !wasKicked) recoil = 0f;
            wasKicked = kicked;
            if (recoil < 1f) recoil = Mathf.Min(1f, recoil + dt / Mathf.Max(0.05f, recoilTime));

            float shaped = recoil < 0.2f ? Mathf.SmoothStep(0f, 1f, recoil / 0.2f)
                                         : Mathf.SmoothStep(1f, 0f, (recoil - 0.2f) / 0.8f);
            transform.rotation = Quaternion.Euler(-recoilLean * shaped, yaw, 0f);
        }
    }
}
