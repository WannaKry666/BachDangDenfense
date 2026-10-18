using UnityEngine;

namespace BachDang.Core
{
    /// <summary>
    /// Lưu thành tích tốt nhất qua các lần chơi.
    ///
    /// Không lưu "điểm" vì game này không có điểm. Hai con số nói đúng chuyện
    /// đã xảy ra:
    ///
    ///  · SỐ CỜ CÒN LẠI khi thắng — thước đo duy nhất của một ván thắng đẹp.
    ///    Thắng với 20/20 và thắng với 1/20 là hai chuyện khác hẳn nhau.
    ///  · ĐỢT XA NHẤT — thước đo cho người chưa thắng bao giờ, để họ thấy
    ///    mình đang tiến chứ không chỉ thấy mình lại thua.
    ///
    /// PlayerPrefs là đủ: hai số nguyên, không có gì đáng giấu, và một file
    /// lưu riêng chỉ để chứa hai số thì phiền hơn là được.
    /// </summary>
    public static class ScoreStore
    {
        const string BestFlagsBase = "BachDang.BestFlags";
        const string FurthestWaveBase = "BachDang.FurthestWave";

        // Kỷ lục tách theo độ khó: thắng 20/20 ở mức Dễ không được đè lên kỷ
        // lục mức Khó. Mức Thường giữ nguyên khoá cũ để kỷ lục có từ trước khi
        // có độ khó không bị mất.
        static string BestFlagsKey => Keyed(BestFlagsBase, DifficultySettings.Current);
        static string FurthestWaveKey => Keyed(FurthestWaveBase, DifficultySettings.Current);

        static string Keyed(string key, Difficulty d) =>
            d == Difficulty.Normal ? key : key + "." + d;
        const string WaveCountKey = "BachDang.WaveCount";
        const string StartingFlagsKey = "BachDang.StartingFlags";
        const string TutorialDoneKey = "BachDang.TutorialDone";

        // Mặc định khớp trận hiện tại, cho lần mở menu đầu tiên khi chưa ván
        // nào ghi số thật xuống.
        const int DefaultWaveCount = 8;
        const int DefaultStartingFlags = 20;

        /// <summary>Số cờ còn lại nhiều nhất trong một ván THẮNG. 0 = chưa thắng lần nào.</summary>
        public static int BestFlags => PlayerPrefs.GetInt(BestFlagsKey, 0);

        /// <summary>Đợt xa nhất từng tới, thắng hay thua đều tính.</summary>
        public static int FurthestWave => PlayerPrefs.GetInt(FurthestWaveKey, 0);

        public static bool HasWon => BestFlags > 0;

        /// <summary>
        /// Số đợt và số cờ ban đầu của ván gần nhất. Menu chính không nạp cảnh
        /// trận nên không đọc được WaveRunner — ván đấu tự ghi hai số này xuống,
        /// thay cho hai con số viết cứng "/10" và "/20" từng lệch với game.
        /// </summary>
        public static int WaveCount => PlayerPrefs.GetInt(WaveCountKey, DefaultWaveCount);
        public static int StartingFlags => PlayerPrefs.GetInt(StartingFlagsKey, DefaultStartingFlags);

        public static void RecordMatchSize(int waveCount, int startingFlags)
        {
            if (waveCount > 0) PlayerPrefs.SetInt(WaveCountKey, waveCount);
            if (startingFlags > 0) PlayerPrefs.SetInt(StartingFlagsKey, startingFlags);
        }

        /// <summary>
        /// Ghi lại kết quả một ván. Chỉ ghi đè khi tốt hơn, nên gọi nhiều lần
        /// cũng không làm hỏng kỷ lục cũ.
        /// </summary>
        public static void Record(bool won, int flagsLeft, int waveReached)
        {
            if (waveReached > FurthestWave)
                PlayerPrefs.SetInt(FurthestWaveKey, waveReached);

            if (won && flagsLeft > BestFlags)
                PlayerPrefs.SetInt(BestFlagsKey, flagsLeft);

            PlayerPrefs.Save();
        }

        /// <summary>
        /// Sao cho một ván thắng, theo tỷ lệ cờ còn giữ: từ 80% là ba sao, từ
        /// 50% là hai, còn lại một. Thua là không sao. Game chỉ có một màn, nên
        /// sao là thứ giữ người chơi quay lại đánh cho đẹp hơn.
        /// </summary>
        public static int StarsFor(bool won, int flagsLeft, int startingFlags)
        {
            if (!won || flagsLeft <= 0) return 0;
            float ratio = flagsLeft / (float)Mathf.Max(1, startingFlags);
            return ratio >= 0.8f ? 3 : ratio >= 0.5f ? 2 : 1;
        }

        /// <summary>Số sao tốt nhất từng đạt.</summary>
        public static int BestStars => StarsFor(HasWon, BestFlags, StartingFlags);

        /// <summary>Đã đi hết hướng dẫn một lần — ván sau không bắt đọc lại.</summary>
        public static bool TutorialDone => PlayerPrefs.GetInt(TutorialDoneKey, 0) == 1;

        public static void MarkTutorialDone()
        {
            PlayerPrefs.SetInt(TutorialDoneKey, 1);
            PlayerPrefs.Save();
        }

        /// <summary>Kỷ lục vừa bị xoá — dòng kỷ lục đang hiện trên menu phải vẽ lại.</summary>
        public static event System.Action Cleared;

        /// <summary>Xoá kỷ lục mọi độ khó, và bật lại hướng dẫn cho ván sau.</summary>
        public static void Clear()
        {
            foreach (Difficulty d in System.Enum.GetValues(typeof(Difficulty)))
            {
                PlayerPrefs.DeleteKey(Keyed(BestFlagsBase, d));
                PlayerPrefs.DeleteKey(Keyed(FurthestWaveBase, d));
            }
            PlayerPrefs.DeleteKey(TutorialDoneKey);
            PlayerPrefs.Save();
            Cleared?.Invoke();
        }
    }
}
