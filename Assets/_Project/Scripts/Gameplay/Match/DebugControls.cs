using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Phím tắt khi chạy thử. Cân bằng ở tuần 7 sẽ cần chơi lại hàng trăm lần,
/// nên tua nhanh là công cụ tiết kiệm thời gian nhất của cả dự án.
///
/// F2 / F3 / F4 — tốc độ ×1, ×3, ×8 (phím số 1-5 dành cho quân lệnh)
/// F5         — tốc độ ×20, để tua qua cả tám đợt trong nửa phút
/// (Space nay là phím tạm dừng của NGƯỜI CHƠI — xem UI/SpeedControls.)
/// T          — giả kỳ hạm mắc cọc: Tổng phản công ngay
/// F1         — in trạng thái trận đấu ra Console
/// F8         — DEMO: tua thẳng tới đợt 8 kèm dàn tháp nâng tối đa (chạy cả trong bản build)
/// </summary>
namespace BachDang.Gameplay
{
    public sealed class DebugControls : MonoBehaviour
    {
        [SerializeField] bool enabledInBuild;

        [Header("Demo (F8) — có cả trong bản build")]
        [Tooltip("Tắt thì bản build không nhận F8.")]
        [SerializeField] bool demoKeyInBuild = true;

        [Tooltip("Tua tới đợt này (1-based). 8 = đợt kỳ hạm.")]
        [Min(1)][SerializeField] int demoWave = 8;

        [Tooltip("Quân lương tặng thêm sau khi dựng dàn tháp, để người demo còn tự xây.")]
        [Min(0)][SerializeField] int demoSupplies = 1000;

        // Dàn tháp dựng sẵn: tên TowerData (bỏ tiền tố Tower_) và số lượng, mỗi chiếc nâng tối đa.
        // Hằng trong code, không serialize — cảnh giữ bản cũ thì bản build dựng thiếu tháp.
        // Đã thử: 13 tháp max thắng đợt 8 trọn 20/20 cờ; để 18 cho dư sức.
        static readonly DemoTower[] demoTowers =
        {
            new DemoTower { key = "CungThu", count = 7 },
            new DemoTower { key = "MayBanDa", count = 4 },
            new DemoTower { key = "HoaTien", count = 4 },
            new DemoTower { key = "DoanhTrai", count = 3 },
        };

        [System.Serializable]
        public struct DemoTower
        {
            public string key;
            [Min(0)] public int count;
        }

        bool devKeys;
        bool demoUsed;
        float noticeUntil = -1f;
        string notice = "";

        // Menu tạm dừng (Esc) và màn kết thúc đè timeScale = 0 lên trên. Đổi tốc
        // độ lúc ấy là nhả luôn cú dừng của họ — game chạy sau lưng bảng menu.
        static bool SomeoneElsePaused => GameSpeed.Held;

        void Awake()
        {
            devKeys = Application.isEditor || enabledInBuild;
            if (!devKeys && !demoKeyInBuild) enabled = false;
        }

        void Update()
        {
            var keys = Keyboard.current;
            if (keys == null) return;

            if (keys.f8Key.wasPressedThisFrame && !SomeoneElsePaused) DemoJump();
            if (!devKeys) return;

            if (keys.f1Key.wasPressedThisFrame) Report();
            if (SomeoneElsePaused) return;

            if (keys.f2Key.wasPressedThisFrame) SetScale(1f);
            if (keys.f3Key.wasPressedThisFrame) SetScale(3f);
            if (keys.f4Key.wasPressedThisFrame) SetScale(8f);
            if (keys.f5Key.wasPressedThisFrame) SetScale(20f);

            if (keys.tKey.wasPressedThisFrame && !MatchDirector.InputLocked)
            {
                // Giả như kỳ hạm vừa mắc cọc: vào Tổng phản công ngay (MatchDirector.BeginGreatEbb).
                // Đi qua MatchDirector chứ không gọi thẳng Counterattack, để trận đổi trạng thái
                // như thật. Hạm đội không quay đầu — giặc không bao giờ rút.
                if (MatchDirector.Instance != null && MatchDirector.Instance.BeginGreatEbb())
                    Debug.Log("[DebugControls] Tong phan cong (thu).");
            }
        }

        // ------------------------------------------------------------ demo F8

        /// <summary>
        /// Tua tới đợt demoWave và dựng sẵn dàn tháp trên các Ô Xây phủ sông nhiều nhất
        /// (cách PlaytestBot chọn ô). Mỗi trận một lần.
        /// </summary>
        void DemoJump()
        {
            var director = MatchDirector.Instance;
            if (demoUsed || director == null) return;
            if (!director.DemoJumpTo(demoWave - 1))
            {
                Notify("DEMO: không tua được lúc này");
                return;
            }
            demoUsed = true;

            int built = BuildDemoTowers(director.Waves);
            if (demoSupplies > 0) EconomySystem.Instance?.Refund(demoSupplies);
            Notify($"DEMO: tua tới đợt {demoWave} · dựng {built} tháp");
            Debug.Log($"[DebugControls] DEMO — tua tới đợt {demoWave}, dựng {built} tháp.");
        }

