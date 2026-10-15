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
    /// Đồ kể chuyện và không khí (PLAN P6–P7): cờ, hàng rào tre, nhà/lều/chòi
    /// (Meshy), sương sông, mây rìa, bóng mây trôi.
    ///
    /// Cờ là điểm nhấn màu duy nhất được phép bão hoà (bảng màu mục 0.5): đỏ
    /// son và vàng nghệ trên nền xanh rêu — như concept.
    /// </summary>
    public static class EnvPropsBuilder
    {
        const string StructDir = EnvPaths.Root + "/Structures";
        const string PropsAsset = EnvPaths.Meshes + "/Props_BachDang.asset";

        static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        // ================================================================ tổng
        public static string BuildAll()
        {
            var world = EnvWorld.Build();
            var root = (GameObject.Find("Moi Truong") ?? new GameObject("Moi Truong")).transform;
            var sites = Child(root, "Lang Trai");
            Clear(sites);

            if (AssetDatabase.LoadAssetAtPath<Object>(PropsAsset) != null) AssetDatabase.DeleteAsset(PropsAsset);
            var bundle = ScriptableObject.CreateInstance<EnvMeshBundle>();
            AssetDatabase.CreateAsset(bundle, PropsAsset);

            var red = FlagMaterial("M_Env_Flag_Red", new Color(0.62f, 0.09f, 0.06f), new Color(0.85f, 0.62f, 0.18f), 11);
            var yellow = FlagMaterial("M_Env_Flag_Yellow", new Color(0.82f, 0.6f, 0.16f), new Color(0.58f, 0.1f, 0.06f), 12);
            var flagMesh = BuildFlagMesh(); AssetDatabase.AddObjectToAsset(flagMesh, bundle);
            var stakeMesh = BuildPalisadeSegment(); AssetDatabase.AddObjectToAsset(stakeMesh, bundle);
            var bamboo = AssetDatabase.LoadAssetAtPath<Material>(EnvPaths.Materials + "/M_Env_Bamboo_Culm.mat");
            var pole = EnvMaterials.Bark("M_Env_Flag_Pole", "Bamboo001A", new Color(0.55f, 0.5f, 0.4f), 0f);

            var house = LoadStructure("NhaTranh");
            var tent = LoadStructure("LeuTrai");
            var tower = LoadStructure("ChoiCanh");

            var rng = new System.Random(938);
            int count = 0;
            foreach (var s in EnvLayout.Sites)
            {
                var g = new GameObject(s.name).transform;
                g.SetParent(sites, false);
                var face = Quaternion.Euler(0, s.facingDeg, 0);
                if (s.kind == EnvLayout.Kind.Camp)
                {
                    // Hai dãy lều quay mặt ra sông, chòi canh ở góc, cờ dọc bờ.
                    for (int row = 0; row < 2; row++)
                    for (int i = 0; i < (s.radius > 10 ? 4 : 2); i++)
                    {
                        var local = new Vector3((i - 1.5f) * 4.2f + R(rng, -0.4f, 0.4f), 0, row * 5f - 2.5f);
                        count += Place(tent, g, world, s.centre, face, local, s.facingDeg + R(rng, -6, 6), 1.9f, "Leu");
                    }
                    count += Place(tower, g, world, s.centre, face, new Vector3(s.radius * 0.6f, 0, -s.radius * 0.45f), s.facingDeg, 5.6f, "Choi canh");
                    for (int i = 0; i < 7; i++)
                    {
                        var local = new Vector3((i - 3) * 3.4f, 0, -s.radius * 0.7f + R(rng, -0.5f, 0.5f));
                        PlaceMesh(g, "Co", flagMesh, new[] { pole, i % 2 == 0 ? red : yellow }, world, s.centre, face, local, 180f + R(rng, -8, 8), R(rng, 0.9f, 1.1f));
                        count++;
                    }
                    // Hàng rào tre vòng cung phía sau trại.
                    for (int k = 0; k < 10; k++)
                    {
                        float a = Mathf.Lerp(-70, 70, k / 9f) * Mathf.Deg2Rad;
                        var local = new Vector3(Mathf.Sin(a) * s.radius, 0, Mathf.Cos(a) * s.radius);
                        PlaceMesh(g, "Rao tre", stakeMesh, new[] { bamboo }, world, s.centre, face, local, s.facingDeg + a * Mathf.Rad2Deg + 90f, 1f);
                        count++;
                    }
                }
                else
                {
                    int houses = s.radius > 13 ? 6 : 4;
                    for (int i = 0; i < houses; i++)
                    {
                        float a = (i / (float)houses) * Mathf.PI * 2 + R(rng, -0.3f, 0.3f);
                        float d = s.radius * R(rng, 0.35f, 0.65f);
                        var local = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                        count += Place(house, g, world, s.centre, face, local, s.facingDeg + R(rng, -25, 25), R(rng, 3.0f, 3.6f), "Nha");
                    }
                    PlaceMesh(g, "Co lang", flagMesh, new[] { pole, yellow }, world, s.centre, face, Vector3.zero, 180f, 0.8f);
                }
            }

            BuildPiersAndBirds(root, world, bundle);
            BuildMist(root, world);
            BuildCloudShadows();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            return $"Props: {count} vật; nhà={(house != null)}, lều={(tent != null)}, chòi={(tower != null)}";
        }

        static Transform Child(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t == null) { t = new GameObject(name).transform; t.SetParent(parent, false); }
            return t;
        }

        static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        static GameObject LoadStructure(string name)
        {
            foreach (var ext in new[] { ".glb", ".fbx", ".prefab" })
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{StructDir}/{name}{ext}");
                if (go != null) return go;
            }
            return null;
        }

        /// <summary>
        /// Vật liệu URP Lit dựng lại từ texture Meshy, bỏ kênh metallic: mái tranh
        /// và vải không có kim loại, nhưng bản đồ metallic Meshy sinh ra có đốm
        /// làm mái phản chiếu trời xanh thành vệt lam.
        /// </summary>
        static Material StructureMaterial(string name)
        {
            string src = System.IO.Path.Combine(EnvPaths.DownloadRoot, "meshy", name + "_textures");
            if (!System.IO.Directory.Exists(src)) return null;
            string dst = StructDir + "/Textures";
            EnvPaths.EnsureFolder(dst);
            Texture2D Copy(string file, bool normal)
            {
                string from = System.IO.Path.Combine(src, file);
                if (!System.IO.File.Exists(from)) return null;
                string to = $"{dst}/T_{name}_{file}";
                if (!System.IO.File.Exists(EnvPaths.ToFull(to))) System.IO.File.Copy(from, EnvPaths.ToFull(to));
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
                var imp = (TextureImporter)AssetImporter.GetAtPath(to);
                if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; imp.SaveAndReimport(); }
                return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
            }
            var m = EnvMaterials.GetOrCreate("M_Env_" + name, "Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", Copy("base_color.png", false));
            var n = Copy("normal.png", true);
            if (n != null) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
            m.SetColor("_BaseColor", new Color(0.88f, 0.86f, 0.82f));
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.18f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Vector3 Ground(EnvWorld w, Vector2 centre, Quaternion face, Vector3 local)
        {
            var p = centre + new Vector2((face * local).x, (face * local).z);
            return new Vector3(p.x, w.Sample(w.H, p.x, p.y), p.y);
        }

        /// <summary>Đặt một mô hình Meshy, thu phóng theo chiều cao mong muốn (tỉ lệ game).</summary>
        static int Place(GameObject prefab, Transform parent, EnvWorld w, Vector2 centre, Quaternion face, Vector3 local,
                         float yaw, float height, string label)
        {
            if (prefab == null) return 0;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = label;
            var b = Bounds(go);
            float s = height / Mathf.Max(b.size.y, 0.01f);
            go.transform.localScale = Vector3.one * s;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var pos = Ground(w, centre, face, local);
            go.transform.position = pos;
            b = Bounds(go);
            go.transform.position += Vector3.up * (pos.y - b.min.y - 0.08f);   // chân cắm nhẹ xuống đất
            var mat = StructureMaterial(prefab.name);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.gameObject.layer = 2;
                if (mat != null) { var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = mat; r.sharedMaterials = ms; }
            }
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return 1;
        }

        static void PlaceMesh(Transform parent, string name, Mesh mesh, Material[] mats, EnvWorld w, Vector2 centre,
                              Quaternion face, Vector3 local, float yaw, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = Ground(w, centre, face, local) - Vector3.up * 0.1f;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            go.layer = 2;
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // ================================================================= cờ
        /// <summary>Cán tre cao 4,5 + lá cờ lưới 12×6 treo dọc cán. Màu đỉnh R tăng theo khoảng cách tới cán để gió phất đuôi cờ.</summary>
        static Mesh BuildFlagMesh()
        {
            var b = new EnvMeshBuilder(2);
            float H = 4.5f;
            b.Tube(0, new[] { Vector3.zero, Vector3.up * H * 0.5f, Vector3.up * H }, new[] { 0.05f, 0.045f, 0.035f }, 6, 0.1f, 1f, new[] { 0f, 0.02f, 0.05f }, 0);
            int nx = 12, ny = 6; float w = 1.5f, h = 0.95f;
            var start = new List<int>();
            for (int j = 0; j <= ny; j++)
            for (int i = 0; i <= nx; i++)
            {
                float u = i / (float)nx, v = j / (float)ny;
                var p = new Vector3(u * w, H - 0.1f - (1 - v) * h, 0);
                float sway = Mathf.Pow(u, 1.1f);
                int idx = b.Add(p, Vector3.back, new Vector4(1, 0, 0, -1), new Vector2(u, v), new Color(sway, u, 0.2f + u * 0.6f, 1));
                if (i == 0 && j == 0) start.Add(idx);
            }
            int s0 = start[0];
            for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                int a = s0 + j * (nx + 1) + i;
                b.Quad(1, a, a + nx + 1, a + nx + 2, a + 1);
            }
            return b.ToMesh("Flag");
        }

        static Material FlagMaterial(string name, Color main, Color border, int seed)
        {
            EnvPaths.EnsureFolder(EnvPaths.Textures + "/Props");
            string path = $"{EnvPaths.Textures}/Props/T_{name}.png";
            int N = 256;
            var img = new EnvImage(N, N);
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N, v = y / (float)N;
                bool edge = u > 0.9f || v < 0.08f || v > 0.92f;
                // Vải thô: sợi dọc ngang + loang màu.
                float weave = 0.93f + 0.07f * Mathf.Sin(x * 1.9f) * Mathf.Sin(y * 2.1f);
                float blot = 0.85f + 0.3f * Mathf.PerlinNoise(u * 4 + seed, v * 4);
                var c = (edge ? border : main) * weave * blot;
                c.a = 1;
                img[x, y] = c;
            }
            img.SavePng(path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.sRGBTexture = true; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport();

            var m = EnvMaterials.GetOrCreate(name, EnvMaterials.VegetationShader);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            m.SetTexture("_BumpMap", null); m.SetTexture("_MaskMap", null);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_VariationAmount", 0.1f);
            m.SetFloat("_AlphaClip", 0); m.DisableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Smoothness", 0.15f);
            m.SetFloat("_Translucency", 0.6f);
            m.SetColor("_TranslucencyColor", new Color(1f, 0.6f, 0.4f));
            m.SetFloat("_VertexAO", 0);
            // Cờ vải nặng: biên độ lớn nhưng nhịp chậm (grounded/weighty).
            m.SetFloat("_WindBend", 0.55f);
            m.SetFloat("_WindFlutter", 0.12f);
            m.SetFloat("_WindFrequency", 1.3f);
            m.SetFloat("_Cull", 0);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ============================================================ rào tre
        /// <summary>Một đoạn rào 3 đơn vị: 11 cọc tre vót nhọn + 2 thanh ngang buộc.</summary>
        static Mesh BuildPalisadeSegment()
        {
            var b = new EnvMeshBuilder(1);
            var r = new System.Random(5);
            for (int i = 0; i < 11; i++)
            {
                float x = -1.5f + i * 0.3f;
                float h = R(r, 1.9f, 2.4f);
                var lean = new Vector3(R(r, -0.05f, 0.05f), 1, R(r, -0.08f, 0.02f)).normalized;
                var p0 = new Vector3(x, -0.3f, 0);
                b.Tube(0, new[] { p0, p0 + lean * h * 0.9f, p0 + lean * h }, new[] { 0.065f, 0.06f, 0.005f }, 6, 0.1f, 1f, new[] { 0f, 0f, 0f }, 0);
            }
            foreach (float y in new[] { 0.6f, 1.5f })
                b.Tube(0, new[] { new Vector3(-1.6f, y, 0.07f), new Vector3(1.6f, y, 0.07f) }, new[] { 0.04f, 0.04f }, 5, 0.1f, 1f, new[] { 0f, 0f }, 0);
            return b.ToMesh("Palisade");
        }

        // ================================================== bến thuyền, cò
        /// <summary>
        /// Mỗi làng một bến gỗ ở mép nước gần nhất, hai thuyền nhỏ Đại Việt neo
        /// bên cạnh (chép hình của ThuyenNhoQuanTa, không script); vài đàn cò lượn
        /// trên bãi bồi quanh map.
        /// </summary>
        static void BuildPiersAndBirds(Transform root, EnvWorld w, EnvMeshBundle bundle)
        {
            var parent = Child(root, "Ben Thuyen");
            Clear(parent);
            var pier = BuildPierMesh(); AssetDatabase.AddObjectToAsset(pier, bundle);
            var wood = EnvMaterials.Bark("M_Env_Pier_Wood", "Bark012", new Color(0.62f, 0.56f, 0.5f), 1f);
            var boat = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/ThuyenNhoQuanTa.prefab");
            foreach (var s in EnvLayout.Sites)
            {
                if (s.kind != EnvLayout.Kind.Village) continue;
                // Hướng tới mép nước gần nhất.
                float best = 1e9f; Vector2 shore = default, dir = default;
                for (int k = 0; k < 24; k++)
                {
                    float a = k / 24f * Mathf.PI * 2;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    for (float r = s.radius; r < 60; r += 1f)
                    {
                        var p = s.centre + d * r;
                        if (EnvWorld.DistToPlay(p.x, p.y) < 6) break;          // không lấn vùng chơi
                        if (w.Sample(w.H, p.x, p.y) < 0.15f) { if (r < best) { best = r; shore = p - d * 2f; dir = d; } break; }
                    }
                }
                if (best > 1e8f) continue;
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                var g = new GameObject("Ben " + s.name);
                g.transform.SetParent(parent, false);
                g.transform.position = new Vector3(shore.x, 0.35f, shore.y);
                g.transform.rotation = Quaternion.Euler(0, yaw, 0);
                g.AddComponent<MeshFilter>().sharedMesh = pier;
                g.AddComponent<MeshRenderer>().sharedMaterial = wood;
                g.layer = 2;
                if (boat != null)
                    for (int i = 0; i < 2; i++)
                    {
                        var side = new Vector2(dir.y, -dir.x) * (i == 0 ? 2.2f : -2.2f);
                        var bp = shore + dir * (4f + i * 1.5f) + side;
                        var b = CopyVisual(boat, g.transform, "Thuyen neo " + i);
                        b.transform.position = new Vector3(bp.x, 0, bp.y);
                        b.transform.rotation = Quaternion.Euler(0, yaw + 90 + (i == 0 ? 8 : -12), 0);
                        var bob = b.AddComponent<EnvDecorBob>(); bob.hullLength = 3f; bob.draft = 0.05f;
                    }
            }

            var birdsT = Child(root, "Co Bay");
            Clear(birdsT);
            foreach (var c in new[] { new Vector3(-60, 0, 22), new Vector3(135, 0, 25), new Vector3(40, 0, -45), new Vector3(20, 0, 85) })
            {
                var go = new GameObject("Dan co");
                go.transform.SetParent(birdsT, false);
                go.transform.position = c;
                go.AddComponent<EnvBirdFlock>();
            }
        }

        /// <summary>Cầu tàu 7×1,6: cọc gỗ cắm xuống bùn, mặt ván lệch nhau.</summary>
        static Mesh BuildPierMesh()
        {
            var b = new EnvMeshBuilder(1);
            var r = new System.Random(3);
            for (int i = 0; i <= 4; i++)
                foreach (float x in new[] { -0.75f, 0.75f })
                {
                    var p = new Vector3(x, 0.15f, i * 1.7f);
                    b.Tube(0, new[] { p - Vector3.up * 3f, p + Vector3.up * 0.35f }, new[] { 0.09f, 0.08f }, 6, 0.3f, 1f, new[] { 0f, 0f }, 0);
                }
            for (int i = 0; i < 18; i++)
            {
                float z = i * 0.4f + 0.2f, y = 0.2f + (float)r.NextDouble() * 0.03f;
                var a = new Vector3(-0.85f, y, z - 0.18f); var c = new Vector3(0.85f, y, z + 0.18f);
                var n = Vector3.up; var t = new Vector4(1, 0, 0, -1); var col = new Color(0, 0, 0, 1);
                int v0 = b.Add(new Vector3(a.x, y, a.z), n, t, new Vector2(0, 0), col);
                int v1 = b.Add(new Vector3(a.x, y, c.z), n, t, new Vector2(0, 0.35f), col);
                int v2 = b.Add(new Vector3(c.x, y, c.z), n, t, new Vector2(1.6f, 0.35f), col);
                int v3 = b.Add(new Vector3(c.x, y, a.z), n, t, new Vector2(1.6f, 0), col);
                b.Quad(0, v0, v1, v2, v3);
            }
            return b.ToMesh("Pier");
        }

        // ======================================================== sương, mây
        static void BuildMist(Transform root, EnvWorld w)
        {
            var mistT = Child(root, "Suong");
            Clear(mistT);
            var sh = Shader.Find("BachDang/Mist");
            var river = EnvMaterials.GetOrCreate("M_Env_Mist_River", "BachDang/Mist");
            river.SetColor("_Color", new Color(0.88f, 0.85f, 0.78f)); river.SetFloat("_Density", 0.42f);
            river.SetVector("_NearFade", new Vector4(30, 75, 0, 0)); river.SetFloat("_NoiseScale", 0.03f);
            river.renderQueue = 3050;
            var edge = EnvMaterials.GetOrCreate("M_Env_Mist_Edge", "BachDang/Mist");
            edge.SetColor("_Color", new Color(0.92f, 0.9f, 0.86f)); edge.SetFloat("_Density", 0.8f);
            edge.SetVector("_NearFade", new Vector4(40, 90, 0, 0)); edge.SetFloat("_NoiseScale", 0.012f);
            edge.SetFloat("_SoftDepth", 12f); edge.SetFloat("_EdgeFade", 0.4f);
            edge.renderQueue = 3060;
            EditorUtility.SetDirty(river); EditorUtility.SetDirty(edge);

            void Card(string n, Vector3 c, Vector2 size, float yaw, Material m)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = n;
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(mistT, false);
                go.transform.position = c;
                go.transform.rotation = Quaternion.Euler(90, yaw, 0);
                go.transform.localScale = new Vector3(size.x, size.y, 1);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                go.layer = 2;
            }

            // Sương dọc sông thượng nguồn (Tây) — lớp mỏng sát mặt nước.
            for (float x = -195; x < -10; x += 38)
            {
                float z = EnvWorld.RiverCenterZ(x);
                Card("Suong song", new Vector3(x, 1.4f, z), new Vector2(46, 34), Mathf.Atan2(1, 0) * 0, river);
            }
            // Sương ngoài cửa biển và các vịnh đá vôi.
            for (int i = 0; i < 7; i++)
                Card("Suong bien", new Vector3(150 + i * 22, 2.5f, -40 + (i % 3) * 55), new Vector2(70, 50), i * 25, river);

            // Mây rìa thế giới: vòng mây dày ở cao độ thấp che mép backdrop
            // (đúng mẹo của concept — mây ở rìa ảnh).
            float half = EnvWorld.Size * 0.5f;
            var c0 = new Vector2(EnvWorld.OriginX + half, EnvWorld.OriginZ + half);
            for (int k = 0; k < 28; k++)
            {
                float a = k / 28f * Mathf.PI * 2;
                var p = c0 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (half - 20);
                Card("May ria", new Vector3(p.x, 10f + (k % 4) * 5f, p.y), new Vector2(160, 110), a * Mathf.Rad2Deg, edge);
            }
        }

        /// <summary>Bóng mây trôi: cookie của nắng, nhiễu lát liền (tileable) 512², giá trị 0,55–1.</summary>
        static void BuildCloudShadows()
        {
            string path = EnvPaths.Textures + "/Props/T_Env_CloudShadow.png";
            int N = 512;
            var img = new EnvImage(N, N);
            float F(float x, float y)
            {
                float v = 0, a = 0.5f, f = 1;
                for (int i = 0; i < 4; i++) { v += a * Mathf.PerlinNoise(x * f * 6f + i * 17, y * f * 6f - i * 9); f *= 2; a *= 0.5f; }
                return v / 0.9375f;
            }
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N, v = y / (float)N;
                // Trộn 4 góc cho liền mép (seamless).
                float n = F(u, v) * (1 - u) * (1 - v) + F(u - 1, v) * u * (1 - v) + F(u, v - 1) * (1 - u) * v + F(u - 1, v - 1) * u * v;
                float cloud = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.5f, 0.72f, n));
                float lit = 1f - cloud * 0.45f;
                img[x, y] = new Color(lit, lit, lit, 1);
            }
            img.SavePng(path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Cookie;
            imp.textureShape = TextureImporterShape.Texture2D;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.sRGBTexture = false;
            imp.SaveAndReimport();

            var sun = GameObject.Find("Mat Troi").GetComponent<Light>();
            sun.cookie = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (sun.TryGetComponent<UniversalAdditionalLightData>(out var ald))
                ald.lightCookieSize = new Vector2(320, 320);
        }

        /// <summary>Chép riêng phần hình (MeshFilter + MeshRenderer) của prefab, giữ đúng transform con.</summary>
        static bool ActiveInPrefab(Transform t, Transform root)
        {
            for (; t != null; t = t.parent) { if (!t.gameObject.activeSelf) return false; if (t == root) break; }
            return true;
        }

        public static GameObject CopyVisual(GameObject src, Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var srcRoot = src.transform;
            foreach (var mr in src.GetComponentsInChildren<MeshRenderer>(true))
            {
                // Prefab asset không nằm trong cảnh nên activeInHierarchy luôn false: tự lần activeSelf.
                if (!mr.enabled || !ActiveInPrefab(mr.transform, srcRoot)) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var c = new GameObject(mr.name);
                c.transform.SetParent(go.transform, false);
                var m = srcRoot.worldToLocalMatrix * mr.transform.localToWorldMatrix;
                c.transform.localPosition = m.GetColumn(3);
                c.transform.localRotation = m.rotation;
                c.transform.localScale = m.lossyScale;
                c.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = c.AddComponent<MeshRenderer>();
                r.sharedMaterials = mr.sharedMaterials;
                r.shadowCastingMode = ShadowCastingMode.On;
                c.layer = 2;
            }
            return go;
        }
    }
}
