using UnityEngine;

namespace BachDang.Core
{
    public enum Difficulty
    {
        Easy,
        Normal,
        Hard
    }

    /// <summary>
    /// Độ khó người chơi chọn ở menu chính, lưu qua các lần chơi.
    ///
    /// Chỉ chỉnh bốn núm, đều là hệ số nhân lên số liệu đã cân ở mức Thường —
    /// không đụng vào dữ liệu đợt hay loại địch, nên cân bằng gốc vẫn là một
    /// chỗ duy nhất (WaveData, EnemyData) và Thường chơi y hệt trước khi có độ khó.
    ///
    /// Kỳ hạm có núm máu riêng, lệch ít hơn: thắng hay thua do nó có chìm trên
    /// bãi cọc hay không, nên nhân máu nó như thuyền thường thì mức Khó gần như
    /// không thể thắng, còn mức Dễ thì cú kết trôi qua chẳng ai thấy.
    /// </summary>
    public static class DifficultySettings
    {
        const string Key = "BachDang.Difficulty";

        public static Difficulty Current
        {
            get => (Difficulty)Mathf.Clamp(PlayerPrefs.GetInt(Key, (int)Difficulty.Normal), 0, 2);
            set
            {
                PlayerPrefs.SetInt(Key, (int)value);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Nhân máu thuyền địch thường.</summary>
        public static float EnemyHealth => Pick(0.75f, 1f, 1.3f);

        /// <summary>Nhân máu kỳ hạm.</summary>
        public static float FlagshipHealth => Pick(0.85f, 1f, 1.1f);

        /// <summary>Nhân quân lương thưởng khi giết hoặc bào được địch.</summary>
        public static float Bounty => Pick(1.2f, 1f, 0.85f);

        /// <summary>Nhân quân lương lúc vào trận.</summary>
        public static float StartingSupplies => Pick(1.25f, 1f, 0.85f);

        /// <summary>Nhân khoảng cách giữa hai thuyền trong một nhóm — lớn hơn là thưa hơn, dễ thở hơn.</summary>
        public static float SpawnSpacing => Pick(1.25f, 1f, 0.85f);

        public static string Label(Difficulty d) => d switch
        {
            Difficulty.Easy => L.T("Dễ"),
            Difficulty.Hard => L.T("Khó"),
            _ => L.T("Thường")
        };

        static float Pick(float easy, float normal, float hard) => Current switch
        {
            Difficulty.Easy => easy,
            Difficulty.Hard => hard,
            _ => normal
        };
    }
}
