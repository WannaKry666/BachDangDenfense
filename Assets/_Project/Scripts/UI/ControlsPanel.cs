using BachDang.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Bảng ĐIỀU KHIỂN — mọi phím và thao tác chuột trong một màn hình.
    ///
    /// Trước đây cách điều khiển chỉ nằm trong chú thích đầu các file code
    /// (CameraRig, CommanderSelection, AllySelection…): người chơi không đọc
    /// mã nguồn thì không biết Q/E xoay camera, G gọi đợt, hay bấm Ngô Quyền
    /// rồi bấm chỗ đến là điều được ông.
    ///
    /// Mở từ: nút "Điều khiển" ở menu chính và menu tạm dừng, nút "?" cạnh nút
    /// tốc độ, phím H. Mở giữa trận thì game DỪNG (đọc mà hạm đội vẫn chạy thì
    /// vô nghĩa) và đóng là trả lại đúng tốc độ cũ. Esc / H / nút Đóng để đóng.
    ///
    /// Nội dung đối chiếu với code ngày 2026-10-07 — đổi phím ở đâu thì sửa
    /// bảng <see cref="Sections"/> ở đây.
    /// </summary>
    public static class ControlsPanel
    {
        static readonly (string title, (string key, string what)[] rows)[] Sections =
        {
            ("CAMERA", new[]
            {
                ("W A S D / phím mũi tên", "Lia camera — giữ Shift để lia nhanh"),
                ("Q / E", "Xoay trái / phải"),
                ("Lăn chuột · R / F", "Thu phóng (về phía con trỏ)"),
                ("Giữ chuột giữa / kéo chuột phải", "Xoay, ngẩng / cúi camera"),
                ("Rê chuột ra mép màn hình", "Lia theo mép (tắt được trong Cài đặt)"),
                ("Home", "Về góc nhìn ban đầu"),
            }),
            ("XÂY DỰNG", new[]
            {
                ("Thanh xây góc dưới phải", "Chọn loại công trình — ô đặt được sẽ sáng lên"),
                ("Chuột trái lên ô sáng", "Dựng công trình"),
                ("Chuột phải / Esc", "Thôi cầm công trình"),
                ("Bấm vào công trình", "Xem chỉ số, nâng cấp, bán"),
                ("Bấm doanh trại, rồi bấm mặt nước", "Dời điểm tập kết thuỷ quân"),
            }),
            ("CHỈ HUY", new[]
            {
                ("Bấm Ngô Quyền, rồi bấm chỗ đến", "Điều Ngô Quyền — tháp gần ông bắn nhanh hơn"),
                ("Bấm thuyền quân ta, rồi bấm chỗ đến", "Điều cả nhóm thuyền của một doanh trại"),
                ("Chuột phải / Esc", "Bỏ chọn"),
                ("1 – 2", "Ra quân lệnh (có hồi chiêu, trong tầm soái kỳ)"),
            }),
            ("TRẬN ĐÁNH", new[]
            {
                ("G", "Ra quân / gọi đợt sớm (thưởng quân lương)"),
                ("Space", "Tạm dừng — vẫn xây và ra lệnh được"),
                ("×1 / ×2", "Tốc độ trận (góc trên phải)"),
                ("Esc", "Menu tạm dừng"),
                ("H", "Mở / đóng bảng này"),
            }),
        };

        static GameObject root;
        static bool pausedByMe;

        public static bool IsOpen => root != null && root.activeSelf;

        /// <summary>Khung hình Esc / H đã dùng để đóng bảng — PauseMenu đọc để khỏi mở menu cùng lúc.</summary>
        public static int ClosedFrame { get; private set; } = -1;
        public static int OpenedFrame { get; private set; } = -1;

        public static void Toggle(Transform anyOnCanvas)
        {
            // Cùng một cú H vừa bị ControlsPanelInput dùng để đóng thì đừng mở lại.
            if (ClosedFrame == Time.frameCount) return;
            if (IsOpen) Close();
            else Open(anyOnCanvas);
        }

        public static void Open(Transform anyOnCanvas)
        {
            if (root == null) Build(anyOnCanvas);
            if (root == null) return;

            // Dừng game nếu đang chạy; menu tạm dừng / màn kết thúc đã dừng sẵn
            // thì không đụng, để lúc đóng không nhả nhầm cú dừng của họ.
            pausedByMe = Time.timeScale > 0f;
            if (pausedByMe) Time.timeScale = 0f;

            root.SetActive(true);
            root.transform.SetAsLastSibling();
            OpenedFrame = Time.frameCount;
        }

        public static void Close()
        {
            if (root == null || !root.activeSelf) return;
            root.SetActive(false);
            ClosedFrame = Time.frameCount;
            if (pausedByMe) Core.GameSpeed.Apply();
            pausedByMe = false;
        }

        /// <summary>Thêm nút "Điều khiển" vào một menu — cùng cách SettingsPanel.Attach thêm nút "Cài đặt".</summary>
        public static Button Attach(Button at, float spacing, RectTransform growPanel)
        {
            var button = SettingsPanel.AttachButton(at, spacing, growPanel, "Nut Dieu Khien", L.T("Điều khiển"));
            if (button != null) button.onClick.AddListener(() => Open(button.transform));
            return button;
        }

        // ------------------------------------------------------------ dựng

        static void Build(Transform anyOnCanvas)
        {
            var canvas = anyOnCanvas != null ? anyOnCanvas.GetComponentInParent<Canvas>() : null;
            if (canvas == null) return;
            canvas = canvas.rootCanvas;

            root = new GameObject("Bang Dieu Khien", typeof(RectTransform), typeof(Image));
            var rootRect = (RectTransform)root.transform;
            rootRect.SetParent(canvas.transform, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);

            // Canvas riêng vẽ trên cùng — trên cả menu tạm dừng và bảng cài đặt.
            var own = root.AddComponent<Canvas>();
            own.overrideSorting = true;
            own.sortingOrder = 600;
            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<ControlsPanelInput>();

            var skin = UISkin.Current;
            var box = UIBuild.Rect("Khung", rootRect);
            UIBuild.Anchor(box, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1700f, 820f));
            var boxImage = box.gameObject.AddComponent<Image>();
            boxImage.color = new Color(0.07f, 0.06f, 0.05f, 0.97f);
            if (skin != null && skin.panel != null)
            {
                boxImage.color = Color.white;
                UISkin.Dress(boxImage, skin.panel, skin.panelBorderScale);
            }

            // Tiêu đề trên vệt mực.
            var head = UIBuild.Rect("Tieu De", box);
            UIBuild.Anchor(head, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(620f, 96f));
            if (skin != null && skin.inkStroke != null)
            {
                var ink = head.gameObject.AddComponent<Image>();
                ink.sprite = skin.inkStroke;
                ink.raycastTarget = false;
            }
            var title = UIBuild.Label(head, "Chu", 44, TextAnchor.MiddleCenter);
            title.text = L.T("ĐIỀU KHIỂN");
            title.fontStyle = FontStyles.Bold;
            title.characterSpacing = 8f;
            title.color = UIBuild.Gold;

            // Bốn nhóm, lưới 2 × 2.
            const float colWidth = 770f, rowHeight = 38f;
            for (int s = 0; s < Sections.Length; s++)
            {
                float x = s % 2 == 0 ? -405f : 405f;
                float y = s < 2 ? -150f : -470f;
                var section = UIBuild.Rect(Sections[s].title, box);
                UIBuild.Anchor(section, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(x, y), new Vector2(colWidth, 300f));

                var header = UIBuild.Label(section, "Nhom", 28, TextAnchor.UpperLeft);
                header.text = L.T(Sections[s].title);
                header.fontStyle = FontStyles.Bold;
                header.characterSpacing = 6f;
                header.color = UIBuild.Gold;

                var line = UIBuild.Rect("Gach", section);
                UIBuild.Anchor(line, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -40f), new Vector2(colWidth, 2f));
                var lineImage = line.gameObject.AddComponent<Image>();
                lineImage.color = new Color(UIBuild.Bronze.r, UIBuild.Bronze.g, UIBuild.Bronze.b, 0.6f);
                lineImage.raycastTarget = false;

                var rows = Sections[s].rows;
                for (int r = 0; r < rows.Length; r++)
                {
                    float ry = -54f - r * rowHeight;

                    var keyRect = UIBuild.Rect("Phim " + r, section);
                    UIBuild.Anchor(keyRect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, ry), new Vector2(350f, rowHeight));
                    var key = UIBuild.Label(keyRect, "Chu", 21, TextAnchor.MiddleLeft);
                    key.text = L.T(rows[r].key);
                    key.fontStyle = FontStyles.Bold;
                    key.color = new Color(1f, 0.86f, 0.55f);
                    key.textWrappingMode = TextWrappingModes.Normal;
                    key.enableAutoSizing = true;
                    key.fontSizeMin = 15f;
                    key.fontSizeMax = 21f;

                    var whatRect = UIBuild.Rect("Mo Ta " + r, section);
                    UIBuild.Anchor(whatRect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(366f, ry), new Vector2(colWidth - 366f, rowHeight));
                    var what = UIBuild.Label(whatRect, "Chu", 21, TextAnchor.MiddleLeft);
                    what.text = L.T(rows[r].what);
                    what.color = UIBuild.Parchment;
                    what.enableAutoSizing = true;
                    what.fontSizeMin = 15f;
                    what.fontSizeMax = 21f;
                }
            }

            // Nút Đóng.
            var close = UIBuild.Button(box, "Nut Dong", L.T("Đóng  (Esc)"), 26, out _, out _,
                                       skin != null ? skin.button : null, skin != null ? skin.buttonBorderScale : 4f);
            UIBuild.Anchor((RectTransform)close.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                           new Vector2(0f, 40f), new Vector2(280f, 64f));
            close.onClick.AddListener(Close);

            root.SetActive(false);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { root = null; pausedByMe = false; ClosedFrame = -1; }
    }

    /// <summary>Esc / H đóng bảng điều khiển khi nó đang mở.</summary>
    sealed class ControlsPanelInput : MonoBehaviour
    {
        void Update()
        {
            var keys = Keyboard.current;
            if (keys == null) return;
            if (ControlsPanel.OpenedFrame == Time.frameCount) return;   // cú H vừa mở bảng
            if (keys.escapeKey.wasPressedThisFrame || keys.hKey.wasPressedThisFrame) ControlsPanel.Close();
        }
    }
}
