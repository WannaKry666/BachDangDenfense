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
    /// Lời dẫn ở các mốc trong trận (docs/KICHBAN-LongTieng.md mục 2): một dòng phụ đề
    /// nhỏ phía dưới HUD kèm giọng đọc — không dải đen, không chậm hình, người chơi vẫn chơi.
    ///
    ///   evt_release    bấm RA QUÂN
    ///   evt_tide_fall  đợt đầu tiên triều bắt đầu rút (tideAtEnd &lt; 1)
    ///   evt_flagship   đợt kỳ hạm
    ///   evt_relief     kỳ hạm mắc cọc → Hoằng Tháo gọi viện (nói sau phim Tổng phản công)
    ///
    /// Mỗi lời một lần mỗi trận. Đang chiếu phim thì xếp hàng chờ phim xong.
    /// Tự gắn vào canvas HUD khi cảnh trận nạp — không phải sửa cảnh bằng tay.
    /// </summary>
    public sealed class NarrationToast : MonoBehaviour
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
            if (Object.FindFirstObjectByType<NarrationToast>() != null) return;

            Canvas best = null;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && c.renderMode != RenderMode.WorldSpace && (best == null || c.sortingOrder < best.sortingOrder))
                    best = c;
            if (best == null) return;

            var rect = UIBuild.Rect("Loi Dan", best.transform);
            rect.anchorMin = new Vector2(0.2f, 0.16f);
            rect.anchorMax = new Vector2(0.8f, 0.16f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(0f, 64f);
            rect.anchoredPosition = Vector2.zero;
            rect.gameObject.AddComponent<NarrationToast>();
        }

        [Min(0.05f)][SerializeField] float fadeSeconds = 0.35f;
        [Tooltip("Phụ đề còn lại bấy nhiêu giây sau khi đọc xong.")]
        [SerializeField] float linger = 1.2f;

        readonly Queue<string> queue = new();
        readonly HashSet<string> said = new();
        CanvasGroup group;
        TMP_Text text;
        float showFor, alpha;

        MatchDirector director;
        WaveRunner waves;
        bool tideFallSaid;

        void Start()
        {
            var bg = gameObject.AddComponent<Image>();
            bg.color = UIBuild.Ink;
            bg.raycastTarget = false;
            group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            text = UIBuild.Label((RectTransform)transform, "Chu", 22f, TextAnchor.MiddleCenter);
            UIBuild.Para(text);
            text.rectTransform.offsetMin = new Vector2(24f, 6f);
            text.rectTransform.offsetMax = new Vector2(-24f, -6f);
            text.color = UIBuild.Parchment;
            text.fontStyle = FontStyles.Italic;
            Apply(0f);

            director = MatchDirector.Instance != null ? MatchDirector.Instance : Object.FindFirstObjectByType<MatchDirector>();
            if (director != null) waves = director.Waves;
            if (waves == null) waves = Object.FindFirstObjectByType<WaveRunner>();
            if (waves != null)
            {
                waves.Released += OnReleased;
                waves.WaveStarted += OnWave;
            }
            Flagship.TrappedOnStakes += OnTrapped;
        }

        void OnDestroy()
        {
            if (waves != null)
            {
                waves.Released -= OnReleased;
                waves.WaveStarted -= OnWave;
            }
            Flagship.TrappedOnStakes -= OnTrapped;
        }

        void OnReleased() => Queue("evt_release");

        void OnWave(int index, WaveData wave)
        {
            if (wave == null) return;
            if (wave.isBossWave) { Queue("evt_flagship"); return; }
            if (!tideFallSaid && wave.tideAtEnd < 0.999f) { tideFallSaid = true; Queue("evt_tide_fall"); }
        }

        void OnTrapped(Flagship flagship) => Queue("evt_relief");

        void Queue(string id)
        {
            if (!said.Add(id)) return;
            queue.Enqueue(id);
        }

        void Update()
        {
            // Phim chiếu hay trận đã phân thắng thua: tắt ngay, kể cả lúc game đứng hình (phim kết
            // thắng + bảng kết quả giữ timeScale = 0 — bản trước để dòng cũ kẹt lại trên bảng).
            bool over = director != null && director.IsOver;
            if (over) { queue.Clear(); showFor = 0f; }
            if (over || (Time.timeScale == 0f && MatchDirector.CinematicBusy)) { Apply(0f); return; }

            // Menu tạm dừng: đứng cả phụ đề lẫn lời (GameAudio tự dừng lời). Vẫn ghi alpha (xem dưới).
            if (Time.timeScale == 0f) { Apply(alpha); return; }

            bool film = MatchDirector.CinematicBusy;
            if (showFor > 0f)
            {
                showFor -= Time.unscaledDeltaTime;
                // Phim cướp màn hình giữa chừng (phim dùng chung kênh lời): bỏ lời dẫn này.
                if (film) showFor = 0f;
            }
            else if (!film && queue.Count > 0)
            {
                var id = queue.Dequeue();
                text.text = Narration.Text(id);
                // Lời dẫn dài (cắm cọc, thả cọc…) xuống 2–3 dòng: khung cao ra theo chữ, mọc lên trên.
                UIBuild.FitHeight(text, (RectTransform)transform, 12f, 64f, 132f);
                showFor = Narration.Say(id) + linger;
                transform.SetAsLastSibling();
            }

            // Ghi alpha mỗi khung: CinematicOverlay giấu rồi trả alpha cũ của các khối HUD — đừng để
            // nó trả lại một dòng đã hết hạn. Đang chiếu phim thì tắt hẳn.
            float target = showFor > 0f ? 1f : 0f;
            Apply(film ? 0f : Mathf.MoveTowards(alpha, target, Time.unscaledDeltaTime / fadeSeconds));
        }

        void Apply(float a)
        {
            alpha = a;
            group.alpha = a;
        }
    }
}
