using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Lời thuyết minh: câu kể theo id, có giọng đọc.
    ///
    ///   Caption = Narration.Text("ca_01");          // phụ đề (đã dịch)
    ///   float s = Narration.Say("ca_01");           // đọc; trả về số giây lời kéo dài
    ///
    /// Câu nằm ở Resources/VO/lines.txt ("id TAB câu tiếng Việt"), giọng ở
    /// Resources/VO/&lt;id&gt;.mp3 (Edge-TTS, Tools/vo/gen_vo.sh — docs/KICHBAN-LongTieng.md).
    /// Phụ đề tiếng Anh dịch qua L.T như mọi chữ khác; giọng chỉ có tiếng Việt.
    ///
    /// Thiếu clip hay người chơi kéo âm lượng thuyết minh về 0 thì không có tiếng, nhưng
    /// Say/Length vẫn trả độ dài ước theo số chữ — phim vẫn đủ lâu để đọc phụ đề.
    /// </summary>
    public static class Narration
    {
        const string LinesPath = "VO/lines";
        const string VolumeKey = "BachDang.Volume.Voice";

        static Dictionary<string, string> lines;
        static readonly Dictionary<string, AudioClip> clips = new();

        // Mỗi lần vào Play nạp lại câu / clip: sửa lines.txt hay sinh lại giọng không bị bản cũ trong bộ nhớ đè
        // (khi Editor tắt domain reload lúc vào Play, biến tĩnh sống qua các lần chạy).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()
        {
            lines = null;
            clips.Clear();
            PausesWithGame = true;
        }

        /// <summary>Âm lượng lời thuyết minh (0 = tắt giọng, phụ đề vẫn hiện).</summary>
        public static float Volume
        {
            get => PlayerPrefs.GetFloat(VolumeKey, 1f);
            set { PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value)); GameAudio.ApplyNarrationVolume(); }
        }

        /// <summary>
        /// Lời dừng theo game khi Time.timeScale = 0 (menu tạm dừng). Phim tranh tắt cờ này:
        /// nó chiếu cả khi game đang bị giữ (bảng kết trận) và tự lo bỏ qua.
        /// </summary>
        public static bool PausesWithGame = true;

        /// <summary>Đang đọc.</summary>
        public static bool Speaking => GameAudio.NarrationPlaying;

        /// <summary>Câu tiếng Việt gốc của <paramref name="id"/> (chưa dịch) — "" nếu không có.</summary>
        public static string Source(string id)
        {
            Load();
            return id != null && lines.TryGetValue(id, out var s) ? s : "";
        }

        /// <summary>Phụ đề đã dịch.</summary>
        public static string Text(string id) => L.T(Source(id));

        /// <summary>Số giây lời kéo dài: độ dài clip, không có clip thì ước theo số chữ.</summary>
        public static float Length(string id)
        {
            var clip = Clip(id);
            if (clip != null) return clip.length;
            return Mathf.Max(1.5f, Source(id).Length / 15f);
        }

        /// <summary>Đọc một câu (cắt câu đang đọc dở). Trả về Length(id).</summary>
        public static float Say(string id)
        {
            var clip = Clip(id);
            GameAudio.PlayNarration(clip);
            return Length(id);
        }

        /// <summary>Thôi đọc (bỏ qua phim).</summary>
        public static void Stop() => GameAudio.PlayNarration(null);

        static AudioClip Clip(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (!clips.TryGetValue(id, out var clip))
            {
                clip = Resources.Load<AudioClip>("VO/" + id);
                clips[id] = clip;
            }
            return clip;
        }

        static void Load()
        {
            if (lines != null) return;
            lines = new Dictionary<string, string>();
            var asset = Resources.Load<TextAsset>(LinesPath);
            if (asset == null) { Debug.LogWarning("[Narration] Thiếu Resources/VO/lines.txt."); return; }

            foreach (var raw in asset.text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                int tab = line.IndexOf('\t');
                if (tab <= 0 || tab == line.Length - 1) continue;
                lines[line.Substring(0, tab)] = line.Substring(tab + 1);
            }
        }
    }
}
