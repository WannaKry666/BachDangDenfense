using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Một quân lệnh của Ngô Quyền. Lớp con quyết định hiệu quả;
    /// hồi chiêu, giá uy tín và cách chọn mục tiêu nằm chung ở đây.
    /// </summary>
    public abstract class AbilityData : ScriptableObject
    {
        [Header("Nhận dạng")]
        public string displayName = "Quân lệnh";
        [TextArea(2, 4)] public string description;

        [Header("Chi phí")]
        [Min(1f)] public float cooldown = 30f;
        [Min(0)] public int prestigeCost = 25;

        [Header("Chỉ mục tiêu")]
        public AbilityTargeting targeting = AbilityTargeting.Global;

        [Tooltip("Bán kính tác dụng, tính bằng số ô lưới. Global thì bỏ qua.")]
        [Min(0.5f)] public float radiusInCells = 4f;

        public float RadiusWorld =>
            radiusInCells * (GridManager.Instance != null ? GridManager.Instance.CellSize : 1f);

        /// <summary>
        /// Hỏi trước khi ra lệnh. Trả false thì CommanderAbilities từ chối và
        /// KHÔNG trừ uy tín, KHÔNG vào hồi chiêu — người chơi không phải trả giá
        /// cho một quân lệnh không làm gì cả.
        /// </summary>
        public virtual bool CanExecute(in AbilityContext context, out string reason)
        {
            reason = null;
            return true;
        }

        public abstract void Execute(in AbilityContext context);
    }
}
