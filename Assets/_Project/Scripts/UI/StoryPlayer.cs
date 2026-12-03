using System;
using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Phim tranh kể sử (docs/KICHBAN-LongTieng.md mục 1 và 4): mỗi tấm tranh lia / zoom
    /// chậm (Ken Burns), dải phụ đề đen phía dưới, phụ đề và giọng thuyết minh (Narration).
    ///
    ///   StoryPlayer.Play(StoryPlayer.Intro, () => ...);   // mở đầu, trước trận
    ///   StoryPlayer.Play(StoryPlayer.Victory, () => ...); // kết thắng, trước bảng kết quả
    ///
    /// Tranh: Resources/Story/&lt;id&gt;.png (16:9). Thiếu tranh thì nền mực, phim vẫn chạy.
    /// Mỗi tranh dài ít nhất bằng lời đọc + một nhịp nghỉ. Enter / chuột trái: tranh kế;
    /// Esc: bỏ cả phim. Chạy theo giờ thật, kể cả khi game đang bị giữ (bảng kết trận).
    /// </summary>
    public sealed class StoryPlayer : MonoBehaviour
    {
        /// <summary>Một tấm tranh: id lời (cũng là tên tranh), tâm khung đầu → cuối (uv 0..1), độ zoom đầu → cuối.</summary>
        public readonly struct Slide
        {
            public readonly string id;
            public readonly Vector2 from, to;
            public readonly float zoomFrom, zoomTo;

            public Slide(string id, Vector2 from, Vector2 to, float zoomFrom, float zoomTo)
            {
                this.id = id;
                this.from = from;
                this.to = to;
                this.zoomFrom = zoomFrom;
                this.zoomTo = zoomTo;
            }
        }

        static readonly Vector2 C = new(0.5f, 0.5f);

        // Tranh bám mép TRÊN màn (Art), phần đáy tràn ra ngoài / nằm dưới dải phụ đề — mặt người
        // thường ở nửa trên tranh. Zoom nhẹ (≤ 1.25) để không mất đầu; tâm y &gt; 0.5 là khung lệch lên.
        public static readonly Slide[] Intro =
        {
            new("intro_01", new Vector2(0.42f, 0.56f), new Vector2(0.58f, 0.56f), 1.15f, 1.15f),
            new("intro_02", C, new Vector2(0.5f, 0.57f), 1.00f, 1.15f),
            new("intro_03", new Vector2(0.55f, 0.57f), C, 1.15f, 1.00f),
            new("intro_04", new Vector2(0.43f, 0.57f), new Vector2(0.56f, 0.57f), 1.12f, 1.12f),
            new("intro_05", new Vector2(0.45f, 0.5f), new Vector2(0.55f, 0.56f), 1.00f, 1.15f),
            // Tranh có vết trắng gần mép dưới (uv y ~0.14) — luôn nằm dưới dải phụ đề với khung này.
            new("intro_06", C, new Vector2(0.5f, 0.58f), 1.00f, 1.20f),
            new("intro_07", new Vector2(0.5f, 0.58f), C, 1.18f, 1.00f),
        };

        public static readonly Slide[] Victory =
        {
            new("epi_01", new Vector2(0.43f, 0.56f), new Vector2(0.57f, 0.56f), 1.12f, 1.12f),
            new("epi_02", new Vector2(0.5f, 0.57f), C, 1.15f, 1.00f),
            new("epi_03", C, new Vector2(0.5f, 0.6f), 1.00f, 1.25f),
            new("epi_04", new Vector2(0.5f, 0.57f), C, 1.15f, 1.00f),
        };

        /// <summary>Đang chiếu một phim tranh.</summary>
        public static bool Playing => current != null;

        static StoryPlayer current;

        const float Fade = 0.6f;
        const float Pause = 0.8f;      // nghỉ sau lời đọc trước khi sang tranh
        const float MinSlide = 4f;
        const float SkipGrace = 0.4f;
        const float BarHeight = 0.11f;
        const float MaxBarHeight = 0.2f;

        Slide[] slides;
        Action done;
        int index = -1;
        float clock, slideLength, life;
        bool closing;
        float closeAt;

        CanvasGroup root;
        RawImage front, back;
        CanvasGroup frontGroup, backGroup;
        TMP_Text caption;
        RectTransform bottom;

        /// <summary>Chiếu <paramref name="reel"/>; xong (hay bị bỏ qua) thì gọi <paramref name="onDone"/>.</summary>
        public static void Play(Slide[] reel, Action onDone)
        {
            if (MatchDirector.StoryAutoSkip || reel == null || reel.Length == 0) { onDone?.Invoke(); return; }
            if (current != null) current.Close(immediate: true);

            var go = new GameObject("Phim Tranh");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;   // trên HUD và bảng kết trận, dưới cài đặt (500 là của nó, nhưng nó không mở được lúc chiếu)
            UIBuild.Expand(go.AddComponent<CanvasScaler>());
            go.AddComponent<GraphicRaycaster>();   // nuốt cú bấm, không lọt xuống nút phía dưới

            current = go.AddComponent<StoryPlayer>();
            MatchDirector.StoryPlaying = true;
            current.slides = reel;
            current.done = onDone;
            current.Build();
        }

        void Build()
        {
            root = gameObject.AddComponent<CanvasGroup>();
            root.alpha = 0f;

            var bg = UIBuild.Rect("Nen", transform);
            Stretch(bg);
            var bgImg = bg.gameObject.AddComponent<Image>();
            bgImg.color = Color.black;   // chặn raycast: bấm vào phim là "tranh kế", không bấm xuyên

            back = Art("Tranh Sau", out backGroup);
            front = Art("Tranh Truoc", out frontGroup);

            // Chỉ dải dưới (phụ đề): dải trên ăn mất đầu nhân vật trong tranh.
            bottom = Bar("Dai Duoi", false);
            bottom.pivot = new Vector2(0.5f, 0f);   // phụ đề dài thì dải mọc lên trên, không tụt khỏi mép màn

            caption = UIBuild.Para(UIBuild.Label(bottom, "Phu De", 28f, TextAnchor.MiddleCenter));
            caption.rectTransform.offsetMin = new Vector2(140f, 22f);
            caption.rectTransform.offsetMax = new Vector2(-140f, -6f);
            caption.color = UIBuild.Parchment;

            var hint = UIBuild.Label(bottom, "Goi Y", 15f, TextAnchor.LowerRight);
            hint.rectTransform.offsetMin = new Vector2(0f, 8f);
            hint.rectTransform.offsetMax = new Vector2(-28f, 0f);
            hint.color = UIBuild.Dim;
            hint.text = L.T("Enter / chuột trái: tiếp · Esc: bỏ qua");

            Narration.PausesWithGame = false;
            Next();
        }

        RawImage Art(string name, out CanvasGroup group)
        {
            // Rộng bằng màn, cao theo tỉ lệ tranh, bám mép trên: tranh 3:2 trên màn 16:9 chỉ hụt phần đáy.
            var r = UIBuild.Rect(name, transform);
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = Vector2.one;
            r.pivot = new Vector2(0.5f, 1f);
            r.offsetMin = r.offsetMax = Vector2.zero;
            var fit = r.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
            fit.aspectRatio = 16f / 9f;
            var img = r.gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            group = r.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            return img;
        }

        RectTransform Bar(string name, bool isTop)
        {
            var r = UIBuild.Rect(name, transform);
            r.anchorMin = isTop ? new Vector2(0f, 1f - BarHeight) : Vector2.zero;
            r.anchorMax = isTop ? Vector2.one : new Vector2(1f, BarHeight);
            r.offsetMin = r.offsetMax = Vector2.zero;
            var img = r.gameObject.AddComponent<Image>();
            img.color = Color.black;
            img.raycastTarget = false;
            return r;
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        void Next()
        {
            index++;
            if (index >= slides.Length) { Close(immediate: false); return; }

            // Tranh cũ lui ra sau để mờ dần, tranh mới hiện lên trên.
            (front, back) = (back, front);
            (frontGroup, backGroup) = (backGroup, frontGroup);
            // Giữ hai tranh ở lớp 1–2 (trên nền, dưới dải đen và phụ đề).
            back.transform.SetSiblingIndex(1);
            front.transform.SetSiblingIndex(2);

            var s = slides[index];
            var tex = Resources.Load<Texture2D>("Story/" + s.id);
            front.texture = tex;
            // Tranh sinh ra có thể là 3:2 chứ không 16:9 — phủ kín màn theo đúng tỉ lệ tranh, cắt bớt mép, không bóp méo.
            if (tex != null && tex.height > 0 && front.TryGetComponent(out AspectRatioFitter fit))
                fit.aspectRatio = (float)tex.width / tex.height;
            front.color = tex != null ? Color.white : UIBuild.Ink;
            frontGroup.alpha = 0f;

            caption.text = Narration.Text(s.id);
            float screen = ((RectTransform)transform).rect.height;
            UIBuild.FitHeight(caption, bottom, 28f, screen * BarHeight, screen * MaxBarHeight);
            slideLength = Mathf.Max(MinSlide, Narration.Say(s.id) + Pause);
            clock = 0f;
            Frame(front, s, 0f);
        }

        /// <summary>Ken Burns bằng uvRect: zoom &gt; 1 là cắt bớt khung, tâm khung trượt từ from tới to.</summary>
        static void Frame(RawImage img, Slide s, float k)
        {
            k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k));
            float zoom = Mathf.Max(1f, Mathf.Lerp(s.zoomFrom, s.zoomTo, k));
            float size = 1f / zoom;
            Vector2 centre = Vector2.Lerp(s.from, s.to, k);
            float half = size * 0.5f;
            centre.x = Mathf.Clamp(centre.x, half, 1f - half);
            centre.y = Mathf.Clamp(centre.y, half, 1f - half);
            img.uvRect = new Rect(centre.x - half, centre.y - half, size, size);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            life += dt;

            if (closing)
            {
                root.alpha = Mathf.MoveTowards(root.alpha, 0f, dt / Fade);
                if (Time.unscaledTime >= closeAt) Finish();
                return;
            }

            root.alpha = Mathf.MoveTowards(root.alpha, 1f, dt / Fade);
            clock += dt;
            frontGroup.alpha = Mathf.MoveTowards(frontGroup.alpha, 1f, dt / Fade);
            backGroup.alpha = Mathf.MoveTowards(backGroup.alpha, 0f, dt / Fade);
            // Ken Burns chạy qua cả quãng mờ vào / mờ ra.
            Frame(front, slides[index], clock / (slideLength + Fade));

            if (life > SkipGrace)
            {
                var keys = Keyboard.current;
                if (keys != null && keys.escapeKey.wasPressedThisFrame) { Close(immediate: false); return; }
                if (CinematicSkip.Pressed()) { Next(); return; }
            }
            if (clock >= slideLength) Next();
        }

        void Close(bool immediate)
        {
            if (closing && !immediate) return;
            Narration.Stop();
            closing = true;
            closeAt = Time.unscaledTime + (immediate ? 0f : Fade);
            if (immediate) Finish();
        }

        void Finish()
        {
            if (current == this) current = null;
            Narration.PausesWithGame = true;
            MatchDirector.StoryPlaying = false;
            MatchDirector.MarkCinematicEnded();   // cú Esc / Enter vừa bỏ qua không bấm luôn nút phía dưới
            var callback = done;
            done = null;
            Destroy(gameObject);
            callback?.Invoke();
        }

        void OnDestroy()
        {
            if (current != this) return;
            current = null;
            Narration.PausesWithGame = true;
            MatchDirector.StoryPlaying = false;
        }
    }
}
