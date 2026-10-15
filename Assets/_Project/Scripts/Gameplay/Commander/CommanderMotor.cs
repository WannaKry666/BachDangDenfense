using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Đôi chân của Ngô Quyền — hoặc con thuyền của ông khi <see cref="afloat"/>.
    ///
    /// Không dùng NavMesh: cảnh không có NavMeshSurface nào, và cũng không cần
    /// bake. GridManager đã biết ô nào đi được rồi — Bờ, Lau sậy, Gò cao.
    /// Người chơi tự chỉ chỗ đến nên cũng chẳng cần tìm đường, chỉ cần đi thẳng
    /// và trượt dọc mép bờ khi cạ vào.
    ///
    /// Ông đi trên một mặt phẳng: cảnh không có Terrain, nên cao độ lấy thẳng
    /// từ mặt phẳng lưới, đúng cái mặt phẳng mà camera và việc đặt tháp dùng.
    /// </summary>
    public sealed class CommanderMotor : MonoBehaviour
    {
        [Header("Di chuyển")]
        [Tooltip("Đơn vị thế giới mỗi giây. Ô lưới rộng 2 đơn vị, nên 7 là ~3,5 ô/giây — " +
                 "nhanh hơn mọi thuyền, kể cả Mông đồng (4.5).")]
        [Min(0.5f)] public float speed = 7f;

        [Tooltip("Tốc độ xoay người về hướng đi.")]
        [Min(1f)] public float turnSpeed = 12f;

        [Tooltip("Gần đích bấy nhiêu thì coi như đã tới.")]
        [Min(0.02f)] public float arriveDistance = 0.2f;

        [Tooltip("Model trong prefab xoay sẵn bao nhiêu độ quanh trục Y so với gốc. " +
                 "NgoQuyen_Rigged mặt sẵn về +Z nên để 0. Model nào gắn lệch thì bù ở đây — " +
                 "không có nó thì ông đi ngang như cua.")]
        [Range(-180f, 180f)] public float facingOffsetDegrees;

        [Header("Thuyền soái")]
        [Tooltip("Ông đứng trên chiến thuyền và đi trên lòng sông thay vì trên bờ.\n\n" +
                 "Trên bờ ông chỉ ở được một bên sông, nên vòng tầm lệnh không bao giờ " +
                 "với tới bờ bên kia. Trên nước thì cả ba luồng, cả hai bờ đều tới được. " +
                 "Xem docs/PLAN-NgoQuyen-ThuyenSoai.md.")]
        public bool afloat = true;

        [Tooltip("Gốc prefab nằm cao hơn mặt nước bấy nhiêu. Âm là thân thuyền " +
                 "chìm xuống nước một chút.")]
        public float waterlineOffset = -0.15f;

        Vector3 destination;
        bool moving;

        /// <summary>Đang trên đường tới đích. CommanderAnimation đọc để chuyển Idle ↔ Run.</summary>
        public bool IsMoving => moving;

        /// <summary>Đang đi trên thuyền. Trên thuyền ông đứng, không chạy.</summary>
        public bool Afloat => afloat;

        public Vector3 Destination => destination;

        float GroundY => GridManager.Instance != null ? GridManager.Instance.Origin.y : 0f;

        /// <summary>
        /// Chân ông đặt lên mặt đất THẬT, không phải mặt phẳng lưới. Lưới phẳng
        /// ở y = 0 còn bờ sông cao gần một đơn vị, nên lấy y của lưới thì ông
        /// lún tới đầu gối mỗi lần đi lên gò.
        /// </summary>
        Vector3 OnGround(Vector3 p)
        {
            if (afloat)
            {
                // Nổi theo triều — cùng mặt nước mà thuyền ta và thuyền địch dùng.
                var tide = TideSystem.Instance;
                p.y = (tide != null ? tide.WaterY : GroundY) + waterlineOffset;
                return p;
            }

            p.y = TerrainSurface.Height(p, GroundY);
            return p;
        }

        /// <summary>
        /// Ông đứng được ở điểm này không — trên thuyền là ô sông, trên bờ là ô
        /// đi được và không vướng cồn đá. CommanderSelection hỏi trước khi ra lệnh.
        /// Thuyền chỉ đòi ô sông, không đòi đủ rộng cho cả thân: bấm sát bờ thì
        /// tìm đường tự đưa thuyền tới chỗ rộng gần nhất, khỏi nuốt mất cú bấm.
        /// </summary>
        public bool CanStandAt(Vector3 worldPoint) =>
            afloat ? WaterPathfinder.IsWater(worldPoint) : Walkable(worldPoint, true);

        /// <summary>Điểm này đặt lên mặt nước (thuyền) hoặc mặt đất (đi bộ).</summary>
        public Vector3 OnSurface(Vector3 worldPoint) => OnGround(worldPoint);

        void Start()
        {
            // Ở Start chứ không phải Awake: GridManager.Instance chỉ chắc chắn
            // có sau khi mọi Awake đã chạy xong.
            if (afloat && !HullPathfinder.IsClear(transform.position)
                && TryNearestWater(transform.position, out Vector3 water))
                transform.position = water;

            destination = transform.position;
            transform.position = OnGround(transform.position);
        }

        /// <summary>
        /// Điểm nước gần nhất đủ rộng cho cả thân thuyền soái (không có thì điểm
        /// nước gần nhất), quét từng vòng nửa ô một. Để prefab còn đặt trên bờ
        /// (chỗ cũ của bản đi bộ) vẫn tự xuống nước khi vào trận.
        /// </summary>
        public static bool TryNearestWater(Vector3 from, out Vector3 water) =>
            TryNearest(from, HullPathfinder.IsClear, out water)
            || TryNearest(from, WaterPathfinder.IsWater, out water);

        static bool TryNearest(Vector3 from, System.Func<Vector3, bool> ok, out Vector3 found)
        {
            const float ring = 0.5f;
            for (int r = 1; r <= 60; r++)
            for (int i = 0; i < r * 8; i++)
            {
                float a = i * Mathf.PI * 2f / (r * 8);
                Vector3 p = from + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (r * ring);
                if (ok(p)) { found = p; return true; }
            }
            found = from;
            return false;
        }

        /// <summary>
        /// Ra lệnh đi tới một điểm. Bên gọi tự lo việc kiểm ô có đi được không —
        /// CommanderSelection làm việc đó trước khi gọi, để cú bấm vào ô không
        /// đi được còn rơi xuống cho bảng thông tin tháp nhận.
        /// </summary>
        public void MoveTo(Vector3 worldPoint)
        {
            destination = new Vector3(worldPoint.x, GroundY, worldPoint.z);
            moving = true;

            // Vòng qua đá và bệ. Không tìm được (chưa có lưới) thì đi thẳng như cũ.
            bool found = afloat
                ? HullPathfinder.TryFind(transform.position, destination, waypoints)
                : WalkPathfinder.TryFind(transform.position, destination, waypoints);
            if (!found || waypoints.Count == 0)
            {
                waypoints.Clear();
                waypoints.Add(destination);
            }
            // Đích không tới được thì điểm cuối là chỗ gần nhất tới được.
            destination = waypoints[waypoints.Count - 1];
            Ordered?.Invoke(destination);
        }

        /// <summary>
        /// Vừa nhận lệnh đi, kèm đích thật (sau khi tìm đường). CommanderCombat lấy
        /// đích này làm chỗ canh mới. Báo bằng sự kiện chứ không để bên kia tự dò
        /// "vừa đi xong": lệnh đi một quãng ngắn bắt đầu và kết thúc gọn trong một
        /// khung hình, dò theo IsMoving là bỏ lỡ.
        /// </summary>
        public event System.Action<Vector3> Ordered;

        public void Stop()
        {
            moving = false;
            waypoints.Clear();
        }

        readonly List<Vector3> waypoints = new();

        /// <summary>Các điểm còn phải đi qua, điểm cuối là đích. Để vẽ và để kiểm.</summary>
        public IReadOnlyList<Vector3> Waypoints => waypoints;

        void Update()
        {
            if (!moving)
            {
                // Đứng yên vẫn phải nổi theo triều — không thì nước rút, thuyền treo lơ lửng.
                if (afloat) transform.position = OnGround(transform.position);
                return;
            }

            Vector3 position = transform.position;
            Vector3 to = waypoints.Count > 0 ? waypoints[0] - position : destination - position;
            to.y = 0f;

            // Điểm giữa đường thì chạm là qua, không phải dừng hẳn rồi mới rẽ.
            bool last = waypoints.Count <= 1;
            float reach = last ? arriveDistance : Mathf.Max(arriveDistance, speed * Time.deltaTime);
            if (to.sqrMagnitude <= reach * reach)
            {
                if (!last)
                {
                    waypoints.RemoveAt(0);
                    return;
                }
                Stop();
                return;
            }

            Vector3 step = to.normalized * (speed * Time.deltaTime);

            // Đừng vọt qua đích rồi giật ngược lại khi khung hình chậm.
            if (step.sqrMagnitude > to.sqrMagnitude) step = to;

            transform.position = OnGround(Slide(position, step));
            Face(to);
        }

        /// <summary>
        /// Đi thẳng nếu được; vướng thì thử trượt theo từng trục một.
        /// Nhờ vậy men theo mép bờ vẫn đi tiếp được thay vì dính cứng vào tường.
        /// </summary>
        Vector3 Slide(Vector3 from, Vector3 step)
        {
            // Lỡ đang đứng lẹm vào đá (vị trí đặt sẵn trong cảnh, đá mới thêm) thì
            // bỏ qua đá cho tới khi ra khỏi — không thì bước nào cũng bị chặn và
            // ông đứng chôn chân tại đó cả trận.
            // Thuyền soái cũng vậy: đang sát bờ (vừa áp mạn một chiếc đi men bờ) thì
            // chỉ đòi ô nước dưới tâm cho tới khi ra được chỗ rộng.
            bool rocks = afloat ? HullPathfinder.IsClear(from) : !WalkMask.Blocks(from);

            Vector3 full = from + step;
            if (Walkable(full, rocks)) return full;

            Vector3 alongX = from + new Vector3(step.x, 0f, 0f);
            if (Walkable(alongX, rocks)) return alongX;

            Vector3 alongZ = from + new Vector3(0f, 0f, step.z);
            if (Walkable(alongZ, rocks)) return alongZ;

            // Bị kẹt hẳn — bỏ lệnh, đừng để ông rung tại chỗ mãi.
            Stop();
            return from;
        }

        /// <summary>
        /// Trên bờ: loại ô phải đi được (bờ, lau, gò), và — nếu <paramref name="checkRocks"/> —
        /// không vướng cồn đá. Đá tràn qua biên ô nên lưới ô không tự biết.
        /// Trên thuyền: <paramref name="checkRocks"/> nghĩa là đòi nước quanh cả thân.
        /// </summary>
        bool Walkable(Vector3 worldPoint, bool checkRocks)
        {
            // Trên thuyền: chỉ ô sông. Cồn đá giữa sông là ô gò cao nên tự bị chặn.
            if (afloat) return checkRocks ? HullPathfinder.IsClear(worldPoint) : WaterPathfinder.IsWater(worldPoint);

            if (checkRocks && WalkMask.Blocks(worldPoint)) return false;

            var grid = GridManager.Instance;
            if (grid == null) return true;
            return grid.IsWalkable(grid.WorldToCell(worldPoint));
        }

        /// <summary>Quay mũi dần về hướng này. CommanderCombat dùng khi đậu sát mạn địch.</summary>
        public void Face(Vector3 direction)
        {
            if (direction.sqrMagnitude < 0.0001f) return;

            // Xoay gốc prefab, rồi trừ đi độ lệch sẵn có của model — đích đến là
            // MODEL nhìn về hướng đi, không phải cái gốc vô hình nhìn về hướng đi.
            Quaternion look = Quaternion.LookRotation(direction.normalized, Vector3.up)
                            * Quaternion.Euler(0f, facingOffsetDegrees, 0f);

            transform.rotation = Quaternion.Slerp(
                transform.rotation, look, turnSpeed * Time.deltaTime);
        }

        void OnDrawGizmosSelected()
        {
            if (!moving) return;
            Gizmos.color = new Color(0.85f, 0.72f, 0.28f, 0.8f);
            Vector3 prev = transform.position;
            foreach (var p in waypoints) { Gizmos.DrawLine(prev, p); prev = p; }
            Gizmos.DrawWireSphere(destination, 0.4f);
        }
    }
}
