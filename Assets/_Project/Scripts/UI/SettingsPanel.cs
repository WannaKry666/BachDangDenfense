using System;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Bảng cài đặt: âm lượng, hai tuỳ chọn camera và mức đồ hoạ.
    ///
    /// Dựng bằng code lúc chạy, và MỌI nút đều nhân bản từ một nút có sẵn
    /// trong cảnh. Nhờ vậy bảng mặc đúng kiểu chữ, màu nền, màu khi rê chuột
    /// của menu đang có mà không phải dựng tay ở hai cảnh, và sửa kiểu nút
    /// gốc là bảng này đổi theo.
    ///
    /// Dùng chung cho menu chính và menu tạm dừng — mỗi nơi chỉ gọi Attach.
    /// </summary>
    public static class SettingsPanel
    {
        const float VolumeStep = 0.1f;

        static GameObject root;
        static Button template;
        static Action refresh;

        public static bool IsOpen => root != null && root.activeSelf;

        /// <summary>
        /// Thêm nút "Cài đặt" vào một menu, nhân bản từ nút mẫu.
        ///
        /// growPanel khác null: nút mới vào ĐÚNG CHỖ của nút mẫu, mọi nút từ
        /// đó trở lên dịch lên một nấc và bảng cao thêm một nấc (menu tạm dừng,
        /// nút neo đáy bảng). growPanel null: nút mới vào chỗ nút mẫu, còn nút
        /// mẫu lùi xuống một nấc (menu chính, nút xếp giữa màn hình).
        /// </summary>
        public static Button Attach(Button at, float spacing, RectTransform growPanel)
        {
            var button = AttachButton(at, spacing, growPanel, "Nut Cai Dat", "Cài đặt");
            if (button != null) button.onClick.AddListener(() => Open(at));
            return button;
        }

        /// <summary>
        /// Nhân bản <paramref name="at"/> thành một nút mới cùng kiểu và chèn vào
        /// menu theo luật của <see cref="Attach"/>. Dùng chung cho nút "Cài đặt"
        /// và nút "Điều khiển" (ControlsPanel).
        /// </summary>
        public static Button AttachButton(Button at, float spacing, RectTransform growPanel, string name, string label)
        {
            if (at == null) return null;

            var button = UnityEngine.Object.Instantiate(at, at.transform.parent);
            button.name = name;
            button.onClick = new Button.ButtonClickedEvent();
            SetLabel(button, label);

            var rect = (RectTransform)button.transform;
            var atRect = (RectTransform)at.transform;
            rect.anchoredPosition = atRect.anchoredPosition;
            rect.SetSiblingIndex(atRect.GetSiblingIndex() + 1);

            if (growPanel != null)
            {
                float y = atRect.anchoredPosition.y;
                foreach (Transform child in atRect.parent)
                {
                    if (child == rect || child.GetComponent<Button>() == null) continue;
                    var r = (RectTransform)child;
                    if (r.anchoredPosition.y >= y - 0.5f)
                        r.anchoredPosition += new Vector2(0f, spacing);
                }
                growPanel.sizeDelta += new Vector2(0f, spacing);
            }
            else
            {
                atRect.anchoredPosition -= new Vector2(0f, spacing);
            }

            return button;
        }

        public static void Open(Button styleFrom)
        {
            if (root == null) Build(styleFrom);
            if (root == null) return;

            root.SetActive(true);
            root.transform.SetAsLastSibling();
            refresh?.Invoke();
        }

        public static void Close()
        {
            if (root != null) root.SetActive(false);
            PlayerPrefs.Save();
        }

        // ---- dựng bảng ----

        static void Build(Button styleFrom)
        {
            template = styleFrom;
            var canvas = styleFrom != null ? styleFrom.GetComponentInParent<Canvas>() : null;
            if (canvas == null) return;
            canvas = canvas.rootCanvas;

            root = new GameObject("Bang Cai Dat", typeof(RectTransform), typeof(Image));
            var rootRect = (RectTransform)root.transform;
            rootRect.SetParent(canvas.transform, false);
            Stretch(rootRect);
            root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);

            // Canvas riêng, vẽ trên cùng. Menu tạm dừng có canvas con riêng nên
            // làm con cuối cùng của canvas gốc vẫn bị nó vẽ đè lên.
            var own = root.AddComponent<Canvas>();
            own.overrideSorting = true;
            own.sortingOrder = 500;
            root.AddComponent<GraphicRaycaster>();

            var box = new GameObject("Khung", typeof(RectTransform), typeof(Image));
            var boxRect = (RectTransform)box.transform;
            boxRect.SetParent(rootRect, false);
            boxRect.sizeDelta = new Vector2(620f, 560f);
            box.GetComponent<Image>().color = new Color(0.10f, 0.11f, 0.12f, 1f);
            var skin = UISkin.Current;
            if (skin != null && skin.panel != null)
            {
                // Cùng khung đồng thau với menu tạm dừng nằm ngay dưới nó.
                var boxImage = box.GetComponent<Image>();
                boxImage.color = Color.white;
                UISkin.Dress(boxImage, skin.panel, skin.panelBorderScale);
            }

            var title = NewText(boxRect, "CÀI ĐẶT", 36, TextAnchor.MiddleCenter);
            Place(title.rectTransform, new Vector2(0f, 240f), new Vector2(560f, 50f));

            float y = 165f;
            var master = VolumeRow(boxRect, "Âm lượng tổng", y,
                () => GameAudio.MasterVolume, v => GameAudio.MasterVolume = v);
            y -= 62f;
            var music = VolumeRow(boxRect, "Nhạc", y,
                () => GameAudio.MusicVolume, v => GameAudio.MusicVolume = v);
            y -= 62f;
            var sfx = VolumeRow(boxRect, "Hiệu ứng", y,
                () => GameAudio.SfxVolume, v => GameAudio.SfxVolume = v);
            y -= 76f;
            var edge = ToggleRow(boxRect, "Lia camera khi chạm mép màn hình", y,
                () => GameSettings.EdgePan, GameSettings.SetEdgePan);
            y -= 62f;
            var invert = ToggleRow(boxRect, "Đảo trục ngẩng / cúi camera", y,
                () => GameSettings.InvertPitch, GameSettings.SetInvertPitch);
            y -= 62f;
            var lowGfx = ToggleRow(boxRect, "Đồ hoạ nhẹ (máy yếu)", y,
                () => GameSettings.LowGraphics, GameSettings.SetLowGraphics);

            var done = MakeButton(boxRect, "Xong", new Vector2(0f, -235f), new Vector2(220f, 54f), 24);
            done.onClick.AddListener(Close);

            refresh = () => { master(); music(); sfx(); edge(); invert(); lowGfx(); };
            root.SetActive(false);
        }

        /// <summary>Một dòng "tên ....  [−] 70% [+]". Trả về hàm vẽ lại con số.</summary>
        static Action VolumeRow(RectTransform parent, string label, float y,
                                Func<float> get, Action<float> set)
        {
            var name = NewText(parent, label, 22, TextAnchor.MiddleLeft);
            Place(name.rectTransform, new Vector2(-120f, y), new Vector2(300f, 44f));

            var value = NewText(parent, "", 22, TextAnchor.MiddleCenter);
            Place(value.rectTransform, new Vector2(170f, y), new Vector2(90f, 44f));

            Action redraw = () => value.text = Mathf.RoundToInt(get() * 100f) + "%";

            var minus = MakeButton(parent, "−", new Vector2(95f, y), new Vector2(52f, 44f), 26);
            minus.onClick.AddListener(() => { set(Step(get(), -VolumeStep)); redraw(); });

            var plus = MakeButton(parent, "+", new Vector2(245f, y), new Vector2(52f, 44f), 26);
            plus.onClick.AddListener(() => { set(Step(get(), VolumeStep)); redraw(); });

            return redraw;
        }

        /// <summary>Một dòng "tên ....  [BẬT]". Trả về hàm vẽ lại nhãn nút.</summary>
        static Action ToggleRow(RectTransform parent, string label, float y,
                                Func<bool> get, Action<bool> set)
        {
            var name = NewText(parent, label, 22, TextAnchor.MiddleLeft);
            Place(name.rectTransform, new Vector2(-90f, y), new Vector2(360f, 44f));

            var toggle = MakeButton(parent, "", new Vector2(200f, y), new Vector2(130f, 44f), 22);
            Action redraw = () => SetLabel(toggle, get() ? "BẬT" : "TẮT");
            toggle.onClick.AddListener(() => { set(!get()); redraw(); });
            return redraw;
        }

        static float Step(float current, float delta) =>
            Mathf.Clamp01(Mathf.Round((current + delta) / VolumeStep) * VolumeStep);

        static Button MakeButton(RectTransform parent, string label, Vector2 pos, Vector2 size, int fontSize)
        {
            var button = UnityEngine.Object.Instantiate(template, parent);
            button.name = "Nut " + label;
            button.onClick = new Button.ButtonClickedEvent();
            Place((RectTransform)button.transform, pos, size);

            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null)
            {
                text.fontSize = fontSize;
                text.text = label;
            }
            return button;
        }

        static TMP_Text NewText(RectTransform parent, string content, float size, TextAnchor align)
        {
            var go = new GameObject("Chu", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var text = go.GetComponent<TextMeshProUGUI>();
            var style = template != null ? template.GetComponentInChildren<TMP_Text>(true) : null;
            if (style != null) text.font = style.font;
            text.fontSize = size;
            text.alignment = UIBuild.Align(align);
            text.color = style != null ? style.color : Color.white;
            text.text = content;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }

        static void SetLabel(Button button, string label)
        {
            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null) text.text = label;
        }

        static void Place(RectTransform rect, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
