using BachDang.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Các nút góc trên phải: ×1, ×2, tạm dừng, "?", "Esc" (như phím Esc). Phím Space = tạm dừng / chạy tiếp.
    ///
    /// Trận dài chín phút mà bảy đợt đầu còn nhẹ — người chơi sẽ muốn tua. Trước
    /// đây chỉ có phím thử F2–F5, không ai ngoài người viết code biết.
    ///
    /// Tạm dừng của người chơi KHÁC menu tạm dừng: dừng mà vẫn xây, nâng cấp,
    /// ra lệnh được (chuẩn của thể loại thủ thành). Menu Esc và màn kết thúc đè
    /// timeScale = 0 lên trên; lúc ấy các nút này đứng im, không được nhả cú
    /// dừng của họ.
    ///
    /// Tự dựng lúc chạy, gắn vào Canvas HUD là đủ.
    /// </summary>
    public sealed class SpeedControls : MonoBehaviour
    {
        [SerializeField] float fastSpeed = 2f;

        Button normalButton, fastButton, pauseButton;
        Image normalFill, fastFill, pauseFill;
        TMP_Text normalText, fastText, pauseText;
        TMP_Text pausedBanner;
        TMP_Text hint;
        RectTransform hintRoot;
        float hintTimer = 20f;
        RectTransform bannerRoot;
        PauseMenu pauseMenu;

        static bool SomeoneElsePaused => GameSpeed.Held || BachDang.Gameplay.MatchDirector.CinematicBusy;

        void Start()
        {
            var root = UIBuild.Rect("Toc Do", transform);
            UIBuild.Anchor(root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -18f), new Vector2(314f, 52f));

            normalButton = Make(root, "x1", "×1", 0, out normalFill, out normalText);
            fastButton = Make(root, "x2", "×" + fastSpeed.ToString("0.#"), 1, out fastFill, out fastText);
            pauseButton = Make(root, "Dung", "II", 2, out pauseFill, out pauseText);
            // Nút "?" mở bảng điều khiển — thứ người mới cần tìm thấy mà không phải đoán phím.
            var help = Make(root, "Dieu Khien", "?", 3, out _, out var helpText);
            helpText.fontStyle = FontStyles.Bold;
            helpText.color = UIBuild.Gold;
            help.onClick.AddListener(() => ControlsPanel.Toggle(transform));
            // Nút "Esc": cùng việc với phím Esc — đóng bảng đang mở, hoặc mở / đóng menu tạm dừng.
            var esc = Make(root, "Menu", "Esc", 4, out _, out var escText);
            escText.fontSize = 17;
            escText.fontStyle = FontStyles.Bold;
            escText.color = UIBuild.Gold;
            esc.onClick.AddListener(PressEscape);

            normalButton.onClick.AddListener(() => { if (!SomeoneElsePaused) GameSpeed.SetSpeed(1f); });
            fastButton.onClick.AddListener(() => { if (!SomeoneElsePaused) GameSpeed.SetSpeed(fastSpeed); });
            pauseButton.onClick.AddListener(() => { if (!SomeoneElsePaused) GameSpeed.TogglePause(); });

            // Nền mực sau chữ: chữ vàng đè thẳng lên bãi cỏ nắng chiều thì không đọc được.
            bannerRoot = UIBuild.Rect("Dang Tam Dung", transform);
            UIBuild.Anchor(bannerRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -78f), new Vector2(470f, 34f));
            var shade = bannerRoot.gameObject.AddComponent<Image>();
            shade.color = UIBuild.Ink;
            shade.raycastTarget = false;
            var skin = UISkin.Current;
            if (skin != null && skin.inkStroke != null)
            {
                // Vệt mực thay khối đen: cùng chất với banner lớn.
                shade.color = Color.white;
                UISkin.Dress(shade, skin.inkStroke);
                shade.preserveAspect = false;
                bannerRoot.sizeDelta = new Vector2(520f, 46f);
            }
            pausedBanner = UIBuild.Label(bannerRoot, "Chu", 20, TextAnchor.MiddleCenter);
            pausedBanner.text = L.T("TẠM DỪNG — vẫn xây được · Space để chạy tiếp");
            pausedBanner.color = UIBuild.Gold;

            // Gợi ý một lần lúc vào trận, tự tắt sau vài giây.
            hintRoot = UIBuild.Rect("Goi Y Dieu Khien", transform);
            UIBuild.Anchor(hintRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -80f), new Vector2(360f, 30f));
            hint = UIBuild.Label(hintRoot, "Chu", 18, TextAnchor.MiddleRight);
            hint.text = L.T("Nhấn H hoặc ? để xem cách điều khiển");
            hint.color = UIBuild.Parchment;

            GameSpeed.Changed += Refresh;
            Refresh();
        }

        void OnDestroy() => GameSpeed.Changed -= Refresh;

        void PressEscape()
        {
            // Bảng điều khiển tự nghe phím Esc, không qua PauseMenu — nút phải tự đóng nó.
            if (ControlsPanel.IsOpen) { ControlsPanel.Close(); return; }
            if (pauseMenu == null) pauseMenu = Object.FindFirstObjectByType<PauseMenu>();
            if (pauseMenu != null) pauseMenu.Escape();
        }

        static Button Make(RectTransform root, string name, string caption, int index,
                           out Image fill, out TMP_Text label)
        {
            var skin = UISkin.Current;
            var round = skin != null ? skin.roundButton : null;
            var button = UIBuild.Button(root, name, caption, 22, out fill, out label, round);
            // Nút tròn đồng thau cần vuông và to hơn chút để chữ lọt lòng.
            Vector2 size = round != null ? new Vector2(60f, 60f) : new Vector2(56f, 52f);
            UIBuild.Anchor((RectTransform)button.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                           new Vector2(index * 64f, 0f), size);
            return button;
        }

        void Update()
        {
            var keys = Keyboard.current;
            // Đang chiếu phim thì Space không tạm dừng: người chơi hay bấm Space để "bỏ qua",
            // game dừng sau lưng phim (HUD ẩn, không thấy nút dừng) và phim đứng hình mãi.
            if (keys != null && keys.spaceKey.wasPressedThisFrame && !SomeoneElsePaused)
                GameSpeed.TogglePause();

            if (keys != null && keys.hKey.wasPressedThisFrame && !BachDang.Gameplay.MatchDirector.CinematicBusy)
                ControlsPanel.Toggle(transform);

            if (hintRoot != null)
            {
                hintTimer -= Time.unscaledDeltaTime;
                bool show = hintTimer > 0f && !GameSpeed.Paused && !ControlsPanel.IsOpen;
                if (hintRoot.gameObject.activeSelf != show) hintRoot.gameObject.SetActive(show);
                if (show) hint.alpha = Mathf.Clamp01(hintTimer / 1.5f);
                if (ControlsPanel.IsOpen) hintTimer = 0f;   // đã tìm ra rồi thì thôi nhắc
            }

            // Nhấp nháy chậm, chạy bằng giờ thật vì game đang dừng.
            if (pausedBanner != null && bannerRoot.gameObject.activeSelf)
                pausedBanner.color = Color.Lerp(UIBuild.Gold, UIBuild.Parchment,
                                                0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3f));
        }

        void Refresh()
        {
            bool paused = GameSpeed.Paused;
            bool fast = !paused && GameSpeed.Speed > 1.01f;
            bool normal = !paused && !fast;

            Style(normalFill, normalText, normal);
            Style(fastFill, fastText, fast);
            Style(pauseFill, pauseText, paused);
            if (bannerRoot != null) bannerRoot.gameObject.SetActive(paused);
        }

        static void Style(Image fill, TMP_Text label, bool on)
        {
            if (fill != null) fill.color = UIBuild.StateColor(fill, on);
            if (label != null) label.color = on ? UIBuild.Parchment : UIBuild.Dim;
        }
    }
}
