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
    /// Khung phim cho đoạn "Khiêu chiến — giả thua" (LureCinematic): hai dải đen
    /// trên dưới, chú thích kể sử, dòng "Enter / Esc / chuột trái để bỏ qua". HUD còn lại
    /// mờ đi trong lúc chiếu rồi hiện lại.
    ///
    /// Tự gắn vào canvas HUD khi cảnh trận nạp — không phải sửa cảnh bằng tay.
    /// </summary>
    public sealed class CinematicOverlay : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Attach();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Attach();

        static void Attach()
        {
            if (Object.FindFirstObjectByType<MatchDirector>() == null) return;
            if (Object.FindFirstObjectByType<CinematicOverlay>() != null) return;

            Canvas best = null;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && c.renderMode != RenderMode.WorldSpace && (best == null || c.sortingOrder < best.sortingOrder))
                    best = c;
            if (best == null) return;

            var rect = UIBuild.Rect("Khung Phim", best.transform);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.gameObject.AddComponent<CinematicOverlay>();
        }

        [Range(0f, 0.3f)][SerializeField] float barHeight = 0.12f;
        [Min(0.05f)][SerializeField] float slideSeconds = 0.4f;

        RectTransform top, bottom;
        TMP_Text caption, skip;
        float amount;   // 0 = tắt, 1 = dải đen vào hết

        // Khung thông báo sự kiện có chân dung (CounterattackCinematic.Notice — Ngô Quyền truyền lệnh).
        RectTransform notice;
        CanvasGroup noticeGroup;
        RawImage noticePortrait;
        TMP_Text noticeName, noticeText;
        float noticeAlpha;
        string noticeId = "";
        readonly List<(CanvasGroup group, float alpha, bool raycast)> hidden = new();

        void Start()
        {
            top = Bar("Dai Tren", true);
            bottom = Bar("Dai Duoi", false);

            caption = UIBuild.Label(bottom, "Chu Thich", 26f, TextAnchor.MiddleCenter);
            caption.textWrappingMode = TextWrappingModes.Normal;
            caption.rectTransform.offsetMin = new Vector2(80f, 18f);
            caption.rectTransform.offsetMax = new Vector2(-80f, -4f);
            caption.color = UIBuild.Parchment;

            skip = UIBuild.Label(bottom, "Bo Qua", 14f, TextAnchor.LowerRight);
            skip.rectTransform.offsetMin = new Vector2(0f, 6f);
            skip.rectTransform.offsetMax = new Vector2(-24f, 0f);
            skip.color = UIBuild.Dim;
            skip.text = L.T("Enter / Esc / chuột trái để bỏ qua");

            BuildNotice();
            Apply(0f);
        }

        /// <summary>Khung mực: chân dung bên trái, tên vàng, câu lệnh. Nằm trên dải đen dưới, lệch trái.</summary>
        void BuildNotice()
        {
            notice = UIBuild.Rect("Thong Bao", transform);
            notice.anchorMin = notice.anchorMax = new Vector2(0f, 0f);
            notice.pivot = new Vector2(0f, 0f);
            notice.sizeDelta = new Vector2(820f, 170f);
            notice.anchoredPosition = new Vector2(48f, 0f);
            var bg = notice.gameObject.AddComponent<Image>();
            bg.color = UIBuild.Ink;
            bg.raycastTarget = false;
            var edge = notice.gameObject.AddComponent<Outline>();
            edge.effectColor = UIBuild.Bronze;
            edge.effectDistance = new Vector2(2f, -2f);
            noticeGroup = notice.gameObject.AddComponent<CanvasGroup>();
            noticeGroup.blocksRaycasts = false;
            noticeGroup.alpha = 0f;

            var frame = UIBuild.Rect("Chan Dung", notice);
            frame.anchorMin = new Vector2(0f, 0f);
            frame.anchorMax = new Vector2(0f, 1f);
            frame.pivot = new Vector2(0f, 0.5f);
            frame.offsetMin = new Vector2(10f, 10f);
            frame.offsetMax = new Vector2(10f + 140f, -10f);
            noticePortrait = frame.gameObject.AddComponent<RawImage>();
            noticePortrait.raycastTarget = false;
            var portraitEdge = frame.gameObject.AddComponent<Outline>();
            portraitEdge.effectColor = UIBuild.Gold;
            portraitEdge.effectDistance = new Vector2(1.5f, -1.5f);

            noticeName = UIBuild.Label(notice, "Ten", 24f, TextAnchor.UpperLeft);
            noticeName.rectTransform.offsetMin = new Vector2(172f, 0f);
            noticeName.rectTransform.offsetMax = new Vector2(-18f, -12f);
            noticeName.color = UIBuild.Gold;
            noticeName.fontStyle = FontStyles.Bold;

            noticeText = UIBuild.Label(notice, "Loi", 23f, TextAnchor.MiddleLeft);
            noticeText.textWrappingMode = TextWrappingModes.Normal;
            noticeText.rectTransform.offsetMin = new Vector2(172f, 12f);
            noticeText.rectTransform.offsetMax = new Vector2(-18f, -44f);
            noticeText.color = UIBuild.Parchment;
            noticeText.fontStyle = FontStyles.Italic;
        }

        void UpdateNotice(string id)
        {
            if (!string.IsNullOrEmpty(id) && id != noticeId)
            {
                noticeId = id;
                var tex = Resources.Load<Texture2D>("Story/" + CounterattackCinematic.NoticePortrait);
                noticePortrait.texture = tex;
                noticePortrait.uvRect = CounterattackCinematic.NoticePortraitUv;
                noticePortrait.color = tex != null ? Color.white : UIBuild.Ink;
                noticeName.text = L.T(CounterattackCinematic.NoticeSpeaker);
                noticeText.text = Narration.Text(id);
            }
            if (string.IsNullOrEmpty(id)) noticeId = "";

            // Trượt vào từ trái + hiện dần; khung nằm ngay trên dải đen dưới.
            float target = string.IsNullOrEmpty(id) ? 0f : 1f;
            noticeAlpha = Mathf.MoveTowards(noticeAlpha, target, Time.unscaledDeltaTime / 0.35f);
            noticeGroup.alpha = noticeAlpha;
            float bar = barHeight * ((RectTransform)transform).rect.height * Mathf.SmoothStep(0f, 1f, amount);
            notice.anchoredPosition = new Vector2(Mathf.Lerp(-120f, 48f, Mathf.SmoothStep(0f, 1f, noticeAlpha)), bar + 24f);
            notice.gameObject.SetActive(noticeAlpha > 0.001f);
        }

        RectTransform Bar(string name, bool isTop)
        {
            var r = UIBuild.Rect(name, transform);
            r.pivot = new Vector2(0.5f, isTop ? 1f : 0f);
            var img = r.gameObject.AddComponent<Image>();
            img.color = Color.black;
            img.raycastTarget = false;
            return r;
        }

        void Update()
        {
            // Bốn đoạn phim dùng chung khung: đóng cọc mở màn, khiêu chiến, Tổng phản công, kỳ hạm chìm.
            var lure = LureCinematic.Current;
            var sink = FlagshipSinkCinematic.Current;
            var counter = CounterattackCinematic.Current;
            var stakes = StakeCinematic.Current;
            bool lureOn = lure != null && lure.Playing;
            bool sinkOn = sink != null && sink.Playing;
            bool counterOn = counter != null && counter.Playing;
            bool stakesOn = stakes != null && stakes.Playing;
            bool on = lureOn || sinkOn || counterOn || stakesOn;
            string text = sinkOn ? sink.Caption : counterOn ? counter.Caption : lureOn ? lure.Caption
                        : stakesOn ? stakes.Caption : "";

            float target = on ? 1f : 0f;
            if (!Mathf.Approximately(amount, target))
            {
                amount = Mathf.MoveTowards(amount, target, Time.unscaledDeltaTime / slideSeconds);
                Apply(amount);
            }

            if (on)
            {
                transform.SetAsLastSibling();
                if (caption.text != text) caption.text = text;
                HideHud();
            }
            else RestoreHud();

            UpdateNotice(counterOn ? counter.Notice : "");
        }

        void Apply(float a)
        {
            float h = barHeight * Mathf.SmoothStep(0f, 1f, a);
            top.anchorMin = new Vector2(0f, 1f - h);
            top.anchorMax = Vector2.one;
            top.offsetMin = top.offsetMax = Vector2.zero;
            bottom.anchorMin = Vector2.zero;
            bottom.anchorMax = new Vector2(1f, h);
            bottom.offsetMin = bottom.offsetMax = Vector2.zero;

            bool visible = a > 0.01f;
            if (top.gameObject.activeSelf != visible) top.gameObject.SetActive(visible);
            if (bottom.gameObject.activeSelf != visible) bottom.gameObject.SetActive(visible);
            if (caption != null) caption.alpha = a;
        }

        /// <summary>Làm mờ các khối HUD anh em trong lúc chiếu (giữ nguyên alpha cũ để trả lại).</summary>
        void HideHud()
        {
            if (hidden.Count > 0) return;
            var parent = transform.parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child == transform || !child.gameObject.activeSelf) continue;
                if (!child.TryGetComponent(out CanvasGroup g)) g = child.gameObject.AddComponent<CanvasGroup>();
                hidden.Add((g, g.alpha, g.blocksRaycasts));
                g.alpha = 0f;
                g.blocksRaycasts = false;
            }
        }

        void RestoreHud()
        {
            if (hidden.Count == 0) return;
            foreach (var (g, alpha, raycast) in hidden)
            {
                if (g == null) continue;
                g.alpha = alpha;
                g.blocksRaycasts = raycast;
            }
            hidden.Clear();
        }
    }
}
