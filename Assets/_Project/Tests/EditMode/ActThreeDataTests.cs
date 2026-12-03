using BachDang.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BachDang.Tests
{
    /// <summary>
    /// Dữ liệu lịch trận (bản 2026-10-23): giá trị nằm trong ASSET chứ không trong code.
    /// Đổi mặc định trong code mà asset còn lưu giá trị cũ là bẫy đã cắn năm lần
    /// (docs/TIEN-DO.md mục 16).
    /// </summary>
    public sealed class ActThreeDataTests
    {
        const string WaveDir = "Assets/_Project/Data/Waves/";
        const string FlagshipPath = "Assets/_Project/Prefabs/Enemies/KyHamHoangThao.prefab";

        static WaveData Wave(int n) => AssetDatabase.LoadAssetAtPath<WaveData>(WaveDir + "Wave0" + n + ".asset");

        static bool IsFlagship(WaveGroup g) =>
            g.enemy != null && g.enemy.prefab != null && g.enemy.prefab.GetComponent<Flagship>() != null;

        [Test]
        public void OpeningWaves_OneMouthAtATime()
        {
            foreach (var g in Wave(1).groups) Assert.AreEqual(RiverMouth.Lower, g.mouth, "đợt 1 đi luồng dưới");
            foreach (var g in Wave(2).groups) Assert.AreEqual(RiverMouth.Upper, g.mouth, "đợt 2 đi luồng trên");
            foreach (var g in Wave(3).groups) Assert.AreEqual(RiverMouth.Any, g.mouth, "đợt 3 trộn");
        }

        [Test]
        public void Tide_HoldsHigh_ThenFallsFromWaveSix()
        {
            for (int n = 1; n <= 5; n++)
                Assert.Greater(Wave(n).tideAtEnd, 0.66f, "đợt " + n + ": cọc còn chìm");
            Assert.Less(Wave(6).tideAtEnd, Wave(5).tideAtEnd, "triều bắt đầu rút ở đợt 6");
            Assert.Less(Wave(7).tideAtEnd, Wave(6).tideAtEnd);
            Assert.Less(Wave(8).tideAtEnd, 0.1f, "đợt 8 nước kiệt");
            Assert.IsTrue(Wave(8).tideFollowsFlagship, "đợt 8 kiệt theo tiến độ kỳ hạm");
        }

        [Test]
        public void Wave8_LoopsUntilTheFlagshipSinks_AndItSailsLast()
        {
            var wave = Wave(8);
            Assert.IsTrue(wave.isBossWave);
            Assert.IsTrue(wave.loopUntilFlagshipDown);
            float flagshipDelay = -1f, latestOther = 0f;
            foreach (var g in wave.groups)
            {
                if (IsFlagship(g)) flagshipDelay = g.startDelay;
                else latestOther = Mathf.Max(latestOther, g.startDelay);
            }
            Assert.GreaterOrEqual(flagshipDelay, latestOther, "kỳ hạm phải vào sông sau cùng");
        }

        [Test]
        public void EachStage_StrongerAndMoreNumerous()
        {
            int prevCount = 0;
            float prevHealth = 0f, prevDamage = 0f;
            for (int n = 1; n <= 8; n++)
            {
                var wave = Wave(n);
                int count = 0;
                foreach (var g in wave.groups) if (!IsFlagship(g)) count += g.count;
                // Đợt 4 cố ý hạ máu (1,15 → 1,05, cân bằng 2026-10-25, TIEN-DO mục 31): đợt đầu hồi II
                // đã đông hơn hẳn, giữ máu cao thì novice vỡ ngay đợt 4. Từ đợt 5 lại tăng dần.
                if (n != 4) Assert.GreaterOrEqual(wave.healthScale, prevHealth, "đợt " + n + ": máu không giảm");
                Assert.GreaterOrEqual(wave.damageScale, prevDamage, "đợt " + n + ": sát thương không giảm");
                if (n > 1 && n != 3) Assert.Greater(count, prevCount, "đợt " + n + ": đông hơn đợt trước");
                prevCount = count;
                prevHealth = wave.healthScale;
                prevDamage = wave.damageScale;
            }
            Assert.Greater(Wave(8).healthScale, Wave(1).healthScale);
        }

        [Test]
        public void Wave8_DrainsToPlantingLevel()
        {
            Assert.IsTrue(Wave(8).tideToPlantingLevel, "đợt 8 nước kiệt như lúc cắm cọc");
        }

        [Test]
        public void BigShips_ShootTowers()
        {
            foreach (var n in new[] { "LauThuyen", "ThuyenBocDa", "KyHamHoangThao" })
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Enemies/" + n + ".prefab");
                Assert.IsNotNull(go.GetComponent<ShipGunner>(), n + " phải bắn được tháp");
            }
        }

        [Test]
        public void Flagship_SinksByTheNewRule()
        {
            var flagship = AssetDatabase.LoadAssetAtPath<GameObject>(FlagshipPath).GetComponent<Flagship>();
            Assert.IsFalse(flagship.captureMode, "luật đánh chìm, không bắt sống");
        }
    }
}
