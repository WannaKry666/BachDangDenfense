using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace BachDang.EditorTools.UI
{
    /// <summary>
    /// Chuyển chữ uGUI cũ (Text + font Arial dựng sẵn) sang TextMeshPro + Be Vietnam Pro
    /// (PLAN-UXUI mục A2–A3).
    ///
    /// Khó ở chỗ THAM CHIẾU: script nào cũng giữ [SerializeField] Text. Đổi kiểu
    /// trường sang TMP_Text rồi thay component thì mọi tham chiếu đứt. Nên làm
    /// hai pha, ghi chép theo đường dẫn GameObject (Text và TMP nằm cùng một object):
    ///
    ///  1. <see cref="Record"/> — chạy khi code CÒN dùng Text: ghi "component nào,
    ///     trường nào, trỏ tới chữ ở object nào" ra JSON.
    ///  2. Đổi code sang TMP_Text, biên dịch.
    ///  3. <see cref="Convert"/> — thay từng Text bằng TextMeshProUGUI (giữ chữ, cỡ,
    ///     căn lề, màu, xuống dòng), bỏ Outline/Shadow uGUI (TMP vẽ viền bằng vật
    ///     liệu), rồi gắn lại tham chiếu theo JSON.
    /// </summary>
    public static class TmpMigration
    {
        public const string FontDir = "Assets/_Project/Art/UI/Fonts/";
        const string RecordDir = @"D:\Study\ky7\AGU301\research\_downloads\tmp_refs\";

        [System.Serializable]
        class Ref
        {
            public string owner;      // đường dẫn object mang component
            public string type;       // tên kiểu component
            public int index;         // thứ tự trong các component cùng kiểu trên object
            public string property;   // đường dẫn trường
            public string target;     // đường dẫn object mang chữ
        }

        [System.Serializable]
        class RefList { public List<Ref> refs = new(); }

        // ------------------------------------------------------------ pha 1

        public static string Record()
        {
            var scene = SceneManager.GetActiveScene();
            var list = new RefList();
            var seen = new HashSet<string>();
            var dupes = new StringBuilder();

            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    string p = PathOf(t);
                    if (!seen.Add(p) && t.GetComponent<Text>() != null) dupes.Append(p).Append("; ");
                }

            foreach (var root in scene.GetRootGameObjects())
                foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null || mb is Graphic || mb is BaseMeshEffect) continue;
                    var so = new SerializedObject(mb);
                    var it = so.GetIterator();
                    while (it.Next(true))
                    {
                        if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                        if (it.objectReferenceValue is not Text text) continue;
                        list.refs.Add(new Ref
                        {
                            owner = PathOf(mb.transform),
                            type = mb.GetType().FullName,
                            index = IndexOf(mb),
                            property = it.propertyPath,
                            target = PathOf(text.transform)
                        });
                    }
                }

            Directory.CreateDirectory(RecordDir);
            File.WriteAllText(RecordDir + scene.name + ".json", JsonUtility.ToJson(list, true));
            return scene.name + ": " + list.refs.Count + " tham chiếu" +
                   (dupes.Length > 0 ? " — TRÙNG ĐƯỜNG DẪN: " + dupes : "");
        }

        static int IndexOf(Component c)
        {
            var all = c.GetComponents(c.GetType());
            return System.Array.IndexOf(all, c);
        }

        static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            for (var p = t.parent; p != null; p = p.parent) sb.Insert(0, p.name + "/");
            return sb.ToString();
        }

        static Transform FindPath(Scene scene, string path)
        {
            int slash = path.IndexOf('/');
            string rootName = slash < 0 ? path : path.Substring(0, slash);
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name != rootName) continue;
                if (slash < 0) return root.transform;
                var found = root.transform.Find(path.Substring(slash + 1));
                if (found != null) return found;
            }
            return null;
        }

        // ------------------------------------------------------------ font

        /// <summary>
        /// Dựng hai font asset (thường + đậm) từ Be Vietnam Pro, nạp sẵn toàn bộ chữ
        /// Việt để không giật lúc gặp chữ mới, gắn bản đậm vào bảng độ đậm của bản
        /// thường, bật viền đen + bóng trong vật liệu mặc định, và đặt làm font mặc
        /// định của TMP Settings (để chữ sinh lúc chạy cũng dùng nó).
        /// </summary>
        public static string BuildFonts()
        {
            var regular = MakeFont("BeVietnamPro-Regular");
            var bold = MakeFont("BeVietnamPro-Bold");
            if (regular == null || bold == null) return "thiếu file .ttf";

            // Bảng trả về chính mảng bên trong, sửa phần tử là sửa thẳng vào asset.
            regular.fontWeightTable[7].regularTypeface = bold;      // 700 = đậm
            EditorUtility.SetDirty(regular);

            var settings = Resources.Load<TMP_Settings>("TMP Settings");
            if (settings != null)
            {
                var so = new SerializedObject(settings);
                so.FindProperty("m_defaultFontAsset").objectReferenceValue = regular;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
            return "font: " + regular.characterTable.Count + " / " + bold.characterTable.Count + " ký tự";
        }

        static TMP_FontAsset MakeFont(string name)
        {
            string assetPath = FontDir + name + " SDF.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null) { StyleMaterial(existing.material); return existing; }

            var font = AssetDatabase.LoadAssetAtPath<Font>(FontDir + name + ".ttf");
            if (font == null) return null;

            var asset = TMP_FontAsset.CreateFontAsset(font, 72, 9, GlyphRenderMode.SDFAA, 1024, 1024,
                                                      AtlasPopulationMode.Dynamic, true);
            asset.name = name + " SDF";
            AssetDatabase.CreateAsset(asset, assetPath);

            asset.atlasTextures[0].name = name + " Atlas";
            AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
            asset.material.name = name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);

            asset.TryAddCharacters(VietnameseCharset(), out _);
            StyleMaterial(asset.material);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        /// <summary>Viền đen mảnh + bóng mềm: chữ đè lên đồng thau và cảnh nắng vẫn đọc được.</summary>
        static void StyleMaterial(Material m)
        {
            if (m == null) return;
            m.SetFloat("_OutlineWidth", 0.18f);
            m.SetColor("_OutlineColor", new Color(0f, 0f, 0f, 1f));
            m.EnableKeyword("OUTLINE_ON");
            m.EnableKeyword("UNDERLAY_ON");
            m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.55f));
            m.SetFloat("_UnderlayOffsetX", 0.6f);
            m.SetFloat("_UnderlayOffsetY", -0.6f);
            m.SetFloat("_UnderlayDilate", 0.2f);
            m.SetFloat("_UnderlaySoftness", 0.35f);
            EditorUtility.SetDirty(m);
        }

        static string VietnameseCharset()
        {
            var sb = new StringBuilder();
            void Range(int a, int b) { for (int c = a; c <= b; c++) sb.Append((char)c); }
            Range(0x20, 0x7E);      // ASCII
            Range(0xA0, 0xFF);      // Latin-1 (× · …)
            Range(0x100, 0x17F);    // Latin Ext-A (Ă ă Đ đ Ĩ ĩ Ũ ũ)
            Range(0x1A0, 0x1B0);    // Ơ ơ Ư ư
            Range(0x300, 0x323);    // dấu ghép
            Range(0x1EA0, 0x1EF9);  // Latin Extended Additional — chữ Việt có dấu
            Range(0x2010, 0x2027);  // — – ‘ ’ “ ” …
            sb.Append('\u2192').Append('\u25B6').Append('\u25BA').Append('\u2605');
            return sb.ToString();
        }

        // ------------------------------------------------------------ pha 3

        public static string Convert()
        {
            var scene = SceneManager.GetActiveScene();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontDir + "BeVietnamPro-Regular SDF.asset");
            if (font == null) return "chưa dựng font — chạy BuildFonts trước";

            string file = RecordDir + scene.name + ".json";
            if (!File.Exists(file)) return "chưa có bản ghi " + file;
            var list = JsonUtility.FromJson<RefList>(File.ReadAllText(file));

            int converted = 0;
            var texts = new List<Text>();
            foreach (var root in scene.GetRootGameObjects())
                texts.AddRange(root.GetComponentsInChildren<Text>(true));

            foreach (var old in texts)
            {
                var go = old.gameObject;
                var s = new Snapshot(old);
                foreach (var fx in go.GetComponents<BaseMeshEffect>()) Object.DestroyImmediate(fx);
                Object.DestroyImmediate(old);
                var tmp = go.AddComponent<TextMeshProUGUI>();
                s.ApplyTo(tmp, font);
                converted++;
            }

            int relinked = 0, missing = 0;
            var log = new StringBuilder();
            foreach (var r in list.refs)
            {
                var owner = FindPath(scene, r.owner);
                var target = FindPath(scene, r.target);
                var type = System.Type.GetType(r.type) ?? FindType(r.type);
                var comps = owner != null && type != null ? owner.GetComponents(type) : null;
                var tmp = target != null ? target.GetComponent<TMP_Text>() : null;
                if (comps == null || r.index >= comps.Length || tmp == null)
                {
                    missing++;
                    log.Append(r.owner).Append('.').Append(r.property).Append("; ");
                    continue;
                }
                var so = new SerializedObject(comps[r.index]);
                var prop = so.FindProperty(r.property);
                if (prop == null) { missing++; log.Append(r.property).Append("?; "); continue; }
                prop.objectReferenceValue = tmp;
                so.ApplyModifiedPropertiesWithoutUndo();
                relinked++;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return scene.name + ": đổi " + converted + " chữ, gắn lại " + relinked + " tham chiếu" +
                   (missing > 0 ? ", HỤT " + missing + ": " + log : "");
        }

        static System.Type FindType(string fullName)
        {
            foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = a.GetType(fullName);
                if (t != null) return t;
            }
            return null;
        }

        /// <summary>Mọi thứ cần giữ của một Text trước khi xoá nó.</summary>
        readonly struct Snapshot
        {
            readonly string text;
            readonly int size;
            readonly FontStyle style;
            readonly TextAnchor anchor;
            readonly Color color;
            readonly bool raycast, enabled, wrap, bestFit, rich;
            readonly int minSize, maxSize;
            readonly float lineSpacing;

            public Snapshot(Text t)
            {
                text = t.text; size = t.fontSize; style = t.fontStyle; anchor = t.alignment;
                color = t.color; raycast = t.raycastTarget; enabled = t.enabled;
                wrap = t.horizontalOverflow == HorizontalWrapMode.Wrap;
                bestFit = t.resizeTextForBestFit; minSize = t.resizeTextMinSize; maxSize = t.resizeTextMaxSize;
                lineSpacing = t.lineSpacing; rich = t.supportRichText;
            }

            public void ApplyTo(TextMeshProUGUI t, TMP_FontAsset font)
            {
                t.font = font;
                t.text = text;
                t.fontSize = size;
                t.fontStyle = style switch
                {
                    FontStyle.Bold => FontStyles.Bold,
                    FontStyle.Italic => FontStyles.Italic,
                    FontStyle.BoldAndItalic => FontStyles.Bold | FontStyles.Italic,
                    _ => FontStyles.Normal
                };
                t.alignment = Align(anchor);
                t.color = color;
                t.raycastTarget = raycast;
                t.enabled = enabled;
                t.richText = rich;
                t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                t.overflowMode = TextOverflowModes.Overflow;
                t.lineSpacing = (lineSpacing - 1f) * 40f;
                if (bestFit)
                {
                    t.enableAutoSizing = true;
                    t.fontSizeMin = minSize;
                    t.fontSizeMax = maxSize;
                }
            }
        }

        public static TextAlignmentOptions Align(TextAnchor a) => a switch
        {
            TextAnchor.UpperLeft => TextAlignmentOptions.TopLeft,
            TextAnchor.UpperCenter => TextAlignmentOptions.Top,
            TextAnchor.UpperRight => TextAlignmentOptions.TopRight,
            TextAnchor.MiddleLeft => TextAlignmentOptions.Left,
            TextAnchor.MiddleRight => TextAlignmentOptions.Right,
            TextAnchor.LowerLeft => TextAlignmentOptions.BottomLeft,
            TextAnchor.LowerCenter => TextAlignmentOptions.Bottom,
            TextAnchor.LowerRight => TextAlignmentOptions.BottomRight,
            _ => TextAlignmentOptions.Center
        };
    }
}
