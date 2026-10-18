using BachDang.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Bấm chọn một NHÓM thuỷ quân, rồi bấm chỗ muốn nhóm ấy tới.
    ///
    /// Đơn vị điều khiển là cả nhóm ba chiếc của một doanh trại, không phải
    /// từng chiếc. Ba chiếc ấy sinh ra cùng nhau, chết rồi thả lại cùng nhau,
    /// và chặn được gì cũng là nhờ đứng cạnh nhau — bắt người chơi bấm ba lần
    /// để làm một việc thì chỉ tổ đếm thêm cú bấm chứ không thêm quyết định nào.
    ///
    /// Cùng một cách dùng với Ngô Quyền, cố ý: người chơi đã học "bấm chọn rồi
    /// bấm chỗ đến" một lần thì không phải học lại lần hai.
    ///
    /// Chuột trái có năm nơi muốn dùng, nên thứ tự phải cố định. Thứ tự ấy
    /// không nằm trong file nào cả — nó nằm ở DefaultExecutionOrder:
    ///
    ///   -50  CommanderSelection   chọn/điều Ngô Quyền
    ///   -45  AllySelection        chọn/điều thuỷ quân   ← file này
    ///   -40  RallyPointPicker     dời cờ hiệu doanh trại
    ///   -30  BuildRing            vòng chọn công trình
    ///     0  TowerInspector       vòng nút công trình
    ///
    /// Ai chạy trước thì được quyền TIÊU cú bấm; ai không tiêu thì nhường
    /// xuống dưới. Nhờ vậy bấm lên bờ trong khi đang chọn nhóm vẫn mở được
    /// vòng nút của tháp, thay vì sai thuyền bò lên cạn.
    ///
    /// Chọn theo khoảng cách TRÊN MÀN HÌNH chứ không raycast vật lý: thuyền ta
    /// không có collider, và phép thử theo pixel thì đúng ở mọi góc camera mà
    /// không phải dựng thêm layer nào.
    /// </summary>
    [DefaultExecutionOrder(-45)]
    public sealed class AllySelection : MonoBehaviour
    {
        [SerializeField] Camera worldCamera;

        [Header("Chọn")]
        [Tooltip("Bấm trong bấy nhiêu pixel quanh một chiếc thì tính là trúng nhóm của nó.")]
        [Min(4f)] public float selectPixelRadius = 34f;

        [Tooltip("Ngắm vào ngang thân thuyền chứ không vào sống đáy.")]
        [Min(0f)] public float pickHeight = 0.6f;

        /// <summary>Doanh trại đang được chọn — tức cả nhóm quân của nó.</summary>
        public Barracks Selected { get; private set; }

        void Awake()
        {
            if (worldCamera == null) worldCamera = Camera.main;
        }

        void Update()
        {
            if (worldCamera == null) worldCamera = Camera.main;

            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) Deselect();

            var mouse = Mouse.current;
            if (mouse == null) return;

            if (mouse.rightButton.wasPressedThisFrame) Deselect();
            if (!mouse.leftButton.wasPressedThisFrame) return;

            if (PointerArbiter.IsOverUI || PointerArbiter.RightDragging) return;
            if (PointerArbiter.MenuOpen) return;

            // Ngô Quyền chạy trước và có thể đã tiêu cú bấm này.
            if (PointerArbiter.LeftClickConsumed) return;

            Vector2 screen = mouse.position.ReadValue();

            var hit = UnitUnder(screen);
            if (hit != null)
            {
                // Bấm lại vào nhóm đang chọn thì bỏ chọn, giống Ngô Quyền.
                if (Selected == hit.Home) Deselect();
                else Select(hit.Home);
                PointerArbiter.ConsumeLeftClick();
                return;
            }

            if (Selected == null) return;

            TryOrderMove(screen);
        }

        /// <summary>
        /// Ra lệnh tới một ô SÔNG. Bấm lên bờ thì không tiêu cú bấm — xem ghi
        /// chú đầu file: thuyền không bò lên cạn được, nên cú bấm ấy gần như
        /// chắc chắn là người chơi đang muốn xem thứ gì đó trên bờ.
        /// </summary>
        void TryOrderMove(Vector2 screen)
        {
            var grid = GridManager.Instance;
            if (grid == null || worldCamera == null) return;

            if (!grid.TryRaycastCell(worldCamera.ScreenPointToRay(screen), out var cell)) return;
            if (grid.GetTile(cell) != TileType.River) return;

            Selected.OrderSquad(grid.CellToWorld(cell));
            PointerArbiter.ConsumeLeftClick();
        }

        AlliedUnit UnitUnder(Vector2 screen)
        {
            if (worldCamera == null) return null;

            var units = AllyRegistry.Active;

            // Trước hết: bấm trúng thân thuyền nào (hộp bao mô hình), lấy chiếc
            // gần camera nhất. Vòng pixel bên dưới chỉ là dự phòng cho lúc zoom
            // xa — zoom sát thì thuyền dài hơn hẳn 34 pixel quanh một điểm.
            Ray ray = worldCamera.ScreenPointToRay(screen);
            AlliedUnit hitBody = null;
            float hitDistance = float.MaxValue;

            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (unit == null || !unit.IsAlive || unit.Home == null) continue;
                if (!PickVolume.Raycast(unit.transform, ray, out float along)) continue;
                if (along >= hitDistance) continue;

                hitDistance = along;
                hitBody = unit;
            }

            if (hitBody != null) return hitBody;

            AlliedUnit best = null;
            float bestDistance = selectPixelRadius * selectPixelRadius;

            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (unit == null || !unit.IsAlive || unit.Home == null) continue;

                Vector3 world = unit.transform.position + Vector3.up * pickHeight;
                Vector3 projected = worldCamera.WorldToScreenPoint(world);

                // z âm nghĩa là nó đang ở sau lưng camera.
                if (projected.z <= 0f) continue;

                float d = ((Vector2)projected - screen).sqrMagnitude;
                if (d >= bestDistance) continue;

                bestDistance = d;
                best = unit;
            }

            return best;
        }

        public void Select(Barracks squad)
        {
            if (Selected == squad) return;

            if (Selected != null) Selected.SetSquadSelected(false);

            Selected = squad;

            if (Selected != null)
            {
                Selected.SetSquadSelected(true);

                // Chỉ một thứ được chọn một lúc — xem CommanderSelection.Select.
                if (commander == null) commander = Object.FindFirstObjectByType<CommanderSelection>();
                if (commander != null) commander.Deselect();
            }
        }

        CommanderSelection commander;

        public void Deselect() => Select(null);
    }
}
