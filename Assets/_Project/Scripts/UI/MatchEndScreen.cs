using System;
using System.Collections;
using System.Collections.Generic;
using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Màn hình kết thúc trận, kiểu Dynasty Warriors (PLAN-UXUI mục H3), chia hai
    /// nhịp như mọi game hành động:
    ///
    ///  1. THÀNH TÍCH — vệt mực quét ngang, chữ lớn ĐẠI THẮNG / THẤT THỦ đập
    ///     xuống, ba huy hiệu sao trống đồng bật lần lượt, dấu triện "KỶ LỤC MỚI".
    ///     Khoảnh khắc cảm xúc đến trước, con số đến sau.
    ///  2. CHIẾN BÁO — khối thành tích thu lên trên, bảng thông số hiện từng dòng
    ///     với số đếm chạy lên; nút Chơi lại / Về menu hiện cuối cùng.
    ///
    /// Bấm chuột / Enter / Space bỏ qua hiệu ứng; Enter, Esc chỉ thuộc về nút khi
    /// nút đã hiện — bấm nhanh để xem cho hết không được vô tình chơi lại.
    ///
    /// Hai điều cũ vẫn giữ:
    ///  · DỪNG GAME bằng GameSpeed.Hold — không thì thuỷ triều vẫn lên xuống và
    ///    tháp vẫn bắn sau lưng bảng. Mọi chuyển động ở đây chạy bằng giờ thật.
    ///  · TRẢ LẠI timeScale trước khi nạp lại cảnh (GameSpeed.Reset).
    /// </summary>
    public sealed class MatchEndScreen : MonoBehaviour
    {
        [SerializeField] RectTransform panel;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text summaryText;
        [SerializeField] Button restartButton;
        [SerializeField] string menuScene = "MainMenu";

        MatchDirector director;
        Button menuButton;
        bool shown;

        /// <summary>Bảng kết quả đang hiện. Menu tạm dừng hỏi để khỏi chồng lên.</summary>
        public bool IsShown => shown;

        void Start()
        {
            if (panel != null) panel.gameObject.SetActive(false);
            if (restartButton != null)
            {
                restartButton.onClick.AddListener(Restart);
                AddMenuButton();
                UIBuild.ClickSound(restartButton);
            }

            Subscribe();
        }

        /// <summary>Nút "Về menu chính" nhân bản từ nút Chơi lại, cùng kiểu với nó.</summary>
        void AddMenuButton()
        {
            menuButton = Instantiate(restartButton, restartButton.transform.parent);
            menuButton.name = "Nut Ve Menu";
            menuButton.onClick = new Button.ButtonClickedEvent();
            menuButton.onClick.AddListener(ToMenu);
            UIBuild.ClickSound(menuButton);

            var label = menuButton.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = L.T("Về menu chính") + "  [Esc]";

            // Phím tắt ghi ngay trên nút (ReadKeys).
            var restartLabel = restartButton.GetComponentInChildren<TMP_Text>(true);
            if (restartLabel != null) restartLabel.text += "  [Enter]";   // chữ đặt sẵn trong cảnh, SceneTranslator đã dịch
        }

        void OnDestroy()
        {
            if (director != null) director.StateChanged -= OnStateChanged;
        }

        void Update()
        {
            // MatchDirector có thể khởi tạo sau UI; thử nối lại cho tới khi được.
            if (director == null) Subscribe();
            ReadKeys();
        }

        // ---- phím ----

        const float KeyGrace = 0.5f;
        const float ButtonGrace = 0.25f;
        float shownAt;
        float buttonsAt;
        PauseMenu pauseMenu;

        /// <summary>Đang ở nhịp nào: 1 thành tích, 2 chiến báo, 3 nút đã hiện.</summary>
        int phase;
        /// <summary>Người chơi muốn tua: hiệu ứng đang chạy nhảy thẳng tới khung cuối.</summary>
        bool skip;

        /// <summary>
        /// Trước khi nút hiện: chuột / Enter / Space / Esc chỉ tua hiệu ứng. Sau đó
        /// Enter = Chơi lại, Esc = Về menu. Bỏ qua nửa giây đầu (cú Esc / Enter vừa
        /// bỏ qua phim kết không được tua mất màn thành tích), và nhường khi hộp hỏi /
        /// cài đặt / điều khiển / menu tạm dừng đang mở.
        /// </summary>
        void ReadKeys()
        {
            if (!shown || Time.unscaledTime - shownAt < KeyGrace) return;
            var keys = UnityEngine.InputSystem.Keyboard.current;
            if (keys == null) return;
            if (ConfirmDialog.IsOpen || SettingsPanel.IsOpen || ControlsPanel.IsOpen
                || ControlsPanel.ClosedFrame == Time.frameCount) return;
            if (pauseMenu == null) pauseMenu = UnityEngine.Object.FindFirstObjectByType<PauseMenu>();
            if (pauseMenu != null && pauseMenu.IsOpen) return;

            bool enter = keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame;
            bool esc = keys.escapeKey.wasPressedThisFrame;

            if (phase < 3)
            {
                var mouse = UnityEngine.InputSystem.Mouse.current;
                bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
                if (enter || esc || click || keys.spaceKey.wasPressedThisFrame) skip = true;
                return;
            }

            if (Time.unscaledTime - buttonsAt < ButtonGrace) return;
            if (enter) Restart();
            else if (esc) ToMenu();
        }

        void Subscribe()
        {
            var found = MatchDirector.Instance;
            if (found == null || found == director) return;

            director = found;
            director.StateChanged += OnStateChanged;

            // Bắt trường hợp trận đã kết thúc trước khi kịp nối.
            OnStateChanged(director.State);
        }

        void OnStateChanged(MatchState state)
        {
            if (shown) return;
            if (state != MatchState.Won && state != MatchState.Lost) return;

            shown = true;
            shownAt = float.PositiveInfinity;   // phím chưa thuộc về bảng khi phim kết còn chiếu
            if (state != MatchState.Won) { shownAt = Time.unscaledTime; Show(false); return; }

            // Thắng: phim tranh kể đoạn kết sử trước (docs/KICHBAN-LongTieng.md mục 4), rồi mới tới bảng.
            // Đứng hình thế giới ngay (phim chạy giờ thật); Show giữ thêm một lớp, Chơi lại / Về menu nhả hết.
            Core.GameSpeed.Hold();
            StoryPlayer.Play(StoryPlayer.Victory, () =>
            {
                shownAt = Time.unscaledTime;
                Show(true);
            });
        }

        void Show(bool won)
        {
            var result = Gather(won);

            if (panel != null) panel.gameObject.SetActive(true);
            Build();
            Fill(result);

            // Lớp dừng không bao giờ nhả: chỉ Chơi lại / Về menu (GameSpeed.Reset) mới thoát.
            Core.GameSpeed.Hold();
            StartCoroutine(Present(result));
        }

        // ---- số liệu ----

        sealed class Result
        {
            public bool Won;
            public int Stars;
            public bool NewRecord;
            public int Wave, Total;
            public string Subtitle;
            public string Note;
            public string Record;
            public readonly List<Row> Rows = new();
        }

        struct Row
        {
            public string Label;
            public int Value;
            public Func<int, string> Format;
            public Color Color;
            public Sprite Icon;
        }

        /// <summary>
        /// Gom số liệu, tính sao, và ghi kỷ lục — kỷ lục cũ được chụp lại TRƯỚC khi
        /// ghi để biết ván này có phá kỷ lục không, còn dòng kỷ lục ở cuối bảng đọc
        /// con số SAU khi ghi.
        /// </summary>
        Result Gather(bool won)
        {
            var economy = EconomySystem.Instance;
            var waves = director != null ? director.Waves : null;
            var skin = UISkin.Current;

            int flags = economy != null ? economy.Flags : 0;
            int startFlags = economy != null ? economy.StartingFlags : ScoreStore.StartingFlags;
            int wave = waves != null ? Mathf.Max(waves.CurrentWaveIndex + 1, 0) : 0;
            int total = waves != null ? waves.WaveCount : 0;
            if (won) wave = total;

            int trapped = director != null ? director.TrappedCount : 0;
            int drowned = economy != null ? economy.TrappedStakeKills : 0;
            bool drownedHalf = trapped > 0 && drowned * 2 >= trapped;
            int stars = ScoreStore.StarsFor(won, flags, startFlags, drownedHalf);

            int oldFlags = ScoreStore.BestFlags, oldStars = ScoreStore.BestStars, oldWave = ScoreStore.FurthestWave;
            bool newRecord = !ScoreStore.Suspended && (won ? flags > oldFlags || stars > oldStars : wave > oldWave);

            if (waves != null && economy != null)
                ScoreStore.RecordMatchSize(waves.WaveCount, economy.StartingFlags);
            ScoreStore.Record(won, flags, wave);
            if (won) ScoreStore.RecordStars(stars);

            var r = new Result
            {
                Won = won, Stars = stars, NewRecord = newRecord, Wave = wave, Total = total,
                Subtitle = won ? L.T("HOẰNG THÁO TỬ TRẬN — HẠM ĐỘI NAM HÁN TAN TRÊN SÔNG BẠCH ĐẰNG") : LoseTitle(),
                Note = won
                    ? L.T("Lưu Cung ở Hải Môn nghe tin bại trận, rút quân về nước. Năm 939 Ngô Quyền xưng vương, đóng đô Cổ Loa.")
                    : NextTime(),
                Record = L.F("Độ khó {0} · {1}", DifficultySettings.Label(DifficultySettings.Current), ScoreStore.HasWon
                    ? L.F("Kỷ lục: thắng với {0} lá cờ ({1}/3 sao)", ScoreStore.BestFlags, ScoreStore.BestStars)
                    : L.F("Chưa thắng lần nào · đợt xa nhất {0}", ScoreStore.FurthestWave)),
            };

            Color gold = UIBuild.Gold, red = new(0.92f, 0.42f, 0.34f, 1f);
            Func<int, string> plain = v => v.ToString();

            r.Rows.Add(new Row { Label = L.T("Cờ giữ được"), Value = flags, Color = flags > 0 ? gold : red,
                                 Format = v => v + " / " + startFlags, Icon = skin != null ? skin.iconFlags : null });
            r.Rows.Add(new Row { Label = L.T("Đợt"), Value = wave, Color = gold,
                                 Format = v => v + " / " + total, Icon = skin != null ? skin.iconWave : null });
            if (economy != null)
            {
                r.Rows.Add(new Row { Label = L.T("Thuyền bị diệt"), Value = economy.Kills, Color = gold, Format = plain });
                r.Rows.Add(new Row { Label = L.T("Cọc đánh chìm"), Value = economy.StakeKills, Color = gold, Format = plain });
                r.Rows.Add(new Row { Label = L.T("Thuyền sa bẫy"), Value = trapped, Color = gold, Format = plain });
                r.Rows.Add(new Row { Label = L.T("Chết đuối giữa bãi cọc"), Value = drowned, Color = gold, Format = plain });
                r.Rows.Add(new Row { Label = L.T("Lọt qua phòng tuyến"), Value = economy.Leaks,
                                     Color = economy.Leaks > 0 ? red : gold, Format = plain });
                if (economy.Merit > 0)
                    r.Rows.Add(new Row { Label = L.T("Chiến công lúc nước rút"), Value = economy.Merit, Color = gold, Format = plain });
                r.Rows.Add(new Row { Label = L.T("Quân lương còn lại"), Value = economy.Supplies, Color = gold,
                                     Format = plain, Icon = skin != null ? skin.iconSupplies : null });
            }
            // CaptureSeconds chỉ được ghi ở luật bắt (captureMode) và luật kỳ hạm không máu.
            if (won && director != null && director.CaptureSeconds >= 0f)
                r.Rows.Add(new Row { Label = L.T("Áp mạn bắt Hoằng Tháo sau khi mắc cọc"),
                                     Value = Mathf.RoundToInt(director.CaptureSeconds), Color = gold,
                                     Format = v => L.F("{0} giây", v) });
            return r;
        }

        /// <summary>
        /// Có hai kiểu thua hoàn toàn khác nhau, và nói gộp thành "phòng tuyến
        /// vỡ" là bỏ phí cơ hội dạy duy nhất còn lại.
        ///
        ///  · HẾT CỜ giữa chừng — người chơi không cầm cự nổi. Phải cho họ biết
        ///    còn thiếu bao lâu nữa là tới nước rút; đó chính là thứ khiến người
        ///    ta bấm Chơi lại.
        ///  · KỲ HẠM THOÁT — nước đã rút nhưng bãi cọc không đủ sức giữ nó.
        ///    Bài học khác hẳn: lần sau nhớ gia cố bãi cọc.
        /// </summary>
        string LoseTitle()
        {
            switch (director != null ? director.LoseReason : LoseReason.None)
            {
                case LoseReason.FlagsOut: return L.T("PHÒNG TUYẾN VỠ — HẾT CỜ");
                case LoseReason.FlagshipBreached: return L.T("KỲ HẠM HOẰNG THÁO VƯỢT TỚI ĐÀI CHỈ HUY");
                case LoseReason.FlagshipNotTrapped: return L.T("KỲ HẠM KHÔNG MẮC CỌC — HOẰNG THÁO THOÁT");
                case LoseReason.EbbExpired: return L.T("NƯỚC LÊN LẠI TRƯỚC KHI ĐÁNH CHÌM ĐƯỢC KỲ HẠM");
            }

            var tide = BachDang.Core.TideSystem.Instance;
            bool afterEbb = tide != null && tide.NormalizedLevel < 0.2f;

            if (afterEbb && director != null && director.WreckedFlagship != null)
                return L.T("HOẰNG THÁO TRỐN THOÁT KHỎI KỲ HẠM MẮC CỌC");

            return afterEbb
                ? L.T("HOẰNG THÁO THOÁT KHỎI BÃI CỌC")
                : L.T("PHÒNG TUYẾN VỠ TRƯỚC KHI NƯỚC KỊP RÚT");
        }

        /// <summary>Một câu "lần sau…" theo đúng lý do thua.</summary>
        string NextTime()
        {
            switch (director != null ? director.LoseReason : LoseReason.None)
            {
                case LoseReason.FlagsOut:
                    return L.T("Lần sau: dựng thêm tháp sát khúc sông hẹp, cài phục binh cạnh lau sậy.");
                case LoseReason.FlagshipBreached:
                case LoseReason.FlagshipNotTrapped:
                    return L.T("Lần sau: cắm cọc dày sau mũi đảo — chỗ kỳ hạm nằm khi nước rút, nơi hai luồng gặp nhau.");
                case LoseReason.EbbExpired:
                    return L.T("Lần sau: cắm thêm cọc quanh kỳ hạm để nó bị xé nhanh hơn, dựng doanh trại thủy quân gần cửa sông.");
            }
            return null;
        }

        // ---- dựng giao diện ----

        // Khối thành tích (toạ độ quanh tâm màn 1920×1080).
        const float FeatsY = 40f;
        const float FeatsUpY = 372f;      // vị trí sau khi thu lên ở nhịp chiến báo
        const float FeatsUpScale = 0.55f;
        const float BannerWidth = 1400f;
        const float StarSize = 128f;
        const float StarGap = 300f;

        // Bảng chiến báo.
        const float BoardWidth = 820f;
        const float BoardTop = 262f;
        const float Margin = 34f;
        const float HeaderHeight = 46f;
        const float RowHeight = 40f;
        const float Gap = 14f;
        const float RecordHeight = 28f;
        const float RestartWidth = 300f, RestartHeight = 68f;
        const float MenuWidth = 250f, MenuHeight = 58f;

        static readonly Color StarOff = new(0.45f, 0.42f, 0.38f, 0.45f);

        RectTransform feats, banner, starCaptionRoot, stamp, lossBar, lossFill;
        TMP_Text bigTitle, subtitle, lossLabel, hint, note, record;
        readonly DrumStar[] stars = new DrumStar[3];
        readonly TMP_Text[] starCaptions = new TMP_Text[3];
        CanvasGroup featsGroup, captionsGroup, stampGroup, lossGroup, hintGroup, boardGroup, footGroup;
        RectTransform board, rowRoot;
        readonly List<(RectTransform rect, CanvasGroup group, TMP_Text value)> rowViews = new();
        bool built;

        void Build()
        {
            if (built || panel == null) return;
            built = true;
            var skin = UISkin.Current;

            // Chữ cũ của bảng (một khối tiêu đề + một khối tóm tắt) nhường chỗ cho bố cục mới.
            if (titleText != null) titleText.gameObject.SetActive(false);
            if (summaryText != null) summaryText.gameObject.SetActive(false);

            // Canvas riêng vẽ trên cả HUD (đồng hồ nước rút, dòng hướng dẫn nằm sau bảng
            // trong thứ tự anh em), dưới cài đặt (500) và hộp hỏi (510).
            if (!panel.TryGetComponent<Canvas>(out var own)) own = panel.gameObject.AddComponent<Canvas>();
            own.overrideSorting = true;
            own.sortingOrder = 450;
            if (!panel.TryGetComponent<GraphicRaycaster>(out _)) panel.gameObject.AddComponent<GraphicRaycaster>();
            // Màn che đậm hơn bản cũ: HUD giờ nằm dưới nó, chữ đồng hồ không được lấn chữ lớn.
            if (panel.TryGetComponent<Image>(out var dim)) dim.color = new Color(dim.color.r, dim.color.g, dim.color.b, 0.9f);

            // ---- nhịp 1: thành tích ----
            feats = UIBuild.Rect("Thanh Tich", panel);
            UIBuild.Anchor(feats, Center, Center, new Vector2(0f, FeatsY), new Vector2(BannerWidth, 560f));
            featsGroup = feats.gameObject.AddComponent<CanvasGroup>();
            featsGroup.blocksRaycasts = false;

            banner = UIBuild.Rect("Vet Muc", feats);
            UIBuild.Anchor(banner, Center, new Vector2(0f, 0.5f), new Vector2(-BannerWidth * 0.5f, 140f), new Vector2(BannerWidth, 200f));
            var ink = banner.gameObject.AddComponent<Image>();
            ink.raycastTarget = false;
            if (skin != null && skin.inkStroke != null) { UISkin.Dress(ink, skin.inkStroke, skin.panelBorderScale); ink.preserveAspect = false; ink.color = new Color(1f, 1f, 1f, 0.95f); }
            else ink.color = UIBuild.Ink;

            bigTitle = Text(feats, "Chu Lon", 112, new Vector2(0f, 146f), new Vector2(1300f, 170f));
            bigTitle.fontStyle = FontStyles.Bold | FontStyles.Italic;
            bigTitle.characterSpacing = 8f;

            subtitle = Text(feats, "Chu Phu", 26, new Vector2(0f, 22f), new Vector2(1300f, 44f));
            subtitle.fontStyle = FontStyles.Bold;

            starCaptionRoot = UIBuild.Rect("Dieu Kien Sao", feats);
            UIBuild.Anchor(starCaptionRoot, Center, Center, Vector2.zero, Vector2.zero);
            captionsGroup = starCaptionRoot.gameObject.AddComponent<CanvasGroup>();
            for (int i = 0; i < 3; i++)
            {
                var rect = UIBuild.Rect("Sao " + (i + 1), feats);
                UIBuild.Anchor(rect, Center, Center, new Vector2((i - 1) * StarGap, -110f), new Vector2(StarSize, StarSize));
                stars[i] = rect.gameObject.AddComponent<DrumStar>();
                stars[i].raycastTarget = false;
                starCaptions[i] = UIBuild.Para(Text(starCaptionRoot, "Chu Sao", 20, new Vector2((i - 1) * StarGap, -212f), new Vector2(270f, 62f)));
                starCaptions[i].alignment = TextAlignmentOptions.Top;
            }

            // Thua: thanh "cầm cự tới đợt" thay cho ba sao.
            var lossRoot = UIBuild.Rect("Tien Do", feats);
            UIBuild.Anchor(lossRoot, Center, Center, new Vector2(0f, -110f), new Vector2(700f, 120f));
            lossGroup = lossRoot.gameObject.AddComponent<CanvasGroup>();
            lossLabel = Text(lossRoot, "Chu", 30, new Vector2(0f, 26f), new Vector2(700f, 44f));
            lossBar = UIBuild.Rect("Khung", lossRoot);
            UIBuild.Anchor(lossBar, Center, Center, new Vector2(0f, -28f), new Vector2(640f, 26f));
            lossBar.gameObject.AddComponent<Image>().color = UIBuild.Bronze;
            var lossInner = UIBuild.Rect("Long", lossBar);
            lossInner.anchorMin = Vector2.zero; lossInner.anchorMax = Vector2.one;
            lossInner.offsetMin = new Vector2(3f, 3f); lossInner.offsetMax = new Vector2(-3f, -3f);
            lossInner.gameObject.AddComponent<Image>().color = UIBuild.Ink;
            lossFill = UIBuild.Rect("Lua", lossInner);
            lossFill.anchorMin = Vector2.zero; lossFill.anchorMax = new Vector2(0f, 1f);
            lossFill.offsetMin = lossFill.offsetMax = Vector2.zero;
            lossFill.gameObject.AddComponent<Image>().color = UIBuild.Cinnabar;
            foreach (var image in lossRoot.GetComponentsInChildren<Image>()) image.raycastTarget = false;

            // Dấu triện đỏ son, nghiêng như đóng tay.
            stamp = UIBuild.Rect("Dau Trien", feats);
            UIBuild.Anchor(stamp, Center, Center, new Vector2(540f, -40f), new Vector2(250f, 80f));
            stamp.localRotation = Quaternion.Euler(0f, 0f, 12f);
            stampGroup = stamp.gameObject.AddComponent<CanvasGroup>();
            var stampEdge = stamp.gameObject.AddComponent<Image>();
            stampEdge.color = UIBuild.Gold;
            stampEdge.raycastTarget = false;
            var stampFace = UIBuild.Rect("Mat", stamp);
            stampFace.anchorMin = Vector2.zero; stampFace.anchorMax = Vector2.one;
            stampFace.offsetMin = new Vector2(4f, 4f); stampFace.offsetMax = new Vector2(-4f, -4f);
            var face = stampFace.gameObject.AddComponent<Image>();
            face.color = UIBuild.Cinnabar;
            face.raycastTarget = false;
            var stampText = Text(stamp, "Chu", 32, Vector2.zero, new Vector2(230f, 70f));
            stampText.fontStyle = FontStyles.Bold;
            stampText.text = L.T("KỶ LỤC MỚI");

            hint = Text(panel, "Nhac", 22, Vector2.zero, new Vector2(900f, 40f));
            UIBuild.Anchor(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(900f, 40f));
            hint.color = UIBuild.Dim;
            hint.text = L.T("Bấm để xem chiến báo") + "  [Enter]";
            hintGroup = hint.gameObject.AddComponent<CanvasGroup>();

            // ---- nhịp 2: chiến báo, dựng trong khung "Bang" có sẵn ----
            board = restartButton != null ? restartButton.transform.parent as RectTransform
                  : summaryText != null ? summaryText.rectTransform.parent as RectTransform : null;
            if (board == null) return;
            board.SetAsLastSibling();
            boardGroup = board.GetComponent<CanvasGroup>();
            if (boardGroup == null) boardGroup = board.gameObject.AddComponent<CanvasGroup>();

            var header = Text(board, "Chien Bao", 34, Vector2.zero, new Vector2(BoardWidth - 80f, HeaderHeight));
            Top(header.rectTransform, Margin, HeaderHeight, BoardWidth - 80f);
            header.fontStyle = FontStyles.Bold;
            header.characterSpacing = 6f;
            header.color = UIBuild.Gold;
            header.text = L.T("CHIẾN BÁO");

            var rule = UIBuild.Rect("Gach", board);
            Top(rule, Margin + HeaderHeight + 2f, 2f, BoardWidth - 160f);
            var ruleImage = rule.gameObject.AddComponent<Image>();
            ruleImage.color = new Color(UIBuild.Bronze.r, UIBuild.Bronze.g, UIBuild.Bronze.b, 0.7f);
            ruleImage.raycastTarget = false;

            rowRoot = UIBuild.Rect("Dong", board);
            Top(rowRoot, Margin + HeaderHeight + Gap, 0f, BoardWidth - 140f);

            footGroup = UIBuild.Rect("Chan", board).gameObject.AddComponent<CanvasGroup>();
            var foot = (RectTransform)footGroup.transform;
            foot.anchorMin = Vector2.zero; foot.anchorMax = Vector2.one;
            foot.offsetMin = foot.offsetMax = Vector2.zero;
            footGroup.blocksRaycasts = false;
            note = UIBuild.Para(Text(foot, "Ghi Chu", 21, Vector2.zero, new Vector2(BoardWidth - 110f, 60f)));
            note.fontStyle = FontStyles.Italic;
            record = Text(foot, "Ky Luc", 18, Vector2.zero, new Vector2(BoardWidth - 110f, RecordHeight));
            record.color = UIBuild.Dim;

            DressButton(restartButton, RestartWidth, RestartHeight, 26, true);
            DressButton(menuButton, MenuWidth, MenuHeight, 22, false);
        }

        void Fill(Result r)
        {
            if (!built) return;
            bigTitle.text = r.Won ? L.T("ĐẠI THẮNG") : L.T("THẤT THỦ");
            bigTitle.color = r.Won ? UIBuild.Gold : new Color(0.86f, 0.24f, 0.18f, 1f);
            subtitle.text = r.Subtitle;

            string[] conditions =
            {
                L.T("Bắt được Hoằng Tháo"),
                L.T("Giữ từ 50% số cờ"),
                L.T("Giữ từ 85% số cờ · quá nửa thuyền sa bẫy chết đuối"),
            };
            for (int i = 0; i < 3; i++)
            {
                stars[i].gameObject.SetActive(r.Won);
                stars[i].color = i < r.Stars ? UIBuild.Gold : StarOff;
                starCaptions[i].text = conditions[i];
                starCaptions[i].color = i < r.Stars ? UIBuild.Parchment : UIBuild.Dim;
            }
            captionsGroup.gameObject.SetActive(r.Won);
            lossGroup.gameObject.SetActive(!r.Won);
            lossLabel.text = L.F("Cầm cự tới đợt {0}/{1}", r.Wave, r.Total);

            if (board == null) return;

            foreach (var view in rowViews) Destroy(view.rect.gameObject);
            rowViews.Clear();
            for (int i = 0; i < r.Rows.Count; i++) rowViews.Add(MakeRow(r.Rows[i], i));

            note.text = r.Note ?? "";
            note.gameObject.SetActive(!string.IsNullOrEmpty(r.Note));
            record.text = r.Record;
            LayoutBoard(r.Rows.Count);
        }

        (RectTransform, CanvasGroup, TMP_Text) MakeRow(Row row, int index)
        {
            float width = BoardWidth - 140f;
            var rect = UIBuild.Rect("Dong " + index, rowRoot);
            UIBuild.Anchor(rect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                           new Vector2(0f, -index * RowHeight), new Vector2(width, RowHeight));
            var group = rect.gameObject.AddComponent<CanvasGroup>();

            // Dòng chẵn có nền mực nhạt cho mắt dò ngang dễ hơn.
            if (index % 2 == 0)
            {
                var band = rect.gameObject.AddComponent<Image>();
                band.color = new Color(0f, 0f, 0f, 0.28f);
                band.raycastTarget = false;
            }

            float textLeft = 14f;
            if (row.Icon != null)
            {
                var icon = UIBuild.Rect("Bieu Tuong", rect);
                UIBuild.Anchor(icon, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(32f, 32f));
                var image = icon.gameObject.AddComponent<Image>();
                image.sprite = row.Icon;
                image.preserveAspect = true;
                image.raycastTarget = false;
                textLeft = 50f;
            }

            var label = UIBuild.Label(rect, "Nhan", 23, TextAnchor.MiddleLeft);
            label.rectTransform.offsetMin = new Vector2(textLeft, 0f);
            label.rectTransform.offsetMax = new Vector2(-170f, 0f);
            label.text = row.Label;

            var value = UIBuild.Label(rect, "So", 26, TextAnchor.MiddleRight);
            value.rectTransform.offsetMin = new Vector2(width - 170f, 0f);
            value.rectTransform.offsetMax = new Vector2(-14f, 0f);
            value.fontStyle = FontStyles.Bold;
            value.color = row.Color;
            value.text = row.Format(row.Value);
            return (rect, group, value);
        }

        /// <summary>Xếp bảng từ trên xuống theo số dòng thật; đỉnh bảng đứng yên dưới khối thành tích.</summary>
        void LayoutBoard(int rows)
        {
            float noteHeight = note.gameObject.activeSelf
                ? UIBuild.FitHeight(note, note.rectTransform, 6f, 30f, 110f) : 0f;
            float rowsTop = Margin + HeaderHeight + Gap;
            float rowsHeight = rows * RowHeight;
            float y = rowsTop + rowsHeight + Gap;

            Top(note.rectTransform, y, noteHeight, BoardWidth - 110f);
            if (noteHeight > 0f) y += noteHeight + 4f;
            Top(record.rectTransform, y, RecordHeight, BoardWidth - 110f);
            y += RecordHeight + Gap + 4f;

            float height = y + RestartHeight + Margin;
            UIBuild.Anchor(board, Center, Center, new Vector2(0f, BoardTop - height * 0.5f), new Vector2(BoardWidth, height));

            float buttonY = Margin + RestartHeight * 0.5f;
            float span = RestartWidth + 24f + MenuWidth;
            Bottom(restartButton, -span * 0.5f + RestartWidth * 0.5f, buttonY);
            Bottom(menuButton, span * 0.5f - MenuWidth * 0.5f, buttonY);
        }

        void DressButton(Button button, float width, float height, float fontSize, bool primary)
        {
            if (button == null) return;
            var rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(width, height);
            var skin = UISkin.Current;
            if (button.targetGraphic is Image image)
            {
                if (skin != null && skin.button != null) UISkin.Dress(image, skin.button, skin.buttonBorderScale);
                // Chơi lại là nút chính: nhuộm đỏ son cho nổi hơn nút Về menu.
                image.color = primary ? UIBuild.StateColor(image, true) : Color.white;
            }
            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null)
            {
                text.rectTransform.anchorMin = Vector2.zero;
                text.rectTransform.anchorMax = Vector2.one;
                text.rectTransform.offsetMin = new Vector2(12f, 4f);
                text.rectTransform.offsetMax = new Vector2(-12f, -4f);
                text.fontStyle = primary ? FontStyles.Bold : FontStyles.Normal;
                UIBuild.Shrink(text, fontSize);
            }
            if (button.GetComponent<CanvasGroup>() == null) button.gameObject.AddComponent<CanvasGroup>();
        }

        static readonly Vector2 Center = new(0.5f, 0.5f);

        TMP_Text Text(RectTransform parent, string name, float size, Vector2 pos, Vector2 box)
        {
            var text = UIBuild.Label(parent, name, size, TextAnchor.MiddleCenter);
            UIBuild.Anchor(text.rectTransform, Center, Center, pos, box);
            if (titleText != null) text.font = titleText.font;
            return text;
        }

        /// <summary>Neo vào mép trên của khung cha, cách đỉnh <paramref name="fromTop"/>.</summary>
        static void Top(RectTransform rect, float fromTop, float height, float width) =>
            UIBuild.Anchor(rect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -fromTop), new Vector2(width, height));

        static void Bottom(Button button, float x, float y)
        {
            if (button == null) return;
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = Center;
            rect.anchoredPosition = new Vector2(x, y);
        }

        // ---- trình diễn ----

        IEnumerator Present(Result r)
        {
            if (!built) yield break;
            phase = 1;
            skip = false;

            // Trạng thái đầu: mọi thứ ẩn, chờ bật lần lượt.
            banner.localScale = new Vector3(0f, 1f, 1f);
            Fade(bigTitle, 0f);
            Fade(subtitle, 0f);
            foreach (var star in stars) star.rectTransform.localScale = Vector3.zero;
            captionsGroup.alpha = 0f;
            lossGroup.alpha = 0f;
            stampGroup.alpha = 0f;
            hintGroup.alpha = 0f;
            SetButtons(false, 0f);
            if (board != null)
            {
                boardGroup.alpha = 0f;
                boardGroup.blocksRaycasts = false;
                board.gameObject.SetActive(false);
            }

            // Nhịp 1 — thành tích.
            yield return Tween(0.35f, t => banner.localScale = new Vector3(Ease(t), 1f, 1f));
            if (!skip) GameAudio.Play(Sfx.WaveStart);
            yield return Tween(0.3f, t =>
            {
                Fade(bigTitle, t);
                float s = Mathf.Lerp(1.6f, 1f, Ease(t));
                bigTitle.rectTransform.localScale = new Vector3(s, s, 1f);
            });
            yield return Tween(0.25f, t => Fade(subtitle, t));

            if (r.Won)
            {
                captionsGroup.alpha = 1f;
                foreach (var caption in starCaptions) Fade(caption, 0f);
                for (int i = 0; i < 3; i++)
                {
                    var caption = starCaptions[i];
                    if (!skip && i < r.Stars) GameAudio.Play(Sfx.UiClick);
                    var star = stars[i].rectTransform;
                    yield return Tween(0.3f, t =>
                    {
                        float s = Back(t);
                        star.localScale = new Vector3(s, s, 1f);
                        Fade(caption, t);
                    });
                    yield return Wait(0.12f);
                }
            }
            else
            {
                float ratio = r.Total > 0 ? Mathf.Clamp01(r.Wave / (float)r.Total) : 0f;
                yield return Tween(0.25f, t => lossGroup.alpha = t);
                yield return Tween(0.6f, t => lossFill.anchorMax = new Vector2(ratio * Ease(t), 1f));
            }

            if (r.NewRecord)
            {
                if (!skip) GameAudio.Play(Sfx.StakeStrike);
                yield return Tween(0.25f, t =>
                {
                    stampGroup.alpha = t;
                    float s = Mathf.Lerp(2.2f, 1f, Ease(t));
                    stamp.localScale = new Vector3(s, s, 1f);
                });
            }

            for (float t = 0f; t < 1.8f && !skip; t += Time.unscaledDeltaTime)
            {
                hintGroup.alpha = 0.55f + 0.45f * Mathf.Sin(t * 5f);
                yield return null;
            }
            hintGroup.alpha = 0f;

            // Nhịp 2 — chiến báo. Cú bấm tua nhịp 1 không được tua luôn nhịp 2.
            skip = false;
            phase = 2;
            if (board == null) { phase = 3; yield break; }

            yield return Tween(0.45f, t =>
            {
                float e = Ease(t);
                float s = Mathf.Lerp(1f, FeatsUpScale, e);
                feats.localScale = new Vector3(s, s, 1f);
                feats.anchoredPosition = new Vector2(0f, Mathf.Lerp(FeatsY, FeatsUpY, e));
                captionsGroup.alpha = 1f - t;
            });

            board.gameObject.SetActive(true);
            foreach (var view in rowViews) view.group.alpha = 0f;
            footGroup.alpha = 0f;
            Vector2 home = board.anchoredPosition;
            yield return Tween(0.3f, t =>
            {
                boardGroup.alpha = t;
                board.anchoredPosition = home + new Vector2(0f, -30f * (1f - Ease(t)));
            });

            for (int i = 0; i < rowViews.Count; i++)
            {
                var view = rowViews[i];
                var row = r.Rows[i];
                yield return Tween(0.35f, t =>
                {
                    view.group.alpha = Mathf.Clamp01(t * 3f);
                    view.value.text = row.Format(Mathf.RoundToInt(row.Value * Ease(t)));
                });
                yield return Wait(0.05f);
            }

            yield return Tween(0.3f, t => footGroup.alpha = t);

            boardGroup.blocksRaycasts = true;
            SetButtons(true, 0f);
            skip = false;
            yield return Tween(0.25f, t => SetButtons(true, t));
            phase = 3;
            buttonsAt = Time.unscaledTime;
        }

        void SetButtons(bool on, float alpha)
        {
            foreach (var button in new[] { restartButton, menuButton })
            {
                if (button == null || !button.TryGetComponent<CanvasGroup>(out var group)) continue;
                group.alpha = alpha;
                group.interactable = on;
                group.blocksRaycasts = on;
            }
        }

        IEnumerator Tween(float duration, Action<float> step)
        {
            for (float t = 0f; t < duration && !skip; t += Time.unscaledDeltaTime)
            {
                step(t / duration);
                yield return null;
            }
            step(1f);
        }

        IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds && !skip; t += Time.unscaledDeltaTime) yield return null;
        }

        static void Fade(TMP_Text text, float alpha) => text.alpha = alpha;

        static float Ease(float t) => 1f - (1f - t) * (1f - t) * (1f - t);

        /// <summary>Vượt quá rồi nảy về — sao "bật" ra chứ không chỉ to dần.</summary>
        static float Back(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        void Restart()
        {
            // Trả tốc độ TRƯỚC khi nạp cảnh: timeScale sống qua chuyển cảnh.
            Core.GameSpeed.Reset();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void ToMenu()
        {
            Core.GameSpeed.Reset();
            SceneManager.LoadScene(menuScene);
        }
    }
}
