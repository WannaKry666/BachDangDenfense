using BachDang.Core;
using NUnit.Framework;
using UnityEngine;

namespace BachDang.Tests
{
    /// <summary>Luật sát thương của Health: giáp, kháng lửa, sàn máu, hệ số nhận đòn.</summary>
    public sealed class HealthTests
    {
        GameObject go;
        Health health;

        [SetUp]
        public void SetUp()
        {
            go = new GameObject("health-test");
            health = go.AddComponent<Health>();
            health.Configure(100f, 5f, 0.5f);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(go);

        [Test]
        public void Arrow_IsReducedByArmor()
        {
            health.TakeDamage(new DamagePacket(20f, DamageType.Arrow));
            Assert.AreEqual(85f, health.Current, 0.001f);
        }

        [Test]
        public void PierceAndImpact_IgnoreArmor()
        {
            health.TakeDamage(new DamagePacket(20f, DamageType.Pierce));
            health.TakeDamage(new DamagePacket(20f, DamageType.Impact));
            Assert.AreEqual(60f, health.Current, 0.001f);
        }

        [Test]
        public void Fire_AppliesResistanceThenArmor()
        {
            // 20 × (1 − 0.5) − 5 = 5
            health.TakeDamage(new DamagePacket(20f, DamageType.Fire));
            Assert.AreEqual(95f, health.Current, 0.001f);
        }

        [Test]
        public void ArmoredHit_StillDealsMinimumDamage()
        {
            health.TakeDamage(new DamagePacket(1f, DamageType.Arrow));
            Assert.AreEqual(99f, health.Current, 0.001f);
        }

        [Test]
        public void ContinuousSlice_SkipsArmorAndMinimum()
        {
            health.TakeDamage(new DamagePacket(0.2f, DamageType.Arrow, null, continuous: true));
            Assert.AreEqual(99.8f, health.Current, 0.001f);
        }

        [Test]
        public void Floor_KeepsTargetAlive()
        {
            health.Floor = 1f;
            health.TakeDamage(new DamagePacket(500f, DamageType.Impact));
            Assert.AreEqual(1f, health.Current, 0.001f);
            Assert.IsTrue(health.IsAlive);
        }

        [Test]
        public void DamageScale_MultipliesIncomingDamage()
        {
            health.DamageScale = 0.5f;
            health.TakeDamage(new DamagePacket(20f, DamageType.Impact));
            Assert.AreEqual(90f, health.Current, 0.001f);
        }

        [Test]
        public void Died_FiresOnceAtZero()
        {
            int deaths = 0;
            health.Died += _ => deaths++;
            health.TakeDamage(new DamagePacket(500f, DamageType.Impact));
            health.TakeDamage(new DamagePacket(500f, DamageType.Impact));
            Assert.AreEqual(1, deaths);
            Assert.IsFalse(health.IsAlive);
        }

        [Test]
        public void SetMaxHealth_KeepsRatio()
        {
            health.TakeDamage(new DamagePacket(50f, DamageType.Impact));
            health.SetMaxHealth(200f);
            Assert.AreEqual(100f, health.Current, 0.001f);
        }

        [Test]
        public void SetNormalized_NeverKills()
        {
            health.SetNormalized(0f);
            Assert.IsTrue(health.IsAlive);
        }
    }
}
