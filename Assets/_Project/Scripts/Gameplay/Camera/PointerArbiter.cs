using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Trọng tài chuột phải.
    ///
    /// Chuột phải có hai việc chồng lên nhau: XOAY CAMERA khi giữ và kéo,
    /// BỎ CHỌN THÁP khi bấm rồi nhả. Nếu mỗi nơi tự đoán thì người chơi
    /// xoay camera một cái là mất luôn thứ đang cầm trên tay.
    ///
    /// Một chỗ quyết định, mọi nơi cùng hỏi:
    ///  · Nhả mà con trỏ chưa dịch quá 6 pixel → BẤM.
    ///  · Dịch quá 6 pixel → KÉO, và cú nhả không huỷ chọn gì cả.
    ///
    /// Đọc trạng thái nút bằng isPressed chứ không bằng wasPressedThisFrame:
    /// lớp này lấy mẫu lười (chỉ tính khi có người hỏi), nên một khung hình
    /// không ai hỏi là mất luôn sự kiện cạnh. Trạng thái mức thì tự bắt kịp.
    /// </summary>
    public static class PointerArbiter
    {
        /// <summary>Dịch quá bấy nhiêu pixel thì coi là kéo, không phải bấm.</summary>
        public const float DragThreshold = 6f;

        static int sampledFrame = -1;
        static int consumedFrame = -1;
        static Vector2 pressPosition;
        static bool held;
        static bool dragged;
        static bool clicked;

        /// <summary>
        /// Cú bấm trái khung hình này đã có người nhận.
        ///
        /// Chuột trái có tới bốn nơi muốn dùng: đặt công trình, chọn Ngô Quyền,
        /// ra lệnh cho ông đi, và mở bảng thông tin tháp. Ai nhận trước thì gọi
        /// ConsumeLeftClick, những nơi sau hỏi cờ này rồi đứng im.
        ///
        /// Thứ tự do execution order quyết định: CommanderSelection chạy sớm
        /// (DefaultExecutionOrder âm) nên nó xếp trên TowerInspector.
        /// </summary>
        public static bool LeftClickConsumed => consumedFrame == Time.frameCount;

        public static void ConsumeLeftClick() => consumedFrame = Time.frameCount;

        /// <summary>
        /// Một bảng chọn đang mở và giữ quyền dùng chuột trái — hiện là vòng
        /// chọn công trình quanh bệ.
        ///
        /// Cờ này nằm ở ĐÂY chứ không nằm trong lớp giao diện, vì assembly
        /// BachDang.UI tham chiếu BachDang.Gameplay chứ không có chiều ngược lại:
        /// CommanderSelection và RallyPointPicker đều thuộc Gameplay và không
        /// nhìn thấy gì trong UI. PointerArbiter vốn đã là chỗ phân xử chuột,
        /// nên đây là chỗ đúng cho nó.
        /// </summary>
        public static bool MenuOpen { get; set; }

        /// <summary>Vừa bấm-và-nhả chuột phải mà không kéo đi đâu.</summary>
        public static bool RightClicked
        {
            get { Sample(); return clicked; }
        }

        /// <summary>Đang giữ chuột phải và đã kéo quá ngưỡng — camera đang xoay.</summary>
        public static bool RightDragging
        {
            get { Sample(); return held && dragged; }
        }

        /// <summary>
        /// Con trỏ đang nằm trên một phần tử giao diện.
        ///
        /// TowerPlacer phải hỏi trước khi đặt, nếu không bấm lên nút trong shop
        /// sẽ đặt luôn một cái tháp ở chỗ mặt đất nằm sau cái nút đó.
        /// </summary>
        public static bool IsOverUI =>
            EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        static void Sample()
        {
            if (sampledFrame == Time.frameCount) return;
            sampledFrame = Time.frameCount;

            clicked = false;

            var mouse = Mouse.current;
            if (mouse == null)
            {
                held = false;
                dragged = false;
                return;
            }

            Vector2 position = mouse.position.ReadValue();
            bool pressed = mouse.rightButton.isPressed;

            if (pressed && !held)
            {
                held = true;
                dragged = false;
                pressPosition = position;
            }
            else if (!pressed && held)
            {
                clicked = !dragged;
                held = false;
                dragged = false;
            }

            if (held && !dragged &&
                (position - pressPosition).sqrMagnitude > DragThreshold * DragThreshold)
                dragged = true;
        }
    }
}
