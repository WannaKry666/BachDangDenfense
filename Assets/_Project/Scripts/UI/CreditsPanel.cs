using BachDang.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Bảng GIỚI THIỆU — ai làm game và tài nguyên bên thứ ba đã dùng.
    ///
    /// Không chỉ là phép lịch sự: phông Be Vietnam Pro theo giấy phép SIL OFL
    /// phải ghi công khi phát hành, và ghi rõ nguồn CC0 (Kenney, ambientCG,
    /// Poly Haven) giúp người khác biết tài nguyên nào được dùng lại thoải mái.
    ///
    /// Mở từ nút "Giới thiệu" ở menu chính. Esc hoặc nút Đóng để đóng.
    /// Thêm tài nguyên mới thì thêm dòng vào <see cref="Sections"/>.
    /// </summary>
    public static class CreditsPanel
    {
        static readonly (string title, (string what, string who)[] rows)[] Sections =
        {
            ("TRÒ CHƠI", new[]
            {
                ("Trận Bạch Đằng", "Trận Bạch Đằng năm 938 — Ngô Quyền đại phá thuỷ quân Nam Hán"),
                ("Thiết kế & lập trình", "nghuynhdangkhoixyz@gmail.com"),
                ("Động cơ", "Unity 6 · Universal Render Pipeline"),
            }),
            ("ÂM THANH", new[]
            {
                ("Hiệu ứng âm thanh", "Kenney (kenney.nl) — Impact Sounds, Interface Sounds, RPG Audio · CC0"),
                ("Nhạc hiệu", "Kenney (kenney.nl) — Music Jingles · CC0"),
            }),
            ("HÌNH ẢNH", new[]
            {
                ("Mô hình 3D", "Tạo bằng Meshy AI (meshy.ai)"),
                ("Chất liệu bề mặt", "ambientCG (ambientcg.com) · CC0"),
                ("Bầu trời", "Poly Haven (polyhaven.com) — Kloppenheim 06 · CC0"),
            }),
            ("PHÔNG CHỮ", new[]
            {
                ("Be Vietnam Pro", "The Be Vietnam Pro Project Authors · SIL Open Font License 1.1"),
            }),
        };

        static GameObject root;

        public static bool IsOpen => root != null && root.activeSelf;

        public static void Open(Transform anyOnCanvas)
        {
            if (root == null) Build(anyOnCanvas);
            if (root == null) return;
            root.SetActive(true);
            root.transform.SetAsLastSibling();
        }

        public static void Close()
        {
            if (root != null) root.SetActive(false);
        }

        /// <summary>Thêm nút "Giới thiệu" vào một menu — cùng cách SettingsPanel.Attach thêm nút "Cài đặt".</summary>
        public static Button Attach(Button at, float spacing, RectTransform growPanel)
        {
            var button = SettingsPanel.AttachButton(at, spacing, growPanel, "Nut Gioi Thieu", L.T("Giới thiệu"));
            if (button != null) button.onClick.AddListener(() => Open(button.transform));
            return button;
        }

        // ------------------------------------------------------------ dựng

        static void Build(Transform anyOnCanvas)
        {
            var canvas = anyOnCanvas != null ? anyOnCanvas.GetComponentInParent<Canvas>() : null;
            if (canvas == null) return;
            canvas = canvas.rootCanvas;

            root = new GameObject("Bang Gioi Thieu", typeof(RectTransform), typeof(Image));
            var rootRect = (RectTransform)root.transform;
            rootRect.SetParent(canvas.transform, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);

            var own = root.AddComponent<Canvas>();
            own.overrideSorting = true;
            own.sortingOrder = 600;
            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<CreditsPanelInput>();

            var skin = UISkin.Current;
            var box = UIBuild.Rect("Khung", rootRect);
            UIBuild.Anchor(box, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1300f, 820f));
            var boxImage = box.gameObject.AddComponent<Image>();
            boxImage.color = new Color(0.07f, 0.06f, 0.05f, 0.97f);
            if (skin != null && skin.panel != null)
            {
                boxImage.color = Color.white;
                UISkin.Dress(boxImage, skin.panel, skin.panelBorderScale);
            }

            var head = UIBuild.Rect("Tieu De", box);
            UIBuild.Anchor(head, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(620f, 96f));
            if (skin != null && skin.inkStroke != null)
            {
                var ink = head.gameObject.AddComponent<Image>();
                ink.sprite = skin.inkStroke;
                ink.raycastTarget = false;
            }
            var title = UIBuild.Label(head, "Chu", 44, TextAnchor.MiddleCenter);
            title.text = L.T("GIỚI THIỆU");
            title.fontStyle = FontStyles.Bold;
            title.characterSpacing = 8f;
            title.color = UIBuild.Gold;

            // Một cột: tiêu đề nhóm, rồi từng dòng "việc — ai".
            const float width = 1140f, rowHeight = 36f;
            float y = -140f;
            foreach (var (sectionTitle, rows) in Sections)
            {
                var header = UIBuild.Rect(sectionTitle, box);
                UIBuild.Anchor(header, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(width, 34f));
                var headerText = UIBuild.Label(header, "Nhom", 26, TextAnchor.MiddleLeft);
                headerText.text = L.T(sectionTitle);
                headerText.fontStyle = FontStyles.Bold;
                headerText.characterSpacing = 6f;
                headerText.color = UIBuild.Gold;
                y -= 40f;

                for (int r = 0; r < rows.Length; r++)
                {
                    var whatRect = UIBuild.Rect("Viec " + r, box);
                    UIBuild.Anchor(whatRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                                   new Vector2(-width / 2f + 160f, y), new Vector2(320f, rowHeight));
                    var what = UIBuild.Label(whatRect, "Chu", 20, TextAnchor.MiddleLeft);
                    what.text = L.T(rows[r].what);
                    what.fontStyle = FontStyles.Bold;
                    what.color = new Color(1f, 0.86f, 0.55f);

                    var whoRect = UIBuild.Rect("Ai " + r, box);
                    UIBuild.Anchor(whoRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                                   new Vector2(170f, y), new Vector2(width - 340f, rowHeight));
                    var who = UIBuild.Label(whoRect, "Chu", 20, TextAnchor.MiddleLeft);
                    who.text = L.T(rows[r].who);
                    who.color = UIBuild.Parchment;
                    who.enableAutoSizing = true;
                    who.fontSizeMin = 14f;
                    who.fontSizeMax = 20f;

                    y -= rowHeight;
                }
                y -= 14f;
            }

            var close = UIBuild.Button(box, "Nut Dong", L.T("Đóng  (Esc)"), 26, out _, out _,
                                       skin != null ? skin.button : null, skin != null ? skin.buttonBorderScale : 4f);
            UIBuild.Anchor((RectTransform)close.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                           new Vector2(0f, 40f), new Vector2(280f, 64f));
            close.onClick.AddListener(Close);

            root.SetActive(false);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => root = null;
    }

    /// <summary>Esc đóng bảng giới thiệu khi nó đang mở.</summary>
    sealed class CreditsPanelInput : MonoBehaviour
    {
        void Update()
        {
            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) CreditsPanel.Close();
        }
    }
}
