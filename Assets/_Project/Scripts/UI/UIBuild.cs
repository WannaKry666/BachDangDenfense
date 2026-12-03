using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Dựng nhanh chữ và nút bằng code cho các mảnh HUD tự sinh lúc chạy.
    ///
    /// Tạm thời — khi bộ kiểu Dynasty Warriors (PLAN-UXUI mục A) xong thì mọi
    /// màu và font ở đây đọc từ UIStyle, các mảnh HUD không phải sửa gì.
    /// </summary>
    public static class UIBuild
    {
        public static readonly Color Ink = new(0.07f, 0.055f, 0.045f, 0.86f);
        public static readonly Color Bronze = new(0.72f, 0.54f, 0.23f, 1f);
        public static readonly Color Gold = new(0.89f, 0.71f, 0.33f, 1f);
        public static readonly Color Cinnabar = new(0.70f, 0.17f, 0.13f, 0.95f);
        public static readonly Color Parchment = new(0.95f, 0.90f, 0.77f, 1f);
        public static readonly Color Dim = new(0.63f, 0.55f, 0.42f, 1f);

        /// <summary>Đổi kiểu căn lề uGUI cũ sang TextMeshPro.</summary>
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

        /// <summary>
        /// Canvas co giãn kiểu Expand quanh 1920×1080: 1920×1080 là vùng tối thiểu,
        /// màn hẹp ngang (16:10, 4:3) có thêm chiều cao thay vì bị bóp chiều ngang
        /// làm các khung rộng chồng lên nhau; màn siêu rộng thì thêm chiều ngang.
        /// </summary>
        public static void Expand(CanvasScaler scaler)
        {
            if (scaler == null) return;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        public static void Anchor(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        /// <summary>
        /// Chữ TextMeshPro. Font lấy mặc định từ TMP Settings (Be Vietnam Pro); viền
        /// đen và bóng nằm sẵn trong vật liệu font nên không cần Outline của uGUI.
        /// </summary>
        public static TMP_Text Label(RectTransform parent, string name, float size, TextAnchor align)
        {
            var rect = Rect(name, parent);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.alignment = Align(align);
            text.color = Parchment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            Shrink(text, size);
            // Chữ trong suốt với con trỏ — bấm trúng chữ không được hụt nút.
            text.raycastTarget = false;
            return text;
        }

        /// <summary>
        /// Không vừa khung thì co chữ, tối đa còn <paramref name="minRatio"/> cỡ gốc;
        /// co hết cỡ vẫn dài thì cắt bằng "…" chứ không tràn ra ngoài khung.
        /// Bản dịch tiếng Anh thường dài hơn tiếng Việt — đây là lưới an toàn chung.
        /// </summary>
        public static TMP_Text Shrink(TMP_Text text, float size, float minRatio = 0.7f)
        {
            text.fontSize = size;
            text.fontSizeMax = size;
            text.fontSizeMin = Mathf.Round(size * minRatio);
            text.enableAutoSizing = true;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        /// <summary>Đoạn văn nhiều dòng: xuống dòng, vẫn co chữ khi khung chật.</summary>
        public static TMP_Text Para(TMP_Text text)
        {
            text.textWrappingMode = TextWrappingModes.Normal;
            return text;
        }

        /// <summary>
        /// Chữ cố ý không có khung (mọc tự do theo nội dung): tắt co chữ và cắt "…".
        /// </summary>
        public static TMP_Text Free(TMP_Text text)
        {
            text.enableAutoSizing = false;
            text.fontSize = text.fontSizeMax;
            text.overflowMode = TextOverflowModes.Overflow;
            return text;
        }

        /// <summary>
        /// Nới chiều cao <paramref name="frame"/> cho vừa chữ (đo ở cỡ gốc, theo bề
        /// rộng hiện tại của khung chữ), kẹp trong [min, max]. <paramref name="pad"/>
        /// là phần khung dư ra ngoài vùng chữ (lề trên + dưới). Quá max thì để co chữ
        /// lo phần còn lại. Gọi lại mỗi lần đổi nội dung. Trả về chiều cao mới.
        /// </summary>
        public static float FitHeight(TMP_Text text, RectTransform frame, float pad, float min, float max)
        {
            float width = text.rectTransform.rect.width;
            float size = text.enableAutoSizing ? text.fontSizeMax : text.fontSize;
            float keep = text.fontSize;
            text.fontSize = size;
            float need = text.GetPreferredValues(text.text, width, 0f).y + pad;
            text.fontSize = keep;
            float height = Mathf.Clamp(Mathf.Ceil(need), min, max);
            frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            return height;
        }

        /// <summary>
        /// Màu trạng thái cho <paramref name="fill"/> của nút. Nút mặc sprite thì
        /// fill CHÍNH LÀ sprite, nên chỉ nhuộm nhẹ (đỏ son khi bật, tối đi khi tắt);
        /// nút khối màu thì tô thẳng đỏ son / đen mực như cũ.
        /// </summary>
        public static Color StateColor(Image fill, bool on)
        {
            bool skinned = fill != null && fill.sprite != null;
            if (skinned) return on ? new Color(1f, 0.62f, 0.52f, 1f) : new Color(0.78f, 0.78f, 0.78f, 1f);
            return on ? Cinnabar : Ink;
        }

        /// <summary>
        /// Nút có viền đồng: một Image viền, một Image nền bên trong, và chữ.
        /// Truyền <paramref name="sprite"/> thì nút mặc sprite đó (bộ da Dynasty
        /// Warriors) và <paramref name="fill"/> trả về chính Image mang sprite.
        /// </summary>
        public static Button Button(RectTransform parent, string name, string caption, int fontSize,
                                    out Image fill, out TMP_Text label, Sprite sprite = null, float borderScale = 4f)
        {
            var rect = Rect(name, parent);

            var border = rect.gameObject.AddComponent<Image>();
            border.color = Bronze;

            if (sprite != null)
            {
                border.color = Color.white;
                UISkin.Dress(border, sprite, borderScale);
                fill = border;
                label = Label(rect, "Chu", fontSize, TextAnchor.MiddleCenter);
                label.text = caption;
                var skinned = rect.gameObject.AddComponent<Button>();
                skinned.targetGraphic = border;
                var c = skinned.colors;
                c.normalColor = Color.white;
                c.highlightedColor = new Color(1f, 0.95f, 0.85f, 1f);
                c.selectedColor = Color.white;
                c.pressedColor = new Color(0.7f, 0.66f, 0.6f, 1f);
                c.fadeDuration = 0.08f;
                skinned.colors = c;
                return ClickSound(skinned);
            }

            var inner = Rect("Nen", rect);
            inner.anchorMin = Vector2.zero;
            inner.anchorMax = Vector2.one;
            inner.offsetMin = new Vector2(2f, 2f);
            inner.offsetMax = new Vector2(-2f, -2f);
            fill = inner.gameObject.AddComponent<Image>();
            fill.color = Ink;
            fill.raycastTarget = false;

            label = Label(rect, "Chu", fontSize, TextAnchor.MiddleCenter);
            label.text = caption;

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = border;
            var colors = button.colors;
            colors.normalColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.highlightedColor = Color.white;
            colors.selectedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.pressedColor = new Color(0.65f, 0.6f, 0.55f, 1f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            return ClickSound(button);
        }

        /// <summary>
        /// Gắn tiếng click vào nút. Nút nào bị thay hẳn onClick (nhân bản rồi
        /// gán ButtonClickedEvent mới) thì phải gọi lại sau khi thay.
        /// </summary>
        public static Button ClickSound(Button button)
        {
            if (button != null) button.onClick.AddListener(() => GameAudio.Play(Sfx.UiClick));
            return button;
        }
    }
}
