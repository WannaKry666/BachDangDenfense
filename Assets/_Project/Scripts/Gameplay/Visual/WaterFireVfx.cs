using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Biển lửa trên mặt sông — chỗ loạt tên Hỏa công rơi xuống.
    ///
    /// Lửa trên thân thuyền (ShipVfx) chỉ nói chiếc nào đang cháy; nhìn từ
    /// camera TD thì vài đốm lửa lẻ giữa sông rất dễ lẫn. Đây là thứ cho người
    /// chơi thấy NGAY cả vùng mình vừa đốt. Năm lớp, từ dưới lên:
    ///
    ///  · mảng sáng loang lổ trên mặt nước (Fire_WaterGlow), nhấp nháy;
    ///  · lưỡi lửa — flipbook 8x8 khung (Fire_Flipbook), mỗi hạt một pha riêng
    ///    nên cả vùng không liếm lên cùng nhịp;
    ///  · lõi lửa — lưỡi nhỏ hơn, sáng trắng vàng, dồn về giữa vùng;
    ///  · tia lửa kéo vệt bay lên, lượn theo gió;
    ///  · khói đen cuộn cao (Fire_Smoke, 2x2 cụm), để nhìn từ xa vẫn thấy chỗ cháy;
    /// cộng một ngọn đèn hắt ánh lửa lên thân thuyền xung quanh.
    ///
    /// Texture nằm trong Resources/VFX. Thiếu file nào thì lớp đó lùi về chấm
    /// mềm của VfxMaterials — xấu hơn nhưng không vỡ.
    ///
    /// Mặc định chỉ là hình ảnh. Gọi <see cref="Burns"/> thì biển lửa đốt thật:
    /// thuyền địch nào trong vùng lúc lửa còn cháy — kể cả chiếc đi vào sau —
    /// đều bén lửa. Nhờ vậy Hỏa công thả trước vào khúc sông trống vẫn có ích.
    /// Bám theo mực nước để thuỷ triều lên xuống thì lửa vẫn nằm trên mặt sông,
    /// và chỉ mọc trên các ô sông trong vùng — không bò lên bờ.
    /// </summary>
    public sealed class WaterFireVfx : MonoBehaviour
    {
        const float FadeSeconds = 1.5f;
        const float FloatAbove = 0.05f;
        const int FlameTiles = 8;

        static Material flameMaterial, coreMaterial, sparkMaterial, smokeMaterial;
        static Texture2D flameSheet, smokeSheet, waterGlow;
        static bool texturesLoaded;

        ParticleSystem flames, core, sparks, smoke;
        Transform glow;
        MeshRenderer glowRenderer;
        Material glowMaterial;
        Light flicker;

        readonly System.Collections.Generic.List<Vector2> riverCells = new();
        float cellSize = 1f;
        float flameRate, coreRate, sparkRate, smokeRate;
        float flameCarry, coreCarry, sparkCarry, smokeCarry;

        float radius;
        float delay;
        float burn;
        float age;
        bool lit;

        // Đốt thật (tuỳ chọn) — xem Burns().
        const float IgniteInterval = 0.25f;
        float igniteDps, igniteDuration, igniteTimer;
        float strikeDamage;
        Object igniteSource;

        static readonly Color GlowColor = new(1f, 0.62f, 0.32f, 0.85f);

        /// <summary>
        /// Thắp một biển lửa tròn bán kính <paramref name="radius"/> quanh
        /// <paramref name="centre"/>, sau <paramref name="delay"/> giây (để khớp
        /// lúc tên rơi xuống), cháy trong <paramref name="duration"/> giây rồi tàn.
        /// </summary>
        public static WaterFireVfx Spawn(Vector3 centre, float radius, float duration, float delay = 0f)
        {
            if (!Application.isPlaying || radius <= 0f) return null;

            var go = new GameObject("Bien Lua");
            go.transform.position = centre;

            var vfx = go.AddComponent<WaterFireVfx>();
            vfx.radius = radius;
            vfx.burn = Mathf.Max(0.1f, duration);
            vfx.delay = Mathf.Max(0f, delay);
            vfx.Build();
            vfx.SnapToWater();
            vfx.CollectRiverCells();
            return vfx;
        }

        static void LoadTextures()
        {
            if (texturesLoaded) return;
            texturesLoaded = true;

            flameSheet = Resources.Load<Texture2D>("VFX/Fire_Flipbook");
            smokeSheet = Resources.Load<Texture2D>("VFX/Fire_Smoke");
            waterGlow = Resources.Load<Texture2D>("VFX/Fire_WaterGlow");

            // Sheet kẹp mép, không lặp: lặp thì khung này rỉ sang khung bên cạnh.
            if (flameSheet != null) flameSheet.wrapMode = TextureWrapMode.Clamp;
            if (smokeSheet != null) smokeSheet.wrapMode = TextureWrapMode.Clamp;
            if (waterGlow != null) waterGlow.wrapMode = TextureWrapMode.Clamp;
        }

        void Build()
        {
            LoadTextures();
            float area = radius * radius;

            // ---- lưỡi lửa ----
            flames = MakeSystem("Lua", 120 + (int)(area * 2.5f));
            {
                var main = flames.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
                // Rộng và cao bốc riêng: ngọn bè, ngọn mảnh, ngọn vươn cao — không
                // còn là một dãy nón giống hệt nhau.
                main.startSize3D = true;
                main.startSizeX = new ParticleSystem.MinMaxCurve(1.6f, 3.2f);
                main.startSizeY = new ParticleSystem.MinMaxCurve(2.6f, 5.2f);
                main.startSizeZ = new ParticleSystem.MinMaxCurve(1f);
                main.startRotation = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1f, 1f, 1f, 0.95f), new Color(1f, 0.85f, 0.7f, 0.85f));

                flameRate = 0.7f * area + 8f;
                Rise(flames, 0.15f, 0.55f);
                Flipbook(flames, flameSheet, FlameTiles, animate: true);
                Swell(flames, 0.55f, 1f, 0.35f);
                FadeOut(flames, Color.white, new Color(1f, 0.7f, 0.5f));

                var renderer = flames.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = FlameMaterial;
                // Gốc ngọn lửa ở đáy khung: nhấc hạt lên nửa thân để lửa mọc TỪ mặt nước.
                renderer.pivot = new Vector3(0f, 0.45f, 0f);
                renderer.flip = new Vector3(0.5f, 0f, 0f);   // một nửa số ngọn lật ngang
                renderer.sortingFudge = 2f;
            }

            // ---- lõi lửa ----
            core = MakeSystem("Loi Lua", 120);
            {
                var main = core.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
                main.startRotation = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1f, 1f, 0.9f, 0.85f), new Color(1f, 0.9f, 0.6f, 0.7f));

                coreRate = 0.45f * area + 6f;
                Rise(core, 0.2f, 0.6f);
                Flipbook(core, flameSheet, FlameTiles, animate: true);
                Swell(core, 0.7f, 1f, 0.3f);
                FadeOut(core, Color.white, new Color(1f, 0.8f, 0.5f));

                var renderer = core.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = CoreMaterial;
                renderer.pivot = new Vector3(0f, 0.45f, 0f);
                renderer.sortingFudge = 1f;
            }

            // ---- tia lửa ----
            sparks = MakeSystem("Tia Lua", 260);
            {
                var main = sparks.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1f, 0.92f, 0.55f), new Color(1f, 0.5f, 0.15f));
                main.gravityModifier = -0.1f;

                sparkRate = 1.0f * area + 10f;
                Rise(sparks, 2f, 4.5f);

                var noise = sparks.noise;
                noise.enabled = true;
                noise.strength = 1.2f;
                noise.frequency = 0.7f;
                noise.scrollSpeed = 0.6f;

                FadeOut(sparks, Color.white, new Color(1f, 0.35f, 0.1f));

                // Kéo vệt theo hướng bay: chấm tròn đứng yên trông như bụi, có vệt mới ra tia lửa.
                var renderer = sparks.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = SparkMaterial;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.06f;
                renderer.lengthScale = 1.5f;
            }

            // ---- khói ----
            smoke = MakeSystem("Khoi", 160);
            {
                var main = smoke.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(2.4f, 4.4f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.10f, 0.09f, 0.08f, 0.75f), new Color(0.22f, 0.19f, 0.17f, 0.6f));

                smokeRate = 0.45f * area + 5f;
                Rise(smoke, 1.2f, 2.4f);
                Flipbook(smoke, smokeSheet, 2, animate: false);

                var spin = smoke.rotationOverLifetime;
                spin.enabled = true;
                spin.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

                var size = smoke.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.9f));

                FadeOut(smoke, Color.white, Color.white);
                smoke.GetComponent<ParticleSystemRenderer>().sharedMaterial = SmokeMaterial;
            }

            // ---- mảng sáng trên mặt nước ----
            var disc = GameObject.CreatePrimitive(PrimitiveType.Quad);
            disc.name = "Anh Lua";
            Destroy(disc.GetComponent<Collider>());
            glow = disc.transform;
            glow.SetParent(transform, false);
            glow.localRotation = Quaternion.Euler(90f, 0f, 0f);
            glow.localScale = Vector3.one * (radius * 2.5f);

            glowRenderer = disc.GetComponent<MeshRenderer>();
            glowMaterial = Textured(GlowColor, additive: true, waterGlow);
            glowRenderer.sharedMaterial = glowMaterial;
            glowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            glowRenderer.receiveShadows = false;
            glowRenderer.enabled = false;

            // ---- ánh lửa ----
            // Thứ làm cả vùng "sáng lên" chứ không chỉ có hạt bay lơ lửng.
            var lightGo = new GameObject("Anh Sang Lua");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = Vector3.up * 1.5f;
            flicker = lightGo.AddComponent<Light>();
            flicker.type = LightType.Point;
            flicker.color = new Color(1f, 0.55f, 0.2f);
            flicker.range = radius * 2.2f;
            flicker.intensity = 0f;
            flicker.shadows = LightShadows.None;
            flicker.enabled = false;
        }

        ParticleSystem MakeSystem(string name, int maxParticles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;

            // Không tự phát: Update tự rải hạt lên đúng các ô sông (EmitOnWater).
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        /// <summary>
        /// Gom tâm các ô SÔNG nằm trong vùng. Vùng tròn hay trùm lên bờ, mà lửa
        /// trên cỏ trên đá thì sai: bè lửa trôi trên nước chứ không bò lên bờ.
        /// Không có lưới thì để trống — rải khắp đĩa tròn như thường.
        /// </summary>
        void CollectRiverCells()
        {
            riverCells.Clear();
            var grid = GridManager.Instance;
            if (grid == null) return;

            cellSize = grid.CellSize;
            var centreCell = grid.WorldToCell(transform.position);
            int reach = Mathf.CeilToInt(radius / cellSize) + 1;
            float radiusSqr = radius * radius;

            for (int dy = -reach; dy <= reach; dy++)
            for (int dx = -reach; dx <= reach; dx++)
            {
                var cell = new Vector2Int(centreCell.x + dx, centreCell.y + dy);
                if (!grid.InBounds(cell) || grid.GetTile(cell) != TileType.River) continue;

                Vector3 world = grid.CellToWorld(cell);
                Vector2 flat = new(world.x - transform.position.x, world.z - transform.position.z);
                if (flat.sqrMagnitude <= radiusSqr) riverCells.Add(flat);
            }
        }

        /// <summary>Một điểm ngẫu nhiên trên mặt nước, lệch khỏi tâm vùng không quá <paramref name="reach"/>.</summary>
        Vector3 WaterPoint(float reach)
        {
            Vector2 offset = default;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                if (riverCells.Count > 0)
                {
                    var c = riverCells[Random.Range(0, riverCells.Count)];
                    offset = c + new Vector2(Random.Range(-0.5f, 0.5f), Random.Range(-0.5f, 0.5f)) * cellSize;
                }
                else offset = Random.insideUnitCircle * radius;

                if (offset.sqrMagnitude <= reach * reach) break;
            }

            var p = transform.position;
            return new Vector3(p.x + offset.x, p.y, p.z + offset.y);
        }

        void EmitOnWater(ParticleSystem ps, int count, float reach, float lift = 0f)
        {
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                emit.position = WaterPoint(reach) + Vector3.up * lift;
                ps.Emit(emit, 1);
            }
        }

        /// <summary>Phát đều theo nhịp, cộng dồn phần lẻ để tốc độ thấp vẫn ra hạt.</summary>
        void Pump(ParticleSystem ps, float rate, ref float carry, float reach, float lift = 0f)
        {
            carry += rate * Time.deltaTime;
            int count = (int)carry;
            if (count <= 0) return;
            carry -= count;
            EmitOnWater(ps, count, reach, lift);
        }

        /// <summary>Hạt bốc thẳng lên, hơi chao ngang.</summary>
        static void Rise(ParticleSystem ps, float riseMin, float riseMax)
        {
            var main = ps.main;
            main.startSpeed = 0f;

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            velocity.y = new ParticleSystem.MinMaxCurve(riseMin, riseMax);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
        }

        /// <summary>
        /// Chạy flipbook. Lửa: chạy hết sheet trong đời hạt, mỗi hạt bắt đầu
        /// ở một khung ngẫu nhiên. Khói: mỗi hạt chọn một cụm, đứng yên.
        /// </summary>
        static void Flipbook(ParticleSystem ps, Texture2D sheet, int tiles, bool animate)
        {
            if (sheet == null) return;

            var anim = ps.textureSheetAnimation;
            anim.enabled = true;
            anim.mode = ParticleSystemAnimationMode.Grid;
            anim.numTilesX = tiles;
            anim.numTilesY = tiles;
            anim.animation = ParticleSystemAnimationType.WholeSheet;
            anim.frameOverTime = animate
                ? new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f))
                : new ParticleSystem.MinMaxCurve(0f);
            // Khung đầu tính theo tỉ lệ 0..1 của cả sheet, không phải chỉ số khung.
            anim.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            anim.cycleCount = 1;
        }

        /// <summary>Bùng lên rồi co lại: hạt mọc từ nhỏ, lớn nhất ở đoạn đầu, tàn dần.</summary>
        static void Swell(ParticleSystem ps, float start, float peak, float end)
        {
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            var curve = new AnimationCurve(
                new Keyframe(0f, start), new Keyframe(0.3f, peak), new Keyframe(1f, end));
            size.size = new ParticleSystem.MinMaxCurve(1f, curve);
        }

        static void FadeOut(ParticleSystem ps, Color start, Color end)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f),
                        new GradientAlphaKey(0.75f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;
        }

        void Update()
        {
            age += Time.deltaTime;
            SnapToWater();

            if (!lit)
            {
                if (age < delay) return;
                lit = true;
                flames.Play(true);
                core.Play(true);
                sparks.Play(true);
                smoke.Play(true);
                glowRenderer.enabled = true;
                flicker.enabled = true;

                // Bùng một đợt ngay lúc tên rơi xuống, không chờ hạt nhỏ giọt ra.
                EmitOnWater(flames, Mathf.Min(40, 8 + (int)(radius * radius * 0.4f)), radius);
                EmitOnWater(sparks, 40, radius);
                StrikeShips();
            }

            float t = age - delay;
            float end = burn + FadeSeconds;

            if (t < burn)
            {
                IgniteShips();
                Pump(flames, flameRate, ref flameCarry, radius * 0.95f);
                Pump(core, coreRate, ref coreCarry, radius * 0.55f);
                Pump(sparks, sparkRate, ref sparkCarry, radius * 0.85f);
                Pump(smoke, smokeRate, ref smokeCarry, radius * 0.7f, lift: 1.6f);
            }

            // Bùng lên nhanh lúc tên vừa rơi, cháy ổn định, rồi tàn dần.
            float strength = t < 0.25f ? t / 0.25f
                           : t < burn ? 1f
                           : Mathf.Clamp01(1f - (t - burn) / FadeSeconds);
            float flare = t < 0.6f ? Mathf.Lerp(1.6f, 1f, t / 0.6f) : 1f;
            float wobble = 0.8f + 0.2f * Mathf.PerlinNoise(Time.time * 6f, radius);

            var c = GlowColor;
            c.a *= strength * wobble * flare;
            VfxMaterials.SetColor(glowMaterial, c);
            glow.localScale = Vector3.one * (radius * 2.5f * (0.92f + 0.08f * flare));
            glow.localRotation = Quaternion.Euler(90f, t * 4f, 0f);   // xoay chậm cho mảng sáng không đứng im

            flicker.intensity = 3.5f * strength * flare * (0.75f + 0.5f * Mathf.PerlinNoise(Time.time * 9f, 0.3f));

            if (t >= end + 2.5f) Destroy(gameObject);   // chờ khói bay hết
        }

        /// <summary>
        /// Cho biển lửa đốt thật: trong lúc còn cháy, thuyền địch nào trong vùng
        /// cũng bén lửa <paramref name="dps"/>/giây, cháy tiếp
        /// <paramref name="duration"/> giây sau khi ra khỏi vùng.
        /// </summary>
        public WaterFireVfx Burns(float dps, float duration, Object source)
        {
            igniteDps = dps;
            igniteDuration = duration;
            igniteSource = source;
            return this;
        }

        /// <summary>
        /// Gây <paramref name="damage"/> sát thương lửa một lần lên mọi thuyền
        /// địch trong vùng đúng lúc lửa bùng — tức lúc loạt tên rơi xuống.
        /// Dùng cùng nguồn với <see cref="Burns"/>, nên gọi Burns trước.
        /// </summary>
        public WaterFireVfx Strikes(float damage)
        {
            strikeDamage = damage;
            return this;
        }

        void StrikeShips()
        {
            if (strikeDamage <= 0f) return;

            float radiusSqr = radius * radius;
            var centre = transform.position;
            var ships = EnemyRegistry.Active;

            for (int i = ships.Count - 1; i >= 0; i--)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive || ship.Health == null) continue;

                Vector3 flat = ship.transform.position - centre;
                flat.y = 0f;
                if (flat.sqrMagnitude > radiusSqr) continue;

                ship.Health.TakeDamage(new DamagePacket(strikeDamage, DamageType.Fire, igniteSource));
            }
        }

        /// <summary>
        /// Quét theo nhịp chứ không mỗi khung hình. BurningStatus chỉ gia hạn,
        /// không cộng dồn, nên quét lại chiếc đang cháy là vô hại.
        /// </summary>
        void IgniteShips()
        {
            if (igniteDps <= 0f || igniteDuration <= 0f) return;

            igniteTimer -= Time.deltaTime;
            if (igniteTimer > 0f) return;
            igniteTimer = IgniteInterval;

            float radiusSqr = radius * radius;
            var centre = transform.position;
            var ships = EnemyRegistry.Active;

            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;

                Vector3 flat = ship.transform.position - centre;
                flat.y = 0f;
                if (flat.sqrMagnitude > radiusSqr) continue;

                BurningStatus.Apply(ship.gameObject, igniteDps, igniteDuration, igniteSource);
            }
        }

        void SnapToWater()
        {
            var tide = TideSystem.Instance;
            if (tide == null) return;

            var p = transform.position;
            p.y = tide.WaterY + FloatAbove;
            transform.position = p;
        }

        void OnDestroy()
        {
            if (glowMaterial != null) Destroy(glowMaterial);
        }

        /// <summary>Vật liệu hạt của VfxMaterials, thay chấm mềm bằng texture nếu có.</summary>
        static Material Textured(Color color, bool additive, Texture2D texture)
        {
            var material = VfxMaterials.Particle(color, additive);
            if (texture != null)
            {
                material.SetTexture("_BaseMap", texture);
                material.SetTexture("_MainTex", texture);
            }
            return material;
        }

        static Material FlameMaterial => flameMaterial != null ? flameMaterial
            : flameMaterial = Textured(Color.white, additive: true, flameSheet);

        static Material CoreMaterial => coreMaterial != null ? coreMaterial
            : coreMaterial = Textured(Color.white, additive: true, flameSheet);

        static Material SparkMaterial => sparkMaterial != null ? sparkMaterial
            : sparkMaterial = VfxMaterials.Particle(new Color(1f, 0.8f, 0.4f), additive: true);

        static Material SmokeMaterial => smokeMaterial != null ? smokeMaterial
            : smokeMaterial = Textured(new Color(1f, 1f, 1f, 0.85f), additive: false, smokeSheet);
    }
}
