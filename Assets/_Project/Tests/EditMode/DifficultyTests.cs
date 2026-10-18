using BachDang.Core;
using NUnit.Framework;

namespace BachDang.Tests
{
    /// <summary>
    /// Độ khó: Thường phải đúng bằng số liệu gốc (hệ số 1), Dễ nới tay, Khó siết lại.
    /// Đọc/ghi PlayerPrefs thật nên luôn trả lại mức người chơi đang chọn.
    /// </summary>
    public sealed class DifficultyTests
    {
        Difficulty saved;

        [SetUp]
        public void SetUp() => saved = DifficultySettings.Current;

        [TearDown]
        public void TearDown() => DifficultySettings.Current = saved;

        [Test]
        public void Normal_LeavesBalanceUntouched()
        {
            DifficultySettings.Current = Difficulty.Normal;
            Assert.AreEqual(1f, DifficultySettings.EnemyHealth);
            Assert.AreEqual(1f, DifficultySettings.FlagshipHealth);
            Assert.AreEqual(1f, DifficultySettings.Bounty);
            Assert.AreEqual(1f, DifficultySettings.StartingSupplies);
            Assert.AreEqual(1f, DifficultySettings.SpawnSpacing);
        }

        [Test]
        public void Easy_IsKinder_AndHard_IsHarsher()
        {
            DifficultySettings.Current = Difficulty.Easy;
            float easyHp = DifficultySettings.EnemyHealth, easyBounty = DifficultySettings.Bounty;
            DifficultySettings.Current = Difficulty.Hard;
            float hardHp = DifficultySettings.EnemyHealth, hardBounty = DifficultySettings.Bounty;

            Assert.Less(easyHp, 1f);
            Assert.Greater(hardHp, 1f);
            Assert.Greater(easyBounty, 1f);
            Assert.Less(hardBounty, 1f);
        }

        [Test]
        public void Flagship_SwingsLessThanOrdinaryShips()
        {
            DifficultySettings.Current = Difficulty.Hard;
            Assert.Less(DifficultySettings.FlagshipHealth, DifficultySettings.EnemyHealth);
            DifficultySettings.Current = Difficulty.Easy;
            Assert.Greater(DifficultySettings.FlagshipHealth, DifficultySettings.EnemyHealth);
        }

        [Test]
        public void Labels_FollowLanguage()
        {
            var savedLanguage = L.Current;
            try
            {
                L.Current = Language.Vietnamese;
                Assert.AreEqual("Dễ", DifficultySettings.Label(Difficulty.Easy));
                Assert.AreEqual("Thường", DifficultySettings.Label(Difficulty.Normal));
                Assert.AreEqual("Khó", DifficultySettings.Label(Difficulty.Hard));

                L.Current = Language.English;
                Assert.AreEqual("Easy", DifficultySettings.Label(Difficulty.Easy));
                Assert.AreEqual("Hard", DifficultySettings.Label(Difficulty.Hard));
            }
            finally { L.Current = savedLanguage; }
        }
    }
}
