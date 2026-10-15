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

        /// <summary>timeScale đúng theo lựa chọn của người chơi.</summary>
        public static float Scale => Paused ? 0f : Speed;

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
            Changed = null;
        }
    }
}
