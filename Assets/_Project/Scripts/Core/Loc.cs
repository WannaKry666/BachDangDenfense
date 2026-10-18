using System.Collections.Generic;
using UnityEngine;

namespace BachDang.Core
{
    public enum Language
    {
        Vietnamese,
        English
    }

    /// <summary>
    /// Bản địa hoá kiểu gettext: CHÍNH CÂU TIẾNG VIỆT là khoá.
    ///
    ///   label.text = L.T("Bắt đầu");                    // "Start" khi chọn tiếng Anh
    ///   label.text = L.F("Đợt {0}/{1}", wave, total);   // chuỗi có số: dùng mẫu {0}
    ///
    /// Vì sao không dùng khoá trừu tượng ("menu.start"): game viết tiếng Việt
    /// trước, toàn bộ UI dựng bằng code với chữ nằm ngay trong lời gọi. Lấy câu
    /// gốc làm khoá thì đọc code vẫn thấy chữ thật, quên dịch một câu thì game
    /// hiện tiếng Việt chứ không hiện "menu.start", và dịch thêm chỉ là thêm
    /// một dòng vào bảng.
    ///
    /// Bảng nằm ở Resources/Localization/en.txt (Unity không nhận .tsv là TextAsset), mỗi dòng "tiếng Việt TAB tiếng Anh",
    /// xuống dòng viết là \n. Dòng bắt đầu bằng # là chú thích.
    ///
    /// Đổi ngôn ngữ có hiệu lực khi nạp lại cảnh: bảng cài đặt tự nạp lại
    /// menu chính; giữa trận thì áp dụng từ lần nạp cảnh sau. Chữ đặt sẵn trong
    /// cảnh (nút, tiêu đề) được BachDang.UI.SceneTranslator dịch lúc cảnh nạp.
    /// </summary>
    public static class L
    {
        const string LanguageKey = "BachDang.Language";

        static Dictionary<string, string> english;

        public static Language Current
        {
            get => (Language)Mathf.Clamp(PlayerPrefs.GetInt(LanguageKey, (int)Language.Vietnamese), 0, 1);
            set
            {
                PlayerPrefs.SetInt(LanguageKey, (int)value);
                PlayerPrefs.Save();
            }
        }

        public static string LanguageLabel(Language language) =>
            language == Language.English ? "English" : "Tiếng Việt";

        /// <summary>Dịch một câu. Không có trong bảng thì trả lại nguyên câu tiếng Việt.</summary>
        public static string T(string vietnamese)
        {
            if (string.IsNullOrEmpty(vietnamese) || Current == Language.Vietnamese) return vietnamese;
            var table = English();
            return table.TryGetValue(vietnamese, out var translated) ? translated : vietnamese;
        }

        /// <summary>Dịch một mẫu rồi điền số: L.F("Đợt {0}/{1}", 3, 8).</summary>
        public static string F(string vietnameseFormat, params object[] args) =>
            string.Format(T(vietnameseFormat), args);

        /// <summary>Có bản dịch cho câu này không — để công cụ kiểm tra tìm câu còn sót.</summary>
        public static bool Has(string vietnamese) => English().ContainsKey(vietnamese);

        static Dictionary<string, string> English()
        {
            if (english != null) return english;

            // Chưa có bảng thì đừng nhớ bảng rỗng — lần sau còn nạp lại được.
            var asset = Resources.Load<TextAsset>("Localization/en");
            if (asset == null) return new Dictionary<string, string>();
            english = new Dictionary<string, string>();

            foreach (var raw in asset.text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                int tab = line.IndexOf('\t');
                if (tab <= 0 || tab == line.Length - 1) continue;
                string vi = Unescape(line.Substring(0, tab));
                string en = Unescape(line.Substring(tab + 1));
                english[vi] = en;
            }
            return english;
        }

        static string Unescape(string s) => s.Replace("\\n", "\n");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => english = null;
    }
}
