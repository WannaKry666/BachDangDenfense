using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    public enum ImpactKind
    {
        ArrowHit,     // mũi tên cắm vào mạn thuyền: vài tia lửa, vụn gỗ
        StoneHit,     // đạn đá nổ: bụi, mảnh vỡ tung toé
        StakeStrike,  // cọc đâm thủng thân: gỗ văng lên, nước bắn trắng
        WaterSplash   // rơi xuống nước: cột nước
    }

    /// <summary>
    /// Hiệu ứng va chạm cho cả trận: đạn trúng, cọc đâm, quân lệnh lan ra.
    ///
    /// Trước đây mọi cú bắn đều im lặng về mặt hình ảnh — thanh máu tụt là dấu
    /// hiệu duy nhất cho biết có gì vừa xảy ra. Cọc Bạch Đằng, thứ cả trận đấu
    /// chờ đợi, xé thuyền mà không có một giọt nước nào bắn lên.
    ///
    /// Dựng bằng code như ShipVfx, không cần asset. Mỗi loại có một pool hạt
    /// cố định; hết chỗ thì lấy lại cái cũ nhất thay vì dựng thêm, để một đợt
    /// tám máy bắn đá cùng nổ không làm tụt khung hình.
    /// </summary>
    public sealed class ImpactVfx : MonoBehaviour
    {
        const int PoolPerKind = 16;

        static ImpactVfx instance;

        readonly Dictionary<ImpactKind, List<ParticleSystem>> pools = new();
        readonly Dictionary<ImpactKind, int> cursor = new();
        readonly List<Pulse> pulses = new();

        struct Pulse
        {
            public GroundRing Ring;
            public float Age, Life, From, To;
            public Color Color;
        }

        static ImpactVfx Get()
        {
            if (instance != null) return instance;
            if (!Application.isPlaying) return null;

            var go = new GameObject("Hieu Ung Va Cham");
            instance = go.AddComponent<ImpactVfx>();
            return instance;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        /// <summary>Phát một hiệu ứng va chạm tại một điểm.</summary>
        public static void Play(ImpactKind kind, Vector3 position)
        {
            var host = Get();
            if (host == null) return;

            var ps = host.Next(kind);
            ps.transform.position = position;
            ps.Clear(true);
            ps.Play(true);

            GameAudio.Play(kind switch
            {
                ImpactKind.ArrowHit => Sfx.ArrowHit,
                ImpactKind.StoneHit => Sfx.StoneHit,
                ImpactKind.StakeStrike => Sfx.StakeStrike,
                _ => Sfx.Splash
            });
        }

        /// <summary>
        /// Vòng sáng lan ra trên mặt đất — quân lệnh vừa rơi xuống chỗ này.
        /// Bán kính là vùng tác dụng thật của quân lệnh, nên người chơi thấy
        /// luôn nó phủ tới đâu.
        /// </summary>
        public static void CastPulse(Vector3 centre, float radius, Color color)
        {
            var host = Get();
            if (host == null || radius <= 0f) return;

            var ring = GroundRing.Create("Vong Quan Lenh", null);
            ring.transform.position = centre;
            ring.transform.SetParent(host.transform, true);

            host.pulses.Add(new Pulse
            {
                Ring = ring,
                Age = 0f,
                Life = 0.9f,
                From = radius * 0.25f,
                To = radius,
                Color = color
            });
        }

        void Update()
        {
            for (int i = pulses.Count - 1; i >= 0; i--)
            {
                var p = pulses[i];
                p.Age += Time.unscaledDeltaTime;

                if (p.Ring == null || p.Age >= p.Life)
                {
                    if (p.Ring != null) Destroy(p.Ring.gameObject);
                    pulses.RemoveAt(i);
                    continue;
                }

                float t = p.Age / p.Life;
                float eased = 1f - (1f - t) * (1f - t);
                float r = Mathf.Lerp(p.From, p.To, eased);

                var c = p.Color;
                c.a *= 1f - t;

                // Bề dày thu dần theo thời gian: sóng mỏng đi khi lan xa.
                p.Ring.Show(r, Mathf.Lerp(0.9f, 0.25f, t), c);
                pulses[i] = p;
            }
        }

        ParticleSystem Next(ImpactKind kind)
        {
            if (!pools.TryGetValue(kind, out var list))
            {
                list = new List<ParticleSystem>(PoolPerKind);
                pools[kind] = list;
                cursor[kind] = 0;
            }

            // Còn cái nào rảnh thì dùng.
            for (int i = 0; i < list.Count; i++)
                if (!list[i].IsAlive(true)) return list[i];

            if (list.Count < PoolPerKind)
            {
                var made = Build(kind);
                list.Add(made);
                return made;
            }

            // Hết chỗ: lấy lại cái cũ nhất theo vòng.
            int index = cursor[kind];
            cursor[kind] = (index + 1) % list.Count;
            return list[index];
        }

        ParticleSystem Build(ImpactKind kind)
        {
            var go = new GameObject("VFX " + kind);
            go.transform.SetParent(transform, false);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.2f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 48;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            switch (kind)
            {
                case ImpactKind.ArrowHit:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(1f, 0.78f, 0.35f), new Color(0.55f, 0.40f, 0.25f));
                    main.gravityModifier = 1f;
                    emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 9) });
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.15f;
                    renderer.sharedMaterial = Spark;
                    break;

                case ImpactKind.StoneHit:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(0.62f, 0.55f, 0.46f), new Color(0.40f, 0.34f, 0.27f));
                    main.gravityModifier = 0.7f;
                    emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 20) });
                    shape.shapeType = ParticleSystemShapeType.Hemisphere;
                    shape.radius = 0.6f;
                    shape.rotation = new Vector3(-90f, 0f, 0f);
                    renderer.sharedMaterial = Dust;
                    break;

                case ImpactKind.StakeStrike:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 6.5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.35f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(0.92f, 0.96f, 1f), new Color(0.45f, 0.33f, 0.20f));
                    main.gravityModifier = 1.6f;
                    emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
                    shape.shapeType = ParticleSystemShapeType.Cone;
                    shape.angle = 28f;
                    shape.radius = 0.5f;
                    shape.rotation = new Vector3(-90f, 0f, 0f);
                    renderer.sharedMaterial = Splash;
                    break;

                case ImpactKind.WaterSplash:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.8f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(0.95f, 0.98f, 1f), new Color(0.70f, 0.82f, 0.88f));
                    main.gravityModifier = 1.8f;
                    emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 16) });
                    shape.shapeType = ParticleSystemShapeType.Cone;
                    shape.angle = 14f;
                    shape.radius = 0.3f;
                    shape.rotation = new Vector3(-90f, 0f, 0f);
                    renderer.sharedMaterial = Splash;
                    break;
            }

            return ps;
        }

        static Material spark, dust, splash;

        static Material Spark => spark != null ? spark
            : spark = VfxMaterials.Particle(new Color(1f, 0.75f, 0.4f), additive: true);

        static Material Dust => dust != null ? dust
            : dust = VfxMaterials.Particle(new Color(1f, 1f, 1f, 0.85f), additive: false);

        static Material Splash => splash != null ? splash
            : splash = VfxMaterials.Particle(new Color(1f, 1f, 1f, 0.9f), additive: false);
    }
}
