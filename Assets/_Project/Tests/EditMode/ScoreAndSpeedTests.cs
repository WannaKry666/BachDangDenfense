using BachDang.Core;
using NUnit.Framework;
using UnityEngine;

namespace BachDang.Tests
{
    /// <summary>Sao theo cờ còn lại, và GameSpeed giữ timeScale khớp lựa chọn người chơi.</summary>
    public sealed class ScoreAndSpeedTests
    {
        [TestCase(false, 20, 20, 0)]
        [TestCase(true, 0, 20, 0)]
        [TestCase(true, 20, 20, 3)]
        [TestCase(true, 16, 20, 3)]
        [TestCase(true, 15, 20, 2)]
        [TestCase(true, 10, 20, 2)]
        [TestCase(true, 9, 20, 1)]
        [TestCase(true, 1, 20, 1)]
        public void StarsFor_FollowsFlagRatio(bool won, int flags, int starting, int expected)
        {
            Assert.AreEqual(expected, ScoreStore.StarsFor(won, flags, starting));
        }

        [TearDown]
        public void TearDown() => GameSpeed.Reset();

        [Test]
        public void Pause_ZeroesTimeScale_AndResumeRestoresSpeed()
        {
            GameSpeed.SetSpeed(2f);
            GameSpeed.SetPaused(true);
            Assert.AreEqual(0f, Time.timeScale);

            GameSpeed.SetPaused(false);
            Assert.AreEqual(2f, Time.timeScale);
        }

        [Test]
        public void SetSpeed_ClearsPause()
        {
            GameSpeed.SetPaused(true);
            GameSpeed.SetSpeed(1f);
            Assert.IsFalse(GameSpeed.Paused);
            Assert.AreEqual(1f, Time.timeScale);
        }
    }
}
