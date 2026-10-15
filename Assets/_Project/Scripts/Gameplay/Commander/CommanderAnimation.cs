using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Nối CommanderMotor với Animator của model Ngô Quyền đã gắn xương
    /// (MeshyImports/NgoQuyen_Rigged).
    ///
    /// Chỉ đẩy MỘT cờ "Moving" sang Animator; chuyển trạng thái nằm trong
    /// NgoQuyen.controller. Clip chạy là kiểu chạy tại chỗ (Hips không trôi),
    /// nên applyRootMotion phải tắt — CommanderMotor sở hữu vị trí của gốc.
    /// </summary>
    public sealed class CommanderAnimation : MonoBehaviour
    {
        static readonly int MovingId = Animator.StringToHash("Moving");
        static readonly int RunSpeedId = Animator.StringToHash("RunSpeed");

        [SerializeField] CommanderMotor motor;

        [Tooltip("Animator trên model con. Bỏ trống thì tìm trong các con.")]
        [SerializeField] Animator animator;

        [Tooltip("Clip chạy tự nó tiến bao nhiêu đơn vị mỗi giây khi model ở tỉ lệ 1 — đo " +
                 "từ bàn chân lúc chạm đất (lùi về sau đúng bằng tốc độ thân tiến). " +
                 "Clip được phát nhanh/chậm lại cho khớp CommanderMotor.speed, không thì " +
                 "chân trượt trên đất. NgoQuyen_Run: 5,60 ở tỉ lệ 1,39 → 4,03.")]
        [Min(0.1f)] public float runClipSpeed = 4.03f;

        void Awake()
        {
            if (motor == null) motor = GetComponent<CommanderMotor>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
        }

        void Update()
        {
            if (animator == null || motor == null) return;
            // Trên thuyền ông đứng ở mũi — thuyền đi chứ ông không chạy.
            animator.SetBool(MovingId, motor.IsMoving && !motor.Afloat);

            float natural = runClipSpeed * animator.transform.lossyScale.y;
            animator.SetFloat(RunSpeedId, motor.speed / Mathf.Max(0.01f, natural));
        }
    }
}
