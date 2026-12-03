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
    ///  · Đồng hồ NƯỚC KIỆT SAU → mặt trống đồng to giữa trên, trên vệt mực;
    ///    lòng trống là bình khắc lậu (nước tụt dần, cọc trồi ở đáy).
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
            UIBuild.Expand(hud.GetComponent<CanvasScaler>());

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

        /// <summary>Chỉ dựng lại thanh quân lệnh (bố cục + ô), không đụng phần HUD khác.</summary>
        [MenuItem("Bach Dang/UI/Dung lai thanh quan lenh")]
        public static string ApplyCommanderBar()
        {
            log.Clear();
            var hud = GameObject.Find("HUD");
            if (hud == null) return "Không thấy HUD trong cảnh đang mở.";
            var skin = AssetDatabase.LoadAssetAtPath<UISkin>(SkinPath);
            SkinCommanderBar((RectTransform)hud.transform, skin);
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

            var (water, stakes) = BuildVessel(face);

            // Số giờ nhỏ, nổi trên mặt nước — đọc chính là mực nước, số chỉ để đếm giây.
            var time = Child(face, "Gio");
            Place(time, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -VesselCentreY - 2f), new Vector2(110f, 40f));
            var timeText = TextOn(time, 28, FontStyles.Bold);
            time.SetAsLastSibling();

            var label = Child(box, "Nhan");
            Place(label, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -178f), new Vector2(600f, 30f));
            var labelText = TextOn(label, 20, FontStyles.Bold);

            var clock = box.GetComponent<EbbClock>();
            if (clock == null) clock = box.gameObject.AddComponent<EbbClock>();
            SetField(clock, "timeText", p => p.objectReferenceValue = timeText);
            SetField(clock, "labelText", p => p.objectReferenceValue = labelText);
            SetField(clock, "water", p => p.objectReferenceValue = water);
            SetField(clock, "stakes", p => p.objectReferenceValue = stakes);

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
                // Viền đồng thau ăn mất ~30 px mỗi bên — tiêu đề phải nằm dưới viền trên,
                // gợi ý 3 dòng (Bước 2) cần cao hơn.
                tutorial.sizeDelta = new Vector2(840f, 164f);
                var title = Find(tutorial, "Buoc");
                if (title != null) title.anchoredPosition = new Vector2(0f, -30f);
                var hint = Find(tutorial, "Goi Y");
                if (hint != null)
                {
                    hint.anchoredPosition = new Vector2(0f, -64f);
                    hint.sizeDelta = new Vector2(780f, 84f);
                }
            }
            log.Append("đồng hồ nước rút: giữa trên\n");
        }

        // Lòng tối của dong_ho.png (856×901): tâm cách mép trên 470 px, bán kính 245 px.
        // Mặt đồng hồ vẽ 152 px rộng → hệ số 0.1776; bình lùi vào trong viền vàng chút ít.
        const float VesselCentreY = 83.5f, VesselSize = 84f, StakeTop = 0.34f;
        const string StakeSprite = ArtDir + "coc_khaclau.png";

        /// <summary>
        /// Bình khắc lậu trong lòng mặt trống: mặt nạ tròn, khối nước (EbbClock kéo
        /// mép trên), hàng cọc ở đáy trong khung cắt (EbbClock kéo mép trên — cọc trồi lên).
        /// </summary>
        static (RectTransform water, RectTransform stakes) BuildVessel(RectTransform face)
        {
            var bowl = Child(face, "Long Binh");
            Place(bowl, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -VesselCentreY), Vector2.one * VesselSize);
            var bowlImage = ImageOn(bowl);
            bowlImage.sprite = Circle;
            bowlImage.raycastTarget = false;
            var mask = bowl.GetComponent<Mask>();
            if (mask == null) mask = bowl.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            var water = Child(bowl, "Nuoc");
            water.anchorMin = Vector2.zero;
            water.anchorMax = Vector2.one;
            water.pivot = new Vector2(0.5f, 0f);
            water.offsetMin = water.offsetMax = Vector2.zero;
            var waterImage = ImageOn(water);
            waterImage.sprite = null;
            waterImage.color = new Color(0.11f, 0.34f, 0.40f, 0.92f);
            waterImage.raycastTarget = false;

            var surface = Child(water, "Mat Nuoc");
            Place(surface, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(VesselSize, 2f));
            var surfaceImage = ImageOn(surface);
            surfaceImage.sprite = null;
            surfaceImage.color = new Color(0.62f, 0.86f, 0.84f, 0.95f);
            surfaceImage.raycastTarget = false;

            var stakes = Child(bowl, "Coc");
            stakes.anchorMin = Vector2.zero;
            stakes.anchorMax = new Vector2(1f, StakeTop);
            stakes.pivot = new Vector2(0.5f, 0f);
            stakes.offsetMin = stakes.offsetMax = Vector2.zero;
            if (stakes.GetComponent<RectMask2D>() == null) stakes.gameObject.AddComponent<RectMask2D>();

            // Hình cọc treo vào mép trên khung: khung cao lên thì ngọn cọc nhô lên trước.
            var row = Child(stakes, "Hinh");
            Place(row, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(VesselSize, VesselSize * StakeTop));
            var rowImage = ImageOn(row);
            rowImage.sprite = StakeRow();
            rowImage.preserveAspect = false;
            rowImage.raycastTarget = false;

            water.SetSiblingIndex(0);
            stakes.SetSiblingIndex(1);
            log.Append("khắc lậu: nước + hàng cọc\n");
            return (water, stakes);
        }

        /// <summary>Hàng cọc gỗ mũi sắt cho đáy bình — vẽ một lần ra PNG nếu chưa có.</summary>
        static Sprite StakeRow()
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(StakeSprite);
            if (sprite != null) return sprite;
            if (System.IO.File.Exists(StakeSprite)) return ImportStakeRow();

            const int w = 256, h = 96, count = 7;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            var wood = new Color(0.27f, 0.18f, 0.10f);
            var iron = new Color(0.50f, 0.52f, 0.53f);
            for (int i = 0; i < count; i++)
            {
                float cx = (i + 0.5f) * w / count;
                float half = 9f + (i % 2) * 1.5f;
                float top = h - 4f - (i % 3) * 5f;     // ngọn so le cho khỏi đều như răng lược
                float tipLength = 30f;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float rise = top - y;
                    if (rise < 0f) continue;
                    float width = rise < tipLength ? half * rise / tipLength : half;
                    float edge = width - Mathf.Abs(x + 0.5f - cx);
                    if (edge <= 0f) continue;
                    float alpha = Mathf.Clamp01(edge);
                    bool tip = rise < tipLength * 0.55f;
                    // Sáng bên trái, tối bên phải — cọc tròn đẽo.
                    float shade = Mathf.Lerp(1.35f, 0.65f, (x + 0.5f - cx + width) / (2f * width + 0.001f));
                    var c = (tip ? iron : wood) * shade;
                    int k = y * w + x;
                    var old = (Color)pixels[k];
                    pixels[k] = Color.Lerp(old, new Color(c.r, c.g, c.b, 1f), alpha);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            System.IO.File.WriteAllBytes(StakeSprite, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            log.Append("vẽ coc_khaclau.png\n");
            return ImportStakeRow();
        }

        static Sprite ImportStakeRow()
        {
            AssetDatabase.ImportAsset(StakeSprite);
            if (AssetImporter.GetAtPath(StakeSprite) is TextureImporter ti)
            {
                // Mặc định của dự án là Multiple — phải ép Single thì mới có một Sprite gốc.
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(StakeSprite);
        }

        static TMP_Text TextOn(RectTransform rect, float size, FontStyles style)
        {
            var text = rect.GetComponent<TMP_Text>();
            if (text == null) text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpMigration.FontDir + "BeVietnamPro-Regular SDF.asset");
            if (font != null) text.font = font;
            text.fontStyle = style;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            UIBuild.Shrink(text, size);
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

        // Bố cục thanh quân lệnh góc dưới trái (pixel ở 1920×1080), không khung nền:
        //   (  1  )  (  2  )      ← hai quân lệnh tròn to, tên ở dưới; rê chuột thì bảng mô tả
        //   Hỏa công Trống…         nổi ngay trên (CommanderBar).
        // Chân dung Ngô Quyền đã bỏ (2026-10-23) — 2026-10-27 dồn hai ô sát góc, phóng to 84 → 124.
        const int SkillCount = 2;
        const float SkillSize = 124f, SkillStep = 150f, SkillY = 38f;
        static readonly Vector2 HeroSize = new(SkillStep * SkillCount, SkillY + SkillSize + 12f);
        static readonly Vector2 BarCorner = new(8f, 8f);
        // Lòng tối của nut_tron chiếm chừng 66% đường kính — chân dung/tấm che lùi vào chừng ấy.
        const float RoundInset = 0.17f;

        static Sprite Circle => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

        static void SkinCommanderBar(RectTransform hud, UISkin skin)
        {
            var bar = Find(hud, "Thanh Quan Lenh");
            if (bar == null) return;

            // Thanh xây công trình đã sang góc dưới phải; quân lệnh sát góc dưới trái.
            Place(bar, Vector2.zero, Vector2.zero, BarCorner, HeroSize);
            // Không khung bảng: các mảnh nổi thẳng trên mặt trận. Tắt luôn để không chặn chuột.
            var barImage = bar.GetComponent<Image>();
            if (barImage != null) barImage.enabled = false;

            // Ngô Quyền và thuyền soái đã bỏ (2026-10-23): gỡ chân dung, bảng tên, thanh máu nếu còn.
            foreach (var path in new[] { "Khung Anh Hung", "Ranh Mau" })
            {
                var old = Find(bar, path);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }

            AssignSkillIcons();
            var abilities = Object.FindFirstObjectByType<CommanderAbilities>()?.Abilities;

            // Thiếu ô (bản cũ chỉ giữ hai) thì nhân bản ô đầu rồi đánh lại số.
            var existing = bar.GetComponentsInChildren<AbilitySlot>(true);
            if (existing.Length > 0)
            {
                var have = new System.Collections.Generic.HashSet<int>();
                foreach (var s in existing) have.Add(new SerializedObject(s).FindProperty("index").intValue);
                for (int i = 0; i < SkillCount; i++)
                {
                    if (have.Contains(i)) continue;
                    var copy = Object.Instantiate(existing[0].gameObject, existing[0].transform.parent);
                    copy.name = "O Quan Lenh " + (i + 1);
                    var so = new SerializedObject(copy.GetComponent<AbilitySlot>());
                    so.FindProperty("index").intValue = i;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    log.Append("thêm ô quân lệnh ").Append(i + 1).Append('\n');
                }
            }

            // Chỉ giữ SkillCount ô quân lệnh; ô thừa gỡ hẳn khỏi cảnh.
            foreach (var slot in bar.GetComponentsInChildren<AbilitySlot>(true))
            {
                int index = new SerializedObject(slot).FindProperty("index").intValue;
                if (index >= SkillCount) { Object.DestroyImmediate(slot.gameObject); continue; }
                var data = abilities != null && index < abilities.Count ? abilities[index] : null;
                SkinSkill(slot, index, data != null && data.icon != null, skin);
            }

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

            log.Append("quân lệnh: ").Append(SkillCount).Append(" ô tròn, góc dưới trái\n");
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
                  new Vector2(index * SkillStep + (SkillStep - SkillSize) * 0.5f, SkillY),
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
            Place(badge, new Vector2(1f, 0f), centre, new Vector2(-12f, 14f), new Vector2(40f, 40f));
            var badgeImage = ImageOn(badge);
            Dress(badgeImage, skin.roundButton, 1f);
            badgeImage.raycastTarget = false;
            badge.gameObject.SetActive(hasIcon);
            if (hasIcon)
                SlotText(rect, "Phim", new Vector2(1f, 0f), centre, new Vector2(-12f, 14f), new Vector2(40f, 40f), 22f, FontStyles.Bold, new Color(1f, 0.85f, 0.45f));
            else
                SlotText(rect, "Phim", centre, centre, Vector2.zero, new Vector2(SkillSize, 48f), 40f, FontStyles.Bold, new Color(1f, 0.85f, 0.45f));
            var key = Find(rect, "Phim");
            if (key != null) key.SetAsLastSibling();
            SlotText(rect, "Dem", centre, centre, Vector2.zero, new Vector2(SkillSize, 44f), 30f, FontStyles.Bold, Color.white);
            // Tên xuống dòng trong đúng bề rộng một ô, không đè sang ô bên.
            SlotText(rect, "Ten", below, top, new Vector2(0f, -2f), new Vector2(SkillStep - 4f, 34f), 17f, FontStyles.Bold, new Color(1f, 0.93f, 0.74f));
            var nameRect = Find(rect, "Ten");
            var nameText = nameRect != null ? nameRect.GetComponent<TMP_Text>() : null;
            if (nameText != null)
            {
                nameText.textWrappingMode = TextWrappingModes.Normal;
                nameText.alignment = TextAlignmentOptions.Top;
                nameText.lineSpacing = -18f;
            }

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
            t.fontStyle = style;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            UIBuild.Shrink(t, fontSize);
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
