using System.Text;
using BachDang.Gameplay;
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
    ///  · Đồng hồ NƯỚC RÚT SAU → mặt trống đồng to giữa trên, trên vệt mực.
    ///    Thước triều đứng cũ trùng việc với đồng hồ nên bị gỡ khỏi HUD.
    ///  · Bảng (quân lệnh, công trình, hướng dẫn, tạm dừng, kết thúc) → khung
    ///    đồng thau 9-slice; nút → nút đồng thau.
    ///  · Khối anh hùng góc dưới trái: chân dung tròn Ngô Quyền, thanh máu
    ///    (khung thanh + dải lửa, cắt bằng mặt nạ), hai ô quân lệnh tròn.
    ///    Thanh xây công trình (BuildRing) nằm góc dưới phải.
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

            // Thước triều cũ trùng việc với đồng hồ — gỡ hẳn.
            var gauge = Find(hud, "Thuoc Trieu");
            if (gauge != null)
            {
                Object.DestroyImmediate(gauge.gameObject);
                log.Append("đã bỏ thước triều\n");
            }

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
                "Huong Dan",
                "Tam Dung/Man Che/Bang", "Ket Thuc Tran/Man Che/Bang"
            };
            foreach (var path in panels)
            {
                var rect = Find(hud, path);
                if (rect == null) { log.Append("thiếu ").Append(path).Append('\n'); continue; }
                Dress(rect.GetComponent<Image>(), skin.panel, panel);
            }

            // Mọi nút trong menu tạm dừng, màn kết thúc. Vòng nút công trình
            // (TowerInspector) tự dựng và tự mặc da lúc chạy.
            foreach (var path in new[] { "Tam Dung", "Ket Thuc Tran" })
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

        // Bố cục khối anh hùng góc dưới trái (pixel ở 1920×1080), không khung nền:
        //   ( chân dung )
        //   ( Ngô Quyền )  [ thanh máu    ]
        //   [ bảng tên  ]   (1)    (2)      ← hai quân lệnh tròn, tên ở dưới
        const string PortraitPath = "Assets/_Project/Art/UI/Portraits/NgoQuyen_Portrait.png";
        static readonly Vector2 HeroSize = new(600f, 214f);
        const float PortraitSize = 190f, PortraitY = 22f, ColumnX = 204f;
        const float BarHeight = 38f, BarTop = -40f;
        const int SkillCount = 2;
        const float SkillSize = 84f, SkillStep = 124f, SkillY = 40f;
        // Lòng tối của nut_tron chiếm chừng 66% đường kính — chân dung/tấm che lùi vào chừng ấy.
        const float RoundInset = 0.17f;

        static Sprite Circle => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

        static void SkinCommanderBar(RectTransform hud, UISkin skin)
        {
            var bar = Find(hud, "Thanh Quan Lenh");
            if (bar == null) return;

            // Thanh xây công trình đã sang góc dưới phải; khối anh hùng chiếm góc dưới trái.
            Place(bar, Vector2.zero, Vector2.zero, new Vector2(24f, 16f), HeroSize);
            // Không khung bảng: các mảnh nổi thẳng trên mặt trận. Tắt luôn để không chặn chuột.
            var barImage = bar.GetComponent<Image>();
            if (barImage != null) barImage.enabled = false;
            float columnWidth = HeroSize.x - ColumnX;

            var portrait = SkinPortrait(bar, skin);

            AssignSkillIcons();
            var abilities = Object.FindFirstObjectByType<CommanderAbilities>()?.Abilities;

            // Chỉ giữ hai ô quân lệnh; ô thừa gỡ hẳn khỏi cảnh.
            foreach (var slot in bar.GetComponentsInChildren<AbilitySlot>(true))
            {
                int index = new SerializedObject(slot).FindProperty("index").intValue;
                if (index >= SkillCount) { Object.DestroyImmediate(slot.gameObject); continue; }
                var data = abilities != null && index < abilities.Count ? abilities[index] : null;
                SkinSkill(slot, index, data != null && data.icon != null, skin);
            }

            // Thanh máu ngay trên hàng quân lệnh.
            var healthTrack = Child(bar, "Ranh Mau");
            Place(healthTrack, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(ColumnX, BarTop), new Vector2(columnWidth, BarHeight));
            var healthFill = Child(Child(healthTrack, "Kenh"), "Mau");
            var healthImage = FlameBar(healthTrack, healthFill, skin);
            var healthText = BarLabel(healthTrack, "Chu Mau");

            // Uy tín đã bỏ khỏi lối chơi — gỡ thanh và chữ của nó nếu còn sót.
            foreach (var path in new[] { "Chu Uy Tin", "Ranh Uy Tin" })
            {
                var old = Find(bar, path);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }

            // Dòng báo từ chối nổi ngay trên khối, canh trái.
            var message = Find(bar, "Bao Tu Choi");
            if (message != null)
            {
                Place(message, new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(4f, 8f), new Vector2(620f, 26f));
                var t = message.GetComponent<TMP_Text>();
                if (t != null) t.alignment = TextAlignmentOptions.BottomLeft;
            }

            var commander = bar.GetComponent<CommanderBar>();
            if (commander != null)
            {
                SetField(commander, "portrait", p => p.objectReferenceValue = portrait);
                SetField(commander, "healthFill", p => p.objectReferenceValue = healthFill);
                SetField(commander, "healthImage", p => p.objectReferenceValue = healthImage);
                SetField(commander, "healthText", p => p.objectReferenceValue = healthText);
            }
            log.Append("anh hùng: chân dung tròn + máu + 2 quân lệnh tròn, góc dưới trái\n");
        }

        const string AbilityDir = "Assets/_Project/Data/Abilities/";
        const string SkillIconDir = "Assets/_Project/Art/UI/Skills/";

        /// <summary>
        /// Gán hình cho quân lệnh theo tên: Ability_HoaCong ↔ Skills/HoaCong.png.
        /// Hình không có thì giữ nguyên (ô chỉ hiện số phím).
        /// </summary>
        static void AssignSkillIcons()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:AbilityData", new[] { AbilityDir.TrimEnd('/') }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var data = AssetDatabase.LoadAssetAtPath<AbilityData>(path);
                string key = System.IO.Path.GetFileNameWithoutExtension(path).Replace("Ability_", "");
                var icon = AssetDatabase.LoadAssetAtPath<Sprite>(SkillIconDir + key + ".png");
                if (data == null || icon == null || data.icon == icon) continue;
                data.icon = icon;
                EditorUtility.SetDirty(data);
                AssetDatabase.SaveAssetIfDirty(data);
                log.Append("hình quân lệnh: ").Append(key).Append('\n');
            }
        }

        /// <summary>
        /// Ô quân lệnh tròn: vòng đồng nut_tron, hình quân lệnh cắt tròn trong lòng
        /// (hoặc số phím to nếu chưa có hình), tấm che hồi chiêu quét vòng
        /// (AbilitySlot nhận ra Image Filled), tên ở dưới.
        /// </summary>
        static void SkinSkill(AbilitySlot slot, int index, bool hasIcon, UISkin skin)
        {
            var rect = (RectTransform)slot.transform;
            Place(rect, Vector2.zero, Vector2.zero,
                  new Vector2(ColumnX + index * SkillStep + (SkillStep - SkillSize) * 0.5f, SkillY),
                  new Vector2(SkillSize, SkillSize));

            Dress(slot.GetComponent<Image>(), skin.roundButton, 1f);
            // Màu trạng thái nay là màu NHUỘM lên đồng thau, không phải màu nền.
            SetField(slot, "ready", p => p.colorValue = Color.white);
            SetField(slot, "waiting", p => p.colorValue = new Color(0.5f, 0.5f, 0.5f, 1f));
            SetField(slot, "suppressed", p => p.colorValue = new Color(1f, 0.5f, 0.45f, 1f));

            var veil = Child(rect, "Man Hoi Chieu");
            veil.anchorMin = Vector2.zero;
            veil.anchorMax = Vector2.one;
            veil.pivot = new Vector2(0.5f, 0.5f);
            veil.offsetMin = Vector2.one * SkillSize * RoundInset;
            veil.offsetMax = -veil.offsetMin;
            var veilImage = ImageOn(veil);
            veilImage.sprite = Circle;
            veilImage.type = Image.Type.Filled;
            veilImage.fillMethod = Image.FillMethod.Radial360;
            veilImage.fillOrigin = (int)Image.Origin360.Top;
            veilImage.fillClockwise = true;
            veilImage.fillAmount = 0f;
            veilImage.preserveAspect = false;
            veilImage.color = new Color(0f, 0f, 0f, 0.65f);
            veilImage.raycastTarget = false;
            veil.SetAsFirstSibling();

            // Hình nằm dưới tấm che: mặt nạ tròn đúng lòng vòng đồng, giống chân dung.
            var iconMask = Child(rect, "Bieu Tuong");
            iconMask.anchorMin = Vector2.zero;
            iconMask.anchorMax = Vector2.one;
            iconMask.offsetMin = Vector2.one * SkillSize * RoundInset;
            iconMask.offsetMax = -iconMask.offsetMin;
            var iconMaskImage = ImageOn(iconMask);
            iconMaskImage.sprite = Circle;
            iconMaskImage.raycastTarget = false;
            var mask = iconMask.GetComponent<Mask>();
            if (mask == null) mask = iconMask.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;
            iconMask.SetAsFirstSibling();

            var icon = Child(iconMask, "Hinh");
            icon.anchorMin = Vector2.zero;
            icon.anchorMax = Vector2.one;
            icon.offsetMin = icon.offsetMax = Vector2.zero;
            var iconImage = ImageOn(icon);
            iconImage.preserveAspect = false;
            iconImage.raycastTarget = false;
            iconImage.enabled = false;   // AbilitySlot.Fill bật lên khi quân lệnh có hình
            SetField(slot, "iconImage", p => p.objectReferenceValue = iconImage);

            var centre = new Vector2(0.5f, 0.5f);
            var below = new Vector2(0.5f, 0f);
            var top = new Vector2(0.5f, 1f);

            // Có hình: số phím thành huy hiệu đồng nhỏ ở góc dưới phải. Không có: số to giữa lòng.
            var badge = Child(rect, "Huy Hieu Phim");
            Place(badge, new Vector2(1f, 0f), centre, new Vector2(-8f, 10f), new Vector2(30f, 30f));
            var badgeImage = ImageOn(badge);
            Dress(badgeImage, skin.roundButton, 1f);
            badgeImage.raycastTarget = false;
            badge.gameObject.SetActive(hasIcon);
            if (hasIcon)
                SlotText(rect, "Phim", new Vector2(1f, 0f), centre, new Vector2(-8f, 10f), new Vector2(30f, 30f), 17f, FontStyles.Bold, new Color(1f, 0.85f, 0.45f));
            else
                SlotText(rect, "Phim", centre, centre, Vector2.zero, new Vector2(SkillSize, 40f), 30f, FontStyles.Bold, new Color(1f, 0.85f, 0.45f));
            var key = Find(rect, "Phim");
            if (key != null) key.SetAsLastSibling();
            SlotText(rect, "Dem", centre, centre, Vector2.zero, new Vector2(SkillSize, 34f), 22f, FontStyles.Bold, Color.white);
            SlotText(rect, "Ten", below, top, new Vector2(0f, -2f), new Vector2(SkillStep + 4f, 20f), 15f, FontStyles.Bold, new Color(1f, 0.93f, 0.74f));

            // Quân lệnh không còn giá uy tín.
            var cost = Find(rect, "Gia");
            if (cost != null) Object.DestroyImmediate(cost.gameObject);
        }

        static void SlotText(RectTransform slot, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
                             float fontSize, FontStyles style, Color color)
        {
            var rect = Find(slot, name);
            if (rect == null) { log.Append("ô quân lệnh thiếu ").Append(name).Append('\n'); return; }
            Place(rect, anchor, pivot, pos, size);
            var t = rect.GetComponent<TMP_Text>();
            if (t == null) return;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
        }

        /// <summary>Khung chân dung tròn Ngô Quyền bên trái khối. Trả về ảnh chân dung.</summary>
        static Image SkinPortrait(RectTransform bar, UISkin skin)
        {
            var box = Child(bar, "Khung Anh Hung");
            Place(box, Vector2.zero, Vector2.zero, new Vector2(0f, PortraitY), new Vector2(PortraitSize, PortraitSize));
            var ring = ImageOn(box);
            Dress(ring, skin.roundButton, 1f);
            ring.raycastTarget = false;

            // Mặt nạ tròn đúng lòng vòng đồng; chân dung vuông bị cắt thành hình tròn.
            var mask = Child(box, "Mat Na");
            mask.anchorMin = Vector2.zero;
            mask.anchorMax = Vector2.one;
            mask.offsetMin = Vector2.one * PortraitSize * RoundInset;
            mask.offsetMax = -mask.offsetMin;
            var maskImage = ImageOn(mask);
            maskImage.sprite = Circle;
            maskImage.color = Color.white;
            maskImage.raycastTarget = false;
            var maskComp = mask.GetComponent<Mask>();
            if (maskComp == null) maskComp = mask.gameObject.AddComponent<Mask>();
            maskComp.showMaskGraphic = false;

            var face = Find(box, "Chan Dung") ?? Child(mask, "Chan Dung");
            face.SetParent(mask, false);
            face.anchorMin = Vector2.zero;
            face.anchorMax = Vector2.one;
            face.offsetMin = face.offsetMax = Vector2.zero;
            var faceImage = ImageOn(face);
            faceImage.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PortraitPath);
            faceImage.preserveAspect = false;
            faceImage.raycastTarget = false;
            faceImage.enabled = faceImage.sprite != null;
            if (faceImage.sprite == null) log.Append("thiếu ảnh chân dung ").Append(PortraitPath).Append('\n');

            // Khung vuông bản trước — bỏ.
            var oldFrame = Find(box, "Vien");
            if (oldFrame != null) Object.DestroyImmediate(oldFrame.gameObject);

            // Bảng tên đè mép dưới vòng.
            var plate = Child(box, "Bang Ten");
            Place(plate, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(PortraitSize - 24f, 32f));
            plate.SetAsLastSibling();
            var plateImage = ImageOn(plate);
            Dress(plateImage, skin.button, skin.buttonBorderScale);
            plateImage.raycastTarget = false;
            var name = Child(plate, "Ten");
            name.anchorMin = Vector2.zero;
            name.anchorMax = Vector2.one;
            name.offsetMin = name.offsetMax = Vector2.zero;
            TextOn(name, 18, FontStyles.Bold).text = "NGÔ QUYỀN";

            return faceImage;
        }

        /// <summary>
        /// Khung thanh + dải lửa. Kênh lửa nằm trong lòng khung (chừa cuộn xoắn
        /// bên trái). CommanderBar đo chiều dài thanh từ cha của phần tô, nên phần
        /// tô phải nằm trong kênh. Trả về ảnh lửa để CommanderBar nhuộm màu.
        /// </summary>
        static Image FlameBar(RectTransform track, RectTransform fill, UISkin skin)
        {
            var frame = ImageOn(track);
            Dress(frame, skin.barFrame, skin.buttonBorderScale);
            frame.raycastTarget = false;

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
            fill.sizeDelta = new Vector2(track.sizeDelta.x - 60f, 0f);
            var fillImage = fill.GetComponent<Image>();
            if (fillImage != null) fillImage.enabled = false;
            if (fill.GetComponent<RectMask2D>() == null) fill.gameObject.AddComponent<RectMask2D>();

            // Dải lửa dài bằng cả kênh; phần tô co lại thì mặt nạ cắt bớt, lửa không bị bóp.
            var flame = Child(fill, "Lua");
            flame.anchorMin = new Vector2(0f, 0f);
            flame.anchorMax = new Vector2(0f, 1f);
            flame.pivot = new Vector2(0f, 0.5f);
            flame.anchoredPosition = Vector2.zero;
            flame.sizeDelta = new Vector2(track.sizeDelta.x - 60f, 6f);
            var flameImage = ImageOn(flame);
            Dress(flameImage, skin.barFlame, 1f);
            flameImage.preserveAspect = false;
            flameImage.raycastTarget = false;
            return flameImage;
        }

        static TMP_Text BarLabel(RectTransform track, string name)
        {
            var rect = Child(track, name);
            StretchLabel(rect, track);
            return TextOn(rect, 18, FontStyles.Bold);
        }

        /// <summary>Chữ phủ kín lòng thanh (chừa cuộn xoắn), canh giữa, luôn vẽ trên lửa.</summary>
        static void StretchLabel(RectTransform label, RectTransform track)
        {
            label.SetParent(track, false);
            label.anchorMin = Vector2.zero;
            label.anchorMax = Vector2.one;
            label.pivot = new Vector2(0.5f, 0.5f);
            label.offsetMin = new Vector2(46f, 0f);
            label.offsetMax = new Vector2(-14f, 0f);
            label.SetAsLastSibling();
            var t = label.GetComponent<TMP_Text>();
            if (t == null) return;
            t.alignment = TextAlignmentOptions.Center;
            t.fontSize = 18;
            t.fontStyle = FontStyles.Bold;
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
