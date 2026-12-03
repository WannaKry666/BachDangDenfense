using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace BachDang.EditorTools.UI
{
    /// <summary>
    /// Soát chữ tràn khung trên mọi chữ UI đang hiện (chạy trong Play mode, ở từng
    /// màn hình cần soát — đổi độ phân giải Game view và ngôn ngữ rồi chạy lại).
    ///
    ///  · TRÀN — chữ vẫn vượt khung (chữ cũ chưa qua UIBuild.Shrink, hoặc khung
    ///    quá nhỏ cho cả cỡ tối thiểu nên đã bị cắt "…").
    ///  · CO — vừa khung nhưng phải co dưới 85% cỡ gốc: nên nới khung.
    ///
    /// Chữ cố ý không khung (UIBuild.Free: không co, overflow tự do) thì bỏ qua.
    /// </summary>
    public static class OverflowAudit
    {
        const float ShrinkWarn = 0.85f;

        [MenuItem("Bach Dang/UI/Soat chu tran khung")]
        public static string Run()
        {
            var log = new StringBuilder();
            int over = 0, shrunk = 0, total = 0;

            foreach (var t in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsSortMode.None))
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text)) continue;
                if (!t.enableAutoSizing && t.overflowMode == TextOverflowModes.Overflow
                    && t.textWrappingMode != TextWrappingModes.NoWrap) continue;   // UIBuild.Free
                total++;
                t.ForceMeshUpdate();

                var rect = t.rectTransform.rect;
                var margin = t.margin;
                float width = rect.width - margin.x - margin.z;
                float height = rect.height - margin.y - margin.w;
                // Chữ tự co thì preferred* đo ở cỡ gốc — chỉ tin isTextOverflowing ("…" đã cắt).
                bool fixedSize = !t.enableAutoSizing;
                bool tooWide = fixedSize && t.textWrappingMode == TextWrappingModes.NoWrap && t.preferredWidth > width + 1f;
                // Dấu chồng tiếng Việt (Ậ, Ằ…) nhô quá khung một chút là bình thường.
                bool tooTall = fixedSize && t.preferredHeight > height * 1.08f + 1f;

                if (t.isTextOverflowing || tooWide || tooTall)
                {
                    over++;
                    Line(log, "TRÀN", t, rect);
                }
                else if (t.enableAutoSizing && t.fontSizeMax > 0f && t.fontSize < t.fontSizeMax * ShrinkWarn)
                {
                    shrunk++;
                    Line(log, "CO " + Mathf.RoundToInt(t.fontSize / t.fontSizeMax * 100f) + "%", t, rect);
                }
            }

            string head = "Soát " + total + " chữ (" + Screen.width + "×" + Screen.height + ", " + Core.L.Current
                        + "): " + over + " tràn, " + shrunk + " co mạnh.";
            string result = log.Length > 0 ? head + "\n" + log : head;
            if (over > 0) Debug.LogWarning(result); else Debug.Log(result);
            return result;
        }

        static void Line(StringBuilder log, string tag, TMP_Text t, Rect rect)
        {
            string text = t.text.Replace('\n', ' ');
            if (text.Length > 60) text = text.Substring(0, 60) + "…";
            log.Append("  [").Append(tag).Append("] ").Append(Path(t.transform))
               .Append("  khung ").Append(Mathf.RoundToInt(rect.width)).Append('×').Append(Mathf.RoundToInt(rect.height))
               .Append("  \"").Append(text).Append("\"\n");
        }

        static string Path(Transform t)
        {
            var sb = new StringBuilder(t.name);
            for (var p = t.parent; p != null; p = p.parent) sb.Insert(0, p.name + "/");
            return sb.ToString();
        }
    }
}
