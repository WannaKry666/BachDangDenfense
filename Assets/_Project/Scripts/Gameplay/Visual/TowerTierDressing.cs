using System.Collections.Generic;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Ngoại hình công trình theo bậc nâng cấp — nâng cấp phải NHÌN THẤY được.
    ///
    /// Con trực tiếp tên "Bac 1", "Bac 2", ... (EnvTierBuilder dựng sẵn trong
    /// prefab) chỉ hiện khi bậc nâng cấp ≥ số đó. Phong cách hoành tráng kiểu
    /// Dynasty Warriors nhưng mang dấu ấn Việt thời Ngô Quyền: cờ đỏ và cờ soái
    /// vàng in mặt trống đồng Đông Sơn, lò lửa, cuối cùng là hào quang lửa vàng.
    ///
    /// Lúc lên bậc: nhóm mới hiện ra bằng một nhịp "bật" (phóng từ 0 lên hơi
    /// quá cỡ rồi về) và một chùm tia lửa vàng + vòng sáng loang ra chân tháp.
    /// Con tên "Lua" (vị trí lò lửa) tự sinh lửa + ánh sáng lúc chạy.
    ///
    /// Đọc bậc qua IUpgradeable (Tower, Barracks) — không cần sửa luồng nâng cấp.
    /// </summary>
    public sealed class TowerTierDressing : MonoBehaviour
    {
        [Tooltip("Tâm hiệu ứng lên bậc, theo toạ độ gốc công trình.")]
        public Vector3 burstCentre = new(0f, 2f, 0f);
        public float burstRadius = 2.5f;

        IUpgradeable source;
        readonly List<(int tier, Transform group, Vector3 scale)> groups = new();
        int shownLevel = -1;
        readonly List<(Transform t, float start)> popping = new();

        void Awake()
        {
            source = GetComponent<IUpgradeable>();
            foreach (Transform c in transform)
            {
                if (!c.name.StartsWith("Bac ")) continue;
                if (!int.TryParse(c.name.Substring(4), out int tier)) continue;
                groups.Add((tier, c, c.localScale));
                foreach (var fire in c.GetComponentsInChildren<Transform>(true))
                    if (fire.name == "Lua") MakeFire(fire);
                    else if (fire.name == "Hao Quang") MakeAura(fire);
                c.gameObject.SetActive(false);
            }
        }

        void Start()
        {
            int level = source != null ? source.UpgradeLevel : 0;
            Apply(level, animate: false);
            // Nâng cấp kiểu "đổi hình" (cung → nỏ liên châu) tạo công trình mới
            // đã ở sẵn bậc cao: vẫn cho nổ một chùm để người chơi thấy vừa nâng.
            if (level > 0 && Application.isPlaying && Time.timeSinceLevelLoad > 1f) Burst(level);
        }

        void Update()
        {
            int level = source != null ? source.UpgradeLevel : 0;
            if (level != shownLevel) Apply(level, animate: true);

            for (int i = popping.Count - 1; i >= 0; i--)
            {
                var (t, start) = popping[i];
                if (t == null) { popping.RemoveAt(i); continue; }
                float x = (Time.time - start) / 0.55f;
                var baseScale = Base(t);
                if (x >= 1f) { t.localScale = baseScale; popping.RemoveAt(i); continue; }
                // Bật: 0 → 1,18 → 1, có hãm cho khỏi nảy nhảy nhót.
                float s = x < 0.6f ? Mathf.SmoothStep(0f, 1.18f, x / 0.6f) : Mathf.Lerp(1.18f, 1f, Mathf.SmoothStep(0f, 1f, (x - 0.6f) / 0.4f));
                t.localScale = baseScale * s;
            }
        }

        Vector3 Base(Transform t)
        {
            foreach (var g in groups) if (g.group == t) return g.scale;
            return Vector3.one;
        }

        void Apply(int level, bool animate)
        {
            bool grew = level > shownLevel && shownLevel >= 0;
            foreach (var (tier, group, scale) in groups)
            {
                bool on = level >= tier;
                if (on && !group.gameObject.activeSelf)
                {
                    group.gameObject.SetActive(true);
                    if (animate && grew) { group.localScale = Vector3.zero; popping.Add((group, Time.time)); }
                }
                else if (!on && group.gameObject.activeSelf) group.gameObject.SetActive(false);
            }
            if (animate && grew) Burst(level);
            shownLevel = level;
        }

        // ------------------------------------------------------------ hiệu ứng

        // VfxMaterials.Particle tạo Material mới mỗi lần gọi, không ai huỷ: mỗi lần lên bậc
        // (và mỗi tháp bậc cao) rò một vật liệu. Dùng chung một cái cho mỗi loại hiệu ứng —
        // chỉ gán sharedMaterial, không ai sửa màu sau đó. Kiểm null mỗi lần: UnloadUnusedAssets
        // có thể huỷ vật liệu tạo lúc chạy mà biến tĩnh vẫn trỏ tới.
        static Material sparkMaterial, ringMaterial, fireMaterial, auraMaterial;

        static Material Cached(ref Material slot, Color color)
        {
            if (slot == null) slot = VfxMaterials.Particle(color, additive: true);
            return slot;
        }

        void Burst(int level)
        {
            var centre = transform.TransformPoint(burstCentre);
            var go = new GameObject("Hieu Ung Len Bac");
            go.transform.position = centre;

            // Tia lửa vàng bắn tung lên rồi rơi.
            var sparks = go.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.duration = 1f; main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 7f + level);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.35f), new Color(1f, 0.45f, 0.1f));
            main.gravityModifier = 0.9f;
            main.maxParticles = 200;
            var em = sparks.emission; em.rateOverTime = 0; em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(50 + level * 25)) });
            var sh = sparks.shape; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.4f;
            var col = sparks.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var r = sparks.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Cached(ref sparkMaterial, new Color(1f, 0.8f, 0.4f));
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.06f; r.lengthScale = 1.5f;
            sparks.Play();

            // Vòng sáng loang ra chân công trình.
            var ringGo = new GameObject("Vong");
            ringGo.transform.SetParent(go.transform, false);
            ringGo.transform.position = transform.position + Vector3.up * 0.15f;
            var ring = ringGo.AddComponent<ParticleSystem>();
            ring.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var rm = ring.main;
            rm.duration = 0.6f; rm.loop = false; rm.startLifetime = 0.6f; rm.startSpeed = 0f;
            rm.startSize = burstRadius * 2.4f; rm.startColor = new Color(1f, 0.75f, 0.3f, 0.8f);
            rm.startRotation3D = false;
            var re = ring.emission; re.rateOverTime = 0; re.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            var rs = ring.shape; rs.enabled = false;
            var rsz = ring.sizeOverLifetime; rsz.enabled = true; rsz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.2f, 1, 1.2f));
            var rc = ring.colorOverLifetime; rc.enabled = true;
            var rg = new Gradient();
            rg.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                       new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            rc.color = rg;
            var rr = ring.GetComponent<ParticleSystemRenderer>();
            rr.sharedMaterial = Cached(ref ringMaterial, new Color(1f, 0.8f, 0.45f));
            rr.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            ring.Play();

            // Loé sáng ngắn.
            var flash = go.AddComponent<Light>();
            flash.type = LightType.Point; flash.color = new Color(1f, 0.75f, 0.4f); flash.range = burstRadius * 3f; flash.intensity = 4f;
            go.AddComponent<FadeLight>().duration = 0.5f;

            Destroy(go, 2f);
        }

        static void MakeFire(Transform at)
        {
            var ps = at.gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.6f, 0.15f), new Color(1f, 0.3f, 0.05f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;
            var em = ps.emission; em.rateOverTime = 40f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.12f; sh.rotation = new Vector3(-90, 0, 0);
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0.1f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.9f, 0.5f), 0f), new GradientColorKey(new Color(0.8f, 0.2f, 0.05f), 1f) },
                      new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Cached(ref fireMaterial, new Color(1f, 0.6f, 0.2f));
            ps.Play();

            var light = at.gameObject.AddComponent<Light>();
            light.type = LightType.Point; light.color = new Color(1f, 0.6f, 0.25f); light.range = 5f; light.intensity = 2.4f;
            light.shadows = LightShadows.None;
            at.gameObject.AddComponent<FlickerLight>();
        }

        /// <summary>Bậc cao nhất: tàn lửa vàng bay lên quanh chân công trình, như hào quang tướng.</summary>
        static void MakeAura(Transform at)
        {
            var ps = at.gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            float r = Mathf.Max(0.5f, at.localScale.x);
            at.localScale = Vector3.one;
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.55f, 0.15f));
            main.gravityModifier = -0.08f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 80;
            var em = ps.emission; em.rateOverTime = 18f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = r; sh.radiusThickness = 0.15f; sh.rotation = new Vector3(-90, 0, 0);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.4f; noise.frequency = 0.6f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.9f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = Cached(ref auraMaterial, new Color(1f, 0.75f, 0.35f));
            ps.Play();
        }

        sealed class FadeLight : MonoBehaviour
        {
            public float duration = 0.5f;
            Light l; float start, i0;
            void Start() { l = GetComponent<Light>(); start = Time.time; i0 = l.intensity; }
            void Update() { if (l) l.intensity = i0 * Mathf.Clamp01(1f - (Time.time - start) / duration); }
        }

        sealed class FlickerLight : MonoBehaviour
        {
            Light l; float i0, seed;
            void Start() { l = GetComponent<Light>(); i0 = l.intensity; seed = Random.value * 10f; }
            void Update() { if (l) l.intensity = i0 * (0.75f + 0.35f * Mathf.PerlinNoise(Time.time * 6f, seed)); }
        }
    }
}
