using System.Text;
using BachDang.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.EditorTools.UI
{
    /// <summary>
    /// Mặc bộ da Dynasty Warriors (đợt A, PLAN-UXUI mục 0.5) cho HUD trong cảnh
    /// đang mở, và sắp lại bố cục theo kiểu thủ thành:
    ///
    ///  · Tài nguyên → ba ô đồng thau góc trên trái, biểu tượng trong hốc tròn.
    ///  · Đồng hồ NƯỚC RÚT SAU → mặt trống đồng to giữa trên, trên vệt mực
    ///    (trước đây là dòng chữ nhỏ nhất dưới đáy thước triều).
    ///  · Bảng (thước triều, quân lệnh, công trình, hướng dẫn, tạm dừng, kết
    ///    thúc) → khung đồng thau 9-slice; nút → nút đồng thau.
    ///  · Thanh uy tín → khung thanh + dải lửa vàng (cắt bằng mặt nạ, không bóp méo).
    ///
    /// Chạy lại được: mảnh nào đã dựng thì tìm lại theo tên, không tạo trùng.
    /// Không đụng logic — chỉ sprite, màu, vị trí và vài tham chiếu hiển thị.
    /// </summary>
    public static class HudSkinBuilder
    {
        const string ArtDir = "Assets/_Project/Art/UI/DW/";
        const string SkinPath = "Assets/_Project/Resources/UISkin.asset";

        static readonly StringBuilder log = new();

        [MenuItem("Bach Dang/UI/Mac da HUD Dynasty Warriors")]
        public static string Apply()
        {
            log.Clear();
            SetBorders();
            var skin = BuildSkin();

            var hud = GameObject.Find("HUD");
            if (hud == null) return "Không thấy HUD trong cảnh đang mở.";
            var root = (RectTransform)hud.transform;

            SkinResources(root, skin);
            SkinClock(root, skin);
            SkinPanels(root, skin);
            SkinCommanderBar(root, skin);
            OutlineTexts(root);

            EditorSceneManager.MarkSceneDirty(hud.scene);
            EditorSceneManager.SaveScene(hud.scene);
            log.Append("Đã lưu cảnh.");
            return log.ToString();
        }

        // ---------------------------------------------------------------- sprite

        static void SetBorders()
        {
            // Viền 9-slice tính bằng pixel ảnh gốc (trái, dưới, phải, trên).
            Border("khung_bang", new Vector4(150, 150, 150, 150));
            Border("khung_mong", new Vector4(110, 110, 110, 110));
            Border("nut_chunhat", new Vector4(80, 80, 80, 80));
            Border("thanh_khung", new Vector4(190, 60, 50, 60));
        }

        static void Border(string name, Vector4 border)
        {
            var path = ArtDir + name + ".png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti) { log.Append("thiếu ").Append(name).Append('\n'); return; }
            if (ti.spriteBorder == border) return;
            ti.spriteBorder = border;
            ti.SaveAndReimport();
            log.Append("viền ").Append(name).Append('\n');
        }

        static Sprite S(string name) => AssetDatabase.LoadAssetAtPath<Sprite>(ArtDir + name + ".png");

        static UISkin BuildSkin()
        {
            var skin = AssetDatabase.LoadAssetAtPath<UISkin>(SkinPath);
            if (skin == null)
            {
                skin = ScriptableObject.CreateInstance<UISkin>();
                AssetDatabase.CreateAsset(skin, SkinPath);
            }
            skin.panel = S("khung_bang");
            skin.thinFrame = S("khung_mong");
            skin.button = S("nut_chunhat");
            skin.roundButton = S("nut_tron");
            skin.resourcePlate = S("o_tainguyen");
            skin.inkStroke = S("vet_muc");
            skin.barFrame = S("thanh_khung");
            skin.barFlame = S("thanh_lua");
            skin.clock = S("dong_ho");
            skin.shield = S("khien");
            skin.iconSupplies = S("icon_gao");
            skin.iconFlags = S("icon_co");
            skin.iconWave = S("icon_dot");
            EditorUtility.SetDirty(skin);
            AssetDatabase.SaveAssetIfDirty(skin);
            return skin;
        }

        // ---------------------------------------------------------------- helpers

        static RectTransform Find(RectTransform parent, string path) => parent.Find(path) as RectTransform;

        static RectTransform Child(RectTransform parent, string name)
        {
            var found = Find(parent, name);
            if (found != null) return found;
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        static Image ImageOn(RectTransform rect)
        {
            var image = rect.GetComponent<Image>();
            if (image == null) image = rect.gameObject.AddComponent<Image>();
            return image;
        }

        static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        static void Dress(Image image, Sprite sprite, float scale, Color? color = null)
        {
            if (image == null || sprite == null) return;
            UISkin.Dress(image, sprite, scale);
            image.color = color ?? Color.white;
        }

        static void SetField(Object target, string field, System.Action<SerializedProperty> set)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) { log.Append("không có trường ").Append(field).Append('\n'); return; }
            set(prop);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- tài nguyên

        static void SkinResources(RectTransform hud, UISkin skin)
        {
            var bar = Find(hud, "Dai Tai Nguyen");
            if (bar == null) { log.Append("thiếu Dai Tai Nguyen\n"); return; }

            Place(bar, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -18f), new Vector2(720f, 80f));
            var barImage = bar.GetComponent<Image>();
            if (barImage != null) barImage.enabled = false;

            string[] texts = { "Quan Luong", "La Co", "Dot" };
            Sprite[] icons = { skin.iconSupplies, skin.iconFlags, skin.iconWave };
            for (int i = 0; i < texts.Length; i++)
            {
                var plate = Child(bar, "O " + texts[i]);
                Place(plate, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(i * 240f, 0f), new Vector2(228f, 77f));
                Dress(ImageOn(plate), skin.resourcePlate, 1f);
                ImageOn(plate).raycastTarget = false;

                var icon = Child(plate, "Bieu Tuong");
                Place(icon, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(39f, 0f), new Vector2(66f, 66f));
                Dress(ImageOn(icon), icons[i], 1f);
                ImageOn(icon).raycastTarget = false;

                // Chữ có thể đã nằm trong ô từ lần chạy trước.
                var text = Find(bar, texts[i]) ?? Find(plate, texts[i]);
                if (text == null) continue;
                text.SetParent(plate, false);
                text.anchorMin = new Vector2(0f, 0f);
                text.anchorMax = new Vector2(1f, 1f);
                text.pivot = new Vector2(0.5f, 0.5f);
                text.offsetMin = new Vector2(82f, 6f);
                text.offsetMax = new Vector2(-18f, -6f);
                var t = text.GetComponent<TMP_Text>();
                if (t == null) continue;
                t.alignment = TextAlignmentOptions.Center;
                t.fontSize = 30;
                t.fontStyle = FontStyles.Bold;
            }

            // Đếm ngược xây ra giữa, ngay dưới đồng hồ nước rút.
            var countdown = Find(bar, "Dem Nguoc") ?? Find(hud, "Dem Nguoc");
            if (countdown != null)
            {
                countdown.SetParent(hud, false);
                Place(countdown, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -212f), new Vector2(460f, 34f));
                var t = countdown.GetComponent<TMP_Text>();
                if (t != null) { t.alignment = TextAlignmentOptions.Center; t.fontSize = 24; }
            }

            var resourceBar = bar.GetComponent<ResourceBar>();
            if (resourceBar != null) SetField(resourceBar, "numbersOnly", p => p.boolValue = true);
            log.Append("tài nguyên: 3 ô góc trên trái\n");
        }

        // ---------------------------------------------------------------- đồng hồ

        static void SkinClock(RectTransform hud, UISkin skin)
        {
            var box = Child(hud, "Dong Ho Nuoc Rut");
            Place(box, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(600f, 200f));
            box.SetSiblingIndex(1);

            var ink = Child(box, "Vet Muc");
            Place(ink, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -84f), new Vector2(620f, 128f));
            Dress(ImageOn(ink), skin.inkStroke, 1f);
            ImageOn(ink).preserveAspect = false;
            ImageOn(ink).raycastTarget = false;

            var face = Child(box, "Mat Dong Ho");
            Place(face, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(152f, 160f));
            Dress(ImageOn(face), skin.clock, 1f);
            ImageOn(face).raycastTarget = false;

            // Lòng đồng hồ nằm thấp hơn tâm ảnh (hai chim Lạc chiếm phần trên).
            var time = Child(face, "Gio");
            Place(time, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -92f), new Vector2(150f, 56f));
            var timeText = TextOn(time, 40, FontStyles.Bold);

            var label = Child(box, "Nhan");
            Place(label, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -178f), new Vector2(360f, 28f));
            var labelText = TextOn(label, 20, FontStyles.Bold);

            var clock = box.GetComponent<EbbClock>();
            if (clock == null) clock = box.gameObject.AddComponent<EbbClock>();
            SetField(clock, "timeText", p => p.objectReferenceValue = timeText);
            SetField(clock, "labelText", p => p.objectReferenceValue = labelText);

            // Dòng đếm ngược nhỏ cũ dưới thước triều — nay trùng với đồng hồ lớn.
            var oldCountdown = Find(hud, "Thuoc Trieu/Dem Nguoc Coc");
            if (oldCountdown != null) oldCountdown.gameObject.SetActive(false);

            // Hướng dẫn lùi xuống, nhường chỗ cho đồng hồ.
            var tutorial = Find(hud, "Huong Dan");
            if (tutorial != null)
            {
                tutorial.anchoredPosition = new Vector2(0f, -252f);
                // Viền đồng thau ăn mất ~30 px mỗi bên — gợi ý 3 dòng (Bước 2) cần cao hơn.
                tutorial.sizeDelta = new Vector2(840f, 148f);
                var hint = Find(tutorial, "Goi Y");
                if (hint != null) hint.sizeDelta = new Vector2(780f, 84f);
            }
            log.Append("đồng hồ nước rút: giữa trên\n");
        }

        static TMP_Text TextOn(RectTransform rect, float size, FontStyles style)
        {
            var text = rect.GetComponent<TMP_Text>();
            if (text == null) text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpMigration.FontDir + "BeVietnamPro-Regular SDF.asset");
            if (font != null) text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            text.color = new Color(1f, 0.93f, 0.74f);
            return text;
        }

        // ---------------------------------------------------------------- bảng & nút

        static void SkinPanels(RectTransform hud, UISkin skin)
        {
            float panel = skin.panelBorderScale, button = skin.buttonBorderScale;
            string[] panels =
            {
                "Thuoc Trieu", "Thanh Quan Lenh", "Huong Dan", "Bang Cong Trinh/Khung",
                "Tam Dung/Man Che/Bang", "Ket Thuc Tran/Man Che/Bang"
            };
            foreach (var path in panels)
            {
                var rect = Find(hud, path);
                if (rect == null) { log.Append("thiếu ").Append(path).Append('\n'); continue; }
                Dress(rect.GetComponent<Image>(), skin.panel, panel);
            }

            // Bảng công trình: phần bật/tắt là con "Khung"; gốc chỉ là vùng neo,
            // phải trong suốt — mặc sprite lên gốc là khung rỗng hiện thường trực.
            var inspectorRoot = Find(hud, "Bang Cong Trinh");
            var inspectorImage = inspectorRoot != null ? inspectorRoot.GetComponent<Image>() : null;
            if (inspectorImage != null) { inspectorImage.sprite = null; inspectorImage.enabled = false; }

            // Mọi nút trong bảng công trình, menu tạm dừng, màn kết thúc.
            foreach (var path in new[] { "Bang Cong Trinh", "Tam Dung", "Ket Thuc Tran" })
            {
                var rect = Find(hud, path);
                if (rect == null) continue;
                foreach (var b in rect.GetComponentsInChildren<Button>(true))
                {
                    var image = b.targetGraphic as Image;
                    if (image == null) image = b.GetComponent<Image>();
                    bool sell = b.name.Contains("Ban");
                    Dress(image, skin.button, button, sell ? new Color(1f, 0.62f, 0.55f) : Color.white);
                }
            }
            log.Append("bảng + nút: khung đồng thau\n");
        }

        // ---------------------------------------------------------------- quân lệnh

        static void SkinCommanderBar(RectTransform hud, UISkin skin)
        {
            var bar = Find(hud, "Thanh Quan Lenh");
            if (bar == null) return;

            foreach (var slot in bar.GetComponentsInChildren<AbilitySlot>(true))
            {
                var image = slot.GetComponent<Image>();
                Dress(image, skin.button, skin.buttonBorderScale);
                // Màu trạng thái nay là màu NHUỘM lên đồng thau, không phải màu nền.
                SetField(slot, "ready", p => p.colorValue = Color.white);
                SetField(slot, "waiting", p => p.colorValue = new Color(0.5f, 0.5f, 0.5f, 1f));
                SetField(slot, "suppressed", p => p.colorValue = new Color(1f, 0.5f, 0.45f, 1f));
            }

            var track = Find(bar, "Ranh Uy Tin");
            var fill = Find(bar, "Ranh Uy Tin/Uy Tin") ?? Find(bar, "Ranh Uy Tin/Kenh/Uy Tin");
            if (track == null || fill == null) { log.Append("thiếu thanh uy tín\n"); return; }

            track.sizeDelta = new Vector2(track.sizeDelta.x, 38f);
            track.anchoredPosition = new Vector2(track.anchoredPosition.x, -24f);
            Dress(track.GetComponent<Image>(), skin.barFrame, skin.buttonBorderScale);

            // Kênh lửa nằm trong lòng khung (chừa cuộn xoắn bên trái). CommanderBar
            // đo chiều dài thanh từ cha của phần tô, nên phần tô phải nằm trong kênh.
            var channel = Child(track, "Kenh");
            channel.anchorMin = Vector2.zero;
            channel.anchorMax = Vector2.one;
            channel.offsetMin = new Vector2(46f, 11f);
            channel.offsetMax = new Vector2(-14f, -11f);
            fill.SetParent(channel, false);
            fill.anchorMin = new Vector2(0f, 0f);
            fill.anchorMax = new Vector2(0f, 1f);
            fill.pivot = new Vector2(0f, 0.5f);
            fill.anchoredPosition = Vector2.zero;
            fill.sizeDelta = new Vector2(fill.sizeDelta.x, 0f);
            var fillImage = fill.GetComponent<Image>();
            if (fillImage != null) fillImage.enabled = false;
            if (fill.GetComponent<RectMask2D>() == null) fill.gameObject.AddComponent<RectMask2D>();

            // Dải lửa dài bằng cả kênh; phần tô co lại thì mặt nạ cắt bớt, lửa không bị bóp.
            var flame = Child(fill, "Lua");
            flame.anchorMin = new Vector2(0f, 0f);
            flame.anchorMax = new Vector2(0f, 1f);
            flame.pivot = new Vector2(0f, 0.5f);
            flame.anchoredPosition = Vector2.zero;
            flame.sizeDelta = new Vector2(track.rect.width - 60f, 6f);
            var flameImage = ImageOn(flame);
            Dress(flameImage, skin.barFlame, 1f);
            flameImage.preserveAspect = false;
            flameImage.raycastTarget = false;

            var commander = bar.GetComponent<CommanderBar>();
            if (commander != null)
            {
                SetField(commander, "prestigeImage", p => p.objectReferenceValue = flameImage);
                SetField(commander, "normal", p => p.colorValue = Color.white);
                SetField(commander, "boosted", p => p.colorValue = new Color(1f, 1f, 0.85f, 1f));
                SetField(commander, "suppressed", p => p.colorValue = new Color(0.65f, 0.4f, 0.4f, 1f));
            }
            log.Append("quân lệnh: nút đồng thau + thanh lửa\n");
        }

        // ---------------------------------------------------------------- chữ

        /// <summary>
        /// Chữ TMP vẽ viền + bóng bằng vật liệu font (TmpMigration.BuildFonts),
        /// nên chỉ cần dọn Outline/Shadow uGUI còn sót — TMP không dùng chúng.
        /// </summary>
        static void OutlineTexts(RectTransform hud)
        {
            int removed = 0;
            foreach (var fx in hud.GetComponentsInChildren<BaseMeshEffect>(true))
            {
                if (fx.GetComponent<TMP_Text>() == null) continue;
                Object.DestroyImmediate(fx);
                removed++;
            }
            log.Append("dọn hiệu ứng viền uGUI thừa: ").Append(removed).Append('\n');
        }
    }
}
