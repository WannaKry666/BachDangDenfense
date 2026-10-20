using System.Collections.Generic;
using System.Linq;
using BachDang.Gameplay.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Dựng môi trường vào cảnh đang mở (BachDang_Prototype).
    ///
    /// Tất cả đồ mới nằm dưới một gốc "Moi Truong" — xoá gốc đó là gỡ sạch.
    /// Đồ cũ chỉ bị ĐỔI chứ không xoá:
    ///  - Dia Hinh: đổi vật liệu sang BachDang/Ground (mesh giữ nguyên).
    ///  - Trang Tri: tắt MeshRenderer của cồn đá và bụi lau cũ (giữ GameObject,
    ///    WalkBlocker và WalkMask đã in sẵn). Hình mới đặt đúng chỗ cũ.
    ///  - Mat Nuoc: thêm một khối nước mở rộng làm con (nâng hạ theo triều cùng).
    /// Không đụng tháp, thuyền, bệ xây, lưới, luồng lạch, bãi cọc.
    ///
    /// Chạy từng bước qua CLI (mỗi bước dưới vài chục giây):
    ///   EnvSceneBuilder.BuildVegetationAssets()
    ///   EnvSceneBuilder.BuildWorld()
    ///   EnvSceneBuilder.BuildScatter()
    ///   EnvSceneBuilder.ApplyLighting()
    /// </summary>
    public static class EnvSceneBuilder
    {
        const string RootName = "Moi Truong";
        const string ScatterAsset = EnvPaths.Data + "/EnvScatter_BachDang.asset";
        const string BackdropAsset = EnvPaths.Meshes + "/Backdrop_BachDang.asset";
        const string RockAsset = EnvPaths.Rocks + "/Rocks_BachDang.asset";

        static EnvTreeFactory.MaterialSet materials;
        static List<EnvTreeFactory.Variant> variants;
        static Dictionary<string, (Mesh, Material)> impostors;

        static Transform Root()
        {
            var go = GameObject.Find(RootName) ?? new GameObject(RootName);
            return go.transform;
        }

        static Transform Child(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t == null) { t = new GameObject(name).transform; t.SetParent(parent, false); }
            return t;
        }

        // Không dùng ?? với component Unity: đối tượng "null giả" của Unity không bị ?? bắt.
        static T GetOrAdd<T>(GameObject go) where T : Component =>
            go.TryGetComponent<T>(out var c) ? c : go.AddComponent<T>();

        static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        // ================================================================ cây
        public static string BuildVegetationAssets()
        {
            materials = EnvTreeFactory.BuildMaterials();
            variants = EnvTreeFactory.BuildAll(materials);
            impostors = new Dictionary<string, (Mesh, Material)>();
            var tints = new Dictionary<EnvTreeFactory.Species, Color>
            {
                [EnvTreeFactory.Species.Broadleaf] = Color.white, [EnvTreeFactory.Species.HeartLeaf] = Color.white,
                [EnvTreeFactory.Species.Mangrove] = Color.white, [EnvTreeFactory.Species.Bamboo] = Color.white,
            };
            foreach (var v in variants.Where(v => v.bakeImpostor))
                impostors[v.name] = EnvImpostorBaker.Bake(v.name, v.lods[0], v.materials, tints[v.species]);
            AssetDatabase.SaveAssets();
            var sb = new System.Text.StringBuilder();
            foreach (var v in variants)
                sb.AppendLine($"{v.name}: LOD0 {v.lods[0].triangles.Length / 3} tris, LOD1 {v.lods[1].triangles.Length / 3} tris, cao {v.lods[0].bounds.size.y:F1}");
            return sb.ToString();
        }

        static void EnsureVegetation()
        {
            if (variants != null && materials != null) return;
            // Nạp lại từ asset đã lưu (sau domain reload biến tĩnh mất).
            materials = EnvTreeFactory.BuildMaterials();
            variants = new List<EnvTreeFactory.Variant>();
            impostors = new Dictionary<string, (Mesh, Material)>();
            var defs = new (EnvTreeFactory.Species sp, string name, Material bark, Material leaf, bool imp)[]
            {
                (EnvTreeFactory.Species.Broadleaf, "Broadleaf_A", materials.barkForest, materials.leafBroad, true),
                (EnvTreeFactory.Species.Broadleaf, "Broadleaf_B", materials.barkForest, materials.leafBroad, true),
                (EnvTreeFactory.Species.HeartLeaf, "HeartLeaf_A", materials.barkForest, materials.leafHeart, true),
                (EnvTreeFactory.Species.Mangrove, "Mangrove_A", materials.barkMangrove, materials.leafMangrove, true),
                (EnvTreeFactory.Species.Mangrove, "Mangrove_B", materials.barkMangrove, materials.leafMangrove, true),
                (EnvTreeFactory.Species.Bamboo, "Bamboo_A", materials.bamboo, materials.bambooLeaf, true),
                (EnvTreeFactory.Species.Nipa, "Nipa_A", null, materials.nipa, false),
                (EnvTreeFactory.Species.Shrub, "Shrub_A", null, materials.leafShrub, false),
                (EnvTreeFactory.Species.Shrub, "Shrub_B", null, materials.leafHeart, false),
                (EnvTreeFactory.Species.Grass, "Grass_A", null, materials.grass, false),
                (EnvTreeFactory.Species.Reed, "Reed_A", null, materials.reed, false),
            };
            string md = EnvPaths.Vegetation + "/Meshes";
            foreach (var d in defs)
            {
                var v = new EnvTreeFactory.Variant
                {
                    species = d.sp, name = d.name, bakeImpostor = d.imp,
                    materials = new[] { d.bark, d.leaf },
                    lods = new[] { AssetDatabase.LoadAssetAtPath<Mesh>($"{md}/{d.name}_LOD0.asset"), AssetDatabase.LoadAssetAtPath<Mesh>($"{md}/{d.name}_LOD1.asset") },
                };
                variants.Add(v);
                if (d.imp)
                {
                    var im = AssetDatabase.LoadAssetAtPath<Mesh>($"{md}/{d.name}_Impostor.asset");
                    var mm = AssetDatabase.LoadAssetAtPath<Material>($"{EnvPaths.Materials}/M_Env_Impostor_{d.name}.mat");
                    if (im != null && mm != null) impostors[d.name] = (im, mm);
                }
            }
        }

        /// <summary>
        /// Chỉ nướng lại hai control map (lớp đất/cỏ/cát/bùn) — không đụng
        /// backdrop, đá hay nước. Vật liệu mặt đất đã trỏ sẵn vào hai file này.
        /// </summary>
        public static string BakeControlOnly()
        {
            var world = EnvWorld.Build();
            WriteControl(world, out _, out _);
            return "Control map nướng lại xong";
        }

        static void WriteControl(EnvWorld world, out string p0, out string p1)
        {
            world.BakeControl(out var c0, out var c1);
            EnvPaths.EnsureFolder(EnvPaths.Textures + "/Control");
            p0 = EnvPaths.Textures + "/Control/T_Env_Control0.png";
            p1 = EnvPaths.Textures + "/Control/T_Env_Control1.png";
            System.IO.File.WriteAllBytes(EnvPaths.ToFull(p0), c0.EncodeToPNG());
            System.IO.File.WriteAllBytes(EnvPaths.ToFull(p1), c1.EncodeToPNG());
            Object.DestroyImmediate(c0); Object.DestroyImmediate(c1);
            foreach (var p in new[] { p0, p1 })
            {
                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceSynchronousImport);
                var imp = (TextureImporter)AssetImporter.GetAtPath(p);
                imp.sRGBTexture = false; imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = true;
                imp.textureCompression = TextureImporterCompression.Uncompressed; imp.maxTextureSize = 1024;
                imp.alphaSource = TextureImporterAlphaSource.FromInput;
                imp.SaveAndReimport();
            }
        }

        // ============================================================== địa hình
        public static string BuildWorld()
        {
            var world = EnvWorld.Build();
            var root = Root();

            // Control map + vật liệu mặt đất dùng chung.
            WriteControl(world, out var p0, out var p1);
            var ground = EnvMaterials.Ground("M_Env_Ground");
            ground.SetTexture("_Control0", AssetDatabase.LoadAssetAtPath<Texture2D>(p0));
            ground.SetTexture("_Control1", AssetDatabase.LoadAssetAtPath<Texture2D>(p1));
            ground.SetVector("_ControlRect", new Vector4(EnvWorld.OriginX, EnvWorld.OriginZ, 1f / EnvWorld.Size, 1f / EnvWorld.Size));
            // Kích thước ô lặp (đơn vị): cỏ, đất rừng, cát, bùn | đất sẫm, đá.
            ground.SetVector("_Tiling0", new Vector4(3.5f, 4.5f, 5f, 4.5f));
            ground.SetVector("_Tiling1", new Vector4(4.5f, 7f, 0, 0));
            ground.SetColor("_Tint0", new Color(0.84f, 0.82f, 0.76f));
            EditorUtility.SetDirty(ground);

            // Mesh vùng chơi dùng vật liệu mới (giữ M_Terrain cũ trong project để quay lại).
            var dh = GameObject.Find("Dia Hinh");
            dh.GetComponent<MeshRenderer>().sharedMaterial = ground;

            // Backdrop: gom mọi chunk vào một asset.
            var chunks = world.BuildBackdropChunks();
            if (AssetDatabase.LoadAssetAtPath<Object>(BackdropAsset) != null) AssetDatabase.DeleteAsset(BackdropAsset);
            EnvPaths.EnsureFolder(EnvPaths.Meshes);
            var holder = ScriptableObject.CreateInstance<EnvMeshBundle>();
            AssetDatabase.CreateAsset(holder, BackdropAsset);
            foreach (var m in chunks) AssetDatabase.AddObjectToAsset(m, holder);
            var innerWater = GameObject.Find("Mat Nuoc/Nuoc");
            var ring = EnvWorld.BuildWaterRing(innerWater != null ? innerWater.GetComponent<MeshFilter>().sharedMesh : null);
            AssetDatabase.AddObjectToAsset(ring, holder);
            AssetDatabase.SaveAssets();

            var back = Child(root, "Dia Hinh Ngoai");
            ClearChildren(back);
            foreach (var m in chunks)
            {
                var go = new GameObject(m.name);
                go.transform.SetParent(back, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ground;
                mr.shadowCastingMode = ShadowCastingMode.On;
                go.layer = 2;   // Ignore Raycast: không chen vào raycast đặt tháp / chọn quân
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            }

            // Nước mở rộng: con của Mat Nuoc để nâng hạ theo triều.
            var water = GameObject.Find("Mat Nuoc").transform;
            var nuoc = water.Find("Nuoc");
            var ringT = water.Find("Nuoc Mo Rong");
            if (ringT == null) { ringT = new GameObject("Nuoc Mo Rong").transform; ringT.SetParent(water, false); }
            ringT.localPosition = nuoc != null ? new Vector3(0, nuoc.localPosition.y, 0) : Vector3.zero;
            var rf = GetOrAdd<MeshFilter>(ringT.gameObject);
            rf.sharedMesh = ring;
            var rr = GetOrAdd<MeshRenderer>(ringT.gameObject);
            rr.sharedMaterial = nuoc != null ? nuoc.GetComponent<MeshRenderer>().sharedMaterial : null;
            rr.shadowCastingMode = ShadowCastingMode.Off;
            ringT.gameObject.layer = nuoc != null ? nuoc.gameObject.layer : 4;

            BuildRocks(world, root);

            if (root.GetComponent<EnvironmentGlobals>() == null) root.gameObject.AddComponent<EnvironmentGlobals>();
            EditorSceneManager.MarkSceneDirty(dh.scene);
            return $"Backdrop: {chunks.Count} chunk, {chunks.Sum(c => c.vertexCount)} đỉnh";
        }

        // ================================================================= đá
        static void BuildRocks(EnvWorld world, Transform root)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(RockAsset) != null) AssetDatabase.DeleteAsset(RockAsset);
            EnvPaths.EnsureFolder(EnvPaths.Rocks);
            var holder = ScriptableObject.CreateInstance<EnvMeshBundle>();
            AssetDatabase.CreateAsset(holder, RockAsset);
            var boulders = new List<Mesh>();
            for (int i = 0; i < 6; i++) { var m = EnvRockFactory.Build(EnvRockFactory.Kind.Boulder, 300 + i); boulders.Add(m); AssetDatabase.AddObjectToAsset(m, holder); }
            var towers = new List<Mesh>();
            for (int i = 0; i < 4; i++) { var m = EnvRockFactory.Build(EnvRockFactory.Kind.KarstTower, 500 + i, 4); towers.Add(m); AssetDatabase.AddObjectToAsset(m, holder); }
            AssetDatabase.SaveAssets();

            var rockMat = EnvMaterials.Rock("M_Env_Rock_Bank", "Rock030", 2.2f, new Color(0.86f, 0.84f, 0.8f), 0.5f, 0.1f);
            var karstMat = EnvMaterials.Rock("M_Env_Rock_Karst", "Rock051", 9f, new Color(0.82f, 0.8f, 0.76f), 0.55f, 0.35f);

            // Cồn đá cũ -> đá mới, đúng vị trí và khuôn khổ cũ.
            var parent = Child(root, "Da");
            ClearChildren(parent);
            var deco = GameObject.Find("Trang Tri");
            var rng = new System.Random(77);
            int replaced = 0, reeds = 0;
            foreach (Transform c in deco.transform)
            {
                var mr = c.GetComponent<MeshRenderer>();
                if (mr == null || mr.sharedMaterial == null) continue;
                string mn = mr.sharedMaterial.name;
                if (mn.StartsWith("M_BuiLau")) { mr.enabled = false; reeds++; continue; }   // lau mới do scatter vẽ
                if (!mn.StartsWith("M_ConDa")) continue;
                var b = mr.bounds;
                mr.enabled = false;
                // Một cồn đá cũ = một cụm 2–3 tảng lệch nhau cho tự nhiên.
                int parts = rng.Next(2, 4);
                for (int k = 0; k < parts; k++)
                {
                    var go = new GameObject($"Da {replaced}_{k}");
                    go.transform.SetParent(parent, false);
                    float f = k == 0 ? 1f : (float)(0.45 + rng.NextDouble() * 0.3);
                    var off = k == 0 ? Vector3.zero : new Vector3((float)(rng.NextDouble() - 0.5) * b.size.x * 0.7f, 0, (float)(rng.NextDouble() - 0.5) * b.size.z * 0.7f);
                    var size = new Vector3(b.size.x * f, b.size.y * f * 1.1f, b.size.z * f);
                    go.transform.position = new Vector3(b.center.x + off.x, b.min.y + size.y * 0.5f - 0.08f * size.y, b.center.z + off.z);
                    go.transform.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
                    go.transform.localScale = size;
                    go.AddComponent<MeshFilter>().sharedMesh = boulders[rng.Next(boulders.Count)];
                    go.AddComponent<MeshRenderer>().sharedMaterial = rockMat;
                    go.layer = 2;
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                }
                replaced++;
            }

            // Tháp đá vôi ngoài khơi và đảo nhỏ sát cửa sông (như concept, phía Vịnh Bắc Bộ).
            var karst = Child(root, "Nui Da Voi");
            ClearChildren(karst);
            var spots = new List<Vector3>();
            for (int tries = 0; tries < 400 && spots.Count < 18; tries++)
            {
                float x = 150f + (float)rng.NextDouble() * 150f;
                float z = -200f + (float)rng.NextDouble() * 460f;
                if (EnvWorld.SeaDepthDist(x, z) < 14f) continue;
                if (Mathf.Abs(z - 28f) < (x - 110f) * 0.65f) continue;   // chừa luồng biển cho hạm đội tiến vào cửa sông
                if (spots.Any(s => (new Vector2(s.x, s.z) - new Vector2(x, z)).magnitude < 16f)) continue;
                spots.Add(new Vector3(x, world.Sample(world.H, x, z), z));
            }
            int n = 0;
            foreach (var s in spots)
            {
                float hgt = 7f + (float)rng.NextDouble() * 14f * Mathf.Clamp01((s.x - 110f) / 120f + 0.3f);
                float wid = hgt * (0.6f + (float)rng.NextDouble() * 0.3f);
                var go = new GameObject($"Dao Da {n++}");
                go.transform.SetParent(karst, false);
                go.transform.position = new Vector3(s.x, s.y + hgt * 0.5f - 1.5f, s.z);
                go.transform.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360, 0);
                go.transform.localScale = new Vector3(wid, hgt, wid * (0.7f + (float)rng.NextDouble() * 0.5f));
                // Tháp thủ tục có đỉnh thuôn nhọn như kim khi kéo cao; dùng khối đá tròn
                // kéo đứng cho dáng đảo đá vôi vòm tròn, vách dựng.
                go.AddComponent<MeshFilter>().sharedMesh = boulders[rng.Next(boulders.Count)];
                go.AddComponent<MeshRenderer>().sharedMaterial = karstMat;
                go.layer = 2;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }
            Debug.Log($"[Env] Thay {replaced} cồn đá, tắt {reeds} bụi lau cũ, {n} đảo đá vôi");
        }

        // ============================================================== cây cỏ
        public static string BuildScatter()
        {
            EnsureVegetation();
            var world = EnvWorld.Build();
            EnvPaths.EnsureFolder(EnvPaths.Data);
            var set = AssetDatabase.LoadAssetAtPath<EnvScatterSet>(ScatterAsset);
            if (set == null) { set = ScriptableObject.CreateInstance<EnvScatterSet>(); AssetDatabase.CreateAsset(set, ScatterAsset); }
            EnvScatterBaker.Bake(world, variants, impostors, set);
            AssetDatabase.SaveAssets();

            var root = Root();
            var holder = Child(root, "Cay Co");
            var r = GetOrAdd<EnvScatterRenderer>(holder.gameObject);
            // Giữ các set khác (đám đông nền) đã gắn sẵn.
            var keep = new List<EnvScatterSet> { set };
            if (r.sets != null) foreach (var o in r.sets) if (o != null && o != set && !keep.Contains(o)) keep.Add(o);
            r.sets = keep.ToArray();
            r.chunkSize = 24f;
            r.Rebuild();
            holder.gameObject.layer = 0;
            EditorSceneManager.MarkSceneDirty(holder.gameObject.scene);
            return string.Join("\n", set.layers.Select(l => $"{l.name}: {l.instances.Length}")) + $"\nTổng {set.InstanceCount}";
        }

        // ============================================================ ánh sáng
        /// <summary>
        /// Chiều vàng có sương (đã chốt): nắng thấp ~20° từ Tây Nam chiếu ngược
        /// về phía biển, bóng dài; bầu trời HDRI; sương xa màu vàng xám.
        /// </summary>
        public static string ApplyLighting()
        {
            // Bầu trời.
            var hdri = AssetDatabase.LoadAssetAtPath<Cubemap>(EnvPaths.Hdri + "/kloppenheim_06_puresky_4k.hdr");
            var skyPath = EnvPaths.Materials + "/M_Env_Sky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if (sky == null) { sky = new Material(Shader.Find("Skybox/Cubemap")); AssetDatabase.CreateAsset(sky, skyPath); }
            sky.SetTexture("_Tex", hdri);
            sky.SetFloat("_Exposure", 1.05f);
            sky.SetColor("_Tint", new Color(0.52f, 0.5f, 0.47f));
            sky.SetFloat("_Rotation", 250f);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.8f;

            // Nắng chiều.
            var sun = GameObject.Find("Mat Troi").GetComponent<Light>();
            sun.transform.rotation = Quaternion.Euler(21f, 62f, 0f);
            sun.color = new Color(1f, 0.8f, 0.6f);
            sun.intensity = 1.9f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            RenderSettings.sun = sun;

            // Sương: màu gần chân trời của HDRI, đặc dần theo khoảng cách.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.66f, 0.62f, 0.55f);
            RenderSettings.fogDensity = 0.0034f;   // camera zoom xa tới 140: đặc hơn thì cả trận bị mờ

            // Camera nhìn tới chân trời (núi xa + biển).
            var cam = GameObject.Find("Camera Rig").GetComponent<Camera>();
            cam.farClipPlane = 1400f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var camData = cam.GetComponent<UniversalAdditionalCameraData>();
            if (camData != null) { camData.renderPostProcessing = true; camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; }

            // Bóng đổ xa hơn: camera chơi cách mặt đất tới 105 đơn vị.
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.shadowDistance = 110f;
                urp.shadowCascadeCount = 4;
                urp.cascade4Split = new Vector3(0.08f, 0.22f, 0.5f);
                urp.mainLightShadowmapResolution = 4096;
                EditorUtility.SetDirty(urp);
            }

            BuildVolume();
            EditorSceneManager.MarkSceneDirty(sun.gameObject.scene);
            return "Lighting applied";
        }

        static void BuildVolume()
        {
            string path = EnvPaths.Data + "/VP_Env_ChieuVang.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }

            T Get<T>() where T : VolumeComponent
            {
                if (!profile.TryGet<T>(out var c)) { c = profile.Add<T>(true); AssetDatabase.AddObjectToAsset(c, profile); }
                c.active = true;
                return c;
            }

            var tone = Get<Tonemapping>(); tone.mode.Override(TonemappingMode.ACES);
            var ca = Get<ColorAdjustments>();
            ca.postExposure.Override(0.15f); ca.contrast.Override(12f); ca.saturation.Override(-16f);
            ca.colorFilter.Override(new Color(1f, 0.97f, 0.92f));
            var wb = Get<WhiteBalance>(); wb.temperature.Override(9f); wb.tint.Override(2f);
            var smh = Get<ShadowsMidtonesHighlights>();
            smh.shadows.Override(new Vector4(0.96f, 0.98f, 1.04f, -0.02f));
            smh.highlights.Override(new Vector4(1.04f, 1.0f, 0.94f, 0f));
            var bloom = Get<Bloom>(); bloom.threshold.Override(1.05f); bloom.intensity.Override(0.35f); bloom.scatter.Override(0.65f);
            var vig = Get<Vignette>(); vig.intensity.Override(0.22f); vig.smoothness.Override(0.45f);
            var grain = Get<FilmGrain>(); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.12f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var root = Root();
            var vt = Child(root, "Hau Ky (Volume)");
            var vol = GetOrAdd<Volume>(vt.gameObject);
            vol.isGlobal = true;
            vol.priority = 0;
            vol.sharedProfile = profile;
        }
    }

}
