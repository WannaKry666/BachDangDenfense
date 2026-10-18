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

        // ---- màn hình & chất lượng ----
        //
        // Độ phân giải và chế độ cửa sổ thì Unity tự nhớ (Screen.SetResolution
        // ghi vào khoá Screenmanager riêng của nó). Mức chất lượng thì không —
        // phải tự lưu và đặt lại mỗi lần mở game.

        const string QualityKey = "BachDang.Graphics.Quality";

        public static readonly FullScreenMode[] DisplayModes =
        {
            FullScreenMode.FullScreenWindow,
            FullScreenMode.ExclusiveFullScreen,
            FullScreenMode.Windowed
        };

        public static string DisplayModeLabel(FullScreenMode mode) => mode switch
        {
            FullScreenMode.ExclusiveFullScreen => Core.L.T("Toàn màn hình"),
            FullScreenMode.Windowed => Core.L.T("Cửa sổ"),
            _ => Core.L.T("Không viền")
        };

        /// <summary>Các độ phân giải màn hình hỗ trợ, bỏ trùng tần số quét, nhỏ tới lớn.</summary>
        public static Vector2Int[] Resolutions()
        {
            var list = new System.Collections.Generic.List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var size = new Vector2Int(r.width, r.height);
                if (size.x >= 1024 && !list.Contains(size)) list.Add(size);
            }
            var current = new Vector2Int(Screen.width, Screen.height);
            if (!list.Contains(current)) list.Add(current);
            list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            return list.ToArray();
        }

        public static void SetResolution(Vector2Int size) =>
            Screen.SetResolution(size.x, size.y, Screen.fullScreenMode);

        public static void SetDisplayMode(FullScreenMode mode) =>
            Screen.SetResolution(Screen.width, Screen.height, mode);

        /// <summary>Tên mức chất lượng cho người chơi đọc. "Mobile"/"PC" là tên kỹ thuật trong QualitySettings.</summary>
        public static string QualityLabel(int level)
        {
            var names = QualitySettings.names;
            if (level < 0 || level >= names.Length) return "?";
            return names[level] switch
            {
                "Mobile" => Core.L.T("Thấp"),
                "PC" => Core.L.T("Cao"),
                _ => names[level]
            };
        }

        public static void SetQuality(int level)
        {
            level = Mathf.Clamp(level, 0, QualitySettings.names.Length - 1);
            QualitySettings.SetQualityLevel(level, true);
            PlayerPrefs.SetInt(QualityKey, level);
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplySavedQuality()
        {
            if (!PlayerPrefs.HasKey(QualityKey)) return;
            int level = PlayerPrefs.GetInt(QualityKey);
            if (level >= 0 && level < QualitySettings.names.Length && level != QualitySettings.GetQualityLevel())
                QualitySettings.SetQualityLevel(level, true);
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
