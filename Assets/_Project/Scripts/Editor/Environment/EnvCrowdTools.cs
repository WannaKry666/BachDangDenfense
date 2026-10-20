using System.Collections.Generic;
using BachDang.Gameplay.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Trận quy mô lớn (PLAN P7.5) cho phần NỀN — không đụng quân và thuyền
    /// gameplay:
    ///  - Quân Đại Việt phục kích dưới tán rừng hai bờ và đứng hàng trong trại:
    ///    vài trăm lính vẽ bằng instancing, gần thì mesh thật, xa thì impostor.
    ///    Lính đứng yên theo tư thế (đứng cầm giáo, quỳ cầm cung) — đúng tinh
    ///    thần "phục kích chờ nước rút"; không cần hoạt ảnh xương.
    ///  - Hạm đội Nam Hán kéo tới ngoài Vịnh Bắc Bộ: chép MESH + VẬT LIỆU của các
    ///    prefab thuyền (không chép script), dập dềnh bằng EnvDecorBob.
    /// </summary>
    public static class EnvCrowdBuilder
    {
        const string CharDir = EnvPaths.Root + "/Characters";
        const string CrowdAsset = EnvPaths.Data + "/EnvCrowd_BachDang.asset";
        const float SoldierHeight = 2.2f;   // Ngô Quyền (anh hùng) cao 2,6

        static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        public static string BuildAll()
        {
            var log = new System.Text.StringBuilder();
            log.AppendLine(BuildCrowd());
            log.AppendLine(BuildFleet());
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            return log.ToString();
        }

        // ============================================================ lính
        public sealed class Soldier { public string name; public Mesh mesh; public Material mat; public Mesh impostor; public Material impMat; }

        /// <summary>
        /// Chuẩn bị một mẫu lính: gộp mesh, chuẩn hoá cao 1, vật liệu Vegetation
        /// (để nướng được impostor) và impostor. Mặc định lấy mô hình Meshy trong
        /// Characters + texture đã tải; truyền src/baseTex để dùng mô hình có sẵn
        /// trong project (ví dụ bộ binh Nam Hán).
        /// </summary>
        public static Soldier Prepare(string name, GameObject srcOverride = null, Texture2D baseOverride = null, Texture2D normalOverride = null)
        {
            var src = srcOverride != null ? srcOverride : AssetDatabase.LoadAssetAtPath<GameObject>($"{CharDir}/{name}.glb");
            if (src == null) return null;

            // Gộp mọi mesh con về không gian gốc, chuẩn hoá: chân ở y = 0, cao 1.
            var combine = new List<CombineInstance>();
            // Giữ cả phép xoay của node gốc: FBX xoay trục Z-lên → Y-lên ở gốc,
            // bỏ đi thì người nằm ngang. Gốc asset ở toạ độ 0 nên vị trí không lệch.
            foreach (var mf in src.GetComponentsInChildren<MeshFilter>())
                combine.Add(new CombineInstance { mesh = mf.sharedMesh, transform = mf.transform.localToWorldMatrix });
            var merged = new Mesh { indexFormat = IndexFormat.UInt32 };
            merged.CombineMeshes(combine.ToArray(), true, true);
            merged.RecalculateBounds();
            var b = merged.bounds;
            float s = 1f / Mathf.Max(b.size.y, 1e-4f);
            var v = merged.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = new Vector3((v[i].x - b.center.x) * s, (v[i].y - b.min.y) * s, (v[i].z - b.center.z) * s);
            merged.vertices = v;
            // Màu đỉnh: không lắc (R = 0), AO = 1 — shader Vegetation đọc kênh này.
            var cols = new Color[v.Length];
            for (int i = 0; i < cols.Length; i++) cols[i] = new Color(0, 0, 0, 1);
            merged.colors = cols;
            if (merged.tangents == null || merged.tangents.Length == 0) merged.RecalculateTangents();
            merged.RecalculateBounds();
            merged.name = name;
            EnvPaths.EnsureFolder(EnvPaths.Meshes);
            var mesh = EnvTreeFactory.SaveMesh(merged, $"{EnvPaths.Meshes}/Crowd_{name}.asset");

            var mat = EnvMaterials.GetOrCreate("M_Env_Crowd_" + name, EnvMaterials.VegetationShader);
            string tdir = System.IO.Path.Combine(EnvPaths.DownloadRoot, "meshy", name + "_textures");
            mat.SetTexture("_BaseMap", baseOverride != null ? baseOverride : CopyTex(tdir, name, "base_color.png", false));
            mat.SetTexture("_BumpMap", baseOverride != null ? normalOverride : CopyTex(tdir, name, "normal.png", true));
            mat.SetTexture("_MaskMap", null);
            mat.SetColor("_BaseColor", new Color(0.86f, 0.84f, 0.8f));
            mat.SetFloat("_VariationAmount", 0.3f);
            mat.SetColor("_ColorVariation", new Color(0.8f, 0.78f, 0.7f));
            mat.SetFloat("_AlphaClip", 0); mat.DisableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Smoothness", 0.2f);
            mat.SetFloat("_Translucency", 0f);
            mat.SetFloat("_VertexAO", 0f);
            mat.SetFloat("_WindBend", 0f); mat.SetFloat("_WindFlutter", 0f);
            mat.SetFloat("_OccluderFade", 0f);
            mat.SetFloat("_Cull", 2);
            mat.renderQueue = 2000;
            EditorUtility.SetDirty(mat);

            var (imp, impMat) = EnvImpostorBaker.Bake("Crowd_" + name, mesh, new[] { mat }, new Color(0.86f, 0.84f, 0.8f));
            impMat.SetFloat("_OccluderFade", 0f);
            impMat.SetFloat("_WindBend", 0f);
            impMat.SetFloat("_Translucency", 0f);
            return new Soldier { name = name, mesh = mesh, mat = mat, impostor = imp, impMat = impMat };
        }

        static Texture2D CopyTex(string dir, string name, string file, bool normal)
        {
            string from = System.IO.Path.Combine(dir, file);
            string dst = CharDir + "/Textures";
            string to = $"{dst}/T_{name}_{file}";
            // Không có bản tải gốc (máy khác / đã dọn Downloads) thì dùng texture
            // đã chép vào project từ trước — trả null sẽ xoá màu lính thành trắng.
            if (!System.IO.File.Exists(from)) return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
            EnvPaths.EnsureFolder(dst);
            System.IO.File.Copy(from, EnvPaths.ToFull(to), true);
            AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(to);
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.maxTextureSize = 1024;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        static string BuildCrowd()
        {
            var stand = Prepare("LinhDung");
            var kneel = Prepare("LinhQuy");
            if (stand == null || kneel == null) return "Crowd: thiếu mô hình lính";

            var world = EnvWorld.Build();
            var rng = new System.Random(939);
            var standM = new List<Matrix4x4>(); var kneelM = new List<Matrix4x4>();

            void Add(Vector2 p, float yaw, bool kneeling)
            {
                float h = world.Sample(world.H, p.x, p.y);
                if (h < 1.0f) return;   // không đứng dưới nước / bãi triều
                var m = Matrix4x4.TRS(new Vector3(p.x, h - 0.03f, p.y), Quaternion.Euler(0, yaw + R(rng, -12, 12), 0),
                                      Vector3.one * SoldierHeight * R(rng, 0.92f, 1.06f) * (kneeling ? 0.62f : 1f));
                (kneeling ? kneelM : standM).Add(m);
            }

            // Phục kích dưới tán rừng hai bờ, sát ngoài mép vùng chơi, quay mặt ra sông.
            var groups = new List<(Vector2 c, float yaw)>();
            for (float x = 8; x <= 88; x += 16) groups.Add((new Vector2(x + R(rng, -3, 3), 61 + R(rng, -1.5f, 2)), 180));
            for (float x = 14; x <= 86; x += 18) groups.Add((new Vector2(x + R(rng, -3, 3), -5 + R(rng, -2, 1.5f)), 0));
            foreach (var (c, yaw) in groups)
            {
                int n = rng.Next(12, 20);
                for (int i = 0; i < n; i++)
                {
                    var p = c + new Vector2(R(rng, -6, 6), R(rng, -2.5f, 2.5f));
                    if (EnvLayout.InClearing(p)) continue;
                    Add(p, yaw, rng.NextDouble() < 0.6);
                }
            }
            // Hàng quân trong trại, giữa lều và dãy cờ.
            foreach (var s in EnvLayout.Sites)
            {
                if (s.kind != EnvLayout.Kind.Camp) continue;
                var face = Quaternion.Euler(0, s.facingDeg, 0);
                int cols = s.radius > 10 ? 8 : 5;
                for (int row = 0; row < 2; row++)
                for (int i = 0; i < cols; i++)
                {
                    var local = face * new Vector3((i - (cols - 1) * 0.5f) * 1.3f, 0, -s.radius * 0.45f - row * 1.3f);
                    Add(s.centre + new Vector2(local.x, local.z), s.facingDeg + 180, false);
                }
            }

            var set = AssetDatabase.LoadAssetAtPath<EnvScatterSet>(CrowdAsset);
            if (set == null) { set = ScriptableObject.CreateInstance<EnvScatterSet>(); AssetDatabase.CreateAsset(set, CrowdAsset); }
            set.layers.Clear();
            foreach (var (sd, list) in new[] { (stand, standM), (kneel, kneelM) })
                set.layers.Add(new EnvScatterLayer
                {
                    name = "Crowd_" + sd.name,
                    instances = list.ToArray(),
                    cullDistance = 420f,
                    lowQualityThinning = 0.4f,
                    lods = new[]
                    {
                        new EnvScatterLod { mesh = sd.mesh, materials = new[] { sd.mat }, maxDistance = 38f, shadows = ShadowCastingMode.On },
                        new EnvScatterLod { mesh = sd.impostor, materials = new[] { sd.impMat }, maxDistance = 420f, shadows = ShadowCastingMode.Off },
                    },
                });
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();

            var holder = GameObject.Find("Moi Truong/Cay Co");
            if (holder != null && holder.TryGetComponent<EnvScatterRenderer>(out var r))
            {
                var sets = new List<EnvScatterSet>(r.sets ?? new EnvScatterSet[0]);
                if (!sets.Contains(set)) sets.Add(set);
                r.sets = sets.ToArray();
                r.Rebuild();
                EditorUtility.SetDirty(r);
            }
            return $"Crowd: {standM.Count} đứng, {kneelM.Count} quỳ";
        }

        // ========================================================== hạm đội
        static string BuildFleet()
        {
            var root = GameObject.Find("Moi Truong").transform;
            var fleet = root.Find("Ham Doi Nen");
            if (fleet != null) Object.DestroyImmediate(fleet.gameObject);
            fleet = new GameObject("Ham Doi Nen").transform;
            fleet.SetParent(root, false);

            var kinds = new (string prefab, float length, int count)[]
            {
                ("LauThuyen", 8.4f, 2), ("MongDong", 4f, 10), ("ThuyenChien", 6.4f, 22),
            };
            var rng = new System.Random(938);
            var used = new List<Vector2>();
            int made = 0;
            foreach (var (prefab, length, count) in kinds)
            {
                var src = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Enemies/{prefab}.prefab");
                if (src == null) continue;
                for (int i = 0; i < count; i++)
                {
                    // Đội hình chữ V mở về phía biển, mũi nhọn hướng vào cửa sông (Tây).
                    Vector2 p = default; bool ok = false;
                    for (int tries = 0; tries < 60 && !ok; tries++)
                    {
                        float depth = prefab == "LauThuyen" ? R(rng, 150, 170) : R(rng, 128, 235);
                        float spread = (depth - 120) * 0.55f;
                        p = new Vector2(depth, 28 + R(rng, -spread, spread));
                        ok = EnvWorld.SeaDepthDist(p.x, p.y) > 6f;
                        foreach (var q in used) if ((q - p).sqrMagnitude < 36) { ok = false; break; }
                    }
                    if (!ok) continue;
                    used.Add(p);
                    var go = CopyVisual(src, fleet, $"{prefab} {i}");
                    go.transform.position = new Vector3(p.x, 0, p.y);
                    go.transform.rotation = Quaternion.Euler(0, -90 + R(rng, -8, 8), 0);
                    var bob = go.AddComponent<EnvDecorBob>();
                    bob.hullLength = length;
                    bob.draft = 0.1f;
                    made++;
                }
            }
            // Tắt sẵn — xem EnvBackdrop.BuildSeaLanes: hạm đội đứng yên làm lộ điểm sinh.
            fleet.gameObject.SetActive(false);
            return $"Fleet: {made} thuyền (đang tắt)";
        }

        public static GameObject CopyVisual(GameObject src, Transform parent, string name) => EnvPropsBuilder.CopyVisual(src, parent, name);
    }
}
