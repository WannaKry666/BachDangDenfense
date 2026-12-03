using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Loạt vò lửa của Hỏa công — máy phóng (<see cref="FireLauncher"/>) ném
    /// mấy vò dầu đang cháy theo đường vồng cao xuống khúc sông; vò vỡ trên mặt
    /// nước thì biển lửa (<see cref="WaterFireVfx"/>) mới bùng.
    ///
    /// Vò bay thật theo đường parabol, xoay lộn, kéo vệt lửa và khói — từ camera
    /// TD nhìn ra ngay lửa từ đâu tới. Vò giữa rơi đúng tâm vùng, các vò còn lại
    /// toả quanh. Không có máy phóng trong cảnh thì Hỏa công lùi về mưa tên
    /// (<see cref="FireArrowVolleyVfx"/>).
    /// </summary>
    public sealed class FirePotVolleyVfx : MonoBehaviour
    {
        const float Gravity = 22f;          // nặng hơn thật cho đường vồng gọn, không lơ lửng
        const float MinFlight = 1.1f;
        const float MaxFlight = 2.4f;
        const float SpeedForFlight = 26f;   // m/s ngang — quãng xa bay lâu hơn
        const float LaunchSpread = 0.12f;

        static Material fireMaterial, smokeMaterial, burstMaterial;

        sealed class Pot
        {
            public Transform body;
            public ParticleSystem trail;
            public Vector3 from, velocity, target, spin;
            public float launch, flight;
            public bool flying, landed;
        }

        Pot[] pots;
        ParticleSystem burst;
        float age;

        /// <summary>
        /// Ném <paramref name="count"/> vò từ <paramref name="from"/> vào vùng tròn
        /// quanh <paramref name="centre"/>, sau <paramref name="delay"/> giây (lúc
        /// cần máy vung lên). Trả về số giây tới khi vò giữa chạm nước.
        /// </summary>
        public static float Spawn(GameObject potPrefab, Vector3 from, Vector3 centre, float radius, int count, float delay)
        {
            if (!Application.isPlaying || potPrefab == null) return 0f;

            var go = new GameObject("Vo Lua Bay");
            var vfx = go.AddComponent<FirePotVolleyVfx>();
            return vfx.Build(potPrefab, from, centre, radius, Mathf.Max(1, count), delay);
        }

        float Build(GameObject potPrefab, Vector3 from, Vector3 centre, float radius, int count, float delay)
        {
            var tide = TideSystem.Instance;
            float waterY = tide != null ? tide.WaterY : centre.y;

            Vector3 flat = centre - from; flat.y = 0f;
            float flight = Mathf.Clamp(flat.magnitude / SpeedForFlight, MinFlight, MaxFlight);

            pots = new Pot[count];
            for (int i = 0; i < count; i++)
            {
                // Vò đầu vào đúng tâm; các vò sau toả đều quanh, lệch ngẫu nhiên.
                Vector2 o = i == 0 ? Vector2.zero
                    : (Vector2)(Quaternion.Euler(0, 0, 360f * i / (count - 1) + Random.Range(-20f, 20f)) * Vector2.right)
                      * radius * Random.Range(0.4f, 0.75f);
                var target = new Vector3(centre.x + o.x, waterY + 0.1f, centre.z + o.y);
                var start = from + Random.insideUnitSphere * 0.4f;
                float t = flight * Random.Range(0.94f, 1.06f);
                if (i == 0) t = flight;

                var p = new Pot
                {
                    from = start,
                    target = target,
                    flight = t,
                    launch = delay + (i == 0 ? 0f : Random.Range(0f, LaunchSpread)),
                    // v0 sao cho p(t) = from + v0·t − ½g·t² chạm đúng đích.
                    velocity = (target - start) / t + 0.5f * Gravity * t * Vector3.up,
                    spin = Random.onUnitSphere * Random.Range(200f, 420f)
                };

                p.body = Instantiate(potPrefab, transform).transform;
                p.body.gameObject.SetActive(false);
                p.trail = MakeTrail(p.body);
                pots[i] = p;
            }

            burst = MakeBurst();
            return pots[0].launch + pots[0].flight;
        }

        void Update()
        {
            age += Time.deltaTime;
            bool alive = false;

            foreach (var p in pots)
            {
                if (p.landed) continue;
                alive = true;
                float t = age - p.launch;
                if (t < 0f) continue;

                if (!p.flying)
                {
                    p.flying = true;
                    p.body.gameObject.SetActive(true);
                    p.trail.Play(true);
                }

                if (t >= p.flight) { Land(p); continue; }

                p.body.position = p.from + p.velocity * t + 0.5f * Gravity * t * t * Vector3.down;
                p.body.Rotate(p.spin * Time.deltaTime, Space.World);
            }

            // Chờ khói vệt và lửa toé tan hết rồi mới huỷ.
            if (!alive && burst.particleCount == 0) Destroy(gameObject);
        }

        void Land(Pot p)
        {
            p.landed = true;
            p.body.gameObject.SetActive(false);
            // Vệt khói còn bay tiếp: tách khỏi vò, ngừng phát, để hạt tự tàn.
            p.trail.transform.SetParent(transform, true);
            p.trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int k = 0; k < 22; k++)
            {
                emit.position = p.target + new Vector3(Random.Range(-0.4f, 0.4f), 0.1f, Random.Range(-0.4f, 0.4f));
                emit.velocity = new Vector3(Random.Range(-3.5f, 3.5f), Random.Range(3f, 8f), Random.Range(-3.5f, 3.5f));
                emit.startSize = Random.Range(0.4f, 1.1f);
                burst.Emit(emit, 1);
            }
            if (p == pots[0]) ImpactVfx.Play(ImpactKind.WaterSplash, p.target);
        }

        // ------------------------------------------------------------ hạt

        ParticleSystem MakeTrail(Transform pot)
        {
            var go = new GameObject("Vet Lua");
            go.transform.SetParent(pot, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.45f), new Color(1f, 0.45f, 0.12f));

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 4f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.2f;

            Fade(ps, Color.white, new Color(0.3f, 0.25f, 0.2f), shrink: true);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = FireMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Khói đen theo sau — nhìn từ xa vẫn thấy đường bay.
            var smokeGo = new GameObject("Vet Khoi");
            smokeGo.transform.SetParent(go.transform, false);
            var smoke = smokeGo.AddComponent<ParticleSystem>();
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var sm = smoke.main;
            sm.loop = true;
            sm.playOnAwake = false;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            sm.maxParticles = 200;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            sm.startSpeed = 0f;
            sm.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            sm.startColor = new ParticleSystem.MinMaxGradient(new Color(0.12f, 0.1f, 0.09f, 0.55f), new Color(0.25f, 0.22f, 0.2f, 0.4f));
            var se = smoke.emission;
            se.rateOverTime = 0f;
            se.rateOverDistance = 2.5f;
            var size = smoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2f));
            Fade(smoke, Color.white, Color.white, shrink: false);
            var sr = smokeGo.GetComponent<ParticleSystemRenderer>();
            sr.sharedMaterial = SmokeMaterial;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        ParticleSystem MakeBurst()
        {
            var go = new GameObject("Lua Toe");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.5f), new Color(1f, 0.4f, 0.1f));
            main.gravityModifier = 1.4f;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;

            Fade(ps, Color.white, new Color(1f, 0.3f, 0.1f), shrink: true);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = BurstMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play(true);
            return ps;
        }

        static void Fade(ParticleSystem ps, Color start, Color end, bool shrink)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;

            if (!shrink) return;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
        }

        static Material FireMaterial => fireMaterial != null ? fireMaterial
            : fireMaterial = VfxMaterials.Particle(new Color(1f, 0.75f, 0.35f), additive: true);

        static Material BurstMaterial => burstMaterial != null ? burstMaterial
            : burstMaterial = VfxMaterials.Particle(new Color(1f, 0.8f, 0.45f), additive: true);

        static Material SmokeMaterial => smokeMaterial != null ? smokeMaterial
            : smokeMaterial = VfxMaterials.Particle(Color.white, additive: false);
    }
}
