using System.Collections.Generic;
using BachDang.Gameplay.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Thu nhỏ thế giới mà vẫn giữ cảm giác rộng.
    ///
    /// Thế giới dựng 512×512 nhưng camera chỉ lia trong vùng chơi ± vài chục đơn
    /// vị. Phần xa hơn chỉ để làm nền chân trời — tốn hình học, tốn cây, tốn
    /// bóng đổ. Ở đây:
    ///  1. Chuyển mọi thứ NGOÀI vùng giữ (<see cref="Keep"/>) sang một lớp riêng,
    ///     chụp riêng lớp đó cùng bầu trời vào một cubemap HDR từ giữa map → skybox.
    ///  2. Xoá các thứ đó khỏi cảnh (và khỏi scatter set), thu mặt nước mở rộng
    ///     về vừa vùng giữ.
    ///  3. Đặt vành sương dọc mép vùng giữ để giấu đường nối cảnh thật / skybox.
    ///
    /// Chạy SAU cùng, trên thế giới đầy đủ (sau BuildWorld / BuildScatter /
    /// EnvPropsBuilder / EnvCrowdBuilder). Dựng lại thế giới thì chạy lại.
    /// </summary>
    public static class EnvSkyboxBaker
    {
        /// <summary>Vùng giữ lại (XZ): vùng chơi 96×76 + viền ~90 quanh vùng lia camera.</summary>
        public static Rect Keep = Rect.MinMaxRect(-70f, -70f, 170f, 130f);
        const int FarLayer = 30;
        const string Dir = EnvPaths.Root + "/Sky";
        static readonly Vector3 BakePoint = new(48f, 40f, 28f);

        static bool Outside(Bounds b) =>
            b.max.x < Keep.xMin || b.min.x > Keep.xMax || b.max.z < Keep.yMin || b.min.z > Keep.yMax;

        static bool Inside(Vector3 p) => Keep.Contains(new Vector2(p.x, p.z));

        /// <summary>
        /// Chạy lại được trên thế giới ĐÃ cắt: skybox hiện tại (đã chứa phần xa
        /// của lần trước) làm nền cho ảnh chụp mới, dải vừa bị cắt được vẽ đè lên.
        /// </summary>
        public static string BakeAndTrim(int size = 1024)
        {
            var log = new System.Text.StringBuilder();
            var root = GameObject.Find("Moi Truong").transform;
            // Vành sương cũ nằm ở mép vùng giữ cũ: không được lọt vào ảnh chụp.
            var oldRing = root.Find("Suong/Vanh Suong");
            if (oldRing != null) Object.DestroyImmediate(oldRing.gameObject);
            // Tấm sương mềm (so độ sâu cảnh) chụp vào skybox thành cục trắng đặc trên mặt nước: bỏ trước khi chụp.
            var mists = root.Find("Suong");
            if (mists != null)
                for (int i = mists.childCount - 1; i >= 0; i--)
                {
                    var c = mists.GetChild(i);
                    var r0 = c.GetComponent<Renderer>();
                    if (r0 != null && Outside(r0.bounds)) Object.DestroyImmediate(c.gameObject);
                }
            log.AppendLine("Vùng giữ: " + Keep);

            // ---- 1. gom phần xa vào lớp riêng
            var far = new List<GameObject>();
            foreach (var group in new[] { "Dia Hinh Ngoai", "Nui Da Voi", "Lang Trai", "Ham Doi Nen", "Suong", "Ben Thuyen", "Da" })
            {
                var g = root.Find(group);
                if (g == null) continue;
                foreach (Transform c in g)
                {
                    var rs = c.GetComponentsInChildren<Renderer>(true);
                    if (rs.Length == 0) continue;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    // Mây rìa cũ luôn bỏ (thay bằng vành sương mới), kể cả khi lọt vùng giữ.
                    if (Outside(b) || c.name == "May ria") far.Add(c.gameObject);
                }
            }
            foreach (var go in far) foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = FarLayer;
            log.AppendLine($"Vật ở xa: {far.Count}");

            // Cây cỏ, lính nền ở xa: một renderer tạm trên lớp riêng.
            var scatter = root.Find("Cay Co").GetComponent<EnvScatterRenderer>();
            var farSet = ScriptableObject.CreateInstance<EnvScatterSet>();
            int farInst = 0;
            foreach (var set in scatter.sets)
                foreach (var l in set.layers)
                {
                    var outside = new List<Matrix4x4>();
                    foreach (var m in l.instances) if (!Inside(m.GetColumn(3))) outside.Add(m);
                    if (outside.Count == 0) continue;
                    farSet.layers.Add(new EnvScatterLayer { name = l.name, lods = l.lods, cullDistance = 2000f, instances = outside.ToArray() });
                    farInst += outside.Count;
                }
            var farRendererGo = new GameObject("__FarScatter") { layer = FarLayer };
            var farRenderer = farRendererGo.AddComponent<EnvScatterRenderer>();
            farRenderer.sets = new[] { farSet };
            farRenderer.chunkSize = 32f;
            farRenderer.distanceScale = 2f;   // cây xa vẫn phải hiện đủ trong ảnh chụp
            log.AppendLine($"Cây cỏ/lính ở xa: {farInst}");

            // Ẩn nước mở rộng khi chụp (sẽ dựng lại nhỏ): ảnh chụp lấy biển từ bầu trời + địa hình đáy biển xa.
            var ring = GameObject.Find("Mat Nuoc/Nuoc Mo Rong");
            // Nước mở rộng PHẢI có trong ảnh (biển xa). Đưa tạm sang lớp xa.
            int ringLayer = ring.layer;
            ring.layer = FarLayer;

            // ---- 2. chụp cubemap HDR
            var camGo = new GameObject("__SkyBakeCam");
            var cam = camGo.AddComponent<Camera>();
            var main = Camera.main;
            cam.CopyFrom(main);
            cam.transform.SetPositionAndRotation(BakePoint, Quaternion.identity);
            cam.cullingMask = 1 << FarLayer;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.5f; cam.farClipPlane = 3000f;
            cam.allowHDR = true;
            if (!camGo.TryGetComponent<UniversalAdditionalCameraData>(out var data)) data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = true;

            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBHalf) { dimension = TextureDimension.Cube };
            rt.Create();
            // Sương thật của cảnh: xa thì nhạt dần vào trời — đúng thứ cần có trong ảnh.
            bool ok = cam.RenderToCubemap(rt, 63);
            var cube = new Cubemap(size, TextureFormat.RGBAHalf, false);
            var face = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true);
            for (int f = 0; f < 6; f++)
            {
                Graphics.SetRenderTarget(rt, 0, (CubemapFace)f);
                face.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                face.Apply();
                // Đọc thẳng: đã thử lật dọc thì cả thế giới lộn ngược.
                cube.SetPixels(face.GetPixels(), (CubemapFace)f);
            }
            cube.Apply(false);
            RenderTexture.active = null;
            Object.DestroyImmediate(face);
            rt.Release(); Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(farRendererGo);
            Object.DestroyImmediate(farSet);
            ring.layer = ringLayer;
            if (!ok) return "RenderToCubemap thất bại";

            EnvPaths.EnsureFolder(Dir);
            // Ghi thành dải 6 mặt EXR để Unity nén BC6H (~8 MB) — lưu Cubemap
            // thô dạng .asset nặng 100 MB. Thứ tự dải ngang: +X −X +Y −Y +Z −Z;
            // hàng ảnh trong dải ngược chiều với hàng mặt cubemap nên lật dọc.
            string cubePath = Dir + "/Sky_BachDang_Baked.exr";
            var strip = new Texture2D(size * 6, size, TextureFormat.RGBAHalf, false, true);
            for (int f = 0; f < 6; f++)
            {
                var px = cube.GetPixels((CubemapFace)f);
                var o = new Color[px.Length];
                for (int y = 0; y < size; y++) System.Array.Copy(px, (size - 1 - y) * size, o, y * size, size);
                strip.SetPixels(f * size, 0, size, size, o);
            }
            strip.Apply(false);
            System.IO.File.WriteAllBytes(EnvPaths.ToFull(cubePath), strip.EncodeToEXR(Texture2D.EXRFlags.CompressZIP));
            Object.DestroyImmediate(strip); Object.DestroyImmediate(cube);
            AssetDatabase.ImportAsset(cubePath, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(cubePath);
            imp.textureShape = TextureImporterShape.TextureCube;
            imp.generateCubemap = TextureImporterGenerateCubemap.FullCubemap;
            imp.sRGBTexture = false; imp.mipmapEnabled = false; imp.maxTextureSize = size;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            var baked = AssetDatabase.LoadAssetAtPath<Cubemap>(cubePath);
            string matPath = Dir + "/M_Sky_BachDang_Baked.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(Shader.Find("Skybox/Cubemap")); AssetDatabase.CreateAsset(mat, matPath); }
            mat.SetTexture("_Tex", baked);
            mat.SetFloat("_Exposure", 1f);
            mat.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
            mat.SetFloat("_Rotation", 0f);
            EditorUtility.SetDirty(mat);
            RenderSettings.skybox = mat;
            log.AppendLine("Skybox: " + cubePath);

            // ---- 3. cắt
            foreach (var go in far) Object.DestroyImmediate(go);
            int kept = 0, dropped = 0;
            foreach (var set in scatter.sets)
            {
                foreach (var l in set.layers)
                {
                    var inside = new List<Matrix4x4>();
                    foreach (var m in l.instances) if (Inside(m.GetColumn(3))) inside.Add(m);
                    dropped += l.instances.Length - inside.Count;
                    l.instances = inside.ToArray();
                    kept += inside.Count;
                }
                EditorUtility.SetDirty(set);
            }
            scatter.Rebuild();
            log.AppendLine($"Scatter: giữ {kept}, bỏ {dropped}");

            // Nước mở rộng thu về vừa vùng giữ (+ chút để khỏi hở ở mép).
            var mf = ring.GetComponent<MeshFilter>();
            var rm = RingMesh(Keep, 8f);
            string ringPath = Dir + "/Water_Ring_Keep.asset";
            mf.sharedMesh = EnvTreeFactory.SaveMesh(rm, ringPath);

            BuildEdgeMist(root);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            return log.ToString();
        }

        /// <summary>Vành nước: hình chữ nhật vùng giữ (nới <paramref name="pad"/>) khoét lỗ vùng chơi.</summary>
        static Mesh RingMesh(Rect keep, float pad)
        {
            var outer = new[]
            {
                new Vector3(keep.xMin - pad, 0, keep.yMin - pad), new Vector3(keep.xMax + pad, 0, keep.yMin - pad),
                new Vector3(keep.xMax + pad, 0, keep.yMax + pad), new Vector3(keep.xMin - pad, 0, keep.yMax + pad),
            };
            var play = EnvWorld.Play;
            var inner = new[]
            {
                new Vector3(play.xMin, 0, play.yMin), new Vector3(play.xMax, 0, play.yMin),
                new Vector3(play.xMax, 0, play.yMax), new Vector3(play.xMin, 0, play.yMax),
            };
            var v = new List<Vector3>(); v.AddRange(outer); v.AddRange(inner);
            var t = new List<int>();
            for (int k = 0; k < 4; k++)
            {
                int o0 = k, o1 = (k + 1) % 4, i0 = 4 + k, i1 = 4 + (k + 1) % 4;
                t.Add(o0); t.Add(i0); t.Add(i1);
                t.Add(o0); t.Add(i1); t.Add(o1);
            }
            var m = new Mesh { name = "Water_Ring_Keep" };
            m.SetVertices(v); m.SetTriangles(t, 0);
            var n = new Vector3[8]; for (int i = 0; i < 8; i++) n[i] = Vector3.up;
            m.normals = n; m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Vành sương dọc mép vùng giữ: hai tầng tấm sương lớn, mép trong mờ dần.
        /// Giấu chỗ địa hình thật dừng lại và ảnh skybox bắt đầu.
        /// </summary>
        static void BuildEdgeMist(Transform root)
        {
            var suong = root.Find("Suong");
            var old = suong.Find("Vanh Suong");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var ringT = new GameObject("Vanh Suong").transform;
            ringT.SetParent(suong, false);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(EnvPaths.Materials + "/M_Env_Mist_Edge.mat");
            if (mat == null) return;

            void Card(Vector3 c, float w, float d, float yaw)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "Suong mep";
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(ringT, false);
                go.transform.position = c;
                go.transform.rotation = Quaternion.Euler(90, yaw, 0);
                go.transform.localScale = new Vector3(w, d, 1);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                go.layer = 2;
            }
            const float step = 45f;
            foreach (var (h, inset, depth) in new[] { (5f, 10f, 55f), (13f, -5f, 70f) })
            {
                for (float x = Keep.xMin; x <= Keep.xMax; x += step)
                {
                    Card(new Vector3(x, h, Keep.yMin + inset), step * 1.5f, depth, 0);
                    Card(new Vector3(x, h, Keep.yMax - inset), step * 1.5f, depth, 0);
                }
                for (float z = Keep.yMin; z <= Keep.yMax; z += step)
                {
                    Card(new Vector3(Keep.xMin + inset, h, z), depth, step * 1.5f, 0);
                    Card(new Vector3(Keep.xMax - inset, h, z), depth, step * 1.5f, 0);
                }
            }
        }
    }
}
