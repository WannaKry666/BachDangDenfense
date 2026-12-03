using UnityEngine.InputSystem;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Phím bỏ qua phim — chung cho phim khiêu chiến và phim kỳ hạm chìm.
    ///
    /// Bản trước nhận "phím bất kỳ", nên cú bấm 1–2 / B / H vừa bỏ qua phim vừa
    /// ra quân lệnh, bật dụng cụ cắm cọc, mở bảng điều khiển. Nay chỉ Enter, Esc
    /// và chuột trái; Space để dành cho tạm dừng (phim đứng theo).
    /// Khung hình bỏ qua được đánh dấu (MatchDirector.CinematicEndedFrame) để
    /// Esc không mở luôn menu tạm dừng.
    /// </summary>
    public static class CinematicSkip
    {
        public static bool Pressed()
        {
            var keys = Keyboard.current;
            if (keys != null && (keys.enterKey.wasPressedThisFrame
                                 || keys.numpadEnterKey.wasPressedThisFrame
                                 || keys.escapeKey.wasPressedThisFrame))
                return true;
            var mouse = Mouse.current;
            return mouse != null && mouse.leftButton.wasPressedThisFrame;
        }
    }
}
