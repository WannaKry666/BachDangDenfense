using UnityEngine;

namespace BachDang.Core
{
    /// <summary>
    /// Nhãn: vật trang trí này chắn đường người đi bộ (Ngô Quyền).
    ///
    /// Chỉ là nhãn — tự nó không làm gì lúc chạy. <see cref="WalkMask"/> đọc các
    /// nhãn này TRONG EDITOR để in hình chiếu thật của từng khối xuống mặt nạ,
    /// rồi lưu mặt nạ vào cảnh. Dời, thêm hay bớt vật cản thì phải in lại
    /// (chuột phải component WalkMask → "In lại mặt nạ").
    ///
    /// Gắn cho cồn đá. Bụi lau KHÔNG gắn — lội qua lau là chuyện bình thường.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WalkBlocker : MonoBehaviour
    {
    }
}
