using BachDang.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Bấm chọn Ngô Quyền, rồi bấm chỗ đến.
    ///
    /// Chuột trái có bốn nơi muốn dùng, nên phải có một thứ tự rõ ràng —
    /// nếu không thì một cú bấm làm ba script cùng phản ứng:
    ///
    ///  1. Con trỏ trên giao diện, hoặc đang xoay camera → bỏ qua hết
    ///  2. Shop đang cầm một loại công trình → cú bấm thuộc về việc đặt
    ///  3. Bấm trúng Ngô Quyền → chọn ông (đang chọn rồi thì bỏ chọn)
    ///  4. Đang chọn ông, bấm lên ô đi được VÀ CÒN TRỐNG → ra lệnh đi tới
    ///  5. Còn lại → nhả cho TowerInspector mở vòng nút công trình
    ///
    /// Điều kiện "còn trống" ở bước 4 là cố ý: bấm lên một cái tháp đang đứng
    /// trên bờ thì người chơi muốn xem cái tháp đó, không phải sai ông đi tới
    /// đứng đè lên nó. Không tiêu cú bấm thì nó rơi xuống đúng nơi cần.
    ///
    /// Chạy sớm hơn TowerInspector nhờ DefaultExecutionOrder âm, nên cờ
    /// PointerArbiter.LeftClickConsumed luôn được đặt trước khi bên kia đọc.
    ///
    /// Chọn ông bằng khoảng cách TRÊN MÀN HÌNH chứ không bằng raycast vật lý:
    /// prefab SoaiKy không có collider nào, và một phép thử theo pixel thì
    /// đúng ở mọi góc camera mà không phải dựng thêm layer hay collider.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class CommanderSelection : MonoBehaviour
    {
        [SerializeField] CommanderMotor commander;
        [SerializeField] TowerPlacer placer;
        [SerializeField] Camera worldCamera;

        [Header("Chọn")]
        [Tooltip("Bấm trong bấy nhiêu pixel quanh ông thì tính là bấm trúng ông.")]
        [Min(4f)] public float selectPixelRadius = 36f;

        [Tooltip("Ngắm vào ngang thân chứ không vào gót chân, để bấm vào người là trúng.")]
        [Min(0f)] public float pickHeight = 1.3f;

        [Tooltip("Ngắm vào transform này thay vì gốc prefab. Trong SoaiKy, Ngô Quyền " +
                 "đứng lệch 0.9 đơn vị khỏi chân cột cờ, nên ngắm vào gốc là bấm hụt. " +
                 "Bỏ trống thì dùng chính gốc.")]
        [SerializeField] Transform pickTarget;

        [Tooltip("Gốc của mô hình thuyền để bấm trúng theo hộp bao. Bỏ trống thì " +
                 "dùng chính Ngô Quyền (CommanderMotor).")]
        [SerializeField] Transform pickVolumeRoot;

        [Tooltip("Vật đánh dấu hiện lên khi ông đang được chọn. Có thể bỏ trống.")]
        [SerializeField] GameObject selectionMarker;

        public bool IsSelected { get; private set; }

        void Awake()
        {
            if (commander == null) commander = Object.FindFirstObjectByType<CommanderMotor>();
            if (worldCamera == null) worldCamera = Camera.main;
            SetMarker(false);
        }

        void Start()
        {
            if (placer == null) placer = Object.FindFirstObjectByType<TowerPlacer>();
        }

        void Update()
        {
            if (worldCamera == null) worldCamera = Camera.main;

            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) Deselect();

            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;

            if (PointerArbiter.IsOverUI || PointerArbiter.RightDragging) return;
            // Vòng chọn công trình đang mở thì cú bấm thuộc về nó.
            if (PointerArbiter.MenuOpen) return;
            if (commander == null) return;

            Vector2 screen = mouse.position.ReadValue();

            if (IsOverCommander(screen))
            {
                // Bấm lại vào ông khi đang chọn thì bỏ chọn — Esc và chuột phải
                // không phải ai cũng nghĩ ra, còn bấm lại chỗ vừa bấm thì ai cũng thử.
                if (IsSelected) Deselect();
                else Select();
                PointerArbiter.ConsumeLeftClick();
                return;
            }

            if (!IsSelected) return;

            TryOrderMove(screen);
        }

        void TryOrderMove(Vector2 screen)
        {
            var grid = GridManager.Instance;
            if (grid == null || worldCamera == null) return;

            if (!grid.TryRaycastCell(worldCamera.ScreenPointToRay(screen), out var cell)) return;

            // Ô không đi được, hoặc đang có công trình đứng: không tiêu cú bấm,
            // để TowerInspector nhận. Xem ghi chú đầu file.
            if (!grid.IsFree(cell)) return;

            // Trên bờ: ô đi được và không nằm dưới cồn đá. Trên thuyền: ô sông.
            Vector3 target = grid.CellToWorld(cell);
            if (!commander.CanStandAt(target)) return;

            commander.MoveTo(target);
            PointerArbiter.ConsumeLeftClick();
        }

        bool IsOverCommander(Vector2 screen)
        {
            if (worldCamera == null || commander == null) return false;

            // Thuyền đã chìm, ông đang rút về soái kỳ: không còn gì để bấm.
            if (commander.TryGetComponent(out CommanderCombat combat) && combat.IsDown) return false;

            // Bấm vào bất cứ chỗ nào trên thân thuyền — đuôi, mũi, cột buồm.
            // Zoom sát thì thuyền dài cả trăm pixel, một vòng 36 pixel quanh
            // người ông không phủ nổi. Vòng pixel bên dưới vẫn giữ cho lúc zoom
            // xa, khi cả con thuyền chỉ còn vài pixel.
            Transform body = pickVolumeRoot != null ? pickVolumeRoot : commander.transform;
            Transform marker = selectionMarker != null ? selectionMarker.transform : null;
            if (PickVolume.Raycast(body, worldCamera.ScreenPointToRay(screen), out _, ignore: marker))
                return true;

            Transform anchor = pickTarget != null ? pickTarget : commander.transform;
            Vector3 world = anchor.position + Vector3.up * pickHeight;
            Vector3 projected = worldCamera.WorldToScreenPoint(world);

            // z âm nghĩa là ông đang ở sau lưng camera.
            if (projected.z <= 0f) return false;

            return ((Vector2)projected - screen).sqrMagnitude
                   <= selectPixelRadius * selectPixelRadius;
        }

        /// <summary>
        /// Bấm chân dung trên HUD: y như bấm vào thuyền ông — chọn, hoặc bỏ chọn
        /// nếu đang chọn. Thuyền đã chìm thì không có gì để chọn.
        /// </summary>
        public void Toggle()
        {
            if (IsSelected) { Deselect(); return; }
            if (commander == null) return;
            if (commander.TryGetComponent(out CommanderCombat combat) && combat.IsDown) return;
            Select();
        }

        public void Select()
        {
            IsSelected = true;
            SetMarker(true);

            // Chỉ một thứ được chọn một lúc. Chọn cả ông lẫn một nhóm thuyền thì
            // bấm xuống sông điều thuyền, bấm lên bờ điều ông — người chơi không
            // đoán được cú bấm tiếp theo sẽ sai ai.
            if (allies == null) allies = Object.FindFirstObjectByType<AllySelection>();
            if (allies != null) allies.Deselect();
        }

        AllySelection allies;

        public void Deselect()
        {
            IsSelected = false;
            SetMarker(false);
        }

        void SetMarker(bool visible)
        {
            if (selectionMarker != null) selectionMarker.SetActive(visible);
        }
    }
}
