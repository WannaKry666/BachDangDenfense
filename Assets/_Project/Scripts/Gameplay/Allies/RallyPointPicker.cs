using BachDang.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Chọn doanh trại rồi bấm chỗ tập kết.
    ///
    /// Cùng một kiểu tương tác với việc ra lệnh cho Ngô Quyền đi
    /// (CommanderSelection): bấm chọn thứ mình muốn điều, rồi bấm chỗ đến.
    /// Một kiểu cho cả hai nên chỉ phải dạy người chơi một lần.
    ///
    /// Chạy SAU CommanderSelection (execution order -40 so với -50) nhưng TRƯỚC
    /// TowerInspector: nếu người chơi đang điều Ngô Quyền thì cú bấm thuộc về
    /// ông, còn nếu đang điều doanh trại thì nó không được rơi xuống thành
    /// "mở vòng nút công trình".
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class RallyPointPicker : MonoBehaviour
    {
        [SerializeField] Camera worldCamera;
        [SerializeField] TowerPlacer placer;

        [Tooltip("Bấm trong bấy nhiêu đơn vị quanh doanh trại thì tính là chọn nó.")]
        [Min(0.5f)] public float pickRadius = 1.6f;

        Barracks selected;

        public Barracks Selected => selected;

        void Awake()
        {
            if (worldCamera == null) worldCamera = Camera.main;
        }

        void Start()
        {
            if (placer == null) placer = Object.FindFirstObjectByType<TowerPlacer>();
        }

        void Update()
        {
            if (worldCamera == null) worldCamera = Camera.main;

            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) selected = null;

            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;

            if (PointerArbiter.IsOverUI || PointerArbiter.RightDragging) return;
            if (PointerArbiter.LeftClickConsumed) return;
            // Vòng chọn công trình đang mở thì cú bấm thuộc về nó.
            if (PointerArbiter.MenuOpen) return;

            var grid = GridManager.Instance;
            if (grid == null) return;

            var ray = worldCamera.ScreenPointToRay(mouse.position.ReadValue());
            if (!grid.TryRaycastPoint(ray, out Vector3 point)) return;

            var hit = BarracksNear(point);
            if (hit != null)
            {
                selected = hit;
                PointerArbiter.ConsumeLeftClick();
                return;
            }

            if (selected == null) return;

            // Bấm ra ngoài: đặt điểm tập kết. Không đặt được thì KHÔNG tiêu cú
            // bấm — để nó rơi xuống cho vòng nút công trình, đúng như khi ra lệnh
            // cho Ngô Quyền đi vào ô không đi được.
            if (selected.TrySetRally(point)) PointerArbiter.ConsumeLeftClick();
        }

        Barracks BarracksNear(Vector3 point)
        {
            var all = Object.FindObjectsByType<Barracks>(FindObjectsSortMode.None);

            Barracks best = null;
            float bestDistance = pickRadius * pickRadius;

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;

                Vector3 flat = all[i].transform.position - point;
                flat.y = 0f;

                float d = flat.sqrMagnitude;
                if (d >= bestDistance) continue;

                bestDistance = d;
                best = all[i];
            }

            return best;
        }
    }
}
