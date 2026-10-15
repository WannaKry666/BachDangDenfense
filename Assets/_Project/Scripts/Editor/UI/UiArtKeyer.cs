using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BachDang.EditorTools.UI
{
    /// <summary>
    /// Biến ảnh UI tạo bằng AI (nền hồng tím đặc #FF00FF) thành sprite trong suốt.
    ///
    /// Ảnh Meshy không có kênh alpha, nên mọi món được tạo trên nền hồng tím —
    /// màu duy nhất không xuất hiện trong bảng màu (đồng thau, gỉ xanh ngọc,
    /// đỏ son, vàng kim, đen mực). Ba bước:
    ///
    ///  1. Tách nền theo độ "hồng tím" = min(R, B) − G. Đồng thau (B thấp), đỏ
    ///     son (B thấp), xanh ngọc (R thấp), mực đen, gạo trắng (G cao) đều ra ~0.
    ///  2. Khử viền hồng ở mép (despill): điểm mép còn ánh hồng thì kéo R, B về G.
    ///  3. Cắt sát mép, chừa 4 px. Ảnh có nhiều món rời (<c>split</c>) thì tách
    ///     từng mảng liền thành file riêng, bỏ mảng nhỏ hơn 2% diện tích.
    ///
    /// Chạy lại được: ghi đè file đích, giữ nguyên .meta (thiết lập sprite, 9-slice).
    /// </summary>
    public static class UiArtKeyer
    {
        public const string RawDir = @"D:\Study\ky7\AGU301\research\_downloads\style\raw";
        public const string OutDir = "Assets/_Project/Art/UI/DW";

        // Ngưỡng độ hồng tím (0..1): dưới Lo là vật, trên Hi là nền, giữa là mép mềm.
        const float Lo = 0.22f, Hi = 0.55f;
        const int Pad = 4;

        /// <summary>Xử lý mọi PNG trong RawDir (trừ file bắt đầu bằng "_").</summary>
        public static string ProcessAll(string splitNames = "nut_chunhat")
        {
            var split = new HashSet<string>(splitNames.Split(','));
            Directory.CreateDirectory(OutDir);
            var log = new StringBuilder();

            foreach (var path in Directory.GetFiles(RawDir, "*.png"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (name.StartsWith("_")) continue;
                log.Append(Process(path, name, split.Contains(name))).Append('\n');
            }
            return log.ToString();
        }

        /// <summary>
        /// Xử lý một ảnh. <paramref name="mono"/> = đưa về xám trung tính — cho vệt mực,
        /// vì AI hay pha chút màu nền vào lõi mực đen thành đen ngả tím.
        /// </summary>
        public static string ProcessOne(string name, bool mono = false, bool splitParts = false) =>
            Process(Path.Combine(RawDir, name + ".png"), name, splitParts, mono);

        static string Process(string path, string name, bool splitParts, bool mono = false)
        {
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            src.LoadImage(File.ReadAllBytes(path));
            int w = src.width, h = src.height;
            var px = src.GetPixels32();
            Object.DestroyImmediate(src);

            var alpha = new float[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                float m = (Mathf.Min(c.r, c.b) - c.g) / 255f;
                float a = 1f - Mathf.InverseLerp(Lo, Hi, m);
                alpha[i] = a;

                if (a < 1f && m > 0f)
                {
                    // Khử ánh hồng: phần R, B vượt G chính là màu nền lem vào.
                    float spill = Mathf.Min(c.r, c.b) - c.g;
                    c.r = (byte)Mathf.Clamp(c.r - spill, 0, 255);
                    c.b = (byte)Mathf.Clamp(c.b - spill, 0, 255);
                }
                if (mono)
                {
                    byte k = (byte)Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                    c.r = c.g = c.b = k;
                }
                c.a = (byte)Mathf.RoundToInt(a * 255f);
                px[i] = c;
            }

            if (!splitParts)
                return name + ": " + Save(px, alpha, w, h, null, name);

            var labels = Label(alpha, w, h, out int count, out var areas);
            var sb = new StringBuilder(name + ": ");
            int part = 0;
            for (int l = 1; l <= count; l++)
            {
                if (areas[l] < w * h * 0.02f) continue;
                part++;
                sb.Append(Save(px, alpha, w, h, (i) => labels[i] == l, name + "_" + part)).Append(' ');
            }
            return sb.ToString();
        }

        /// <summary>Gán nhãn mảng liền (4 hướng) trên những điểm đặc (alpha &gt; 0,5).</summary>
        static int[] Label(float[] alpha, int w, int h, out int count, out List<int> areas)
        {
            var labels = new int[alpha.Length];
            areas = new List<int> { 0 };
            int current = 0;
            var stack = new Stack<int>();

            for (int start = 0; start < alpha.Length; start++)
            {
                if (labels[start] != 0 || alpha[start] <= 0.5f) continue;
                current++;
                int area = 0;
                labels[start] = current;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    area++;
                    int x = i % w, y = i / w;
                    if (x > 0) Visit(i - 1);
                    if (x < w - 1) Visit(i + 1);
                    if (y > 0) Visit(i - w);
                    if (y < h - 1) Visit(i + w);
                }
                areas.Add(area);
            }
            count = current;

            void Visit(int j)
            {
                if (labels[j] != 0 || alpha[j] <= 0.5f) return;
                labels[j] = current;
                stack.Push(j);
            }

            // Mép mềm (alpha ≤ 0,5) theo nhãn của điểm đặc gần nhất bên cạnh.
            for (int pass = 0; pass < 3; pass++)
                for (int i = 0; i < alpha.Length; i++)
                {
                    if (labels[i] != 0 || alpha[i] <= 0.01f) continue;
                    int x = i % w, y = i / w;
                    if (x > 0 && labels[i - 1] != 0) labels[i] = labels[i - 1];
                    else if (x < w - 1 && labels[i + 1] != 0) labels[i] = labels[i + 1];
                    else if (y > 0 && labels[i - w] != 0) labels[i] = labels[i - w];
                    else if (y < h - 1 && labels[i + w] != 0) labels[i] = labels[i + w];
                }
            return labels;
        }

        static string Save(Color32[] px, float[] alpha, int w, int h, System.Func<int, bool> keep, string outName)
        {
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int i = 0; i < px.Length; i++)
            {
                if (alpha[i] <= 0.02f || (keep != null && !keep(i))) continue;
                int x = i % w, y = i / w;
                if (x < minX) minX = x; if (x > maxX) maxX = x;
                if (y < minY) minY = y; if (y > maxY) maxY = y;
            }
            if (maxX < 0) return outName + "=EMPTY";

            minX = Mathf.Max(0, minX - Pad); minY = Mathf.Max(0, minY - Pad);
            maxX = Mathf.Min(w - 1, maxX + Pad); maxY = Mathf.Min(h - 1, maxY + Pad);
            int ow = maxX - minX + 1, oh = maxY - minY + 1;

            var outPx = new Color32[ow * oh];
            for (int y = 0; y < oh; y++)
                for (int x = 0; x < ow; x++)
                {
                    int i = (minY + y) * w + (minX + x);
                    outPx[y * ow + x] = keep == null || keep(i) ? px[i] : new Color32(0, 0, 0, 0);
                }

            var tex = new Texture2D(ow, oh, TextureFormat.RGBA32, false);
            tex.SetPixels32(outPx);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, outName + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return outName + "=" + ow + "x" + oh;
        }

        /// <summary>Đặt mọi PNG trong OutDir thành Sprite UI (không mipmap, nén chất lượng cao).</summary>
        public static string ImportAsSprites()
        {
            var sb = new StringBuilder();
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { OutDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter ti) continue;
                bool dirty = ti.textureType != TextureImporterType.Sprite || ti.mipmapEnabled
                             || !ti.alphaIsTransparency || ti.textureCompression != TextureImporterCompression.CompressedHQ;
                if (!dirty) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.mipmapEnabled = false;
                ti.alphaIsTransparency = true;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
                sb.Append(Path.GetFileName(path)).Append(' ');
            }
            return sb.Length > 0 ? "sprite: " + sb : "sprite: nothing to change";
        }

        [MenuItem("Bach Dang/UI/Tach nen anh AI (hong tim)")]
        static void MenuProcess()
        {
            Debug.Log(ProcessAll());
            AssetDatabase.Refresh();
            Debug.Log(ImportAsSprites());
        }
    }
}
