using BachDang.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace BachDang.Tests
{
    /// <summary>
    /// Triều rút không tháo chạy (docs/PLAN-NuocRut-KhongThaoChay.md): hạm đội cứ tiến,
    /// nước cạn và cọc làm chậm nhưng không ghim; kỳ hạm tới đài chỉ huy là thua.
    /// Từ 2026-10-23 triều rút DẦN (đợt 6 → 8): mọi hiệu ứng theo độ cạn (severity 0..1).
    /// </summary>
    public sealed class NoRetreatTests
    {
        [Test]
        public void HighWater_DoesNotSlowAnything()
        {
            Assert.AreEqual(1f, EnemyShip.SpeedFactor(false, 0.5f, 1f, 0f, 0.7f, 0.25f), 1e-4f);
            Assert.AreEqual(1f, EnemyShip.SpeedFactor(true, 0.5f, 1f, 0f, 0.7f, 0.25f), 1e-4f,
                "cọc còn chìm thì không giữ chân");
        }

        [Test]
        public void ShallowerWater_SlowsTheWholeRiverMore()
        {
            float half = EnemyShip.SpeedFactor(false, 0.5f, 1f, 0.5f, 0.7f, 0.25f);
            float dry = EnemyShip.SpeedFactor(false, 0.5f, 1f, 1f, 0.7f, 0.25f);
            Assert.AreEqual(0.85f, half, 1e-4f);
            Assert.AreEqual(0.7f, dry, 1e-4f);
            Assert.Less(dry, half);
        }

        [Test]
        public void Stakes_SlowMoreAsTheTideFalls_ButNeverPin()
        {
            float early = EnemyShip.SpeedFactor(true, 0.5f, 1f, 0.3f, 0.7f, 0.25f);
            float late = EnemyShip.SpeedFactor(true, 0.5f, 1f, 1f, 0.7f, 0.25f);
            Assert.Less(late, early, "triều càng rút cọc càng giữ chặt");

            // Kỳ hạm lúc nước kiệt: 0.3 × 0.7 = 0.21 → kẹp lên sàn 0.25.
            float flagship = EnemyShip.SpeedFactor(true, 0.3f, 1f, 1f, 0.7f, 0.25f);
            Assert.AreEqual(0.25f, flagship, 1e-4f, "sàn tốc độ giữ thuyền luôn tiến");
        }

        /// <summary>
        /// Luật 2026-10-26 (noHealth, mặc định): cọc dọc đường chỉ làm chậm kỳ hạm — nó chỉ
        /// mắc thật ở Ô Nước Kiệt (IsWrecked), nên bị cọc cào qua chưa làm nó hở sườn.
        /// </summary>
        [Test]
        public void Flagship_NoHealth_StakesOnTheWay_DoNotExposeIt()
        {
            var go = new GameObject("flagship");
            var flagship = go.AddComponent<Flagship>();
            var ship = go.GetComponent<EnemyShip>();
            Assert.IsTrue(flagship.NoHealth);
            ship.Trapped = true;
            Assert.AreEqual(1f, flagship.StakeVulnerability, 1e-4f, "chưa tới Ô Nước Kiệt thì chưa mắc cọc");
            Object.DestroyImmediate(go);
        }

        /// <summary>Luật cũ (noHealth tắt): cọc xé lần đầu là mắc cọc, cọc xé gấp bội.</summary>
        [Test]
        public void Flagship_WithHealth_TakesExtraStakeDamage_OnlyOnceTrapped()
        {
            var go = new GameObject("flagship");
            var flagship = go.AddComponent<Flagship>();
            typeof(Flagship).GetField("noHealth", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(flagship, false);
            var ship = go.GetComponent<EnemyShip>();
            Assert.AreEqual(1f, flagship.StakeVulnerability, 1e-4f);

            ship.Trapped = true;
            Assert.Greater(flagship.StakeVulnerability, 1f, "mắc cọc: cọc xé kỳ hạm gấp bội");
            Object.DestroyImmediate(go);
        }

        [Test]
        public void Flagship_ReachingTheCommandPost_IsReportedOnce()
        {
            var go = new GameObject("flagship");
            var flagship = go.AddComponent<Flagship>();
            int calls = 0;
            void OnBreached(Flagship _) => calls++;
            Flagship.Breached += OnBreached;
            try
            {
                flagship.NotifyBreached();
                flagship.NotifyBreached();
                Assert.IsTrue(flagship.HasBreached);
                Assert.AreEqual(1, calls);
            }
            finally
            {
                Flagship.Breached -= OnBreached;
                Object.DestroyImmediate(go);
            }
        }
    }
}
