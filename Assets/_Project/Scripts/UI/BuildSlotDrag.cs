using BachDang.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BachDang.UI
{
    /// <summary>
    /// Kéo một ô trên thanh xây thả xuống bản đồ. Nhấc lên là cầm công trình
    /// (các ô đặt được hiện lên, y như bấm), thả trúng ô sáng là dựng, thả chỗ
    /// khác là thôi.
    ///
    /// Tách thành lớp riêng vì sự kiện kéo của EventSystem đến qua giao diện
    /// trên CHÍNH GameObject của nút; BuildRing gắn nó vào từng ô lúc dựng thanh.
    /// Bấm-rồi-bấm vẫn chạy song song — kéo chỉ là lối tắt.
    /// </summary>
    public sealed class BuildSlotDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        BuildRing ring;
        TowerData data;

        public void Bind(BuildRing owner, TowerData tower)
        {
            ring = owner;
            data = tower;
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || ring == null) return;
            ring.BeginDrag(data);
        }

        // Không có IDragHandler thì EventSystem không gửi OnBeginDrag/OnEndDrag.
        public void OnDrag(PointerEventData e) { }

        public void OnEndDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || ring == null) return;
            ring.EndDrag(data);
        }
    }
}
