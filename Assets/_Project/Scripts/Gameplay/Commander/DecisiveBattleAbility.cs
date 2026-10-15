using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Quyết chiến Bạch Đằng — chiêu cuối, dùng đúng một lần mỗi trận.
    ///
    /// Gọi NƯỚC RÚT LỚN tới sớm. Cả trận đấu là chờ đúng một thời khắc; chiêu
    /// này cho người chơi quyền tự chọn lấy thời khắc ấy. Đây đúng là điều Ngô
    /// Quyền đã làm.
    ///
    /// Nhưng nó là con dao hai lưỡi, và đó mới là chỗ hay: bấm sớm thì hạm đội
    /// chưa vào hết sông, phần còn lại ngoài cửa biển thoát sạch. Bấm muộn thì
    /// có khi đã hết cờ. Đây là quyết định lớn nhất người chơi phải ra trong
    /// cả ván.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Ability/Quyet Chien Bach Dang", fileName = "Ability_QuyetChien")]
    public sealed class DecisiveBattleAbility : AbilityData
    {
        [Header("Quyết chiến Bạch Đằng")]
        [Tooltip("Chỉ cho dùng khi kỳ hạm đã vào sông. Bấm trước đó thì " +
                 "nước rút vào một khúc sông trống không.")]
        public bool requireBossPhase = true;

        // "Một lần mỗi trận" không cần cờ riêng: dùng xong là trận vào GreatEbb
        // và ở luôn đó tới lúc phân thắng thua, nên CanExecute tự chặn lần hai.
        // Cờ đặt trên ScriptableObject còn nguy hiểm: nó sống qua các lần Play.
        public override bool CanExecute(in AbilityContext context, out string reason)
        {
            reason = null;

            var director = MatchDirector.Instance;
            var tide = TideSystem.Instance;

            if (director == null || tide == null)
            {
                reason = "Trận chưa bắt đầu";
                return false;
            }

            if (tide.IsGreatEbb || director.State == MatchState.GreatEbb)
            {
                reason = "Nước đã rút rồi";
                return false;
            }

            if (director.State == MatchState.Won || director.State == MatchState.Lost)
            {
                reason = "Trận đã kết thúc";
                return false;
            }

            if (requireBossPhase && director.State != MatchState.BossPhase)
            {
                reason = "Kỳ hạm chưa vào sông — chưa tới lúc";
                return false;
            }

            return true;
        }

        public override void Execute(in AbilityContext context)
        {
            MatchDirector.Instance?.BeginGreatEbb();
        }
    }
}
