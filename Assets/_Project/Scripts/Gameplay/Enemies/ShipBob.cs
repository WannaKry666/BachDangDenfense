using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Nhấp nhô thân thuyền theo sóng.
    ///
    /// Không dùng animation clip: thuyền không có xương, và một clip cố định
    /// thì con nào cũng lắc giống hệt con nào. Vài hàm sin lệch pha theo từng
    /// đối tượng cho ra cả hạm đội không con nào trùng nhịp, tốn gần như không
    /// gì.
    ///
    /// Áp lên MODEL CON chứ không phải gốc: EnemyShip ghi đè vị trí và hướng
    /// của gốc mỗi khung hình theo spline, đụng vào đó là hai bên giành nhau.
    ///
    /// Mắc cạn thì ngừng nhấp nhô và nghiêng hẳn sang một bên. Đây không phải
    /// trang trí — nó là tín hiệu duy nhất cho người chơi biết con thuyền đã
    /// dính bãi cọc, nhìn từ camera chiến thuật thì tốc độ chậm lại rất khó thấy.
    /// </summary>
    public sealed class ShipBob : MonoBehaviour
    {
        [Tooltip("Thân thuyền để lắc. Bỏ trống thì lấy con đầu tiên.")]
        [SerializeField] Transform hull;

        [Header("Lúc nổi")]
        [Tooltip("Biên độ nhấp nhô theo trục đứng, tính bằng đơn vị thế giới.")]
        [SerializeField] float heave = 0.06f;
        [Tooltip("Góc lắc ngang tối đa, độ.")]
        [SerializeField] float roll = 2.2f;
        [Tooltip("Góc chúi mũi tối đa, độ.")]
        [SerializeField] float pitch = 1.1f;
        [Tooltip("Số chu kỳ mỗi giây.")]
        [SerializeField] float rate = 0.45f;

        [Header("Lúc mắc cạn")]
        [Tooltip("Góc nghiêng hẳn khi dính bãi cọc, độ.")]
        [SerializeField] float listAngle = 11f;
        [Tooltip("Giây để nghiêng hết, và để dựng lại nếu thoát được.")]
        [SerializeField] float listTime = 0.8f;

        EnemyShip ship;
        Vector3 restPosition;
        Quaternion restRotation;
        float phase;
        float list;

        void Awake()
        {
            ship = GetComponent<EnemyShip>();
            if (hull == null && transform.childCount > 0) hull = transform.GetChild(0);
            if (hull == null) { enabled = false; return; }

            restPosition = hull.localPosition;
            restRotation = hull.localRotation;

            // Lệch pha theo từng đối tượng, nếu không cả hạm đội lắc như một.
            phase = Random.value * Mathf.PI * 2f;
        }

        void LateUpdate()
        {
            if (hull == null) return;

            bool grounded = ship != null && ship.IsGrounded;
            float step = Time.deltaTime / Mathf.Max(listTime, 0.01f);
            list = Mathf.MoveTowards(list, grounded ? 1f : 0f, step);

            float t = Time.time * rate * Mathf.PI * 2f + phase;

            // Nổi bao nhiêu thì còn lắc bấy nhiêu: mắc cạn là nằm im.
            float afloat = 1f - list;

            float y = Mathf.Sin(t) * heave * afloat;
            float rollAngle = Mathf.Sin(t * 0.83f + 1.3f) * roll * afloat
                            + list * listAngle;
            float pitchAngle = Mathf.Sin(t * 1.27f + 2.6f) * pitch * afloat;

            hull.localPosition = restPosition + new Vector3(0f, y, 0f);
            hull.localRotation = restRotation * Quaternion.Euler(pitchAngle, 0f, rollAngle);
        }
    }
}
