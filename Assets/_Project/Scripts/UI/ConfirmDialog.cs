using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Hộp hỏi lại trước một việc không quay lại được — ví dụ bỏ ván đang
    /// chơi để về menu chính. Bấm nhầm một nút không được phép xoá sạch cả
    /// một trận đã thủ mấy đợt.
    ///
    /// Dựng bằng code như <see cref="SettingsPanel"/>: nút nhân bản từ nút có
    /// sẵn trong menu nên mặc đúng kiểu, khung dùng chung da đồng thau.
    /// Nút mặc định là "Ở lại" — bên an toàn — và Esc cũng là "Ở lại".
    /// </summary>
    public static class ConfirmDialog
    {
        static GameObject root;
        static Button template;
        static RectTransform boxRect;
        static TMP_Text titleText;
        static TMP_Text bodyText;
        static Button yesButton;
        static Button noButton;
        static Action onYes;

        public static bool IsOpen => root != null && root.activeSelf;

        /// <summary>
        /// Mở hộp hỏi. <paramref name="yes"/> chỉ chạy khi người chơi bấm nút
        /// đồng ý; huỷ (nút "Ở lại" hoặc Esc) chỉ đóng hộp. <paramref name="yesLabel"/> null
        /// thì chỉ có nút <paramref name="noLabel"/> — hộp báo, không hỏi.
        /// </summary>
        public static void Ask(Button styleFrom, string title, string body,
                               string yesLabel, string noLabel, Action yes)
        {
            if (root == null) Build(styleFrom);
            if (root == null) { yes?.Invoke(); return; }

            onYes = yes;
            titleText.text = title;
            bodyText.text = body;
            // yesLabel null: hộp báo, chỉ một nút đóng ở giữa.
            bool single = yesLabel == null;
            yesButton.gameObject.SetActive(!single);
            if (!single) SetLabel(yesButton, yesLabel);
            SetLabel(noButton, noLabel);
            Layout(single);

            root.SetActive(true);
            root.transform.SetAsLastSibling();
        }

        public static void Close()
        {
            if (root != null) root.SetActive(false);
            onYes = null;
        }

        static void Confirm()
        {
            var action = onYes;
            Close();
            action?.Invoke();
        }

        // ---- dựng hộp ----

        static void Build(Button styleFrom)
        {
            template = styleFrom;
            var canvas = styleFrom != null ? styleFrom.GetComponentInParent<Canvas>() : null;
            if (canvas == null) return;
            canvas = canvas.rootCanvas;

            root = new GameObject("Hop Xac Nhan", typeof(RectTransform), typeof(Image));
            var rootRect = (RectTransform)root.transform;
            rootRect.SetParent(canvas.transform, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);

            // Canvas riêng vẽ trên cả menu tạm dừng (nó có canvas con riêng).
            var own = root.AddComponent<Canvas>();
            own.overrideSorting = true;
            own.sortingOrder = 510;
            root.AddComponent<GraphicRaycaster>();

            var box = new GameObject("Khung", typeof(RectTransform), typeof(Image));
            boxRect = (RectTransform)box.transform;
            boxRect.SetParent(rootRect, false);
            boxRect.sizeDelta = new Vector2(BoxWidth, 320f);
            box.GetComponent<Image>().color = new Color(0.10f, 0.11f, 0.12f, 1f);
            var skin = UISkin.Current;
            if (skin != null && skin.panel != null)
            {
                var boxImage = box.GetComponent<Image>();
                boxImage.color = Color.white;
                UISkin.Dress(boxImage, skin.panel, skin.panelBorderScale);
            }

            titleText = NewText(boxRect, 34, TextAnchor.MiddleCenter);
            Place(titleText.rectTransform, Vector2.zero, new Vector2(BoxWidth - 60f, TitleHeight));

            bodyText = UIBuild.Para(NewText(boxRect, 22, TextAnchor.MiddleCenter));
            Place(bodyText.rectTransform, Vector2.zero, new Vector2(BoxWidth - 80f, 100f));

            noButton = MakeButton(boxRect, Vector2.zero, new Vector2(ButtonWidth, ButtonHeight));
            noButton.onClick.AddListener(Close);
            yesButton = MakeButton(boxRect, Vector2.zero, new Vector2(ButtonWidth, ButtonHeight));
            yesButton.onClick.AddListener(Confirm);

            root.SetActive(false);
        }

        const float BoxWidth = 640f;
        const float TitleHeight = 50f;
        const float ButtonWidth = 240f;
        const float ButtonHeight = 56f;
        const float Margin = 36f;
        const float Gap = 18f;

        /// <summary>
        /// Xếp từ trên xuống theo chiều cao thật của thân chữ: thân dài (nhất là bản
        /// tiếng Anh) thì hộp cao ra, nút bị đẩy xuống thay vì chữ đè lên nút.
        /// </summary>
        static void Layout(bool single)
        {
            var body = bodyText.rectTransform;
            float bodyHeight = UIBuild.FitHeight(bodyText, body, 8f, 60f, 300f);
            float height = Margin + TitleHeight + Gap + bodyHeight + Gap + ButtonHeight + Margin;
            boxRect.sizeDelta = new Vector2(BoxWidth, height);

            float top = height * 0.5f - Margin;
            titleText.rectTransform.anchoredPosition = new Vector2(0f, top - TitleHeight * 0.5f);
            body.anchoredPosition = new Vector2(0f, top - TitleHeight - Gap - bodyHeight * 0.5f);
            float buttonY = -height * 0.5f + Margin + ButtonHeight * 0.5f;
            float half = ButtonWidth * 0.5f + 12f;
            ((RectTransform)noButton.transform).anchoredPosition = new Vector2(single ? 0f : -half, buttonY);
            ((RectTransform)yesButton.transform).anchoredPosition = new Vector2(half, buttonY);
        }

        static Button MakeButton(RectTransform parent, Vector2 pos, Vector2 size)
        {
            var button = UnityEngine.Object.Instantiate(template, parent);
            button.name = "Nut Hoi";
            button.onClick = new Button.ButtonClickedEvent();
            UIBuild.ClickSound(button);
            Place((RectTransform)button.transform, pos, size);

            // Nút mẫu có thể là khiên Gọi đợt (đứng, nhãn lùi 30/24 px): mặc lại da nút
            // chữ nhật và trải nhãn kín lòng nút, kẻo nhãn chỉ còn vài px rồi bị cắt "…".
            var skin = UISkin.Current;
            if (skin != null && skin.button != null && button.targetGraphic is Image image)
                UISkin.Dress(image, skin.button, skin.buttonBorderScale);
            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null)
            {
                text.rectTransform.anchorMin = Vector2.zero;
                text.rectTransform.anchorMax = Vector2.one;
                text.rectTransform.offsetMin = new Vector2(12f, 4f);
                text.rectTransform.offsetMax = new Vector2(-12f, -4f);
                text.lineSpacing = 0f;
                UIBuild.Shrink(text, 24);
            }
            return button;
        }

        static TMP_Text NewText(RectTransform parent, float size, TextAnchor align)
        {
            var text = UIBuild.Label(parent, "Chu", size, align);
            var style = template != null ? template.GetComponentInChildren<TMP_Text>(true) : null;
            if (style != null) text.font = style.font;
            text.color = style != null ? style.color : Color.white;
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
    }
}
