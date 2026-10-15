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
/// T          — gọi NƯỚC RÚT LỚN ngay, không phải chờ hết tám đợt
/// F1         — in trạng thái trận đấu ra Console
/// </summary>
namespace BachDang.Gameplay
{
    public sealed class DebugControls : MonoBehaviour
    {
        [SerializeField] bool enabledInBuild;

        // Menu tạm dừng (Esc) và màn kết thúc đè timeScale = 0 lên trên. Đổi tốc
        // độ lúc ấy là nhả luôn cú dừng của họ — game chạy sau lưng bảng menu.
        static bool SomeoneElsePaused => Time.timeScale == 0f && !GameSpeed.Paused;

        void Awake()
        {
            if (!Application.isEditor && !enabledInBuild) enabled = false;
        }

        void Update()
        {
            var keys = Keyboard.current;
            if (keys == null) return;

            if (keys.f1Key.wasPressedThisFrame) Report();
            if (SomeoneElsePaused) return;

            if (keys.f2Key.wasPressedThisFrame) SetScale(1f);
            if (keys.f3Key.wasPressedThisFrame) SetScale(3f);
            if (keys.f4Key.wasPressedThisFrame) SetScale(8f);
            if (keys.f5Key.wasPressedThisFrame) SetScale(20f);

            if (keys.tKey.wasPressedThisFrame)
            {
                // ForceLowTide() đã hết tác dụng từ khi triều chỉ dập dềnh giữa
                // idleFloor (0.55) và 1: nó đưa nước về 0.55, vẫn TRÊN ngưỡng cọc
                // 0.40, nên bãi cọc không thức dậy và phím này im lặng chẳng làm gì.
                // Thứ cần thử bây giờ là Nước Rút Lớn. Đi qua MatchDirector chứ
                // không gọi thẳng TideSystem, để trận đổi trạng thái và hạm đội
                // quay đầu y như lúc hết lịch thật.
                if (MatchDirector.Instance != null && MatchDirector.Instance.BeginGreatEbb())
                    Debug.Log("[DebugControls] Goi NUOC RUT LON.");
            }
        }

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
                $"Nước rút sau: {(director != null ? director.SecondsUntilGreatEbb.ToString("F0") : "-")}s | " +
                $"Địch sống: {EnemyRegistry.Active.Count} | " +
                $"Quân ta: {AllyRegistry.Active.Count}");
        }

        void OnDisable() => GameSpeed.Reset();
    }
}
