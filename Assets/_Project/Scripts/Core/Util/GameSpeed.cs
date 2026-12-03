using System;
using UnityEngine;

namespace BachDang.Core
{
    /// <summary>
    /// Tốc độ trận do NGƯỜI CHƠI chọn: ×1, ×2, và tạm dừng.
    ///
    /// Trước đây bốn nơi tự ghi thẳng vào Time.timeScale (menu tạm dừng, màn
    /// kết thúc, phím thử, nút tốc độ) và mỗi nơi tự đoán "lúc thôi dừng thì trả
    /// về mấy". Đang ×2 mở menu rồi đóng là về ×1; đang tạm dừng mở menu rồi
    /// đóng là game chạy tiếp. Nay tốc độ người chơi muốn nằm ở đây, còn menu và
    /// màn kết thúc chỉ đè 0 lên trên rồi trả lại <see cref="Scale"/>.
    /// </summary>
    public static class GameSpeed
    {
        public static float Speed { get; private set; } = 1f;

        /// <summary>Người chơi tự tạm dừng (vẫn xây và ra lệnh được).</summary>
        public static bool Paused { get; private set; }

        /// <summary>
        /// Số lớp đang đè dừng lên game: menu tạm dừng, bảng điều khiển, màn kết
        /// thúc. Đếm chứ không phải cờ — hai lớp cùng mở thì đóng một lớp game
        /// vẫn phải dừng (trước đây phim kỳ hạm chìm xong là trả tốc độ, game
        /// chạy tiếp sau lưng menu và màn thắng).
        /// </summary>
        static int holds;

        /// <summary>Phim đang chiếm tốc độ (null = không có phim).</summary>
        static float? cinematicScale;

        /// <summary>Có menu / màn kết thúc đang đè dừng game.</summary>
        public static bool Held => holds > 0;

        /// <summary>
        /// timeScale đúng theo lựa chọn của người chơi (và các lớp đè lên). Phim đè lên cả
        /// lệnh tạm dừng của người chơi: phim đứng theo timeScale = 0, mà người chơi không
        /// thấy nút dừng lúc HUD ẩn — dừng lẫn vào phim là đứng hình không lối ra.
        /// </summary>
        public static float Scale => holds > 0 ? 0f : cinematicScale ?? (Paused ? 0f : Speed);

        /// <summary>Một lớp (menu, màn kết thúc) đè dừng game. Mỗi Hold một Release.</summary>
        public static void Hold()
        {
            holds++;
            Apply();
        }

        public static void Release()
        {
            holds = Mathf.Max(0, holds - 1);
            Apply();
        }

        /// <summary>Phim đặt tốc độ riêng; null trả lại tốc độ người chơi chọn.</summary>
        public static void SetCinematicScale(float? scale)
        {
            cinematicScale = scale;
            Apply();
        }

        public static event Action Changed;

        public static void SetSpeed(float speed)
        {
            Speed = Mathf.Max(0.1f, speed);
            Paused = false;
            Apply();
        }

        public static void SetPaused(bool paused)
        {
            Paused = paused;
            Apply();
        }

        public static void TogglePause() => SetPaused(!Paused);

        /// <summary>Về ×1, bỏ tạm dừng — gọi trước khi nạp cảnh mới.</summary>
        public static void Reset()
        {
            Speed = 1f;
            Paused = false;
            holds = 0;
            cinematicScale = null;
            Apply();
        }

        /// <summary>Trả timeScale về đúng lựa chọn của người chơi (sau khi menu đóng).</summary>
        public static void Apply()
        {
            Time.timeScale = Scale;
            Changed?.Invoke();
        }

        // Vào Play mode không nạp lại domain thì biến tĩnh sống từ lần trước.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Speed = 1f;
            Paused = false;
            holds = 0;
            cinematicScale = null;
            Changed = null;
        }

        /// <summary>
        /// Nạp cảnh mới thì menu / màn kết / phim của cảnh cũ đã mất — lớp dừng của
        /// chúng cũng phải mất theo. Chơi lại / Về menu tự gọi Reset, nhưng cảnh nạp
        /// bằng đường khác (bot chơi thử, công cụ) sẽ đứng hình vì một màn kết không còn.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void HookSceneLoads()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (mode != UnityEngine.SceneManagement.LoadSceneMode.Single) return;
            if (holds == 0 && cinematicScale == null) return;
            holds = 0;
            cinematicScale = null;
            Apply();
        }
    }
}
