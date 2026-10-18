using UnityEngine;
using UnityEngine.EventSystems;

namespace BachDang.UI
{
    /// <summary>
    /// Báo khi con trỏ vào / rời một phần tử UI. Dùng cho nút nâng cấp, nút bán,
    /// thẻ xây công trình và ô quân lệnh — chỗ nào cần hiện chữ giải thích khi rê chuột.
    /// </summary>
    public sealed class HoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public System.Action<bool> Changed;
        public void OnPointerEnter(PointerEventData e) => Changed?.Invoke(true);
        public void OnPointerExit(PointerEventData e) => Changed?.Invoke(false);
    }
}
