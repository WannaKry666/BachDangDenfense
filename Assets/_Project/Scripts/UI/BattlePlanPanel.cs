using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Bảng "kế Bạch Đằng" giữa đáy màn hình (docs/PLAN-Gameplay-BamSu-TD.md):
    ///
    ///  · Pha đóng cọc (phim StakeCinematic, bãi cọc cắm sẵn): không hiện gì.
    ///  · Hồi I–II: một dòng "Phục binh đã cài: N tháp · X quân lương" — người
    ///    chơi thấy cú kết đang chờ mình.
    ///  · Nước Rút Lớn: "Sa bẫy: N thuyền" và nhắc ban Tổng phản công.
    ///
    /// Tự dựng giao diện lúc chạy và tự gắn vào canvas HUD khi cảnh trận nạp
    /// (Bootstrap), nên không phải sửa cảnh bằng tay.
    /// </summary>
    public sealed class BattlePlanPanel : MonoBehaviour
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
            if (Object.FindFirstObjectByType<BattlePlanPanel>() != null) return;

            Canvas best = null;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && c.renderMode != RenderMode.WorldSpace && (best == null || c.sortingOrder < best.sortingOrder))
                    best = c;
            if (best == null) return;

            var rect = UIBuild.Rect("Bang Ke Bach Dang", best.transform);
            rect.gameObject.AddComponent<BattlePlanPanel>();
        }

        RectTransform root;
        TMP_Text infoText;

        MatchDirector director;
        float infoTimer;

        void Start()
        {
            director = MatchDirector.Instance;
            Build();
            Refresh(true);
        }

        void Build()
        {
            root = (RectTransform)transform;
            UIBuild.Anchor(root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 18f), new Vector2(720f, 168f));

            // --- dòng thông tin trong trận ---
            var infoRect = UIBuild.Rect("Thong Tin Ke", root);
            UIBuild.Anchor(infoRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(820f, 56f));
            infoText = UIBuild.Para(UIBuild.Label(infoRect, "Chu", 17f, TextAnchor.MiddleCenter));
            infoText.color = UIBuild.Gold;
            infoText.fontStyle = FontStyles.Bold;
        }


        void Update() => Refresh(false);

        void Refresh(bool force)
        {
            if (director == null) director = MatchDirector.Instance;
            var state = director != null ? director.State : MatchState.Running;

            if (state == MatchState.Planting)
            {
                infoText.text = "";
                return;
            }

            // Thông tin trong trận cập nhật thưa — đếm tháp không cần mỗi khung.
            infoTimer -= Time.unscaledDeltaTime;
            if (!force && infoTimer > 0f) return;
            infoTimer = 0.5f;
            infoText.text = InfoLine(state);
        }

        /// <summary>Sức cọc ở độ cạn này, cho một Thuyền chiến điển hình: mắc cạn ×0,5, nước cạn ×0,7 (EnemyShip.SpeedFactor).</summary>
        static void StakeStrength(StakeField stakes, float severity, out int slowPercent, out int dps)
        {
            float speed = EnemyShip.SpeedFactor(true, 0.5f, 1f, severity, 0.7f, 0.25f);
            slowPercent = Mathf.RoundToInt((1f - speed) * 100f);
            dps = stakes != null ? Mathf.RoundToInt(stakes.baseDamage * stakes.dpsFactor * severity) : 0;
        }

        string InfoLine(MatchState state)
        {
            // Triều đang lên: đồng hồ triều đã báo "Triều đang lên — cọc chìm", không nhắc lại.
            if (state == MatchState.Rising || state == MatchState.Won || state == MatchState.Lost) return "";

            var tide = TideSystem.Instance;
            float severity = tide != null ? tide.StakeSeverity : 0f;
            var stakes = StakeField.Existing;
            StakeStrength(stakes, severity, out int slow, out int dps);

            if (state == MatchState.GreatEbb)
            {
                // Lúc cọc mạnh nhất: vẫn nói cọc đang làm gì (khẩu hiệu phản công đã có trên đồng hồ triều).
                int trapped = director != null ? director.TrappedCount : 0;
                string line = L.F("Sa bẫy: {0} thuyền mắc giữa bãi cọc", trapped);
                return severity > 0f
                    ? line + "   ·   " + L.F("cọc: chậm {0}%, xé {1} máu/giây", slow, dps)
                    : line + "   ·   " + L.T("QUÂN TA TỔNG PHẢN CÔNG — đánh chìm kỳ hạm Hoằng Tháo!");
            }

            // Triều đang rút: nói thẳng cọc đang làm gì — chậm bao nhiêu, xé bao nhiêu.
            if (severity > 0f)
                return L.F("Triều rút — cọc trồi {0}/{1} dải: thuyền trên cọc chậm {2}%, bị xé {3} máu/giây",
                           stakes != null ? stakes.RevealedBands : 0, stakes != null ? stakes.BandCount : 0, slow, dps);

            int count = 0;
            var towers = TowerRegistry.Active;
            for (int i = 0; i < towers.Count; i++)
                if (towers[i] != null && towers[i].IsAmbush) count++;
            return count > 0
                ? L.F("Phục binh lau sậy: {0} tháp — sẽ phục kích, bắn mạnh gấp bội khi triều rút", count)
                : L.T("Dựng tháp cạnh lau sậy để cài phục binh: bắn như thường, triều rút thì phục kích");
        }
    }
}
