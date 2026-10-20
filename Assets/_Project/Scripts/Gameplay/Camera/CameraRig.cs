using BachDang.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Camera chiến thuật kiểu Total War.
    ///
    /// Điều khiển:
    ///   WASD / mũi tên   lia theo hướng camera đang nhìn (giữ Shift để lia nhanh)
    ///   Q / E            xoay trái / phải, giữ phím thì xoay liên tục
    ///   Lăn chuột        thu phóng về phía con trỏ; R / F cũng thu phóng
    ///   Giữ chuột giữa   kéo ngang để xoay, kéo dọc để ngẩng/cúi
    ///   Kéo chuột phải   xoay như chuột giữa (bấm-nhả thì vẫn là bỏ chọn)
    ///   Rê ra mép        lia theo mép màn hình
    ///   Home             về góc nhìn ban đầu
    ///
    /// Những quyết định đáng ghi lại:
    ///
    ///  · GÓC CÚI ĐI THEO ĐỘ XA. Đây là cái làm nên cảm giác Total War: zoom
    ///    sát vào thì camera hạ gần ngang mặt nước như đứng giữa trận, kéo ra xa
    ///    thì ngóc lên nhìn gần như từ trên xuống như xem bản đồ. Chuột giữa chỉ
    ///    cộng thêm một độ lệch (tilt) lên đường cong ấy, chứ không thay nó.
    ///
    ///  · PITCH VẪN KẸP TỪ 12 ĐỘ (cảnh đặt 12–85, lệch tay ±35). GridManager đặt công trình bằng cách bắn tia
    ///    xuống mặt phẳng lưới; pitch càng thấp thì tia càng song song với mặt
    ///    phẳng, điểm chạm chạy ra vô cực. Dưới khoảng 10 độ là bóng mờ xem
    ///    trước nhảy loạn và đặt tháp thành trò may rủi.
    ///
    ///  · LIA CÓ QUÁN TÍNH, XOAY BẰNG CHUỘT THÌ KHÔNG. Tăng tốc và hãm dần khi
    ///    lia bằng phím làm camera có trọng lượng. Nhưng kéo chuột mà cũng nội
    ///    suy thì camera trễ so với tay, cảm giác như bơi trong bùn — nên kéo
    ///    chuột gán thẳng góc xoay.
    ///
    ///  · LIA TỈ LỆ VỚI ĐỘ XA. Tốc độ cố định làm zoom sát vào thì bay như tên
    ///    bắn, zoom xa ra thì ì ạch.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        [Header("Góc nhìn")]
        [SerializeField] float yaw;

        [Tooltip("Góc cúi khi zoom sát nhất — thấp, gần ngang mặt sông.")]
        [SerializeField] float nearPitch = 24f;

        [Tooltip("Góc cúi khi zoom xa nhất — gần như nhìn từ trên xuống.")]
        [SerializeField] float farPitch = 64f;

        [Tooltip("Chuột giữa được lệch khỏi đường cong góc cúi tối đa bấy nhiêu độ.")]
        [SerializeField] float tiltRange = 15f;

        [Tooltip("Giới hạn tuyệt đối. Đừng hạ dưới 18: thấp hơn là việc đặt " +
                 "công trình bắt đầu sai, xem ghi chú đầu file.")]
        [SerializeField] float minPitch = 18f;
        [SerializeField] float maxPitch = 78f;

        [Header("Xoay")]
        [Tooltip("Q/E xoay bấy nhiêu độ mỗi giây.")]
        [SerializeField] float rotateSpeed = 90f;

        [Tooltip("Độ xoay trên mỗi pixel kéo chuột giữa/phải.")]
        [SerializeField] float yawSensitivity = 0.25f;
        [SerializeField] float pitchSensitivity = 0.15f;

        [Tooltip("Tốc độ nội suy cho xoay bằng phím và cho thu phóng.")]
        [SerializeField] float smoothing = 8f;

        [Header("Thu phóng")]
        [SerializeField] float distance = 26f;
        [SerializeField] float minDistance = 12f;
        [SerializeField] float maxDistance = 45f;

        [Tooltip("Mỗi nấc lăn chuột đổi độ xa bấy nhiêu phần.")]
        [Range(0.02f, 0.5f)][SerializeField] float zoomStep = 0.12f;

        [Tooltip("R/F thu phóng bấy nhiêu phần độ xa mỗi giây.")]
        [SerializeField] float keyZoomRate = 1.2f;

        [Tooltip("Zoom vào đúng chỗ con trỏ chỉ, thay vì vào giữa màn hình.")]
        [SerializeField] bool zoomToCursor = true;

        [Header("Di chuyển")]
        [Tooltip("Tốc độ lia ở độ xa chuẩn. Tự co giãn theo thu phóng.")]
        [SerializeField] float panSpeed = 18f;

        [Tooltip("Độ xa dùng làm mốc cho việc co giãn tốc độ lia.")]
        [SerializeField] float panReferenceDistance = 26f;

        [Tooltip("Giữ Shift thì lia nhanh gấp bấy nhiêu lần.")]
        [SerializeField] float fastMultiplier = 2.5f;

        [Tooltip("Độ nhạy quán tính: cao thì bám tay, thấp thì trôi nhiều.")]
        [SerializeField] float panAcceleration = 10f;

        [Header("Lia sát mép màn hình")]
        [Tooltip("Bật/tắt nằm trong menu Cài đặt (GameSettings.EdgePan).")]
        [SerializeField] float edgeMargin = 12f;

        [Tooltip("Camera không bao giờ xuống thấp hơn mặt lưới bấy nhiêu đơn vị.")]
        [SerializeField] float minHeight = 4f;

        // Mặc định kẹp điểm nhìn đúng mép lưới 48×38 ô cỡ 2 đơn vị (gốc lưới ở
        // z = −10), để không lia ra khoảng trống ngoài bản đồ. Rig trong cảnh
        // có giá trị riêng và nó thắng.
        [SerializeField] Vector2 boundsMin = new(0f, -10f);
        [SerializeField] Vector2 boundsMax = new(96f, 66f);

        Camera cam;

        Vector3 focus, targetFocus;
        float pitch, targetPitch;
        float targetYaw;
        float targetDistance;
        float tilt;
        Vector3 panVelocity;

        Vector3 homeFocus;
        float homeYaw, homeDistance;

        // Con trỏ đã thật sự di chuyển trong cửa sổ chưa — xem EdgeDirection.
        bool pointerSeen;

        /// <summary>
        /// Cao độ mặt phẳng dùng cho điểm nhìn và cho tia chiếu xuống đất. Bám
        /// theo lưới nếu có, để camera và việc đặt công trình cùng nói về một mặt phẳng.
        /// </summary>
        float GroundY => GridManager.Instance != null ? GridManager.Instance.Origin.y : 0f;

        void Awake()
        {
            cam = GetComponent<Camera>();
            if (cam == null) cam = Camera.main;

            // Điểm nhìn phải nằm TRÊN MẶT ĐẤT, không phải ở cao độ camera.
            focus = transform.position;
            focus.y = GroundY;
            targetFocus = focus;

            targetYaw = yaw;
            targetDistance = distance;
            pitch = targetPitch = AutoPitch(distance);

            homeFocus = focus;
            homeYaw = yaw;
            homeDistance = distance;

            Apply(instantRotation: true);
        }

        // ---- đoạn camera kịch bản (CameraDirector điều khiển) ----

        bool cinematic;
        Vector3 savedFocus;
        float savedYaw, savedTilt, savedDistance;
        float blendSpeed;

        /// <summary>
        /// Giành quyền điều khiển cho một đoạn kịch bản, và NHỚ chỗ người chơi
        /// đang để camera. Trả lại đúng chỗ ấy mới là tôn trọng người chơi.
        /// </summary>
        public void BeginCinematic(Vector3 focusPoint, float pitchAngle,
                                   float distanceFromFocus, float blendTime)
        {
            if (!cinematic)
            {
                savedFocus = targetFocus;
                savedYaw = targetYaw;
                savedTilt = tilt;
                savedDistance = targetDistance;
            }

            cinematic = true;
            blendSpeed = 1f / Mathf.Max(0.05f, blendTime);
            panVelocity = Vector3.zero;

            targetFocus = new Vector3(focusPoint.x, GroundY, focusPoint.z);
            targetPitch = Mathf.Clamp(pitchAngle, minPitch, maxPitch);
            targetDistance = Mathf.Clamp(distanceFromFocus, minDistance, maxDistance);
        }

        /// <summary>Trả camera về đúng chỗ người chơi đang để trước đó.</summary>
        public void EndCinematic(float blendTime)
        {
            if (!cinematic) return;

            cinematic = false;
            blendSpeed = 1f / Mathf.Max(0.05f, blendTime);

            targetFocus = savedFocus;
            targetYaw = savedYaw;
            tilt = savedTilt;
            targetDistance = savedDistance;
        }

        void Update()
        {
            // Đang chạy kịch bản thì bỏ qua thao tác — CameraDirector sẽ gọi
            // EndCinematic ngay khi người chơi chạm vào bất cứ thứ gì.
            if (cinematic)
            {
                Apply(instantRotation: false);
                return;
            }

            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            float dt = Time.unscaledDeltaTime;

            // Trọng tài lấy mẫu lười — hỏi mỗi khung hình để nó theo kịp nút chuột.
            bool dragRotating = PointerArbiter.RightDragging
                                || (mouse != null && mouse.middleButton.isPressed);

            if (mouse != null)
            {
                if (dragRotating) DragRotate(mouse.delta.ReadValue());
                ScrollZoom(mouse);
            }

            Vector2 move = Vector2.zero;
            bool fast = false;

            if (keyboard != null)
            {
                move = ReadKeyboard(keyboard, dt);
                fast = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            }

            if (GameSettings.EdgePan && !dragRotating && mouse != null && move == Vector2.zero)
                move = EdgeDirection(mouse);

            Pan(move, fast, dt);

            targetFocus.y = GroundY;
            targetFocus.x = Mathf.Clamp(targetFocus.x, boundsMin.x, boundsMax.x);
            targetFocus.z = Mathf.Clamp(targetFocus.z, boundsMin.y, boundsMax.y);

            targetPitch = Mathf.Clamp(AutoPitch(targetDistance) + tilt, minPitch, maxPitch);

            Apply(instantRotation: dragRotating);
        }

        /// <summary>Góc cúi theo độ xa: sát thì thấp, xa thì dốc — xem ghi chú đầu file.</summary>
        float AutoPitch(float dist)
        {
            float t = Mathf.InverseLerp(minDistance, maxDistance, dist);
            return Mathf.Lerp(nearPitch, farPitch, t * t * (3f - 2f * t));
        }

        /// <summary>
        /// Xoay theo tay. Gán thẳng cả giá trị lẫn đích để không dính nội suy.
        /// Kéo dọc chỉnh độ lệch tilt, còn góc cúi thật vẫn đi theo đường cong.
        /// </summary>
        void DragRotate(Vector2 delta)
        {
            targetYaw += delta.x * yawSensitivity;
            yaw = targetYaw;

            float sign = GameSettings.InvertPitch ? -1f : 1f;
            tilt = Mathf.Clamp(tilt + delta.y * pitchSensitivity * sign, -tiltRange, tiltRange);
            pitch = targetPitch = Mathf.Clamp(AutoPitch(targetDistance) + tilt, minPitch, maxPitch);
        }

        void ScrollZoom(Mouse mouse)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) < 0.01f) return;

            // Nhân theo tỉ lệ thay vì cộng một hằng số: ở gần nhích từng chút,
            // ở xa nhảy nhanh.
            float factor = scroll > 0f ? 1f - zoomStep : 1f + zoomStep;
            ZoomBy(factor, zoomToCursor ? mouse.position.ReadValue() : (Vector2?)null);
        }

        /// <summary>
        /// Đổi độ xa theo hệ số. Nếu có điểm con trỏ thì kéo điểm nhìn về phía
        /// điểm đất dưới con trỏ theo đúng tỉ lệ ấy — co giãn quanh một điểm thì
        /// điểm ấy đứng yên trên màn hình, nên chỗ người chơi chỉ vẫn nằm dưới tay.
        /// </summary>
        void ZoomBy(float factor, Vector2? screenPoint)
        {
            float before = targetDistance;
            targetDistance = Mathf.Clamp(targetDistance * factor, minDistance, maxDistance);

            if (screenPoint == null || Mathf.Approximately(before, targetDistance)) return;
            if (!TryGroundPoint(screenPoint.Value, out Vector3 point)) return;

            float shrink = 1f - targetDistance / before;
            Vector3 toPoint = point - targetFocus;
            toPoint.y = 0f;
            targetFocus += toPoint * shrink;
        }

        Vector2 ReadKeyboard(Keyboard keyboard, float dt)
        {
            if (keyboard.qKey.isPressed) targetYaw -= rotateSpeed * dt;
            if (keyboard.eKey.isPressed) targetYaw += rotateSpeed * dt;
            if (keyboard.homeKey.wasPressedThisFrame) GoHome();

            if (keyboard.rKey.isPressed) ZoomBy(1f - keyZoomRate * dt, null);
            if (keyboard.fKey.isPressed) ZoomBy(1f + keyZoomRate * dt, null);

            Vector2 move = Vector2.zero;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move.y += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move.y -= 1f;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move.x -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move.x += 1f;
            return move;
        }

        Vector2 EdgeDirection(Mouse mouse)
        {
            // Cửa sổ không có tiêu điểm thì con trỏ đang ở chỗ khác — đừng lia.
            if (!Application.isFocused) { pointerSeen = false; return Vector2.zero; }

            // Chuột chưa từng đi vào cửa sổ thì vị trí đọc được là (0,0) — đúng
            // góc dưới trái, nằm gọn trong lề lia. Không chặn thì vừa mở game,
            // chưa đụng chuột, camera đã trôi tuột vào góc rừng (đo được: điểm
            // nhìn kẹt ở biên (−19, −19) thay vì (48, 28)). Chỉ tin vị trí con
            // trỏ sau khi nó đã thật sự nhúc nhích.
            if (!pointerSeen)
            {
                if (mouse.delta.ReadValue().sqrMagnitude <= 0f) return Vector2.zero;
                pointerSeen = true;
            }

            Vector2 position = mouse.position.ReadValue();
            if (position.x < 0f || position.y < 0f ||
                position.x > Screen.width || position.y > Screen.height) return Vector2.zero;

            Vector2 move = Vector2.zero;
            if (position.x <= edgeMargin) move.x -= 1f;
            if (position.x >= Screen.width - edgeMargin) move.x += 1f;
            if (position.y <= edgeMargin) move.y -= 1f;
            if (position.y >= Screen.height - edgeMargin) move.y += 1f;
            return move;
        }

        /// <summary>
        /// Lia theo hướng camera đang nhìn, có tăng tốc và hãm dần. Tốc độ tỉ lệ
        /// với độ xa.
        /// </summary>
        void Pan(Vector2 move, bool fast, float dt)
        {
            Vector3 wanted = Vector3.zero;

            if (move.sqrMagnitude > 0f)
            {
                Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * new Vector3(move.x, 0f, move.y);
                float speed = panSpeed * (distance / panReferenceDistance) * (fast ? fastMultiplier : 1f);
                wanted = dir.normalized * speed;
            }

            panVelocity = Vector3.Lerp(panVelocity, wanted, 1f - Mathf.Exp(-panAcceleration * dt));
            if (panVelocity.sqrMagnitude < 0.0001f) panVelocity = Vector3.zero;

            targetFocus += panVelocity * dt;
        }

        /// <summary>
        /// Lia êm tới một điểm trên mặt đất, giữ nguyên góc xoay và độ xa.
        /// Hướng dẫn dùng để đưa người chơi tới chỗ cần bấm.
        /// </summary>
        public void FocusOn(Vector3 point)
        {
            if (cinematic) return;
            targetFocus = new Vector3(point.x, GroundY, point.z);
            panVelocity = Vector3.zero;
        }

        /// <summary>Điểm có nằm trong khung hình (chừa lề) không.</summary>
        public bool IsOnScreen(Vector3 point, float margin = 0.1f)
        {
            if (cam == null) return true;
            Vector3 v = cam.WorldToViewportPoint(point);
            return v.z > 0f && v.x > margin && v.x < 1f - margin && v.y > margin && v.y < 1f - margin;
        }

        void GoHome()
        {
            targetFocus = homeFocus;
            targetYaw = homeYaw;
            targetDistance = homeDistance;
            tilt = 0f;
            panVelocity = Vector3.zero;
        }

        bool TryGroundPoint(Vector2 screenPosition, out Vector3 point)
        {
            point = default;
            if (cam == null) return false;

            Ray ray = cam.ScreenPointToRay(screenPosition);

            var grid = GridManager.Instance;
            if (grid != null) return grid.TryRaycastPoint(ray, out point);

            // Không có lưới (màn hình menu chẳng hạn) thì dùng mặt phẳng y = 0.
            var plane = new Plane(Vector3.up, Vector3.zero);
            if (!plane.Raycast(ray, out float dist)) return false;

            point = ray.GetPoint(dist);
            return true;
        }

        void Apply(bool instantRotation)
        {
            // Lúc chạy kịch bản thì nội suy chậm hơn hẳn, để cú lia vào khúc
            // sông trông như một cú máy chứ không phải một cú giật.
            float rate = cinematic ? blendSpeed : smoothing;
            float blend = 1f - Mathf.Exp(-rate * Time.unscaledDeltaTime);
            float rotationBlend = instantRotation ? 1f : blend;

            yaw = Mathf.LerpAngle(yaw, targetYaw, rotationBlend);
            pitch = Mathf.Lerp(pitch, targetPitch, rotationBlend);
            distance = Mathf.Lerp(distance, targetDistance, blend);
            focus = Vector3.Lerp(focus, targetFocus, blend);

            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 position = focus - rotation * Vector3.forward * distance;
            position.y = Mathf.Max(position.y, GroundY + minHeight);

            transform.SetPositionAndRotation(position, rotation);
        }

        void OnValidate()
        {
            minPitch = Mathf.Clamp(minPitch, 10f, 80f);
            maxPitch = Mathf.Clamp(maxPitch, minPitch + 1f, 85f);
            nearPitch = Mathf.Clamp(nearPitch, minPitch, maxPitch);
            farPitch = Mathf.Clamp(farPitch, nearPitch, maxPitch);
            tiltRange = Mathf.Max(0f, tiltRange);
            panReferenceDistance = Mathf.Max(1f, panReferenceDistance);
            maxDistance = Mathf.Max(maxDistance, minDistance + 1f);
            fastMultiplier = Mathf.Max(1f, fastMultiplier);
        }
    }
}
