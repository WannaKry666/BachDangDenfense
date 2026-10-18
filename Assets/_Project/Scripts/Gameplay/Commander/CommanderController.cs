using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Ngô Quyền trên thuyền soái — tướng kiểu tower defense.
    ///
    /// Ông không tự tay chém: cung thủ trên thuyền bắn, thuyền áp mạn giữ chân
    /// địch (CommanderCombat). Ông vẫn là người chỉ huy — quân lệnh chỉ ra được
    /// trong tầm quanh ông (CommanderAbilities.commandRadiusInCells), và căn cứ
    /// quanh ông bắn nhanh hơn (CommanderAura).
    ///
    /// Bản trước ông đi bộ trên bờ và bị TRẤN ÁP khi địch áp sát: khoá quân lệnh,
    /// mất sạch tài nguyên quân lệnh. Lên thuyền rồi thì ông ở giữa dòng địch suốt, luật ấy
    /// thành phạt liên tục — nên đã bỏ, thay bằng máu: bị đánh chìm thì rút về
    /// soái kỳ một lúc. Xem docs/PLAN-NgoQuyen-ThuyenSoai.md.
    ///
    /// Lớp này nay chỉ gắn các phần còn thiếu, để prefab cũ không phải sửa tay.
    /// </summary>
    public sealed class CommanderController : MonoBehaviour
    {
        void Awake()
        {
            if (GetComponent<CommanderRings>() == null) gameObject.AddComponent<CommanderRings>();
            if (GetComponent<CommanderCombat>() == null) gameObject.AddComponent<CommanderCombat>();
        }
    }
}
