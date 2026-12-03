using System.IO;
using System.Text;
using BachDang.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BachDang.EditorTools.UI
{
    /// <summary>
    /// Dựng màn mở game (cảnh MainMenu) kiểu màn tiêu đề Dynasty Warriors:
    /// nền là cảnh sông Bạch Đằng chụp từ chính game, tên game trên vệt mực,
    /// "nhấn phím bất kỳ", menu đồng thau bên trái, màn dàn trận khi nạp cảnh.
    /// Logic nằm ở <see cref="MainMenu"/>; công cụ này chỉ dựng hình và nối tham chiếu.
    ///
    /// Chạy lại được: mảnh nào đã dựng thì tìm lại theo tên.
    /// Ảnh nền: <c>_downloads/style/menu_bg_b.png</c> (camera (122, 11, 27) nhìn về
    /// (40, 9, 27) — ngược nắng lên thượng nguồn, chụp bằng camera tạm, có hậu kỳ).
    /// </summary>
    public static class MenuBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        const string MenuDir = "Assets/_Project/Art/UI/Menu/";
        const string BackdropSource = @"D:\Study\ky7\AGU301\research\_downloads\style\menu_bg_b.png";

        static readonly Color Gold = new(0.97f, 0.84f, 0.52f);
        static readonly Color GoldDim = new(0.86f, 0.68f, 0.36f);
        static readonly Color Parchment = new(0.95f, 0.90f, 0.79f);

        static readonly StringBuilder log = new();

        [MenuItem("Bach Dang/UI/Dung man mo game")]
        public static string Build()
        {
            log.Clear();
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) return "Mở cảnh MainMenu trước (đang mở " + scene.path + ").";

            Directory.CreateDirectory(MenuDir);
            var bg = ImportSprite(BackdropSource, MenuDir + "menu_bg.png");
            var shade = GradientSprite(MenuDir + "toi_ben_trai.png");
            var skin = AssetDatabase.LoadAssetAtPath<UISkin>("Assets/_Project/Resources/UISkin.asset");
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpMigration.FontDir + "BeVietnamPro-Regular SDF.asset");
            if (bg == null || shade == null || skin == null || font == null) return "thiếu ảnh / skin / font";

            var canvas = GameObject.Find("Menu");
            var menu = canvas != null ? canvas.GetComponent<MainMenu>() : null;
            if (menu == null) return "không thấy Menu / MainMenu";
            var root = (RectTransform)canvas.transform;
            UIBuild.Expand(canvas.GetComponent<CanvasScaler>());

            // ---- nền
            var backdrop = Child(root, "Nen");
            Stretch(backdrop, -70f);
            backdrop.SetSiblingIndex(0);
            var bgImage = ImageOn(backdrop);
            bgImage.sprite = bg;
            bgImage.color = Color.white;
            bgImage.preserveAspect = false;
            bgImage.raycastTarget = false;

            var dim = Child(root, "Toi Ben Trai");
            Stretch(dim, 0f);
            dim.SetSiblingIndex(1);
            var dimImage = ImageOn(dim);
            dimImage.sprite = shade;
            dimImage.color = Color.white;
            dimImage.raycastTarget = false;

            // ---- tiêu đề
            var title = Child(root, "Tieu De");
            Place(title, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(120f, 250f), new Vector2(1100f, 260f));
            var titleGroup = GroupOn(title);

            var ink = Child(title, "Vet Muc");
            Place(ink, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-90f, 10f), new Vector2(1180f, 250f));
            Dress(ImageOn(ink), skin.inkStroke);

            var name = Reparent(root, title, "Ten Game");
            if (name != null)
            {
                Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, 28f), new Vector2(1100f, 120f));
                Style(name, font, 100, FontStyles.Bold, TextAlignmentOptions.Left, Gold);
                name.text = "TRẬN BẠCH ĐẰNG";
                name.characterSpacing = 4f;
            }
            var year = Reparent(root, title, "Nam");
            if (year != null)
            {
                Place(year.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(46f, -54f), new Vector2(900f, 40f));
                Style(year, font, 28, FontStyles.Bold, TextAlignmentOptions.Left, GoldDim);
                year.text = "NĂM 938  ·  NGÔ QUYỀN PHÁ QUÂN NAM HÁN";
                year.characterSpacing = 6f;
            }

            // ---- nhấn phím
            var pressRect = Child(root, "Nhan Phim");
            Place(pressRect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(900f, 50f));
            var press = TextOn(pressRect, font, 30, FontStyles.Bold, TextAlignmentOptions.Center, Parchment);
            press.text = "NHẤN PHÍM BẤT KỲ";
            press.characterSpacing = 10f;

            // ---- menu
            var group = Child(root, "Khoi Menu");
            Place(group, new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(160f, 80f), new Vector2(760f, 520f));
            var menuGroup = GroupOn(group);

            var intro = Reparent(root, group, "Cau Gioi Thieu");
            if (intro != null)
            {
                Place(intro.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(760f, 80f));
                Style(intro, font, 26, FontStyles.Normal, TextAlignmentOptions.TopLeft, Parchment);
                intro.textWrappingMode = TextWrappingModes.Normal;
                // Bỏ theo yêu cầu (2026-10-07): màn tiêu đề chỉ giữ tên game + năm, câu cơ chế để hướng dẫn nói.
                intro.gameObject.SetActive(false);
            }

            string[] buttons = { "Nut Bat Dau", "Nut Thoat" };
            float[] ys = { -20f, -110f };
            for (int i = 0; i < buttons.Length; i++)
            {
                var b = Find(root, buttons[i]) ?? Find(group, buttons[i]);
                if (b == null) { log.Append("thiếu ").Append(buttons[i]).Append('\n'); continue; }
                b.SetParent(group, false);
                Place(b, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, ys[i]), new Vector2(400f, 78f));
                var img = b.GetComponent<Image>();
                img.color = Color.white;
                UISkin.Dress(img, skin.button, skin.buttonBorderScale);
                var label = b.GetComponentInChildren<TMP_Text>(true);
                if (label != null)
                    Style(label, font, 32, FontStyles.Bold, TextAlignmentOptions.Center, i == 0 ? Gold : Parchment);
                var button = b.GetComponent<Button>();
                var c = button.colors;
                c.normalColor = new Color(0.82f, 0.82f, 0.82f);
                c.highlightedColor = Color.white;
                c.selectedColor = new Color(1f, 0.78f, 0.62f);   // chọn bằng bàn phím: ánh đỏ son
                c.pressedColor = new Color(0.65f, 0.6f, 0.55f);
                c.fadeDuration = 0.08f;
                button.colors = c;
            }

            var best = Reparent(root, group, "Ky Luc");
            if (best != null)
            {
                Place(best.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -390f), new Vector2(640f, 40f));
                Style(best, font, 24, FontStyles.Normal, TextAlignmentOptions.Left, GoldDim);
                var flag = Child(group, "Bieu Tuong Ky Luc");
                Place(flag, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -384f), new Vector2(52f, 52f));
                Dress(ImageOn(flag), skin.iconFlags);
            }

            // ---- màn dàn trận
            var load = Child(root, "Dan Tran");
            Stretch(load, 0f);
            load.SetAsLastSibling();
            var loadGroup = GroupOn(load);
            var black = ImageOn(load);
            black.sprite = null;
            black.color = new Color(0.035f, 0.03f, 0.025f, 0.88f);   // để cảnh sông mờ lộ ra sau vệt mực

            var loadInk = Child(load, "Vet Muc");
            Place(loadInk, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(1000f, 200f));
            Dress(ImageOn(loadInk), skin.inkStroke);
            ImageOn(loadInk).color = new Color(1f, 1f, 1f, 0.9f);

            var status = TextOn(Child(load, "Trang Thai"), font, 52, FontStyles.Bold, TextAlignmentOptions.Center, Gold);
            Place(status.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 96f), new Vector2(1000f, 80f));
            status.text = "ĐANG DÀN TRẬN…";
            status.characterSpacing = 8f;

            var track = Child(load, "Thanh");
            Place(track, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(900f, 52f));
            var trackImg = ImageOn(track);
            trackImg.color = Color.white;
            UISkin.Dress(trackImg, skin.barFrame, skin.buttonBorderScale);
            var channel = Child(track, "Kenh");
            channel.anchorMin = Vector2.zero; channel.anchorMax = Vector2.one;
            channel.offsetMin = new Vector2(52f, 14f); channel.offsetMax = new Vector2(-16f, -14f);
            var fill = Child(channel, "Phan To");
            fill.anchorMin = new Vector2(0f, 0f); fill.anchorMax = new Vector2(0f, 1f);
            fill.pivot = new Vector2(0f, 0.5f);
            fill.anchoredPosition = Vector2.zero; fill.sizeDelta = new Vector2(0f, 0f);
            if (fill.GetComponent<RectMask2D>() == null) fill.gameObject.AddComponent<RectMask2D>();
            var flame = Child(fill, "Lua");
            flame.anchorMin = new Vector2(0f, 0f); flame.anchorMax = new Vector2(0f, 1f);
            flame.pivot = new Vector2(0f, 0.5f);
            flame.anchoredPosition = Vector2.zero; flame.sizeDelta = new Vector2(900f - 68f, 10f);
            var flameImg = ImageOn(flame);
            flameImg.sprite = skin.barFlame; flameImg.color = Color.white;
            flameImg.type = Image.Type.Simple; flameImg.preserveAspect = false; flameImg.raycastTarget = false;

            var tip = TextOn(Child(load, "Cau Su"), font, 27, FontStyles.Normal, TextAlignmentOptions.Top, Parchment);
            Place(tip.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(1100f, 140f));
            tip.textWrappingMode = TextWrappingModes.Normal;
            tip.text = "";

            // ---- nối vào MainMenu
            var so = new SerializedObject(menu);
            so.FindProperty("backdrop").objectReferenceValue = backdrop;
            so.FindProperty("titleGroup").objectReferenceValue = titleGroup;
            so.FindProperty("menuGroup").objectReferenceValue = menuGroup;
            so.FindProperty("pressText").objectReferenceValue = press;
            so.FindProperty("loadingGroup").objectReferenceValue = loadGroup;
            so.FindProperty("loadingFill").objectReferenceValue = fill;
            so.FindProperty("loadingTip").objectReferenceValue = tip;
            so.ApplyModifiedPropertiesWithoutUndo();

            var cam = Object.FindFirstObjectByType<Camera>();
            if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.Append("Đã dựng màn mở game và lưu cảnh.");
            return log.ToString();
        }

        // ------------------------------------------------------------ ảnh

        static Sprite ImportSprite(string source, string assetPath)
        {
            if (!File.Exists(assetPath) && File.Exists(source))
            {
                File.Copy(source, assetPath);
                AssetDatabase.ImportAsset(assetPath);
            }
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter ti
                && (ti.textureType != TextureImporterType.Sprite || ti.spriteImportMode != SpriteImportMode.Single))
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.mipmapEnabled = false;
                ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        /// <summary>
        /// Dải tối từ trái sang phải: chữ tiêu đề và menu nằm bên trái phải đọc
        /// được trên nền trời sáng, còn nửa phải giữ nguyên cảnh. Thêm chút tối ở
        /// đáy cho dòng "nhấn phím".
        /// </summary>
        static Sprite GradientSprite(string assetPath)
        {
            if (!File.Exists(assetPath))
            {
                const int w = 256, h = 64;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float u = x / (w - 1f), v = y / (h - 1f);
                        float left = Mathf.Pow(1f - Mathf.Clamp01(u / 0.62f), 1.6f) * 0.82f;
                        float bottom = Mathf.Pow(1f - Mathf.Clamp01(v / 0.3f), 2f) * 0.55f;
                        float a = 1f - (1f - left) * (1f - bottom);
                        tex.SetPixel(x, y, new Color(0.02f, 0.015f, 0.01f, a));
                    }
                tex.Apply();
                File.WriteAllBytes(assetPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(assetPath);
            }
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter ti
                && (ti.textureType != TextureImporterType.Sprite || ti.spriteImportMode != SpriteImportMode.Single))
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.mipmapEnabled = false;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        // ------------------------------------------------------------ dựng

        static RectTransform Find(RectTransform parent, string name) => parent.Find(name) as RectTransform;

        static RectTransform Child(RectTransform parent, string name)
        {
            var found = Find(parent, name);
            if (found != null) return found;
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        static TMP_Text Reparent(RectTransform root, RectTransform into, string name)
        {
            var rect = Find(root, name) ?? Find(into, name);
            if (rect == null) { log.Append("thiếu ").Append(name).Append('\n'); return null; }
            rect.SetParent(into, false);
            return rect.GetComponent<TMP_Text>();
        }

        static void Stretch(RectTransform rect, float bleed)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(bleed, bleed);
            rect.offsetMax = new Vector2(-bleed, -bleed);
        }

        static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        static Image ImageOn(RectTransform rect)
        {
            var image = rect.GetComponent<Image>();
            if (image == null) image = rect.gameObject.AddComponent<Image>();
            return image;
        }

        static CanvasGroup GroupOn(RectTransform rect)
        {
            var group = rect.GetComponent<CanvasGroup>();
            if (group == null) group = rect.gameObject.AddComponent<CanvasGroup>();
            return group;
        }

        static void Dress(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.color = Color.white;
            image.type = Image.Type.Simple;
            image.preserveAspect = false;
            image.raycastTarget = false;
        }

        static TMP_Text TextOn(RectTransform rect, TMP_FontAsset font, float size, FontStyles style,
                               TextAlignmentOptions align, Color color)
        {
            var text = rect.GetComponent<TMP_Text>();
            if (text == null) text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            Style(text, font, size, style, align, color);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            UIBuild.Shrink(text, size);
            text.raycastTarget = false;
            return text;
        }

        static void Style(TMP_Text text, TMP_FontAsset font, float size, FontStyles style,
                          TextAlignmentOptions align, Color color)
        {
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = align;
            text.color = color;
        }
    }
}
