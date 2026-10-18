using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>Các tiếng trong game. Mỗi tiếng là một ô, để trống thì im lặng.</summary>
    public enum Sfx
    {
        BowShot,       // cung, nỏ bắn
        CatapultShot,  // máy bắn đá ném
        ArrowHit,      // tên cắm vào mạn thuyền
        StoneHit,      // đá nổ trên thuyền
        Splash,        // rơi xuống nước
        StakeStrike,   // cọc đâm thủng thân thuyền
        ShipSink,      // thuyền vỡ, chìm
        WaveStart,     // trống báo đợt mới
        GreatEbb,      // Nước Rút Lớn bắt đầu
        AbilityCast,   // ra quân lệnh
        Rejected,      // quân lệnh bị từ chối
        FlagLost,      // lọt lưới, mất một lá cờ
        Victory,
        Defeat,
        MeleeClash,    // giáo va mạn thuyền lúc giáp lá cà. Thêm ở CUỐI: asset lưu theo số thứ tự
        TowerBuild,    // dựng xong công trình
        TowerUpgrade,  // nâng bậc công trình
        TowerSell,     // dỡ công trình, hoàn quân lương
        UiClick        // bấm nút trên giao diện
    }

    /// <summary>
    /// Kho âm thanh — một asset duy nhất trong Resources, GameAudio tự nạp.
    ///
    /// Tách dữ liệu khỏi code để thay tiếng không phải sửa script, và để cảnh
    /// không phải gắn thêm gì: bỏ asset này vào Resources là đủ.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Audio Bank", fileName = "GameAudioBank")]
    public sealed class GameAudioBank : ScriptableObject
    {
        [System.Serializable]
        public sealed class Entry
        {
            public Sfx id;
            [Tooltip("Nhiều clip thì mỗi lần chọn ngẫu nhiên một cái, đỡ nhàm tai.")]
            public AudioClip[] clips;
            [Range(0f, 1f)] public float volume = 0.8f;

            [Tooltip("Lệch cao độ ngẫu nhiên ± bấy nhiêu. Mười mũi tên cùng một " +
                     "cao độ nghe như máy; lệch một chút là nghe như người bắn.")]
            [Range(0f, 0.3f)] public float pitchJitter = 0.08f;

            [Tooltip("Hai lần phát cách nhau tối thiểu bấy nhiêu giây. Tám căn cứ " +
                     "cùng bắn trong một khung hình thì chỉ nghe một tiếng.")]
            [Min(0f)] public float minInterval = 0.06f;
        }

        [Header("Nhạc")]
        [Tooltip("Nhạc nền suốt tám đợt cầm cự.")]
        public AudioClip musicHold;

        [Tooltip("Nhạc lúc Nước Rút Lớn. Để trống thì giữ nhạc cũ nhưng đẩy nhịp lên.")]
        public AudioClip musicEbb;

        [Tooltip("Nhạc menu chính. Để trống thì dùng nhạc cầm cự.")]
        public AudioClip musicMenu;

        [Tooltip("Nhạc lúc kỳ hạm vào sông (đợt boss). Để trống thì giữ nhạc cầm cự.")]
        public AudioClip musicBoss;

        [Range(0f, 1f)] public float musicVolume = 0.55f;

        [Header("Âm nền")]
        [Tooltip("Tiếng sông nước, gió, trống trận xa — lặp suốt trận, không phát ở menu.")]
        public AudioClip ambientRiver;

        [Range(0f, 1f)] public float ambientVolume = 0.35f;

        [Header("Hiệu ứng")]
        public Entry[] effects;

        public Entry Find(Sfx id)
        {
            if (effects == null) return null;
            for (int i = 0; i < effects.Length; i++)
                if (effects[i] != null && effects[i].id == id) return effects[i];
            return null;
        }
    }
}
