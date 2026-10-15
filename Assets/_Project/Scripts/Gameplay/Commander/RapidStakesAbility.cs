using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Gia cố bãi cọc.
    ///
    /// Trước đây quân lệnh này CẮM THÊM mấy cây cọc. Nay cọc đã kín lòng sông
    /// từ đầu trận nên không còn gì để cắm thêm — thay vào đó nó nâng bậc
    /// những cây đã có trong một vùng: bịt sắt, đóng dày, vót nhọn lại.
    ///
    /// Đây là cách duy nhất người chơi tác động được lên cú kết. Mọi thứ khác
    /// họ làm trong 8 đợt đều là cầm cự; riêng chiêu này là đầu tư cho phút thứ
    /// tám, khi nước rút và bãi cọc trở thành thứ giết người.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Ability/Gia Co Bai Coc", fileName = "Ability_GiaCoBaiCoc")]
    public sealed class RapidStakesAbility : AbilityData
    {
        [Header("Gia cố bãi cọc")]
        [Tooltip("Bán kính vùng gia cố, tính bằng số ô lưới.")]
        [Min(1)] public int reinforceRadius = 3;

        [Tooltip("Bậc gia cố tối đa. Mỗi bậc cộng thêm sát thương cho cọc.")]
        [Range(1, 3)] public int maxTier = 2;

        public override bool CanExecute(in AbilityContext context, out string reason)
        {
            reason = null;

            if (!context.HasCell)
            {
                reason = "Chỉ vào một ô trên bản đồ";
                return false;
            }

            var field = StakeField.Existing;
            if (field == null)
            {
                reason = "Chưa có bãi cọc nào";
                return false;
            }

            if (field.CountReinforceable(context.Cell, reinforceRadius, maxTier) == 0)
            {
                reason = "Quanh đây không có cọc nào gia cố thêm được";
                return false;
            }

            return true;
        }

        public override void Execute(in AbilityContext context)
        {
            StakeField.Existing?.Reinforce(context.Cell, reinforceRadius, maxTier);
        }
    }
}
