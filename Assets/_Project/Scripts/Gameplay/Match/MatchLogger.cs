using System.IO;
using System.Text;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Ghi diễn biến trận đấu ra file. Bộ đệm Console của Unity hay trễ và
    /// hay mất dòng, nên mọi phép kiểm tự động đọc file này thay vì đọc log.
    ///
    /// Chỉ chạy trong Editor và trong bản build có bật cờ.
    /// </summary>
    public sealed class MatchLogger : MonoBehaviour
    {
        [SerializeField] string fileName = "match-log.txt";

        [Tooltip("Giãn cách giữa hai lần chụp trạng thái, tính bằng giây thực.")]
        [SerializeField] float snapshotInterval = 2f;

        [Tooltip("Đặt tốc độ game ngay khi bắt đầu. 1 = bình thường.")]
        [SerializeField] float autoTimeScale = 1f;

        [Tooltip("Cho phép chạy trong bản build. Để tắt thì nó tự gỡ mình khi không ở Editor.")]
        [SerializeField] bool enabledInBuild;

        string path;
        float nextSnapshot;
        MatchState lastState = MatchState.Preparing;
        int lastWave = -1;
        int lastFlags = -1;

        void Awake()
        {
            // Chú thích trên lớp này vẫn nói "chỉ chạy trong Editor và trong
            // bản build có bật cờ", nhưng trước đây không có cờ nào và không có
            // phép kiểm nào — bản build sẽ ghi file vào thư mục cài đặt và tự
            // đặt lại Time.timeScale sau lưng người chơi.
            if (Application.isEditor || enabledInBuild) return;

            enabled = false;
            Destroy(this);
        }

        void Start()
        {
            // Ghi vao Logs/ cua du an: thu muc nay Unity luon tao san. Ghi hong
            // thi tat log chu khong nem loi — Error Pause se dung ca game lai.
            try
            {
                string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs");
                Directory.CreateDirectory(dir);
                path = Path.Combine(dir, fileName);
                File.WriteAllText(path, "=== BAT DAU TRAN ===\n");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[MatchLogger] Khong ghi duoc file log, bo qua: " + e.Message, this);
                path = null;
            }

            if (autoTimeScale > 0f && !Mathf.Approximately(autoTimeScale, 1f))
            {
                GameSpeed.SetSpeed(autoTimeScale);
                Write("timeScale = " + autoTimeScale);
            }

            var economy = EconomySystem.Instance;
            if (economy != null)
            {
                lastFlags = economy.Flags;
                economy.RewardGranted += (_, amount, note) =>
                    Write("  +" + amount + " quan luong" + (string.IsNullOrEmpty(note) ? "" : " (" + note + ")"));
            }

            var runner = Object.FindFirstObjectByType<WaveRunner>();
            if (runner != null)
                runner.WaveStarted += (index, wave) =>
                    Write("WAVE " + (index + 1) + " bat dau: " + (wave != null ? wave.label : "?"));
        }

        void OnDisable() => GameSpeed.Reset();

        void Update()
        {
            var director = MatchDirector.Instance;
            var economy = EconomySystem.Instance;

            if (director != null && director.State != lastState)
            {
                lastState = director.State;
                Write(">>> TRANG THAI: " + lastState);
            }

            if (economy != null && economy.Flags != lastFlags)
            {
                Write("  LOT LUOI — la co con " + economy.Flags);
                lastFlags = economy.Flags;
            }

            if (Time.realtimeSinceStartup < nextSnapshot) return;
            nextSnapshot = Time.realtimeSinceStartup + snapshotInterval;

            Snapshot(director, economy);
        }

        void Snapshot(MatchDirector director, EconomySystem economy)
        {
            var tide = TideSystem.Instance;
            var runner = director != null ? director.Waves : null;

            var sb = new StringBuilder();
            sb.Append("[t=").Append(Time.time.ToString("F0")).Append("s] ");

            if (runner != null)
            {
                sb.Append("wave ").Append(runner.CurrentWaveIndex + 1)
                  .Append("/").Append(runner.WaveCount);
                if (runner.BuildTimeRemaining > 0.1f)
                    sb.Append(" (xay ").Append(runner.BuildTimeRemaining.ToString("F0")).Append("s)");
            }

            if (economy != null)
                sb.Append(" | luong ").Append(economy.Supplies)
                  .Append(" co ").Append(economy.Flags);

            if (tide != null)
                sb.Append(" | trieu ").Append(tide.NormalizedLevel.ToString("F2"))
                  .Append(" ").Append(tide.Phase)
                  .Append(tide.StakesActive ? " COC-BAT" : "");

            sb.Append(" | dich ").Append(EnemyRegistry.Active.Count);

            if (runner != null && lastWave != runner.CurrentWaveIndex)
                lastWave = runner.CurrentWaveIndex;

            Write(sb.ToString());
        }

        void Write(string line)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { File.AppendAllText(path, line + "\n"); }
            catch { /* file đang bị khoá thì bỏ qua dòng này */ }
        }
    }
}
