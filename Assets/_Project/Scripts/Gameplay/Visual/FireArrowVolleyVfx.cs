using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Mưa tên lửa của Hỏa công — phục binh trên bờ bắn loạt tên rơi xuống
    /// khúc sông, rồi biển lửa (<see cref="WaterFireVfx"/>) mới bùng.
    ///
    /// Trước đây lửa mọc ngay dưới con trỏ, không có gì báo trước. Loạt tên cho
    /// người chơi thấy lửa từ đâu tới, và nửa giây chờ tên rơi làm cú đốt có nhịp.
    ///
    /// Tên bay thẳng từ phía phục binh (tháp gần nhất, không có thì phía camera)
    /// tới các điểm ngẫu nhiên trên mặt nước trong vùng. Mỗi mũi là một hạt
    /// Stretched Billboard (FireArrow_Streak), chạm nước thì toé tia lửa.
    /// </summary>
    public sealed class FireArrowVolleyVfx : MonoBehaviour
    {
        /// <summary>Thời gian từ lúc ra lệnh tới khi loạt tên chính chạm nước.</summary>
        public const float Travel = 0.85f;

        const float Flight = 0.7f;
        const float LaunchSpread = Travel - Flight;   // mũi đầu bắn lúc 0, mũi cuối lúc này
        const float Height = 14f;
        const float Reach = 12f;

        static Material arrowMaterial, sparkMaterial;
        static Texture2D streak;
        static bool textureLoaded;

        ParticleSystem arrows, sparks;
        Vector3[] targets;
        float[] launches;
        bool[] fired, landed;
        Vector3 from;
        float age;

        /// <summary>
        /// Bắn một loạt tên vào vùng tròn bán kính <paramref name="radius"/>
        /// quanh <paramref name="centre"/>. Trả về số giây tới lúc tên chạm nước
        /// — để biển lửa và sát thương chờ đúng nhịp. Ngoài Play thì trả về 0.
        /// </summary>
        public static float Spawn(Vector3 centre, float radius)
        {
            if (!Application.isPlaying || radius <= 0f) return 0f;

            var go = new GameObject("Mua Ten Lua");
            go.transform.position = centre;
            go.AddComponent<FireArrowVolleyVfx>().Build(centre, radius);
            return Travel;
        }

        void Build(Vector3 centre, float radius)
        {
            LoadTexture();

            var tide = TideSystem.Instance;
            float waterY = tide != null ? tide.WaterY : centre.y;

            // Hướng phục binh: tháp gần nhất, nếu không có thì từ phía camera.
            Vector3 dir = Vector3.zero;
            float best = float.MaxValue;
            var towers = TowerRegistry.Active;
            for (int i = 0; i < towers.Count; i++)
            {
                if (towers[i] == null) continue;
                Vector3 d = towers[i].transform.position - centre;
                d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; dir = d; }
            }
            var cam = Camera.main;
            if (dir.sqrMagnitude < 0.01f && cam != null) { dir = cam.transform.position - centre; dir.y = 0f; }
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.back;
            dir.Normalize();
            from = new Vector3(centre.x, waterY, centre.z) + dir * Reach + Vector3.up * Height;

            int count = Mathf.Clamp(24 + (int)(radius * radius * 1.2f), 30, 70);
            targets = new Vector3[count];
            launches = new float[count];
            fired = new bool[count];
            landed = new bool[count];
            for (int i = 0; i < count; i++)
            {
                Vector2 o = Random.insideUnitCircle * radius;
                targets[i] = new Vector3(centre.x + o.x, waterY + 0.1f, centre.z + o.y);
                launches[i] = Random.Range(0f, LaunchSpread);
            }

            // ---- tên ----
            arrows = MakeSystem("Ten", count);
            {
                var main = arrows.main;
                main.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.42f);
                main.startColor = Color.white;

                var renderer = arrows.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = ArrowMaterial;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.1f;
                renderer.lengthScale = 2.2f;
            }

            // ---- tia lửa lúc chạm nước ----
            sparks = MakeSystem("Toe Lua", count * 8);
            {
                var main = sparks.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1f, 0.92f, 0.55f), new Color(1f, 0.5f, 0.15f));
                main.gravityModifier = 1.2f;

                var col = sparks.colorOverLifetime;
                col.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.35f, 0.1f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                col.color = gradient;

                var renderer = sparks.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = SparkMaterial;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.05f;
                renderer.lengthScale = 1.5f;
            }
        }

        ParticleSystem MakeSystem(string name, int maxParticles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.startSpeed = 0f;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play(true);
            return ps;
        }

        void Update()
        {
            age += Time.deltaTime;

            int splashes = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                if (!fired[i] && age >= launches[i])
                {
                    fired[i] = true;
                    // Tên toả ra một chút quanh chỗ phục binh, không bay từ một điểm.
                    Vector3 start = from + Random.insideUnitSphere * 2.5f;
                    arrows.Emit(new ParticleSystem.EmitParams
                    {
                        applyShapeToPosition = false,
                        position = start,
                        velocity = (targets[i] - start) / Flight,
                        startLifetime = Flight
                    }, 1);
                }

                if (fired[i] && !landed[i] && age >= launches[i] + Flight)
                {
                    landed[i] = true;
                    sparks.Emit(new ParticleSystem.EmitParams
                    {
                        applyShapeToPosition = false,
                        position = targets[i],
                        velocity = Vector3.up * 3f
                    }, 1);
                    for (int k = 0; k < 5; k++)
                        sparks.Emit(new ParticleSystem.EmitParams
                        {
                            applyShapeToPosition = false,
                            position = targets[i],
                            velocity = new Vector3(Random.Range(-2f, 2f), Random.Range(2f, 4.5f), Random.Range(-2f, 2f))
                        }, 1);
                    // Vài cột nước có tiếng — cả loạt đều kêu thì ồn.
                    if (splashes < 1 && Random.value < 0.08f)
                    {
                        splashes++;
                        ImpactVfx.Play(ImpactKind.WaterSplash, targets[i]);
                    }
                }
            }

            if (age >= Travel + 1f) Destroy(gameObject);
        }

        static void LoadTexture()
        {
            if (textureLoaded) return;
            textureLoaded = true;
            streak = Resources.Load<Texture2D>("VFX/FireArrow_Streak");
            if (streak != null) streak.wrapMode = TextureWrapMode.Clamp;
        }

        static Material ArrowMaterial
        {
            get
            {
                if (arrowMaterial != null) return arrowMaterial;
                arrowMaterial = VfxMaterials.Particle(Color.white, additive: true);
                if (streak != null)
                {
                    arrowMaterial.SetTexture("_BaseMap", streak);
                    arrowMaterial.SetTexture("_MainTex", streak);
                }
                return arrowMaterial;
            }
        }

        static Material SparkMaterial => sparkMaterial != null ? sparkMaterial
            : sparkMaterial = VfxMaterials.Particle(new Color(1f, 0.8f, 0.4f), additive: true);
    }
}
