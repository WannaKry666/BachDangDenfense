using System;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Bảng cài đặt: âm lượng, hai tuỳ chọn camera, mức đồ hoạ và xoá kỷ lục.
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
        const float RowStep = 56f;     // giữa hai dòng trong một nhóm
        const float GroupStep = 68f;   // giữa hai nhóm (âm thanh · camera · màn hình)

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
            var button = AttachButton(at, spacing, growPanel, "Nut Cai Dat", Core.L.T("Cài đặt"));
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
            UIBuild.ClickSound(button);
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
            boxRect.sizeDelta = new Vector2(620f, 1020f);
            box.GetComponent<Image>().color = new Color(0.10f, 0.11f, 0.12f, 1f);
            var skin = UISkin.Current;
            if (skin != null && skin.panel != null)
            {
                // Cùng khung đồng thau với menu tạm dừng nằm ngay dưới nó.
                var boxImage = box.GetComponent<Image>();
                boxImage.color = Color.white;
                UISkin.Dress(boxImage, skin.panel, skin.panelBorderScale);
            }

            var title = NewText(boxRect, Core.L.T("CÀI ĐẶT"), 36, TextAnchor.MiddleCenter);
            Place(title.rectTransform, new Vector2(0f, 462f), new Vector2(560f, 50f));

            float y = 398f;
            var master = VolumeRow(boxRect, Core.L.T("Âm lượng tổng"), y,
                () => GameAudio.MasterVolume, v => GameAudio.MasterVolume = v);
            y -= RowStep;
            var music = VolumeRow(boxRect, Core.L.T("Nhạc"), y,
                () => GameAudio.MusicVolume, v => GameAudio.MusicVolume = v);
            y -= RowStep;
            var sfx = VolumeRow(boxRect, Core.L.T("Hiệu ứng"), y,
                () => GameAudio.SfxVolume, v => GameAudio.SfxVolume = v);
            y -= RowStep;
            var ambient = VolumeRow(boxRect, Core.L.T("Âm nền"), y,
                () => GameAudio.AmbientVolume, v => GameAudio.AmbientVolume = v);
            y -= RowStep;
            var voice = VolumeRow(boxRect, Core.L.T("Lời thuyết minh"), y,
                () => Narration.Volume, v => Narration.Volume = v);
            y -= GroupStep;
            var edge = ToggleRow(boxRect, Core.L.T("Lia camera khi chạm mép màn hình"), y,
                () => GameSettings.EdgePan, GameSettings.SetEdgePan);
            y -= RowStep;
            var invert = ToggleRow(boxRect, Core.L.T("Đảo trục ngẩng / cúi camera"), y,
                () => GameSettings.InvertPitch, GameSettings.SetInvertPitch);
            y -= RowStep;
            var lowGfx = ToggleRow(boxRect, Core.L.T("Đồ hoạ nhẹ (máy yếu)"), y,
                () => GameSettings.LowGraphics, GameSettings.SetLowGraphics);

            y -= GroupStep;
            var language = CycleRow(boxRect, Core.L.T("Ngôn ngữ"), y,
                () => ((int)Core.L.Current, 2),
                i => ChangeLanguage((Core.Language)i),
                i => Core.L.LanguageLabel((Core.Language)i));
            y -= RowStep;
            var resolution = CycleRow(boxRect, Core.L.T("Độ phân giải"), y,
                () =>
                {
                    var all = GameSettings.Resolutions();
                    int i = Array.IndexOf(all, new Vector2Int(Screen.width, Screen.height));
                    return (Math.Max(0, i), all.Length);
                },
                i => { var all = GameSettings.Resolutions(); GameSettings.SetResolution(all[i]); },
                i => { var all = GameSettings.Resolutions(); return all[i].x + " × " + all[i].y; });
            y -= RowStep;
            var display = CycleRow(boxRect, Core.L.T("Hiển thị"), y,
                () => (Math.Max(0, Array.IndexOf(GameSettings.DisplayModes, Screen.fullScreenMode)),
                       GameSettings.DisplayModes.Length),
                i => GameSettings.SetDisplayMode(GameSettings.DisplayModes[i]),
                i => GameSettings.DisplayModeLabel(GameSettings.DisplayModes[i]));
            y -= RowStep;
            var quality = CycleRow(boxRect, Core.L.T("Chất lượng"), y,
                () => (QualitySettings.GetQualityLevel(), QualitySettings.names.Length),
                GameSettings.SetQuality,
                GameSettings.QualityLabel);

            y -= GroupStep;
            var clearRecord = ClearRecordButton(boxRect, y);

            var done = MakeButton(boxRect, Core.L.T("Xong"), new Vector2(0f, -410f), new Vector2(220f, 54f), 24);
            done.onClick.AddListener(Close);

            refresh = () =>
            {
                master(); music(); sfx(); ambient(); voice(); edge(); invert(); lowGfx();
                language(); resolution(); display(); quality(); clearRecord();
            };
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
            Action redraw = () => SetLabel(toggle, get() ? Core.L.T("BẬT") : Core.L.T("TẮT"));
            toggle.onClick.AddListener(() => { set(!get()); redraw(); });
            return redraw;
        }

        /// <summary>
        /// Đổi ngôn ngữ. Chữ trên màn hình đã dựng sẵn bằng ngôn ngữ cũ, nên ở
        /// menu chính thì nạp lại cảnh cho mọi thứ dựng lại bằng ngôn ngữ mới.
        /// Giữa trận thì không tự nạp lại (sẽ mất ván): hỏi người chơi — chơi lại ngay
        /// cho cả màn hình đổi tiếng, hay để ván sau (HUD lẫn hai thứ tiếng tới lúc ấy).
        /// </summary>
        static void ChangeLanguage(Core.Language language)
        {
            if (Core.L.Current == language) return;
            Core.L.Current = language;

            if (MatchDirector.Instance != null)
            {
                ConfirmDialog.Ask(template,
                    Core.L.T("Đã đổi ngôn ngữ"),
                    Core.L.T("Chữ đã hiện trên màn hình giữ ngôn ngữ cũ tới khi chơi lại. Chơi lại ngay? Trận đang đánh sẽ bị bỏ."),
                    Core.L.T("Chơi lại"),
                    Core.L.T("Để sau"),
                    Reload);
                return;
            }

            Reload();
        }

        static void Reload()
        {
            Close();
            root = null;
            Core.GameSpeed.Reset();   // timeScale sống qua chuyển cảnh
            UnityEngine.SceneManagement.SceneManager.LoadScene(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }

        /// <summary>
        /// Một dòng "tên ....  [lùi] giá trị [tới]" xoay vòng qua một danh sách.
        /// <paramref name="get"/> trả về (chỉ số đang chọn, số lựa chọn).
        /// Trả về hàm vẽ lại giá trị.
        ///
        /// Đổi độ phân giải / chế độ cửa sổ chỉ có hiệu lực ở khung hình sau,
        /// nên nhãn hiện lựa chọn vừa bấm chứ không đọc lại Screen ngay.
        /// </summary>
        static Action CycleRow(RectTransform parent, string label, float y,
                               Func<(int index, int count)> get, Action<int> set, Func<int, string> describe)
        {
            var name = NewText(parent, label, 22, TextAnchor.MiddleLeft);
            Place(name.rectTransform, new Vector2(-160f, y), new Vector2(220f, 44f));

            var value = NewText(parent, "", 20, TextAnchor.MiddleCenter);
            Place(value.rectTransform, new Vector2(112f, y), new Vector2(200f, 44f));

            int shown = 0;
            Action redraw = () =>
            {
                var (index, count) = get();
                shown = count > 0 ? Mathf.Clamp(index, 0, count - 1) : 0;
                value.text = count > 0 ? describe(shown) : "—";
            };

            void Move(int delta)
            {
                var (_, count) = get();
                if (count <= 0) return;
                shown = (shown + delta + count) % count;
                set(shown);
                value.text = describe(shown);
            }

            var prev = MakeButton(parent, "<", new Vector2(-20f, y), new Vector2(52f, 44f), 26);
            prev.onClick.AddListener(() => Move(-1));
            var next = MakeButton(parent, ">", new Vector2(245f, y), new Vector2(52f, 44f), 26);
            next.onClick.AddListener(() => Move(1));

            return redraw;
        }

        /// <summary>
        /// Nút xoá kỷ lục. Bấm hai lần mới xoá — một cú bấm nhầm không được
        /// phép xoá sạch công sức nhiều ván. Trả về hàm đưa nút về trạng thái đầu.
        /// </summary>
        static Action ClearRecordButton(RectTransform parent, float y)
        {
            var button = MakeButton(parent, "", new Vector2(0f, y), new Vector2(320f, 48f), 22);
            bool armed = false;
            Action reset = () => { armed = false; SetLabel(button, Core.L.T("Xoá kỷ lục")); };
            button.onClick.AddListener(() =>
            {
                if (!armed) { armed = true; SetLabel(button, Core.L.T("Bấm lần nữa để xoá")); return; }
                Core.ScoreStore.Clear();
                armed = false;
                SetLabel(button, Core.L.T("Đã xoá kỷ lục"));
            });
            return reset;
        }

        static float Step(float current, float delta) =>
            Mathf.Clamp01(Mathf.Round((current + delta) / VolumeStep) * VolumeStep);

        static Button MakeButton(RectTransform parent, string label, Vector2 pos, Vector2 size, int fontSize)
        {
            var button = UnityEngine.Object.Instantiate(template, parent);
            button.name = "Nut " + label;
            button.onClick = new Button.ButtonClickedEvent();
            UIBuild.ClickSound(button);
            Place((RectTransform)button.transform, pos, size);

            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null)
            {
                UIBuild.Shrink(text, fontSize);
                text.text = label;
            }
            return button;
        }

        static TMP_Text NewText(RectTransform parent, string content, float size, TextAnchor align)
        {
            var text = UIBuild.Label(parent, "Chu", size, align);
            var style = template != null ? template.GetComponentInChildren<TMP_Text>(true) : null;
            if (style != null) text.font = style.font;
            text.color = style != null ? style.color : Color.white;
            text.text = content;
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
