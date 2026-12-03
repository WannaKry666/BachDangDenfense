using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Thay PHẦN HÌNH của prefab gameplay bằng mô hình Meshy mới, giữ nguyên mọi
    /// thứ còn lại (script, collider, Muzzle, thanh máu, vòng chọn, kích thước).
    ///
    /// Mô hình mới được "đặt vừa khuôn" mô hình cũ: cùng trục dài, cùng chiều
    /// cao (công trình) hoặc cùng chiều dài (thuyền, đạn), cùng tâm và cùng mặt
    /// đáy. Renderer cũ chỉ bị TẮT chứ không xoá — script nào đang trỏ vào
    /// transform cũ (ShipBob.hull, v.v.) vẫn còn nguyên.
    /// </summary>
    public static class EnvAssetUpgrader
    {
        const string ModelDir = "Assets/_Project/Art/Models/V2";
        const string NewName = "Hinh V2";

        public enum Fit { Height, Length }

        sealed class Job
        {
            public string prefab, model; public Fit fit; public string[] replace; public bool rootMesh; public bool flipLong; public bool tipForward;
        }

        static readonly Job[] Jobs =
        {
            new Job { prefab = "Towers/ThapCungThu", model = "ThapCungThu_V2", fit = Fit.Height, replace = new[] { "ThapCungThu_Meshy" } },
            new Job { prefab = "Towers/MayBanDa", model = "MayBanDa_V2", fit = Fit.Length, replace = new[] { "Than" } },
            new Job { prefab = "Towers/DoanhTrai", model = "DoanhTrai_V2", fit = Fit.Height, replace = new[] { "Than", "Co Hieu" } },
            // V3: dựng từ ảnh concept (thuyền thấp, thon, mắt vẽ ở mũi, không buồm) — bản V2 có buồm, cao và thô.
            new Job { prefab = "ThuyenNhoQuanTa", model = "ThuyenNhoQuanTa_V3", fit = Fit.Length, replace = new[] { "Than Thuyen" } },
            new Job { prefab = "Towers/MuiTen", model = "MuiTen_V2", fit = Fit.Length, rootMesh = true, tipForward = true },
            new Job { prefab = "Towers/VienDa", model = "VienDa_V2", fit = Fit.Length, rootMesh = true },
            // Mũi tên cung (MuiTenCung) dựng thủ tục — xem BuildBowArrow. Mẫu Meshy
            // cho ra hai que tre bắt chéo, không phải mũi tên.
        };

        public static string UpgradeAll(string only = null)
        {
            var log = new System.Text.StringBuilder();
            foreach (var j in Jobs)
            {
                if (only != null && !j.prefab.EndsWith(only)) continue;
                log.AppendLine(Upgrade(j));
            }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        /// <summary>
        /// Mũi tên cung mảnh cho tháp cung: cán tre dài 1,1 (bằng mũi tên cũ), đầu
        /// sắt nhọn, ba lông đuôi. Trục bay +Z. Ba submesh: cán, đầu, lông.
        /// </summary>
        public static string BuildBowArrow()
        {
            const float L = 1.1f, r = 0.014f;
            var b = new EnvMeshBuilder(3);
            float z0 = -L * 0.5f, z1 = L * 0.5f - 0.09f;
            var zero = new[] { 0f, 0f };
            b.Tube(0, new[] { new Vector3(0, 0, z0), new Vector3(0, 0, z1) }, new[] { r, r }, 6, 0.05f, 1f, zero, 0);
            // Đầu mũi: chóp bốn cạnh (bodkin).
            b.Tube(1, new[] { new Vector3(0, 0, z1 - 0.01f), new Vector3(0, 0, z1 + 0.03f), new Vector3(0, 0, L * 0.5f) },
                   new[] { r * 1.2f, r * 1.9f, 0.0015f }, 4, 1f, 1f, new[] { 0f, 0f, 0f }, 0);
            // Lông đuôi: 3 tấm tam giác lệch 120°.
            for (int i = 0; i < 3; i++)
            {
                var rot = Quaternion.AngleAxis(i * 120f, Vector3.forward);
                var up = rot * Vector3.up;
                var n = rot * Vector3.right;
                var tan = new Vector4(0, 0, 1, -1);
                var col = new Color(0, 0, 0, 1);
                int a = b.Add(new Vector3(0, 0, z0 + 0.02f) + up * r, n, tan, new Vector2(0, 0), col);
                int c = b.Add(new Vector3(0, 0, z0 + 0.17f) + up * r, n, tan, new Vector2(1, 0), col);
                int d = b.Add(new Vector3(0, 0, z0 + 0.05f) + up * (r + 0.035f), n, tan, new Vector2(0.2f, 1), col);
                b.Tri(2, a, d, c);
            }
            var mesh = EnvTreeFactory.SaveMesh(b.ToMesh("MuiTenCung"), $"{ModelDir}/MuiTenCung_Mesh.asset");

            Material Lit(string name, Color c, float smooth, bool twoSided)
            {
                string mp = $"{ModelDir}/{name}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, mp); }
                m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
                if (twoSided) m.SetFloat("_Cull", 0);
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                return m;
            }
            // Lit thường, KHÔNG dùng shader Vegetation: shader đó đục lỗ mọi thứ sát ống kính.
            var shaft = Lit("M_MuiTenCung_Can", new Color(0.66f, 0.55f, 0.36f), 0.3f, false);
            var head = Lit("M_MuiTenCung_Dau", new Color(0.18f, 0.18f, 0.19f), 0.55f, false);
            var fletch = Lit("M_MuiTenCung_Long", new Color(0.72f, 0.7f, 0.64f), 0.1f, true);

            string path = "Assets/_Project/Prefabs/Towers/MuiTenCung.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.transform.localScale = Vector3.one;
                root.GetComponent<MeshFilter>().sharedMesh = mesh;
                root.GetComponent<MeshRenderer>().sharedMaterials = new[] { shaft, head, fletch };
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            return "MuiTenCung: mũi tên thủ tục " + mesh.triangles.Length / 3 + " tam giác";
        }

        /// <summary>
        /// Tấm chắn nước trong lòng thuyền (shader BachDang/WaterMask) cho thuyền
        /// quân ta: dò bề ngang lòng thuyền theo từng lát dọc thân ở ngay mực
        /// nước (bỏ mái chèo chìa ra ngoài), dựng dải tứ giác cao hơn mực nước
        /// một chút. <paramref name="draftWorld"/> = AlliedUnit.draft.
        /// </summary>
        public static string AddHullWaterMask(string prefab = "ThuyenNhoQuanTa", float draftWorld = 0.12f)
        {
            string path = $"Assets/_Project/Prefabs/{prefab}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var hull = root.transform.Find(NewName);
                if (hull == null) return prefab + ": thiếu " + NewName;
                var old = hull.Find("Chan Nuoc");
                if (old != null) Object.DestroyImmediate(old.gameObject);

                var v = hull.GetComponent<MeshFilter>().sharedMesh.vertices;
                float s = hull.lossyScale.y;
                float wl = draftWorld / s;                 // mực nước, toạ độ mesh
                float lift = 0.06f / s;                    // cao hơn mực nước (chừa sóng lừng)
                var b = new Bounds(v[0], Vector3.zero); foreach (var p in v) b.Encapsulate(p);
                bool longZ = b.size.z >= b.size.x;
                float L0 = longZ ? b.min.z : b.min.x, L1 = longZ ? b.max.z : b.max.x;
                float cross = longZ ? b.center.x : b.center.z;
                // Bề ngang thân ở đáy (không có mái chèo) làm trần cho mỗi lát.
                float keelHalf = 0f;
                foreach (var p in v) if (p.y < wl * 0.6f) keelHalf = Mathf.Max(keelHalf, Mathf.Abs((longZ ? p.x : p.z) - cross));
                float cap = Mathf.Max(keelHalf * 1.6f, 1e-3f);

                const int N = 24;
                var left = new float[N + 1]; var right = new float[N + 1];
                for (int i = 0; i <= N; i++) { left[i] = 0; right[i] = 0; }
                foreach (var p in v)
                {
                    if (p.y > wl + lift * 2f) continue;
                    float a = longZ ? p.z : p.x, c = (longZ ? p.x : p.z) - cross;
                    if (Mathf.Abs(c) > cap) continue;
                    int i = Mathf.Clamp(Mathf.RoundToInt((a - L0) / (L1 - L0) * N), 0, N);
                    if (c < 0) left[i] = Mathf.Min(left[i], c); else right[i] = Mathf.Max(right[i], c);
                }
                var verts = new List<Vector3>(); var tris = new List<int>();
                for (int i = 0; i <= N; i++)
                {
                    float a = Mathf.Lerp(L0, L1, i / (float)N);
                    float l = left[i] * 0.88f, r = right[i] * 0.88f;
                    Vector3 P(float cc) => longZ ? new Vector3(cross + cc, wl + lift, a) : new Vector3(a, wl + lift, cross + cc);
                    verts.Add(P(l)); verts.Add(P(r));
                    if (i > 0) { int k = verts.Count - 4; tris.AddRange(new[] { k, k + 2, k + 3, k, k + 3, k + 1 }); }
                }
                var m = new Mesh { name = prefab + "_WaterMask" };
                m.SetVertices(verts); m.SetTriangles(tris, 0); m.RecalculateBounds();
                m = EnvTreeFactory.SaveMesh(m, $"{ModelDir}/{prefab}_WaterMask.asset");

                string mp = $"{ModelDir}/M_WaterMask.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (mat == null) { mat = new Material(Shader.Find("BachDang/WaterMask")); AssetDatabase.CreateAsset(mat, mp); }
                mat.enableInstancing = true;

                var go = new GameObject("Chan Nuoc");
                go.transform.SetParent(hull, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                go.layer = hull.gameObject.layer;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return $"{prefab}: tấm chắn nước {verts.Count} đỉnh ở mực {wl + lift:F3} (mesh)";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>
        /// Tấm chắn nước cho MỌI thuyền (ta và địch). Khác bản chỉ-thuyền-ta:
        ///  - Tính trong không gian gốc prefab rồi mới gắn vào thân (ShipBob lắc
        ///    thân chứ không lắc gốc) — tấm lắc cùng thân.
        ///  - Đặt cao hơn mực nước <paramref name="lift"/> (mặc định 0,2): đủ trùm
        ///    sóng lừng + nhịp dập dềnh + nghiêng/chúi của ShipBob, nhưng không
        ///    vượt quá 80% mạn thuyền để khỏi lòi ra ngoài.
        /// Mực nước trong gốc prefab = draft (gốc đặt ở WaterY − draft).
        /// </summary>
        public static string AddWaterMasksAll(float lift = 0.2f)
        {
            var log = new System.Text.StringBuilder();
            var jobs = new List<(string prefab, float draft)>();
            var ally = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/ThuyenNhoQuanTa.prefab");
            jobs.Add(("ThuyenNhoQuanTa", ally.GetComponent<BachDang.Gameplay.AlliedUnit>().draft));
            foreach (var guid in AssetDatabase.FindAssets("t:EnemyData"))
            {
                var d = AssetDatabase.LoadAssetAtPath<BachDang.Gameplay.EnemyData>(AssetDatabase.GUIDToAssetPath(guid));
                if (d == null || d.prefab == null) continue;
                string p = AssetDatabase.GetAssetPath(d.prefab).Replace("Assets/_Project/Prefabs/", "").Replace(".prefab", "");
                jobs.Add((p, d.draft));
            }
            foreach (var (prefab, draft) in jobs) log.AppendLine(MaskOne(prefab, draft, lift));
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static string MaskOne(string prefab, float draft, float lift)
        {
            string path = $"Assets/_Project/Prefabs/{prefab}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t != null && t.name == "Chan Nuoc") Object.DestroyImmediate(t.gameObject);

                // Thân = mesh lớn nhất đang bật, không phải lính / thanh máu / vòng chọn.
                MeshRenderer hull = null;
                foreach (var mr in root.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!mr.enabled || mr.GetComponentInParent<BachDang.Gameplay.CrewMember>() != null) continue;
                    var mat = mr.sharedMaterial;
                    if (mat != null && (mat.name.StartsWith("M_Health") || mat.name.StartsWith("M_AllySel"))) continue;
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    if (hull == null || mf.sharedMesh.vertexCount > hull.GetComponent<MeshFilter>().sharedMesh.vertexCount) hull = mr;
                }
                if (hull == null) return prefab + ": không thấy thân";

                var toRoot = root.transform.worldToLocalMatrix * hull.transform.localToWorldMatrix;
                var src = hull.GetComponent<MeshFilter>().sharedMesh.vertices;
                var v = new Vector3[src.Length];
                for (int i = 0; i < v.Length; i++) v[i] = toRoot.MultiplyPoint3x4(src[i]);
                float rs = root.transform.lossyScale.y;
                float wl = draft / rs;

                var b = new Bounds(v[0], Vector3.zero); foreach (var p in v) b.Encapsulate(p);
                bool longZ = b.size.z >= b.size.x;
                float L0 = longZ ? b.min.z : b.min.x, L1 = longZ ? b.max.z : b.max.x;
                float cross = longZ ? b.center.x : b.center.z;
                // Bề ngang đáy (dưới mực nước, không có mái chèo) làm trần bề ngang mỗi lát.
                float keelHalf = 0f;
                foreach (var p in v) if (p.y < wl) keelHalf = Mathf.Max(keelHalf, Mathf.Abs((longZ ? p.x : p.z) - cross));
                float cap = Mathf.Max(keelHalf * 1.5f, 1e-3f);

                // Mạn thuyền ở giữa thân: không để tấm cao quá 80% mạn.
                var sides = new List<float>();
                foreach (var p in v)
                {
                    float a = (longZ ? p.z : p.x) - (longZ ? b.center.z : b.center.x);
                    float c = Mathf.Abs((longZ ? p.x : p.z) - cross);
                    if (Mathf.Abs(a) < (L1 - L0) * 0.2f && c > keelHalf * 0.7f && c < cap && p.y > wl) sides.Add(p.y);
                }
                sides.Sort();
                float gunwale = sides.Count > 0 ? sides[sides.Count * 9 / 10] : wl + lift / rs * 2f;
                float h = Mathf.Min(wl + lift / rs, wl + (gunwale - wl) * 0.9f);

                const int N = 28;
                var left = new float[N + 1]; var right = new float[N + 1];
                foreach (var p in v)
                {
                    if (p.y > h) continue;
                    float a = longZ ? p.z : p.x, c = (longZ ? p.x : p.z) - cross;
                    if (Mathf.Abs(c) > cap) continue;
                    int i = Mathf.Clamp(Mathf.RoundToInt((a - L0) / (L1 - L0) * N), 0, N);
                    if (c < 0) left[i] = Mathf.Min(left[i], c); else right[i] = Mathf.Max(right[i], c);
                }
                var verts = new List<Vector3>(); var tris = new List<int>();
                for (int i = 0; i <= N; i++)
                {
                    float a = Mathf.Lerp(L0, L1, i / (float)N);
                    float l = left[i] * 0.9f, r = right[i] * 0.9f;
                    Vector3 P(float cc) => longZ ? new Vector3(cross + cc, h, a) : new Vector3(a, h, cross + cc);
                    verts.Add(P(l)); verts.Add(P(r));
                    if (i > 0) { int k = verts.Count - 4; tris.AddRange(new[] { k, k + 2, k + 3, k, k + 3, k + 1 }); }
                }
                // Đổi sang không gian thân để gắn làm con của thân.
                var toHull = hull.transform.worldToLocalMatrix * root.transform.localToWorldMatrix;
                for (int i = 0; i < verts.Count; i++) verts[i] = toHull.MultiplyPoint3x4(verts[i]);
                var m = new Mesh { name = prefab.Replace("/", "_") + "_WaterMask" };
                m.SetVertices(verts); m.SetTriangles(tris, 0); m.RecalculateBounds();
                m = EnvTreeFactory.SaveMesh(m, $"{ModelDir}/{prefab.Replace("/", "_")}_WaterMask.asset");

                string mp = $"{ModelDir}/M_WaterMask.mat";
                var matM = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (matM == null) { matM = new Material(Shader.Find("BachDang/WaterMask")); AssetDatabase.CreateAsset(matM, mp); }

                var go = new GameObject("Chan Nuoc");
                go.transform.SetParent(hull.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r2 = go.AddComponent<MeshRenderer>();
                r2.sharedMaterial = matM; r2.shadowCastingMode = ShadowCastingMode.Off; r2.receiveShadows = false;
                go.layer = hull.gameObject.layer;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return $"{prefab}: chắn nước cao {(h - wl) * rs:F2} trên mực nước (mạn {(gunwale - wl) * rs:F2})";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>Đảo chiều trục dài (ví dụ mũi tên ngược đầu) rồi chạy lại cho một prefab.</summary>
        public static string Flip(string prefabSuffix)
        {
            foreach (var j in Jobs) if (j.prefab.EndsWith(prefabSuffix)) { j.flipLong = !j.flipLong; return Upgrade(j); }
            return "không thấy " + prefabSuffix;
        }

        static string Upgrade(Job j)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{j.model}.glb");
            if (src == null) return $"{j.prefab}: thiếu {j.model}.glb";
            string path = $"Assets/_Project/Prefabs/{j.prefab}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var mat = Material(j.model);
                if (j.rootMesh)
                {
                    // Đạn: mesh nằm ngay trên gốc prefab (Projectile xoay gốc theo hướng bay, trục +Z).
                    // Mesh cũ là khối hộp dựng sẵn bị kéo dài bằng scale của gốc: khuôn phải
                    // tính theo kích thước THẬT, rồi đưa scale gốc về 1 để mesh mới không bị ép.
                    var mf = root.GetComponent<MeshFilter>();
                    var ob = mf.sharedMesh.bounds;
                    var sc = root.transform.localScale;
                    var oldB = new Bounds(Vector3.Scale(ob.center, sc), Vector3.Scale(ob.size, sc));
                    // Đạn bay theo +Z (Projectile xoay gốc bằng LookRotation): trục dài phải là Z.
                    if (j.tipForward && oldB.size.x > oldB.size.z) oldB.size = new Vector3(oldB.size.z, oldB.size.y, oldB.size.x);
                    root.transform.localScale = Vector3.one;
                    var mesh = BuildFitted(src, oldB, Matrix4x4.identity, j.fit, j.flipLong, j.model, j.tipForward);
                    mf.sharedMesh = mesh;
                    root.GetComponent<MeshRenderer>().sharedMaterial = mat;
                }
                else
                {
                    // Khuôn = hộp bao (trong không gian gốc prefab) của các renderer cũ.
                    var toRoot = root.transform.worldToLocalMatrix;
                    Bounds? box = null;
                    var olds = new List<MeshRenderer>();
                    foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (System.Array.IndexOf(j.replace, mr.name) < 0) continue;
                        olds.Add(mr);
                        var wb = mr.bounds;
                        foreach (var c in Corners(wb))
                        {
                            var lp = toRoot.MultiplyPoint3x4(c);
                            if (box == null) box = new Bounds(lp, Vector3.zero);
                            else { var b = box.Value; b.Encapsulate(lp); box = b; }
                        }
                    }
                    if (box == null) return $"{j.prefab}: không thấy renderer cũ ({string.Join(",", j.replace)})";

                    var old = root.transform.Find(NewName);
                    if (old != null) Object.DestroyImmediate(old.gameObject);
                    var mesh = BuildFitted(src, box.Value, Matrix4x4.identity, j.fit, j.flipLong, j.model);
                    var go = new GameObject(NewName);
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = ShadowCastingMode.On;
                    go.layer = olds[0].gameObject.layer;
                    foreach (var o in olds) o.enabled = false;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return $"{j.prefab}: đã thay bằng {j.model}";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++)
                yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
        }

        /// <summary>
        /// Gộp mesh của mô hình mới, xoay cho trục dài trùng trục dài của khuôn,
        /// thu phóng đều theo chiều cao/chiều dài khuôn, đặt tâm XZ và đáy trùng khuôn.
        /// </summary>
        internal static Mesh BuildFitted(GameObject src, Bounds target, Matrix4x4 space, Fit fit, bool flip, string name, bool tipForward = false)
        {
            var combine = new List<CombineInstance>();
            foreach (var mf in src.GetComponentsInChildren<MeshFilter>())
                combine.Add(new CombineInstance { mesh = mf.sharedMesh, transform = mf.transform.localToWorldMatrix });
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.CombineMeshes(combine.ToArray(), true, true);
            m.RecalculateBounds();

            var sb = m.bounds;
            bool srcLongX = sb.size.x >= sb.size.z;
            bool dstLongX = target.size.x >= target.size.z;
            // Xoay 90° quanh Y nếu trục dài lệch nhau; lật 180° nếu được yêu cầu.
            var rot = Quaternion.Euler(0, (srcLongX != dstLongX ? 90f : 0f) + (flip ? 180f : 0f), 0);
            var v = m.vertices; var n = m.normals; var t = m.tangents;
            for (int i = 0; i < v.Length; i++) v[i] = rot * (v[i] - sb.center);
            for (int i = 0; i < n.Length; i++) n[i] = rot * n[i];
            for (int i = 0; i < t.Length; i++) { var tv = rot * (Vector3)t[i]; t[i] = new Vector4(tv.x, tv.y, tv.z, t[i].w); }
            var rb = new Bounds(v[0], Vector3.zero); foreach (var p in v) rb.Encapsulate(p);

            // Mũi tên: đầu mũi phải ở +Z (hướng bay).
            if (tipForward)
            {
                float half = rb.extents.z, front = 0, back = 0;
                foreach (var p in v)
                {
                    float cross = Mathf.Abs(p.x) + Mathf.Abs(p.y - rb.center.y);
                    if (p.z > rb.center.z + half * 0.6f) front = Mathf.Max(front, cross);
                    if (p.z < rb.center.z - half * 0.6f) back = Mathf.Max(back, cross);
                }
                // Mẫu Meshy hiện tại: đầu broadhead xoè rộng hơn chùm lông ở phần mút,
                // nên đầu RỘNG hơn là mũi. Đổi mẫu thì xem lại bằng ảnh.
                if (front < back)
                {
                    var flipQ = Quaternion.Euler(0, 180, 0);
                    for (int i = 0; i < v.Length; i++) v[i] = flipQ * v[i];
                    for (int i = 0; i < n.Length; i++) n[i] = flipQ * n[i];
                    for (int i = 0; i < t.Length; i++) { var tv = flipQ * (Vector3)t[i]; t[i] = new Vector4(tv.x, tv.y, tv.z, t[i].w); }
                    rb = new Bounds(v[0], Vector3.zero); foreach (var p in v) rb.Encapsulate(p);
                }
            }

            float s = fit == Fit.Height
                ? target.size.y / Mathf.Max(rb.size.y, 1e-4f)
                : Mathf.Max(target.size.x, target.size.z) / Mathf.Max(Mathf.Max(rb.size.x, rb.size.z), 1e-4f);
            var offset = new Vector3(target.center.x, target.min.y, target.center.z) - new Vector3(rb.center.x, rb.min.y, rb.center.z) * s;
            for (int i = 0; i < v.Length; i++) v[i] = v[i] * s + offset;
            m.vertices = v; m.normals = n; if (t.Length == v.Length) m.tangents = t;
            m.RecalculateBounds();
            m.name = name;
            EnvPaths.EnsureFolder(ModelDir);
            return EnvTreeFactory.SaveMesh(m, $"{ModelDir}/{name}_Mesh.asset");
        }

        /// <summary>URP Lit từ texture Meshy, bỏ metallic (gỗ, tre, đá, lông vũ không có kim loại).</summary>
        internal static Material Material(string name)
        {
            string src = System.IO.Path.Combine(EnvPaths.DownloadRoot, "meshy", name + "_textures");
            string dst = ModelDir + "/Textures";
            EnvPaths.EnsureFolder(dst);
            Texture2D Copy(string file, bool normal)
            {
                string from = System.IO.Path.Combine(src, file);
                if (!System.IO.File.Exists(from)) return null;
                string to = $"{dst}/T_{name}_{file}";
                System.IO.File.Copy(from, EnvPaths.ToFull(to), true);
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
                var imp = (TextureImporter)AssetImporter.GetAtPath(to);
                imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                imp.maxTextureSize = 2048;
                imp.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
            }
            string mp = $"{ModelDir}/M_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, mp); }
            m.SetTexture("_BaseMap", Copy("base_color.png", false));
            var nrm = Copy("normal.png", true);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
            m.SetColor("_BaseColor", new Color(0.9f, 0.88f, 0.84f));
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.2f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
