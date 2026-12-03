using System.Collections.Generic;
using BachDang.Gameplay.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Núi khép thung lũng (chốt 2026-10-01): bờ Bắc, bờ Nam và thượng nguồn.
    ///
    /// "Lòng thung lũng" = vùng camera lia (mở rộng cho làng / trại) + hành lang
    /// sông ngược lên thượng nguồn (khép lại ở x ≈ −185, sông khuất sau khúc quanh)
    /// + biển phía Đông. Ra khỏi lòng thung lũng bao xa thì núi cao bấy nhiêu:
    ///   0–50   đồi thấp phủ rừng (tán vẽ trong shader + cây thật rải ở chân)
    ///   40–185 khối núi và sống núi
    ///   28+    tháp đá vôi vách dựng (fenglin), càng xa càng cao
    /// Phía biển núi thấp dần thành mũi đất / đảo; sát mép thế giới (Tây, Bắc,
    /// Nam) núi nâng lên để không bao giờ thấy mép.
    ///
    /// Đất và cây bị núi phủ thì CẮT hẳn (tam giác địa hình nền, viền xa, cây cỏ).
    /// Bản gốc giữ ở các asset "_Goc" nên chạy lại bao nhiêu lần cũng cắt từ bản gốc.
    /// Không cast bóng: nắng chiều 21° thì một ngọn núi 60 đơn vị đổ bóng dài 150,
    /// trùm tối cả trận.
    /// </summary>
    public static class EnvMountains
    {
        const float Cell = 2f;
        const int N = 257;                                // 512 / 2 + 1 đỉnh mỗi cạnh
        const int Chunk = 32;                             // ô mỗi chunk (64 đơn vị)
        const string MeshDir = EnvPaths.Root + "/Mountains";
        const string MatPath = EnvPaths.Materials + "/M_Env_Mountain.mat";
        const string BackdropAsset = EnvPaths.Meshes + "/Backdrop_BachDang.asset";
        const string FarRingAsset = EnvPaths.Root + "/Sky/FarRing_Mesh.asset";
        const string ScatterAsset = EnvPaths.Data + "/EnvScatter_BachDang.asset";
        const string CrowdAsset = EnvPaths.Data + "/EnvCrowd_BachDang.asset";
        const string HillScatterAsset = EnvPaths.Data + "/EnvScatter_Nui.asset";

        /// <summary>Lòng thung lũng phẳng: tâm camera lia x −19…115, z −29…85, nới cho trại / làng.</summary>
        public static Rect Valley = Rect.MinMaxRect(-45f, -54f, 124f, 102f);

        static float X0 => EnvWorld.OriginX;
        static float Z0 => EnvWorld.OriginZ;

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        static float Fbm(float x, float z, int oct = 4)
        {
            float v = 0, a = 0.5f, f = 1;
            for (int i = 0; i < oct; i++) { v += a * Mathf.PerlinNoise(x * f + 31.7f * i, z * f - 17.3f * i); f *= 2.03f; a *= 0.5f; }
            return v / (1 - Mathf.Pow(0.5f, oct));
        }

        static float Hash(int x, int z, int s)
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + s * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
        }

        /// <summary>Chóp đá vôi vách dựng, đỉnh vòm gồ ghề (cùng dáng EnvWorld.Karst).</summary>
        static float Karst(float x, float z, float cell, float density, float hMin, float hMax, float rMin, float rMax, int seed)
        {
            int cx = Mathf.FloorToInt(x / cell), cz = Mathf.FloorToInt(z / cell);
            float best = 0;
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int gx = cx + i, gz = cz + j;
                if (Hash(gx, gz, seed) > density) continue;
                float px = (gx + 0.2f + 0.6f * Hash(gx, gz, seed + 1)) * cell;
                float pz = (gz + 0.2f + 0.6f * Hash(gx, gz, seed + 2)) * cell;
                float r = Mathf.Lerp(rMin, rMax, Hash(gx, gz, seed + 3));
                float hh = Mathf.Lerp(hMin, hMax, Hash(gx, gz, seed + 4));
                float d = Mathf.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz)) / r;
                d *= 1f + (Mathf.PerlinNoise(x * 0.08f + seed, z * 0.08f) - 0.5f) * 0.5f;
                if (d >= 1) continue;
                float wall = Mathf.Pow(Mathf.Clamp01((1 - d) / 0.45f), 0.5f);
                float dome = 0.86f + 0.14f * Mathf.Sqrt(Mathf.Clamp01(1 - d * d));
                float rough = 0.88f + 0.24f * Mathf.PerlinNoise(x * 0.21f + seed * 3.1f, z * 0.21f);
                best = Mathf.Max(best, hh * wall * dome * rough);
            }
            return best;
        }

        // ------------------------------------------------------------ thung lũng
        static bool Open(float x, float z)
        {
            if (Valley.Contains(new Vector2(x, z))) return true;
            foreach (var s in EnvLayout.Sites)
                if ((new Vector2(x, z) - s.centre).magnitude < s.radius + 16f) return true;
            if (x < -30f)
            {
                // Hành lang sông thượng nguồn hẹp dần rồi khép hẳn: sông khuất sau khúc quanh.
                float half = Mathf.Lerp(26f, 0f, Smooth(-120f, -185f, x));
                if (Mathf.Abs(z - EnvWorld.RiverCenterZ(x)) < half) return true;
            }
            if (x > 90f && EnvWorld.SeaDepthDist(Mathf.Max(x, 96f), z) > -14f) return true;
            return false;
        }

        static float MountainHeight(float x, float z, float d)
        {
            if (d <= 0f) return 0f;
            float f1 = Fbm(x * 0.011f, z * 0.011f);
            float hills = 17f * Smooth(3f, 50f, d) * (0.55f + 0.9f * Fbm(x * 0.03f + 11f, z * 0.03f - 4f));
            float massif = 55f * Smooth(40f, 185f, d) * (0.6f + 0.8f * f1);
            float ridged = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(x * 0.018f + 3f, z * 0.018f + 9f) - 1f);
            massif += 24f * ridged * ridged * Smooth(25f, 110f, d);
            float kar = Karst(x, z, 23f, 0.6f, 24f, 55f, 7.5f, 13f, 41) * Smooth(28f, 80f, d) * (1f + d / 250f);
            float h = Mathf.Max(hills + massif, kar + (hills + massif) * 0.45f);
            // Phía biển: thấp dần thành mũi đất, đảo.
            h *= 1f - 0.85f * Smooth(175f, 290f, x);
            // Sát mép thế giới Tây / Bắc / Nam: nâng lên che mép.
            float edge = Mathf.Min(x - X0, Mathf.Min(z - Z0, Z0 + EnvWorld.Size - z));
            h += 35f * Smooth(60f, 0f, edge) * (1f - Smooth(150f, 230f, x));
            return h;
        }

        // ------------------------------------------------------------- trường
        sealed class Field
        {
            public float[] F;      // cao độ cuối (max đất, núi)
            public float[] G;      // cao độ đất gốc
            public float[] D;      // khoảng cách ra khỏi lòng thung lũng
            public bool[] Bare;    // ngoài vùng còn giữ địa hình nền (đã xoá khi nướng skybox): không có đất thật
            public bool Covered(int i) => F[i] - G[i] > 0.3f || (Bare[i] && D[i] > 0f && F[i] > 0.3f);

            public float Sample(float[] a, float wx, float wz)
            {
                float fx = Mathf.Clamp((wx - X0) / Cell, 0, N - 1.001f), fz = Mathf.Clamp((wz - Z0) / Cell, 0, N - 1.001f);
                int x0 = (int)fx, z0 = (int)fz; float tx = fx - x0, tz = fz - z0;
                float p = a[z0 * N + x0], q = a[z0 * N + x0 + 1], r = a[(z0 + 1) * N + x0], s = a[(z0 + 1) * N + x0 + 1];
                return Mathf.Lerp(Mathf.Lerp(p, q, tx), Mathf.Lerp(r, s, tx), tz);
            }

            /// <summary>Mặt núi tại (x, z) cao hơn y bao nhiêu (âm = không có núi / núi thấp hơn).</summary>
            public float CoverAbove(float wx, float wz, float y)
            {
                float lift = Sample(F, wx, wz) - Sample(G, wx, wz);
                if (lift < 0.3f) return -1f;
                return Sample(F, wx, wz) - y;
            }

            public Vector3 Normal(int x, int z)
            {
                float l = F[z * N + Mathf.Max(x - 1, 0)], r = F[z * N + Mathf.Min(x + 1, N - 1)];
                float d = F[Mathf.Max(z - 1, 0) * N + x], u = F[Mathf.Min(z + 1, N - 1) * N + x];
                return new Vector3(l - r, 2f * Cell, d - u).normalized;
            }
        }

        /// <summary>
        /// Vùng các chunk địa hình nền còn giữ sau EnvSkyboxBaker (lưới chunk 32 từ gốc thế giới,
        /// ôm EnvSkyboxBaker.Keep). Ngoài vùng này đất đã bị xoá — chỉ còn viền xa thấp — nên
        /// cao độ EnvWorld ở đó (có chóp đá vôi riêng cao tới 46) KHÔNG còn hình thật: không được
        /// lấy nó làm cớ bỏ ô núi, nếu không mặt núi thủng đúng chỗ chóp cũ.
        /// </summary>
        static Rect KeptGround()
        {
            var k = EnvSkyboxBaker.Keep;
            float x0 = X0 + Mathf.Floor((k.xMin - X0) / 32f) * 32f, x1 = X0 + Mathf.Ceil((k.xMax - X0) / 32f) * 32f;
            float z0 = Z0 + Mathf.Floor((k.yMin - Z0) / 32f) * 32f, z1 = Z0 + Mathf.Ceil((k.yMax - Z0) / 32f) * 32f;
            return Rect.MinMaxRect(x0, z0, x1, z1);
        }

        static Field Compute(EnvWorld world)
        {
            var f = new Field { F = new float[N * N], G = new float[N * N], D = new float[N * N], Bare = new bool[N * N] };
            var kept = KeptGround();
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                int i = z * N + x;
                float wx = X0 + x * Cell, wz = Z0 + z * Cell;
                f.D[i] = Open(wx, wz) ? 0f : 1e6f;
                f.Bare[i] = !kept.Contains(new Vector2(wx, wz));
                f.G[i] = world.Sample(world.H, wx, wz);
            }
            Chamfer(f.D);
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                int i = z * N + x;
                float wx = X0 + x * Cell, wz = Z0 + z * Cell;
                float h = MountainHeight(wx, wz, f.D[i] * Cell);
                f.F[i] = h > 0.3f ? Mathf.Max(f.G[i], EnvWorld.LandY + h) : f.G[i];
            }
            return f;
        }

        static void Chamfer(float[] d)
        {
            const float a = 1f, b = 1.4142f;
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                int i = z * N + x; float v = d[i];
                if (x > 0) v = Mathf.Min(v, d[i - 1] + a);
                if (z > 0) v = Mathf.Min(v, d[i - N] + a);
                if (x > 0 && z > 0) v = Mathf.Min(v, d[i - N - 1] + b);
                if (x < N - 1 && z > 0) v = Mathf.Min(v, d[i - N + 1] + b);
                d[i] = v;
            }
            for (int z = N - 1; z >= 0; z--)
            for (int x = N - 1; x >= 0; x--)
            {
                int i = z * N + x; float v = d[i];
                if (x < N - 1) v = Mathf.Min(v, d[i + 1] + a);
                if (z < N - 1) v = Mathf.Min(v, d[i + N] + a);
                if (x < N - 1 && z < N - 1) v = Mathf.Min(v, d[i + N + 1] + b);
                if (x > 0 && z < N - 1) v = Mathf.Min(v, d[i + N - 1] + b);
                d[i] = v;
            }
        }

        // ---------------------------------------------------------------- dựng
        public static string Build()
        {
            var log = new System.Text.StringBuilder();
            var world = EnvWorld.Build();
            var f = Compute(world);
            var root = GameObject.Find("Moi Truong").transform;

            var mat = BuildMaterial();
            var meshes = BuildMeshes(f);
            var holder = root.Find("Nui");
            if (holder != null) Object.DestroyImmediate(holder.gameObject);
            holder = new GameObject("Nui").transform;
            holder.SetParent(root, false);
            int tris = 0;
            foreach (var m in meshes)
            {
                var go = new GameObject(m.name);
                go.transform.SetParent(holder, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                go.layer = 2;   // Ignore Raycast: không chen vào raycast đặt tháp / chọn quân
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                tris += m.triangles.Length / 3;
            }
            log.AppendLine($"Núi: {meshes.Count} chunk, {tris} tam giác");

            log.AppendLine(TrimMeshes(f, root));
            // TrimMeshes cắt viền xa lại từ bản gốc: hành lang thượng nguồn phải khoét lại.
            if (root.Find(EnvUpstream.HolderName) != null) log.AppendLine(EnvUpstream.Build(world, f.CoverAbove));
            log.AppendLine(TrimScatter(f));
            // TrimScatter cắt lại từ bản gốc, nên cây cỏ trong ruộng mọc lại: dựng ruộng lại theo.
            if (root.Find(EnvRiceFields.HolderName) != null) log.AppendLine(EnvRiceFields.Build(world, f.CoverAbove));
            log.AppendLine(PlantHillTrees(f, root));
            log.AppendLine(CheckBuried(f, root));

            // Vành sương mép vùng giữ (EnvSkyboxBaker) để giấu chỗ địa hình thật gặp skybox chụp sẵn.
            // Núi đã che mép đó, còn tấm sương nằm ngang thì nhìn góc thấp thành một vệt sáng kẻ ngang trời. Tắt, không xoá.
            var ring = root.Find("Suong/Vanh Suong");
            if (ring != null) ring.gameObject.SetActive(false);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            return log.ToString();
        }

        static Material BuildMaterial()
        {
            var shader = Shader.Find("BachDang/Mountain");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, MatPath); }
            mat.shader = shader;
            // Dùng chung texture đá vôi với các đảo đá (M_Env_Rock_Karst, Rock051).
            var karst = AssetDatabase.LoadAssetAtPath<Material>(EnvPaths.Materials + "/M_Env_Rock_Karst.mat");
            if (karst != null)
                foreach (var p in new[] { "_BaseMap", "_BumpMap", "_MaskMap" })
                    mat.SetTexture(p, karst.GetTexture(p));
            mat.SetVector("_ValleyRect", new Vector4(Valley.xMin, Valley.yMin, Valley.xMax, Valley.yMax));
            mat.SetFloat("_CanopySlope", 0.45f);   // sườn khá dốc vẫn phủ rừng; chỉ vách dựng lộ đá
            mat.SetFloat("_ForestTop", 95f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static List<Mesh> BuildMeshes(Field f)
        {
            EnvPaths.EnsureFolder(MeshDir);
            var list = new List<Mesh>();
            int cells = N - 1;
            for (int cz = 0; cz < cells; cz += Chunk)
            for (int cx = 0; cx < cells; cx += Chunk)
            {
                var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tris = new List<int>();
                var map = new Dictionary<int, int>();
                int V(int x, int z)
                {
                    int key = z * N + x;
                    if (map.TryGetValue(key, out int vi)) return vi;
                    // Đỉnh chưa nhô khỏi mặt đất: cắm xuống dưới đất để hai mặt cắt nhau gọn, không chồng (z-fight).
                    float y = f.Covered(key) ? f.F[key] : f.G[key] - 0.6f;
                    verts.Add(new Vector3(X0 + x * Cell, y, Z0 + z * Cell));
                    norms.Add(f.Normal(x, z));
                    map[key] = verts.Count - 1;
                    return verts.Count - 1;
                }
                for (int z = cz; z < Mathf.Min(cz + Chunk, cells); z++)
                for (int x = cx; x < Mathf.Min(cx + Chunk, cells); x++)
                {
                    int i00 = z * N + x, i10 = i00 + 1, i01 = i00 + N, i11 = i01 + 1;
                    if (!(f.Covered(i00) || f.Covered(i10) || f.Covered(i01) || f.Covered(i11))) continue;
                    int a = V(x, z), b = V(x + 1, z), c = V(x + 1, z + 1), d = V(x, z + 1);
                    tris.Add(a); tris.Add(d); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(b);
                }
                if (tris.Count == 0) continue;
                var m = new Mesh { name = $"Nui_{cx / Chunk}_{cz / Chunk}" };
                m.SetVertices(verts); m.SetNormals(norms); m.SetTriangles(tris, 0);
                m.RecalculateBounds();
                // Bounds nới lên trên: shader hạ núi trước camera nhưng không bao giờ nâng.
                list.Add(SaveMesh(m, $"{MeshDir}/{m.name}.asset"));
            }
            // Dọn chunk cũ không còn dùng (núi đổi dáng thì số chunk đổi).
            var keep = new HashSet<string>(); foreach (var m in list) keep.Add(AssetDatabase.GetAssetPath(m));
            foreach (var g in AssetDatabase.FindAssets("Nui_ t:Mesh", new[] { MeshDir }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (!keep.Contains(p)) AssetDatabase.DeleteAsset(p);
            }
            return list;
        }


        /// <summary>
        /// Ghi mesh vào asset, giữ GUID. KHÔNG dùng EnvTreeFactory.SaveMesh ở đây: nó chép
        /// bằng CopySerialized — dữ liệu CPU đổi (collider thấy) nhưng buffer GPU vẫn là
        /// mesh cũ, nên dựng lại núi xong thì hình vẽ ra vẫn là núi lần trước, thủng lỗ
        /// chỗ hai bản lệch nhau. Ghi qua Mesh API thì GPU được nạp lại.
        /// </summary>
        static Mesh SaveMesh(Mesh m, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(m, path); return m; }
            existing.Clear();
            existing.indexFormat = m.indexFormat;
            existing.SetVertices(m.vertices);
            existing.SetNormals(m.normals);
            existing.SetTriangles(m.triangles, 0);
            existing.RecalculateBounds();
            existing.UploadMeshData(false);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(m);
            return existing;
        }
        // ---------------------------------------------------------- cắt đất thừa
        /// <summary>Bản gốc của một asset (tạo một lần), để mỗi lần chạy cắt từ bản chưa cắt.</summary>
        /// <summary>Tra mặt núi cho công cụ khác (EnvRiceFields): núi cao hơn y bao nhiêu tại (x, z).</summary>
        public static System.Func<float, float, float, float> CoverProbe(EnvWorld world) => Compute(world).CoverAbove;

        static string Original(string path)
        {
            string orig = path.Replace(".asset", "_Goc.asset");
            if (AssetDatabase.LoadMainAssetAtPath(orig) == null) AssetDatabase.CopyAsset(path, orig);
            return orig;
        }

        static Dictionary<string, Mesh> MeshesIn(string path)
        {
            var d = new Dictionary<string, Mesh>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Mesh m) d[m.name] = m;
            return d;
        }

        /// <summary>Bỏ tam giác nằm hẳn dưới mặt núi (cả 3 đỉnh bị phủ ≥ 0,8).</summary>
        static int Trim(Mesh target, Mesh original, Field f)
        {
            var v = original.vertices;
            var t = original.triangles;
            var keep = new List<int>(t.Length);
            for (int k = 0; k < t.Length; k += 3)
            {
                bool hidden = true;
                for (int e = 0; e < 3 && hidden; e++)
                {
                    var p = v[t[k + e]];
                    if (f.CoverAbove(p.x, p.z, p.y) < 0.8f) hidden = false;
                }
                if (!hidden) { keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]); }
            }
            target.SetTriangles(keep, 0);
            EditorUtility.SetDirty(target);
            return (t.Length - keep.Count) / 3;
        }

        static string TrimMeshes(Field f, Transform root)
        {
            int cut = 0, emptied = 0;
            var origB = MeshesIn(Original(BackdropAsset));
            var back = root.Find("Dia Hinh Ngoai");
            foreach (Transform c in back)
            {
                var mf = c.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !origB.TryGetValue(mf.sharedMesh.name, out var o)) continue;
                cut += Trim(mf.sharedMesh, o, f);
                bool empty = mf.sharedMesh.triangles.Length == 0;
                c.GetComponent<MeshRenderer>().enabled = !empty;
                if (empty) emptied++;
            }
            int cutRing = 0;
            var ring = root.Find("Vien Xa");
            var origR = MeshesIn(Original(FarRingAsset));
            // Asset một mesh: bản chép đổi tên mesh theo tên file, nên lấy mesh duy nhất.
            Mesh oRing = null; foreach (var m in origR.Values) oRing = m;
            if (ring != null && oRing != null)
                cutRing = Trim(ring.GetComponent<MeshFilter>().sharedMesh, oRing, f);
            return $"Cắt địa hình nền: {cut} tam giác ({emptied} chunk rỗng, tắt renderer); viền xa: {cutRing} tam giác";
        }

        static string TrimScatter(Field f)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var path in new[] { ScatterAsset, CrowdAsset })
            {
                var set = AssetDatabase.LoadAssetAtPath<EnvScatterSet>(path);
                var orig = AssetDatabase.LoadAssetAtPath<EnvScatterSet>(Original(path));
                if (set == null || orig == null) continue;
                int removed = 0;
                foreach (var l in set.layers)
                {
                    var ol = orig.layers.Find(x => x.name == l.name);
                    if (ol == null) continue;
                    var kept = new List<Matrix4x4>(ol.instances.Length);
                    foreach (var m in ol.instances)
                    {
                        var p = (Vector3)m.GetColumn(3);
                        // Gốc cây chìm dưới sườn núi, hoặc mọc lơ lửng trên sườn dốc: bỏ.
                        if (f.CoverAbove(p.x, p.z, p.y) > 0.4f) { removed++; continue; }
                        kept.Add(m);
                    }
                    l.instances = kept.ToArray();
                }
                EditorUtility.SetDirty(set);
                sb.Append($"{System.IO.Path.GetFileNameWithoutExtension(path)}: bỏ {removed}; ");
            }
            return "Cây cỏ bị núi phủ: " + sb;
        }

        // ------------------------------------------------------------ cây chân đồi
        static string PlantHillTrees(Field f, Transform root)
        {
            var src = AssetDatabase.LoadAssetAtPath<EnvScatterSet>(Original(ScatterAsset));
            var set = AssetDatabase.LoadAssetAtPath<EnvScatterSet>(HillScatterAsset);
            if (set == null) { set = ScriptableObject.CreateInstance<EnvScatterSet>(); AssetDatabase.CreateAsset(set, HillScatterAsset); }
            set.layers.Clear();
            var species = new[] { "Broadleaf_A", "Broadleaf_B", "HeartLeaf_A" };
            var buckets = new List<Matrix4x4>[species.Length];
            var templates = new EnvScatterLayer[species.Length];
            for (int s = 0; s < species.Length; s++)
            {
                templates[s] = src.layers.Find(l => l.name == species[s]);
                buckets[s] = new List<Matrix4x4>();
            }
            var rng = new System.Random(2026);
            const float step = 4.2f;
            for (float wz = Z0; wz < Z0 + EnvWorld.Size; wz += step)
            for (float wx = X0; wx < X0 + EnvWorld.Size; wx += step)
            {
                float x = wx + (float)(rng.NextDouble() - 0.5) * step;
                float z = wz + (float)(rng.NextDouble() - 0.5) * step;
                float d = f.Sample(f.D, x, z) * Cell;
                if (d < 3f || d > 75f) continue;
                if (f.Sample(f.F, x, z) - f.Sample(f.G, x, z) < 0.5f) continue;
                float y = f.Sample(f.F, x, z);
                if (y > 32f) continue;
                int gx = Mathf.Clamp(Mathf.RoundToInt((x - X0) / Cell), 0, N - 1), gz = Mathf.Clamp(Mathf.RoundToInt((z - Z0) / Cell), 0, N - 1);
                if (f.Normal(gx, gz).y < 0.8f) continue;
                // Rừng dày ở chân, thưa dần lên cao; mảng rừng theo nhiễu.
                float dens = Smooth(0.35f, 0.6f, Fbm(x * 0.03f + 2f, z * 0.03f + 8f)) * Smooth(75f, 20f, d);
                if (rng.NextDouble() > dens) continue;
                int s = rng.Next(species.Length);
                var t = templates[s];
                if (t == null || t.instances.Length == 0) continue;
                var sample = t.instances[rng.Next(t.instances.Length)];
                float scale = ((Vector3)sample.GetColumn(1)).magnitude * (0.95f + (float)rng.NextDouble() * 0.35f);
                buckets[s].Add(Matrix4x4.TRS(new Vector3(x, y - 0.25f, z), Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0), Vector3.one * scale));
            }
            int total = 0;
            for (int s = 0; s < species.Length; s++)
            {
                if (templates[s] == null) continue;
                set.layers.Add(new EnvScatterLayer
                {
                    name = species[s] + "_Nui", lods = templates[s].lods, cullDistance = templates[s].cullDistance,
                    lowQualityThinning = 0.5f, instances = buckets[s].ToArray(),
                });
                total += buckets[s].Count;
            }
            EditorUtility.SetDirty(set);

            var r = root.Find("Cay Co").GetComponent<EnvScatterRenderer>();
            var sets = new List<EnvScatterSet>(r.sets);
            if (!sets.Contains(set)) sets.Add(set);
            r.sets = sets.ToArray();
            r.Rebuild();
            return $"Cây chân đồi: {total}";
        }

        static string CheckBuried(Field f, Transform root)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var g in new[] { "Lang Trai", "Ben Thuyen", "Ham Doi Nen", "Da", "Co Bay" })
            {
                var t = root.Find(g);
                if (t == null) continue;
                foreach (Transform c in t)
                {
                    var p = c.position;
                    if (f.CoverAbove(p.x, p.z, p.y) > 0.5f) sb.Append($"{g}/{c.name} ");
                }
            }
            return sb.Length == 0 ? "Không vật nào bị núi vùi." : "BỊ VÙI: " + sb;
        }
    }
}
