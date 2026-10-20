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
        static TMP_Text titleText;
        static TMP_Text bodyText;
        static Button yesButton;
        static Button noButton;
        static Action onYes;

        public static bool IsOpen => root != null && root.activeSelf;

        /// <summary>
        /// Mở hộp hỏi. <paramref name="yes"/> chỉ chạy khi người chơi bấm nút
        /// đồng ý; huỷ (nút "Ở lại" hoặc Esc) chỉ đóng hộp.
        /// </summary>
        public static void Ask(Button styleFrom, string title, string body,
                               string yesLabel, string noLabel, Action yes)
        {
            if (root == null) Build(styleFrom);
            if (root == null) { yes?.Invoke(); return; }

            onYes = yes;
            titleText.text = title;
            bodyText.text = body;
            SetLabel(yesButton, yesLabel);
            SetLabel(noButton, noLabel);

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
            var boxRect = (RectTransform)box.transform;
            boxRect.SetParent(rootRect, false);
            boxRect.sizeDelta = new Vector2(600f, 320f);
            box.GetComponent<Image>().color = new Color(0.10f, 0.11f, 0.12f, 1f);
            var skin = UISkin.Current;
            if (skin != null && skin.panel != null)
            {
                var boxImage = box.GetComponent<Image>();
                boxImage.color = Color.white;
                UISkin.Dress(boxImage, skin.panel, skin.panelBorderScale);
            }

            titleText = NewText(boxRect, 34, TextAnchor.MiddleCenter);
            Place(titleText.rectTransform, new Vector2(0f, 106f), new Vector2(540f, 50f));

            bodyText = NewText(boxRect, 22, TextAnchor.MiddleCenter);
            bodyText.textWrappingMode = TextWrappingModes.Normal;
            Place(bodyText.rectTransform, new Vector2(0f, 20f), new Vector2(500f, 100f));

            noButton = MakeButton(boxRect, new Vector2(-130f, -100f), new Vector2(220f, 56f));
            noButton.onClick.AddListener(Close);
            yesButton = MakeButton(boxRect, new Vector2(130f, -100f), new Vector2(220f, 56f));
            yesButton.onClick.AddListener(Confirm);

            root.SetActive(false);
        }

        static Button MakeButton(RectTransform parent, Vector2 pos, Vector2 size)
        {
            var button = UnityEngine.Object.Instantiate(template, parent);
            button.name = "Nut Hoi";
            button.onClick = new Button.ButtonClickedEvent();
            UIBuild.ClickSound(button);
            Place((RectTransform)button.transform, pos, size);

            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null) text.fontSize = 24;
            return button;
        }

        static TMP_Text NewText(RectTransform parent, float size, TextAnchor align)
        {
            var go = new GameObject("Chu", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var text = go.GetComponent<TextMeshProUGUI>();
            var style = template != null ? template.GetComponentInChildren<TMP_Text>(true) : null;
            if (style != null) text.font = style.font;
            text.fontSize = size;
            text.alignment = UIBuild.Align(align);
            text.color = style != null ? style.color : Color.white;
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
    }
}
