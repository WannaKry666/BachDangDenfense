using System.Collections;
using System.Collections.Generic;
using BachDang.Core;
using BachDang.DevTools;
using BachDang.Gameplay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BachDang.Tests
{
    /// <summary>
    /// Đánh trọn ván bằng PlaytestBot ở ×4 và khẳng định kết cục — lưới an toàn cho mọi lần
    /// chỉnh cân bằng (docs/TIEN-DO.md mục 24). Mỗi ván ~2–3 phút giờ thật.
    ///
    /// Thắng ghi kỷ lục vào PlayerPrefs (ScoreStore), nên SetUp chụp và TearDown trả lại
    /// mọi khoá của game. Editor mặc định Play từ MainMenu (Editor/PlayFromMainMenu) — thứ
    /// đó cướp lần vào Play của trình chạy test, nên tắt nó trong lúc chạy.
    /// </summary>
    [Category("Slow")]
    public sealed class MatchOutcomeTests : IPrebuildSetup, IPostBuildCleanup
    {
        const string Scene = "BachDang_Prototype";
        const float Speed = 4f;
        const float RealTimeout = 600f;

        static readonly string[] Bases = { "BachDang.BestFlags", "BachDang.FurthestWave", "BachDang.BestStars" };
        static readonly string[] Plain = { "BachDang.WaveCount", "BachDang.StartingFlags", "BachDang.TutorialDone", "BachDang.Difficulty" };
        readonly Dictionary<string, int?> saved = new();

        // ---- trước/sau khi trình chạy test vào Play (chạy trong Editor) ----

        public void Setup()
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene = null;
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            // Trả lại đúng như Editor/PlayFromMainMenu đặt khi bật.
            if (UnityEditor.EditorPrefs.GetBool("BachDang.PlayFromMainMenu", true))
                foreach (var s in UnityEditor.EditorBuildSettings.scenes)
                {
                    if (!s.enabled) continue;
                    UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene =
                        UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(s.path);
                    break;
                }
#endif
        }

        static IEnumerable<string> AllKeys()
        {
            foreach (var b in Bases)
            {
                yield return b;
                yield return b + "." + Difficulty.Easy;
                yield return b + "." + Difficulty.Hard;
            }
            foreach (var k in Plain) yield return k;
        }

        [SetUp]
        public void SnapshotPrefs()
        {
            saved.Clear();
            foreach (var k in AllKeys()) saved[k] = PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null;
        }

        [TearDown]
        public void RestorePrefs()
        {
            GameSpeed.Reset();
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            PlaytestBot.Headless = false;
            FlagshipSinkCinematic.AutoSkip = false;
            foreach (var kv in saved)
            {
                if (kv.Value.HasValue) PlayerPrefs.SetInt(kv.Key, kv.Value.Value);
                else PlayerPrefs.DeleteKey(kv.Key);
            }
            PlayerPrefs.Save();
        }

        IEnumerator Play(string strategy, Difficulty difficulty = Difficulty.Normal)
        {
            DifficultySettings.Current = difficulty;
            yield return SceneManager.LoadSceneAsync(Scene);
            yield return null;
            Assert.IsNotNull(MatchDirector.Instance, "scene trận không có MatchDirector");

            // Không hình: cùng bước thời gian như ×4 nhưng không chờ đồng hồ thật.
            PlaytestBot.Headless = true;
            PlaytestBot.Launch(strategy, Speed, "test-" + strategy + "-" + difficulty);
            float started = Time.realtimeSinceStartup;
            yield return new WaitUntil(() =>
                (PlaytestBot.Instance != null && PlaytestBot.Instance.Finished)
                || Time.realtimeSinceStartup - started > RealTimeout);
            Assert.IsTrue(PlaytestBot.Instance.Finished, strategy + ": ván không kết thúc trong " + RealTimeout + " s");
            Debug.Log($"[MatchOutcomeTests] {strategy}/{difficulty}: {PlaytestBot.Instance.Result} cờ={PlaytestBot.Instance.FlagsLeft} đợt={PlaytestBot.Instance.WaveReached} cọc giết={PlaytestBot.Instance.StakeKills}/{PlaytestBot.Instance.Kills}");
        }

        [UnityTest, Timeout(700000)]
        public IEnumerator Balanced_Wins()
        {
            yield return Play("balanced");
            Assert.AreEqual("Won", PlaytestBot.Instance.Result);
            Assert.GreaterOrEqual(PlaytestBot.Instance.FlagsLeft, 12);
        }

        /// <summary>
        /// Người mới (ô xây đại, xây chậm, không dùng quân lệnh) ở mức Thường: mục tiêu đã chốt
        /// (25/10) là thắng sát hoặc thua chừng 1/3 số ván — nên không đòi thắng, chỉ đòi không
        /// vỡ sớm: thắng, hoặc trụ được tới hồi cuối (đợt 7).
        /// Đo 27/10: thắng còn 16 · 4 · 10 cờ, một ván thua ở đợt 7.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Novice_HoldsToLateGame()
        {
            yield return Play("novice");
            if (PlaytestBot.Instance.Result != "Won")
                Assert.GreaterOrEqual(PlaytestBot.Instance.WaveReached, 7, "mức Thường quá khó với người mới: vỡ trước hồi cuối");
        }

        /// <summary>Mức Khó: chơi giỏi vẫn thắng.</summary>
        [UnityTest, Timeout(700000)]
        public IEnumerator Hard_BalancedWins()
        {
            yield return Play("balanced", Difficulty.Hard);
            Assert.AreEqual("Won", PlaytestBot.Instance.Result);
        }

        /// <summary>
        /// Bãi cọc cắm sẵn (2026-10-27): không ai bấm gì, trận vẫn tự có cọc ở Ô Nước Kiệt, phim
        /// đóng cọc chiếu xong (ở đây bỏ qua) thì triều lên và vào hồi I.
        /// </summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator PrePlanted_LowWaterCellStaked_AndWavesStart()
        {
            DifficultySettings.Current = Difficulty.Normal;
            StakeCinematic.AutoSkip = true;
            try
            {
                yield return SceneManager.LoadSceneAsync(Scene);
                var director = MatchDirector.Instance;
                float started = Time.realtimeSinceStartup;
                while (director.State != MatchState.Running && Time.realtimeSinceStartup - started < 30f)
                    yield return null;
                Assert.Greater(StakeField.Existing.Count, 0, "bãi cọc không được cắm sẵn");
                Assert.IsTrue(director.LowWaterCellStaked(), "Ô Nước Kiệt không có cọc");
                Assert.AreEqual(MatchState.Running, director.State, "triều không tự lên sau phim đóng cọc");
            }
            finally
            {
                StakeCinematic.AutoSkip = false;
            }
        }

        /// <summary>
        /// Kỳ hạm không chết được (2026-10-26): tháp bắn chỉ trầy xước, máu không xuống dưới sàn
        /// trước khi bị áp mạn, quân ta không chặn được trước Ô Nước Kiệt; ván thắng đi đúng chuỗi
        /// mắc cọc ở ô → nước kiệt → áp mạn → phim chìm.
        /// </summary>
        [UnityTest, Timeout(700000)]
        public IEnumerator Balanced_WinsThroughLowWaterCell()
        {
            bool wrecked = false, sinking = false, everHurt = false, everBlocked = false;
            float lowestBeforeWreck = 1f;
            float wreckProgress = -1f;
            System.Action<Flagship> onWreck = f => { wrecked = true; wreckProgress = f.Ship.PathProgress; };
            System.Action<Flagship> onSink = _ => sinking = true;
            Flagship.Wrecked += onWreck;
            Flagship.Sinking += onSink;
            try
            {
                DifficultySettings.Current = Difficulty.Normal;
                yield return SceneManager.LoadSceneAsync(Scene);
                yield return null;
                PlaytestBot.Headless = true;
                PlaytestBot.Launch("balanced", Speed, "test-nohealth");
                float started = Time.realtimeSinceStartup;
                while (!(PlaytestBot.Instance != null && PlaytestBot.Instance.Finished)
                       && Time.realtimeSinceStartup - started < RealTimeout)
                {
                    foreach (var f in Flagship.Active)
                    {
                        if (f == null || f.Ship == null || !f.Ship.IsAlive || f.IsSinking) continue;
                        if (f.Ship.Health.Normalized < 0.999f) everHurt = true;
                        if (!f.IsWrecked) lowestBeforeWreck = Mathf.Min(lowestBeforeWreck, f.Ship.Health.Normalized);
                        if (!f.IsWrecked && f.Ship.IsEngaged) everBlocked = true;
                    }
                    yield return null;
                }
                Assert.AreEqual("Won", PlaytestBot.Instance.Result);
                Assert.IsTrue(wrecked, "kỳ hạm không mắc cọc ở Ô Nước Kiệt");
                Assert.IsTrue(sinking, "không có phim chìm");
                Assert.IsTrue(everHurt, "tháp bắn kỳ hạm mà thanh máu không tụt chút nào");
                Assert.GreaterOrEqual(lowestBeforeWreck, 0.59f, "kỳ hạm tụt dưới sàn trầy xước trước khi mắc cọc");
                Assert.IsFalse(everBlocked, "quân ta chặn được kỳ hạm trước Ô Nước Kiệt");
                var runner = MatchDirector.Instance.Waves;
                Assert.GreaterOrEqual(wreckProgress, runner.LowWaterProgress - 0.01f, "mắc cọc trước khi tới Ô Nước Kiệt");
            }
            finally
            {
                Flagship.Wrecked -= onWreck;
                Flagship.Sinking -= onSink;
            }
        }

        [UnityTest, Timeout(700000)]
        public IEnumerator Minimal_LosesEarly()
        {
            yield return Play("minimal");
            Assert.AreEqual("Lost", PlaytestBot.Instance.Result);
            Assert.Less(PlaytestBot.Instance.WaveReached, 5);
        }

        /// <summary>Phim khiêu chiến xong, 3 thuyền dụ địch nhập doanh trại tặng sẵn chứ không biến mất.</summary>
        [UnityTest, Timeout(400000)]
        public IEnumerator StarterBarracks_HasThreeBoatsAfterLure()
        {
            DifficultySettings.Current = Difficulty.Normal;
            yield return SceneManager.LoadSceneAsync(Scene);
            yield return null;
            PlaytestBot.Headless = true;
            PlaytestBot.Launch("balanced", Speed, "test-starter");
            float started = Time.realtimeSinceStartup;
            yield return new WaitUntil(() =>
                (LureCinematic.Current != null && LureCinematic.Current.Done)
                || Time.realtimeSinceStartup - started > 300f);
            Assert.IsNotNull(LureCinematic.Current, "không có phim khiêu chiến");
            Assert.IsTrue(LureCinematic.Current.Done, "phim khiêu chiến không kết thúc");

            var starter = StarterBarracks.Current;
            Assert.IsNotNull(starter, "không có doanh trại tặng sẵn");
            Assert.IsNotNull(starter.Barracks);
            int alive = 0;
            foreach (var u in starter.Barracks.Units) if (u != null) alive++;
            Assert.AreEqual(starter.Barracks.SlotCount, alive, "thuyền dụ địch không về đủ doanh trại");
        }

        [UnityTest, Timeout(700000)]
        public IEnumerator AfterWin_WorldFrozen()
        {
            yield return Play("balanced");
            Assume.That(PlaytestBot.Instance.Result, Is.EqualTo("Won"));

            var eco = EconomySystem.Instance;
            var tide = TideSystem.Instance;
            int supplies = eco.Supplies, flags = eco.Flags;
            float level = tide.NormalizedLevel;

            // Thứ gì đó bật lại timeScale sau màn tổng kết (bot từng làm vậy): thế giới vẫn đứng yên.
            Time.timeScale = 4f;
            yield return new WaitForSecondsRealtime(10f);

            Assert.AreEqual(supplies, eco.Supplies, "quân lương còn cộng sau khi thắng");
            Assert.AreEqual(flags, eco.Flags);
            Assert.AreEqual(level, tide.NormalizedLevel, 1e-4f, "con nước còn chạy sau khi thắng");

            var placer = Object.FindFirstObjectByType<TowerPlacer>();
            BuildPad free = null;
            foreach (var p in BuildPad.Active) if (p.IsFree) { free = p; break; }
            var data = Resources.FindObjectsOfTypeAll<TowerData>();
            if (free != null && data.Length > 0)
                Assert.IsFalse(placer.Build(free, data[0]), "vẫn xây được tháp sau khi thắng");
        }
    }
}
