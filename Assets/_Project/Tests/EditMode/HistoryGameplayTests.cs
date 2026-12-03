using System.Reflection;
using BachDang.Core;
using BachDang.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace BachDang.Tests
{
    /// <summary>
    /// Luật của bản "gameplay bám sử" (docs/PLAN-Gameplay-BamSu-TD.md):
    /// con nước 3 hồi theo lịch đợt, giá phục binh, sao theo "quá nửa chết đuối".
    /// </summary>
    public sealed class HistoryGameplayTests
    {
        GameObject host;
        WaveRunner runner;
        TideProfile profile;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("test runner");
            runner = host.AddComponent<WaveRunner>();
            profile = ScriptableObject.CreateInstance<TideProfile>();

            // 4 đợt, mỗi đợt 10 s xây + 40 s đánh: hồi 1 = đợt 0–1, hồi 2 = đợt 2, hồi 3 = đợt 3.
            var waves = new[] { Wave(1, 0.8f), Wave(1, 0.9f), Wave(2, 1f), Wave(3, 0.3f) };
            typeof(WaveRunner).GetField("waves", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(runner, waves);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(profile);
        }

        static WaveData Wave(int act, float tideAtEnd)
        {
            var w = ScriptableObject.CreateInstance<WaveData>();
            w.act = act;
            w.buildTime = 10f;
            w.phaseSeconds = 40f;
            w.tideAtEnd = tideAtEnd;
            return w;
        }

        void SetClock(float t) =>
            typeof(WaveRunner).GetField("clock", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(runner, t);

        [TestCase(0f, 1, 0f)]
        [TestCase(50f, 1, 0.5f)]
        [TestCase(99f, 1, 0.99f)]
        [TestCase(100f, 2, 0f)]
        [TestCase(125f, 2, 0.5f)]
        [TestCase(175f, 3, 0.5f)]
        [TestCase(500f, 3, 1f)]
        public void ActAt_FollowsWaveSchedule(float time, int act, float progress)
        {
            int got = runner.ActAt(time, out float p);
            Assert.AreEqual(act, got);
            Assert.AreEqual(progress, p, 0.01f);
        }

        [Test]
        public void ScriptedTide_FollowsEachWavesTideAtEnd()
        {
            // Đợt 0–2 giữ nước cao (0,8 → 0,9 → 1), đợt 3 rút xuống 0,3 — như đợt 6–8 thật.
            SetClock(0f);
            Assert.AreEqual(profile.floodStartLevel, runner.ScriptedTideLevel(profile), 0.001f);
            SetClock(49.9f);
            Assert.AreEqual(0.8f, runner.ScriptedTideLevel(profile), 0.01f);
            SetClock(99.9f);
            Assert.AreEqual(0.9f, runner.ScriptedTideLevel(profile), 0.01f);
            SetClock(149.9f);
            Assert.AreEqual(1f, runner.ScriptedTideLevel(profile), 0.01f);
            SetClock(175f);
            Assert.AreEqual(0.65f, runner.ScriptedTideLevel(profile), 0.01f, "giữa đợt rút: nửa đường (SmoothStep)");
            SetClock(199.9f);
            Assert.AreEqual(0.3f, runner.ScriptedTideLevel(profile), 0.01f);
        }

        [Test]
        public void ScriptedTide_NeverWakesStakesBeforeTheTideTurns()
        {
            for (float t = 0f; t <= 150f; t += 2.5f)
            {
                SetClock(t);
                Assert.Greater(runner.ScriptedTideLevel(profile), profile.stakeThreshold, "t=" + t);
            }
        }

        [Test]
        public void AmbushPrice_IsDiscounted_AndNeverFree()
        {
            var data = ScriptableObject.CreateInstance<TowerData>();
            data.ambushCostScale = 0.65f;
            Assert.AreEqual(90, data.Price(90, false));
            Assert.AreEqual(59, data.Price(90, true));
            Assert.AreEqual(1, data.Price(1, true));
            Object.DestroyImmediate(data);
        }

        [Test]
        public void AmbushTower_FiresFromTheStart_AndStrikesOnlyAfterTheSignal()
        {
            var go = new GameObject("tower");
            var tower = go.AddComponent<Tower>();
            tower.MakeAmbush();
            Assert.IsTrue(tower.IsAmbush);
            Assert.IsFalse(tower.Concealed, "phục binh không còn nấp — bắn ngay khi dựng");
            Assert.IsFalse(tower.AmbushStruck, "chưa tới triều rút thì chưa phục kích");
            Object.DestroyImmediate(go);
        }

        [Test]
        public void AmbushPrice_DefaultsToNoDiscount()
        {
            var data = ScriptableObject.CreateInstance<TowerData>();
            Assert.AreEqual(90, data.Price(90, true));
            Object.DestroyImmediate(data);
        }

        [TestCase(true, 20, 20, true, 3)]
        [TestCase(true, 20, 20, false, 2)]
        [TestCase(true, 17, 20, true, 3)]
        [TestCase(true, 16, 20, true, 2)]
        [TestCase(true, 10, 20, true, 2)]
        [TestCase(true, 9, 20, true, 1)]
        [TestCase(false, 20, 20, true, 0)]
        public void Stars_NeedHalfTheTrappedFleetDrowned(bool won, int flags, int starting, bool drownedHalf, int expected)
        {
            Assert.AreEqual(expected, ScoreStore.StarsFor(won, flags, starting, drownedHalf));
        }
    }
}
