using BachDang.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Đoạn camera kịch bản cho NƯỚC RÚT LỚN.
    ///
    /// Người chơi đã cầm cự tám phút cho đúng hai giây này. Nhìn bãi cọc trồi
    /// lên từ trên cao xuống thì chẳng thấy gì — phải hạ xuống gần ngang mặt
    /// nước mới thấy cả rừng cọc nhô khỏi mặt sông.
    ///
    /// Một quy tắc tuyệt đối: KHÔNG BAO GIỜ KHOÁ TAY NGƯỜI CHƠI. Chạm bất cứ
    /// phím hay nút chuột nào là trả quyền ngay lập tức. Một đoạn phim đẹp mà
    /// giành mất quyền điều khiển đúng lúc căng nhất thì thà đừng có.
    ///
    /// 2026-10-23: không còn tự chạy (mắc cọc, nước kiệt đều không lia camera).
    /// Focus chỉ còn cho luật bắt sống cũ (captureMode).
    /// </summary>
    [RequireComponent(typeof(CameraRig))]
    public sealed class CameraDirector : MonoBehaviour
    {
        [Header("Khung hình lúc nước rút")]
        [Tooltip("Hạ xuống góc này — gần ngang mặt nước để thấy cọc nhô lên.")]
        [Range(18f, 50f)] public float ebbPitch = 22f;

        [Min(8f)] public float ebbDistance = 18f;

        [Tooltip("Giữ khung hình bấy nhiêu giây rồi trả camera về chỗ cũ.")]
        [Min(1f)] public float holdSeconds = 6f;

        [Min(0.2f)] public float blendSeconds = 1.5f;

        CameraRig rig;
        MatchDirector director;
        float timer;
        bool running;

        static CameraDirector current;

        void Awake()
        {
            rig = GetComponent<CameraRig>();
            current = this;
        }

        /// <summary>
        /// Nhích camera về một điểm (kỳ hạm vừa mắc cọc) trong một nhịp ngắn —
        /// vẫn trả quyền ngay khi người chơi động tay.
        /// </summary>
        public static void Focus(Vector3 point)
        {
            if (current == null || current.rig == null) return;
            current.rig.BeginCinematic(point, current.ebbPitch + 8f, current.ebbDistance, current.blendSeconds);
            current.timer = current.holdSeconds * 0.6f;
            current.running = true;
        }

        void Update()
        {
            Subscribe();

            if (!running) return;

            // Người chơi động tay là trả quyền ngay, không hỏi han gì.
            if (PlayerTouchedControls())
            {
                Stop();
                return;
            }

            timer -= Time.unscaledDeltaTime;
            if (timer <= 0f) Stop();
        }

        void Subscribe()
        {
            if (director != null) return;

            director = MatchDirector.Instance;
            if (director != null) director.StateChanged += OnStateChanged;
        }

        void OnDestroy()
        {
            if (director != null) director.StateChanged -= OnStateChanged;
        }

        void OnStateChanged(MatchState state)
        {
            // 2026-10-23: thôi tự hạ camera lúc kỳ hạm mắc cọc (GreatEbb) — người chơi
            // không muốn bị lia camera trước khi kỳ hạm hết máu. Phim duy nhất là
            // FlagshipSinkCinematic. Begin() giữ lại nếu sau này cần bật lại.
        }

        void Begin()
        {
            if (rig == null) return;

            // Ngắm vào khúc sông đông thuyền nhất — chỗ sắp có chuyện xảy ra.
            Vector3 focus = FleetCentre();

            rig.BeginCinematic(focus, ebbPitch, ebbDistance, blendSeconds);
            timer = holdSeconds;
            running = true;
        }

        void Stop()
        {
            running = false;
            if (rig != null) rig.EndCinematic(blendSeconds);
        }

        /// <summary>Trọng tâm hạm đội. Không có ai thì lấy giữa bản đồ.</summary>
        Vector3 FleetCentre()
        {
            var ships = EnemyRegistry.Active;

            Vector3 sum = Vector3.zero;
            int count = 0;

            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;

                sum += ship.transform.position;
                count++;
            }

            if (count > 0) return sum / count;

            var grid = GridManager.Instance;
            return grid != null
                ? grid.CellToWorld(new Vector2Int(grid.Width / 2, grid.Height / 2))
                : transform.position;
        }

        static bool PlayerTouchedControls()
        {
            var keys = Keyboard.current;
            if (keys != null && keys.anyKey.wasPressedThisFrame) return true;

            var mouse = Mouse.current;
            if (mouse == null) return false;

            return mouse.leftButton.wasPressedThisFrame
                || mouse.rightButton.wasPressedThisFrame
                || mouse.middleButton.wasPressedThisFrame
                || Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f;
        }
    }
}
