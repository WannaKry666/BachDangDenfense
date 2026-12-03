using System.Collections.Generic;
using BachDang.Gameplay.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Ruộng lúa quanh các làng (EnvLayout, kiểu Village): lưới thửa chữ nhật xoay
    /// theo hướng làng, mỗi thửa một mặt phẳng có bờ đất. Trận đánh vào cuối năm
    /// (tháng Chạp) — mùa cấy vụ chiêm — nên phần lớn thửa là nước với mạ non,
    /// lác đác thửa lúa xanh; không có lúa chín.
    ///
    /// Thửa chỉ đặt chỗ đất bằng, khô, ngoài vùng chơi, ngoài khoảng trống làng
    /// và lũy tre, không dưới chân núi. Ruộng trên dốc thành bậc thang: mặt
    /// ruộng ở cao độ cao nhất của thửa, váy đất phủ xuống tới chân.
    /// Cây cỏ scatter mọc trong thửa bị bỏ. EnvMountains.Build chạy lại cái này
    /// sau khi cắt scatter từ bản gốc, nên hai công cụ chạy thứ tự nào cũng được.
    ///
    /// Chạy: <c>EnvRiceFields.Build()</c> (chạy lại được).
    /// </summary>
    public static class EnvRiceFields
    {
        const string MeshAsset = EnvPaths.Meshes + "/RiceFields_BachDang.asset";
        const string MatPath = EnvPaths.Materials + "/M_Env_Paddy.mat";
        const string ScatterAsset = EnvPaths.Data + "/EnvScatter_BachDang.asset";
        const string CrowdAsset = EnvPaths.Data + "/EnvCrowd_BachDang.asset";
        public const string HolderName = "Ruong Lua";

        const float PlotLength = 7.2f, PlotWidth = 5.2f;   // kể cả bờ
        const float BundWidth = 0.32f, BundHeight = 0.2f;
        const float MaxStep = 1.0f;                        // chênh cao tối đa trong một thửa
        const int PlotsPerVillage = 28;

        struct Plot
        {
            public Vector2 centre, along, across;   // along/across: vector đơn vị
            public float y, foot, stage, rnd;
        }

        public static string Build()
        {
            var world = EnvWorld.Build();
            return Build(world, EnvMountains.CoverProbe(world));
        }

        /// <param name="cover">Mặt núi cao hơn y bao nhiêu tại (x, z); âm = không có núi.</param>
        public static string Build(EnvWorld world, System.Func<float, float, float, float> cover)
        {
            var root = GameObject.Find("Moi Truong").transform;
            var holder = root.Find(HolderName);
            if (holder != null) Object.DestroyImmediate(holder.gameObject);
            holder = new GameObject(HolderName).transform;
            holder.SetParent(root, false);

            if (AssetDatabase.LoadMainAssetAtPath(MeshAsset) != null) AssetDatabase.DeleteAsset(MeshAsset);
            var bundle = ScriptableObject.CreateInstance<EnvMeshBundle>();
            AssetDatabase.CreateAsset(bundle, MeshAsset);
            var mat = BuildMaterial();

            var all = new List<Plot>();
            var log = new System.Text.StringBuilder();
            var rng = new System.Random(939);
            foreach (var s in EnvLayout.Sites)
            {
                if (s.kind != EnvLayout.Kind.Village) continue;
                var plots = Layout(world, cover, s, rng);
                all.AddRange(plots);
                log.Append($"{s.name}: {plots.Count} thửa; ");
                if (plots.Count == 0) continue;

                var mesh = BuildMesh(plots, s.name);
                AssetDatabase.AddObjectToAsset(mesh, bundle);
                var go = new GameObject(s.name);
                go.transform.SetParent(holder, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;   // bờ cao 0,2: bóng không đáng tiền
                mr.receiveShadows = true;
                go.layer = 2;   // Ignore Raycast như mọi vật môi trường
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }

            log.Append(TrimScatter(all));
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            return "Ruộng lúa: " + log;
        }

        // ------------------------------------------------------------ bố cục
        static List<Plot> Layout(EnvWorld w, System.Func<float, float, float, float> cover, EnvLayout.Site s, System.Random rng)
        {
            float a = s.facingDeg * Mathf.Deg2Rad;
            // Cùng quy ước với EnvPropsBuilder: Quaternion.Euler(0, facing, 0) * Vector3.right.
            var along = new Vector2(Mathf.Cos(a), -Mathf.Sin(a));
            var across = new Vector2(-along.y, along.x);
            float inner = s.radius + 6f, outer = s.radius + 34f;
            int ni = Mathf.CeilToInt(outer / PlotLength), nj = Mathf.CeilToInt(outer / PlotWidth);

            var candidates = new List<Plot>();
            for (int i = -ni; i <= ni; i++)
            for (int j = -nj; j <= nj; j++)
            {
                var c = s.centre + along * (i * PlotLength) + across * (j * PlotWidth);
                float d = (c - s.centre).magnitude;
                if (d < inner || d > outer) continue;
                if (TryPlot(w, cover, s, c, along, across, out var p)) candidates.Add(p);
            }

            // Thửa gần làng trước: ruộng bám quanh xóm chứ không rải lác đác.
            candidates.Sort((p, q) => (p.centre - s.centre).sqrMagnitude.CompareTo((q.centre - s.centre).sqrMagnitude));
            if (candidates.Count > PlotsPerVillage) candidates.RemoveRange(PlotsPerVillage, candidates.Count - PlotsPerVillage);
            for (int k = 0; k < candidates.Count; k++)
            {
                var p = candidates[k];
                double r = rng.NextDouble();
                // Tháng Chạp: 45% nước vừa cấy, 40% mạ đã bén, 15% lúa xanh.
                p.stage = r < 0.45 ? Mathf.Lerp(0.05f, 0.2f, (float)rng.NextDouble())
                        : r < 0.85 ? Mathf.Lerp(0.25f, 0.4f, (float)rng.NextDouble())
                        : Mathf.Lerp(0.45f, 0.6f, (float)rng.NextDouble());
                p.rnd = (float)rng.NextDouble();
                candidates[k] = p;
            }
            return candidates;
        }

        static bool TryPlot(EnvWorld w, System.Func<float, float, float, float> cover, EnvLayout.Site s,
                            Vector2 c, Vector2 along, Vector2 across, out Plot plot)
        {
            plot = default;
            float hl = PlotLength * 0.5f, hw = PlotWidth * 0.5f;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int u = -2; u <= 2; u++)
            for (int v = -2; v <= 2; v++)
            {
                var p = c + along * (hl * u / 2f) + across * (hw * v / 2f);
                if (EnvWorld.DistToPlay(p.x, p.y) < 4f) return false;                // vùng chơi
                if (w.Sample(w.DWater, p.x, p.y) < 3.5f) return false;              // sát nước
                foreach (var o in EnvLayout.Sites)                                    // khoảng trống + lũy tre
                    if ((p - o.centre).sqrMagnitude < (o.radius + 5f) * (o.radius + 5f)) return false;
                float h = w.Sample(w.H, p.x, p.y);
                if (cover(p.x, p.y, h) > -0.5f) return false;                        // chân núi
                lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
            }
            if (lo < 0.45f || hi > 8f || hi - lo > MaxStep) return false;
            plot = new Plot { centre = c, along = along, across = across, y = hi + 0.06f, foot = lo - 0.35f };
            return true;
        }

        // ------------------------------------------------------------ mesh
        static Mesh BuildMesh(List<Plot> plots, string name)
        {
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>();
            var cols = new List<Color>(); var tris = new List<int>();

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                for (int k = 0; k < 4; k++) { norms.Add(n); cols.Add(col); }
                uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
                // Thứ tự a-b-c-d ngược chiều kim đồng hồ khi nhìn từ phía pháp tuyến.
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
                tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            }

            foreach (var p in plots)
            {
                var al = new Vector3(p.along.x, 0, p.along.y);
                var ac = new Vector3(p.across.x, 0, p.across.y);
                var o = new Vector3(p.centre.x, 0, p.centre.y);
                float hl = PlotLength * 0.5f, hw = PlotWidth * 0.5f;
                float top = p.y + BundHeight;
                var field = new Color(p.stage, p.rnd, 0, 1);
                var earth = new Color(p.stage, p.rnd, 1, 1);
                Vector3 P(float u, float v, float y) => o + al * u + ac * v + Vector3.up * y;

                // Mặt ruộng (trong bờ).
                float iu = hl - BundWidth, iv = hw - BundWidth;
                Quad(P(-iu, -iv, p.y), P(iu, -iv, p.y), P(iu, iv, p.y), P(-iu, iv, p.y), Vector3.up, field,
                     new Vector2(-iu, -iv), new Vector2(iu, -iv), new Vector2(iu, iv), new Vector2(-iu, iv));

                // Bốn bờ: mặt trên + mặt trong; mặt ngoài liền với váy đất.
                // Mỗi cạnh mô tả bằng (đầu, cuối) theo chiều ngược kim đồng hồ quanh thửa, nhìn từ trên.
                var outer = new[] { P(-hl, -hw, 0), P(hl, -hw, 0), P(hl, hw, 0), P(-hl, hw, 0) };
                var innr = new[] { P(-iu, -iv, 0), P(iu, -iv, 0), P(iu, iv, 0), P(-iu, iv, 0) };
                for (int e = 0; e < 4; e++)
                {
                    int f = (e + 1) % 4;
                    Vector3 up(Vector3 v, float y) => new Vector3(v.x, y, v.z);
                    var edgeOut = (outer[f] - outer[e]).normalized;
                    var nOut = Vector3.Cross(Vector3.up, edgeOut).normalized;   // hướng ra ngoài thửa
                    Vector2 uv0 = new Vector2(0, 0), uv1 = new Vector2((outer[f] - outer[e]).magnitude, 0);

                    // mặt trên bờ
                    Quad(up(outer[e], top), up(outer[f], top), up(innr[f], top), up(innr[e], top), Vector3.up, earth, uv0, uv1, uv1, uv0);
                    // mặt trong bờ (nhìn từ trong ruộng)
                    Quad(up(innr[e], top), up(innr[f], top), up(innr[f], p.y), up(innr[e], p.y), -nOut, earth, uv0, uv1, uv1, uv0);
                    // váy đất: từ đỉnh bờ xuống dưới chân thửa
                    Quad(up(outer[e], p.foot), up(outer[f], p.foot), up(outer[f], top), up(outer[e], top), nOut, earth, uv0, uv1, uv1, uv0);
                }
            }

            var m = new Mesh { name = "Ruong_" + name.Replace(' ', '_') };
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs); m.SetColors(cols); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        static Material BuildMaterial()
        {
            var shader = Shader.Find("BachDang/Paddy");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, MatPath); }
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------ cắt cây cỏ
        static bool Inside(List<Plot> plots, Vector3 p, float margin)
        {
            foreach (var q in plots)
            {
                var d = new Vector2(p.x, p.z) - q.centre;
                if (Mathf.Abs(Vector2.Dot(d, q.along)) < PlotLength * 0.5f + margin &&
                    Mathf.Abs(Vector2.Dot(d, q.across)) < PlotWidth * 0.5f + margin) return true;
            }
            return false;
        }

        static string TrimScatter(List<Plot> plots)
        {
            var sb = new System.Text.StringBuilder("cây cỏ bỏ: ");
            foreach (var path in new[] { ScatterAsset, CrowdAsset })
            {
                var set = AssetDatabase.LoadAssetAtPath<EnvScatterSet>(path);
                if (set == null) continue;
                int removed = 0;
                foreach (var l in set.layers)
                {
                    var kept = new List<Matrix4x4>(l.instances.Length);
                    foreach (var m in l.instances)
                    {
                        if (Inside(plots, m.GetColumn(3), 0.8f)) { removed++; continue; }
                        kept.Add(m);
                    }
                    l.instances = kept.ToArray();
                }
                EditorUtility.SetDirty(set);
                sb.Append($"{System.IO.Path.GetFileNameWithoutExtension(path)} {removed}; ");
            }
            // Renderer đã gom lô instance: bắt dựng lại để đọc danh sách mới.
            foreach (var r in Object.FindObjectsByType<EnvScatterRenderer>(FindObjectsSortMode.None)) r.Rebuild();
            return sb.ToString();
        }
    }
}