        int BuildDemoTowers(WaveRunner waves)
        {
            var placer = Object.FindFirstObjectByType<TowerPlacer>();
            var economy = EconomySystem.Instance;
            if (placer == null || waves == null) return 0;

            var catalogue = new Dictionary<string, TowerData>();
            foreach (var t in Resources.FindObjectsOfTypeAll<TowerData>())
                catalogue[t.name.Replace("Tower_", "")] = t;

            var river = new List<Vector3>();
            for (int r = 0; r < waves.RiverRouteCount; r++)
            {
                var route = waves.PickRiverRoute(r);
                if (route == null) continue;
                for (int i = 0; i <= 40; i++) river.Add(route.EvaluatePosition(i / 40f));
            }

            int built = 0;
            foreach (var entry in demoTowers)
            {
                if (!catalogue.TryGetValue(entry.key, out var data)) continue;
                for (int n = 0; n < entry.count; n++)
                {
                    var pad = BestPad(data, river);
                    if (pad == null || !placer.Build(pad, data, free: true)) break;
                    built++;

                    for (int guard = 0; guard < 8; guard++)
                    {
                        var up = pad.Occupant != null ? pad.Occupant.GetComponent<IUpgradeable>() : null;
                        var next = up?.NextUpgrade;
                        if (next == null) break;
                        bool ambush = up is Tower tower && tower.IsAmbush;
                        economy?.Refund(data.Price(next.cost, ambush));   // nâng không tốn của người demo
                        if (placer.Upgrade(pad) == null) break;
                    }
                }
            }
            return built;
        }

        static BuildPad BestPad(TowerData data, List<Vector3> river)
        {
            float cell = GridManager.Instance != null ? GridManager.Instance.CellSize : 1f;
            float range = data.rangeInCells * cell;
            // Doanh trại: tầm là bán kính tập kết — cần sát sông.
            if (data.kind == TowerKind.Barracks) range = Mathf.Max(range, 4f * cell);
            float r2 = range * range;

            BuildPad best = null;
            int bestScore = 0;
            foreach (var pad in BuildPad.Active)
            {
                if (pad == null || !pad.IsFree || !pad.AvailableFor(data)) continue;
                var p = pad.AnchorPosition;
                int score = 0;
                foreach (var q in river)
                {
                    float dx = q.x - p.x, dz = q.z - p.z;
                    if (dx * dx + dz * dz <= r2) score++;
                }
                if (score > bestScore) { bestScore = score; best = pad; }
            }
            return best;
        }

        void Notify(string text)
        {
            notice = text;
            noticeUntil = Time.unscaledTime + 3f;
        }

        void OnGUI()
        {
            if (Time.unscaledTime > noticeUntil) return;
            var style = new GUIStyle(GUI.skin.box) { fontSize = 20, alignment = TextAnchor.MiddleCenter };
            GUI.Box(new Rect(Screen.width * 0.5f - 220f, 24f, 440f, 40f), notice, style);
        }

        // ------------------------------------------------------------ phím thử

        void SetScale(float scale)
        {
            GameSpeed.SetSpeed(scale);
            Debug.Log($"[DebugControls] Tốc độ ×{scale}");
        }

        void Report()
        {
            var director = MatchDirector.Instance;
            var economy = EconomySystem.Instance;
            var tide = TideSystem.Instance;
            var runner = director != null ? director.Waves : null;

            Debug.Log(
                $"Trận: {(director != null ? director.State.ToString() : "-")} | " +
                $"Quân lương: {(economy != null ? economy.Supplies : 0)} | " +
                $"Lá cờ: {(economy != null ? economy.Flags : 0)} | " +
                $"Wave: {(runner != null ? runner.CurrentWaveIndex + 1 : 0)}/{(runner != null ? runner.WaveCount : 0)} | " +
                $"Triều: {(tide != null ? tide.NormalizedLevel.ToString("F2") : "-")} " +
                $"({(tide != null ? tide.Phase.ToString() : "-")}) | " +
                $"Nước kiệt sau: {(director != null ? director.SecondsUntilLowWater.ToString("F0") : "-")}s | " +
                $"Địch sống: {EnemyRegistry.Active.Count} | " +
                $"Quân ta: {AllyRegistry.Active.Count}");
        }

        void OnDisable()
        {
            if (devKeys) GameSpeed.Reset();
        }
    }
}
