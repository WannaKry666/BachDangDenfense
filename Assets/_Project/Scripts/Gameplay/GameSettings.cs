using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Tuỳ chọn người chơi, lưu qua các lần chơi. Menu cài đặt ghi vào đây,
    /// các hệ thống đọc từ đây. Âm lượng nằm ở GameAudio.
    ///
    /// Mặc định nằm ngay ở đây, một chỗ duy nhất: bảng cài đặt và camera cùng
    /// đọc một con số, không có chuyện bảng ghi BẬT mà camera đang tắt.
    /// </summary>
    public static class GameSettings
    {
        const string EdgePanKey = "BachDang.Camera.EdgePan";
        const string InvertPitchKey = "BachDang.Camera.InvertPitch";
        const string LowGraphicsKey = "BachDang.Graphics.Low";

        /// <summary>Lia camera khi con trỏ chạm mép màn hình. Mặc định bật, như Total War.</summary>
        public static bool EdgePan => GetBool(EdgePanKey, true);

        /// <summary>Đảo chiều kéo dọc khi ngẩng/cúi camera.</summary>
        public static bool InvertPitch => GetBool(InvertPitchKey, false);

        /// <summary>
        /// Đồ hoạ mức thấp cho máy yếu: bớt cỏ, bụi, lính nền, rút khoảng cách
        /// chi tiết của cây. Mặc định tắt (game nhắm PC).
        /// </summary>
        public static bool LowGraphics => GetBool(LowGraphicsKey, false);

        public static void SetEdgePan(bool value) => SetBool(EdgePanKey, value);
        public static void SetInvertPitch(bool value) => SetBool(InvertPitchKey, value);

        public static void SetLowGraphics(bool value)
        {
            SetBool(LowGraphicsKey, value);
            Environment.EnvScatterRenderer.SetQuality(value);
        }

        static bool GetBool(string key, bool fallback) =>
            PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) != 0 : fallback;

        static void SetBool(string key, bool value)
        {
            PlayerPrefs.SetInt(key, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
