using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Hào quang trên một tháp đang được Trống thúc quân dồn nhịp bắn.
    ///
    /// Trống phủ cả bản đồ, nên phải nhìn từng tháp mới biết tháp nào đang
    /// được buff và còn bao lâu. Ba lớp:
    ///  · quầng vàng (Drum_Aura) trên đỉnh tháp, luôn quay về camera, đập theo nhịp trống;
    ///  · vòng sóng nhỏ dưới chân tháp, toả ra mỗi nhịp;
    ///  · bụi vàng bay lên quanh thân tháp.
    /// Ba giây cuối nhịp đập thưa và mờ dần — báo trống sắp tắt.
    ///
    /// Gọi <see cref="Attach"/> lần nữa trên cùng tháp chỉ gia hạn, không chồng hiệu ứng.
    /// </summary>
    public sealed class DrumRallyAura : MonoBehaviour
    {
        public const float BeatPeriod = 0.6f;
        const float FadeSeconds = 0.5f;
        const float WarnSeconds = 3f;

        Transform halo, ripple;
        Material haloMaterial, rippleMaterial;
        ParticleSystem motes;
        float height = 3f;
        float footprint = 2f;
        float remaining;
        float age;

        /// <summary>Gắn (hoặc gia hạn) hào quang lên tháp — hay lên chính cái trống trận.</summary>
        public static void Attach(Component tower, float duration)
        {
            if (!Application.isPlaying || tower == null || duration <= 0f) return;

            var aura = tower.GetComponentInChildren<DrumRallyAura>();
            if (aura == null)
            {
                var go = new GameObject("Hao Quang Trong");
                go.transform.SetParent(tower.transform, false);
                aura = go.AddComponent<DrumRallyAura>();
                aura.Build(tower);
            }
            // Trống lệch nhau một chút từ tháp này qua tháp khác — đập cùng
            // một nhịp trên khắp bản đồ trông như máy.
            if (aura.remaining <= 0f) aura.age = -Random.Range(0f, 0.15f);
            aura.remaining = Mathf.Max(aura.remaining, duration);
        }

        void Build(Component tower)
        {
            // Đo tháp: đỉnh để treo quầng sáng, bề ngang để vòng sóng ôm vừa chân.
            var renderers = tower.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                // Kẹp lại: vòng tầm bắn hay cờ hiệu con cũng là Renderer, đo vào thì phình to.
                height = Mathf.Clamp(bounds.max.y - tower.transform.position.y, 1.5f, 12f);
                footprint = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z), 1f, 3f);
            }

            haloMaterial = WarDrumVfx.Textured(WarDrumVfx.Gold, WarDrumVfx.Aura);
            halo = WarDrumVfx.Quad("Quang Vang", transform, haloMaterial);
            halo.localPosition = Vector3.up * (height + 0.4f);

            rippleMaterial = WarDrumVfx.Textured(WarDrumVfx.Gold, WarDrumVfx.Shockwave);
            ripple = WarDrumVfx.FlatQuad("Song Chan Thap", transform, rippleMaterial);
            ripple.localPosition = Vector3.up * 0.15f;

            motes = MakeMotes();
        }

        ParticleSystem MakeMotes()
        {
            var go = new GameObject("Bui Vang");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 0.3f;

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.22f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.92f, 0.6f), new Color(1f, 0.7f, 0.25f));

            var emission = ps.emission;
            emission.rateOverTime = 14f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = footprint;
            shape.rotation = new Vector3(90f, 0f, 0f);

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(height * 0.6f, height * 1.1f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = VfxMaterials.Particle(new Color(1f, 0.85f, 0.45f), additive: true);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            ps.Play(true);
            return ps;
        }

        void Update()
        {
            age += Time.deltaTime;
            remaining -= Time.deltaTime;

            if (remaining <= -FadeSeconds) { Destroy(gameObject); return; }

            // Mờ vào lúc mới nổi trống, mờ ra khi hết.
            float strength = Mathf.Clamp01(age / 0.25f) * Mathf.Clamp01(1f + remaining / FadeSeconds);
            if (remaining > 0f && remaining < WarnSeconds)
                strength *= 0.55f + 0.45f * remaining / WarnSeconds;

            var emission = motes.emission;
            emission.enabled = remaining > 0f;

            // Nhịp trống: phồng mạnh rồi xẹp dần trong mỗi chu kỳ.
            float beat = Mathf.Repeat(Mathf.Max(0f, age), BeatPeriod) / BeatPeriod;
            float thump = Mathf.Exp(-beat * 6f);

            float haloSize = footprint * 2.4f * (0.85f + 0.35f * thump);
            halo.localScale = Vector3.one * haloSize;
            var c = WarDrumVfx.Gold;
            c.a *= strength * (0.55f + 0.45f * thump);
            VfxMaterials.SetColor(haloMaterial, c);

            ripple.localScale = Vector3.one * (footprint * 2f * Mathf.Lerp(0.8f, 2.6f, beat));
            var r = WarDrumVfx.Gold;
            r.a *= strength * (1f - beat) * 0.8f;
            VfxMaterials.SetColor(rippleMaterial, r);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null && halo != null) halo.rotation = cam.transform.rotation;
        }

        void OnDestroy()
        {
            if (haloMaterial != null) Destroy(haloMaterial);
            if (rippleMaterial != null) Destroy(rippleMaterial);
            if (motes != null)
            {
                var renderer = motes.GetComponent<ParticleSystemRenderer>();
                if (renderer != null && renderer.sharedMaterial != null) Destroy(renderer.sharedMaterial);
            }
        }
    }
}
