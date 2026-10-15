using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Viền xa siêu nhẹ quanh vùng giữ (sau EnvSkyboxBaker): khi camera zoom xa
    /// và cúi thấp, cạnh trên khung hình nhìn xuống mặt đất cách ~400 đơn vị —
    /// nếu chỗ đó chỉ có skybox chụp sẵn thì đảo, rừng lệch góc, lộ ngay.
    ///
    /// Ở đây: MỘT mesh lưới 8 đơn vị (~7 nghìn tam giác) từ mép các chunk địa
    /// hình còn giữ ra tới hết thế giới 512×512, một ảnh màu 1024 nướng sẵn
    /// (tán rừng lốm đốm, cỏ, cát, bùn), tán rừng được nâng cao để đường chân
    /// rừng gồ ghề. Không đổ bóng, 1 lệnh vẽ. Nước mở rộng được kéo dài lại ra xa.
    /// Skybox lúc đó chỉ còn lo bầu trời và dãy núi ở chân trời.
    /// </summary>
    public static class EnvFarRing
    {
        const string Dir = EnvPaths.Root + "/Sky";
        const float Cell = 8f;
        // Mép trong = mép ngoài của các chunk 32×32 còn giữ (lưới chunk gốc từ OriginX/OriginZ).
        static Rect Inner()
        {
            var k = EnvSkyboxBaker.Keep;
            float x0 = EnvWorld.OriginX + Mathf.Floor((k.xMin - EnvWorld.OriginX) / 32f) * 32f;
            float x1 = EnvWorld.OriginX + Mathf.Ceil((k.xMax - EnvWorld.OriginX) / 32f) * 32f;
            float z0 = EnvWorld.OriginZ + Mathf.Floor((k.yMin - EnvWorld.OriginZ) / 32f) * 32f;
            float z1 = EnvWorld.OriginZ + Mathf.Ceil((k.yMax - EnvWorld.OriginZ) / 32f) * 32f;
            return Rect.MinMaxRect(x0, z0, x1, z1);
        }

        public static string Build()
        {
            var world = EnvWorld.Build();
            var inner = Inner();
            float W0 = EnvWorld.OriginX, Z0 = EnvWorld.OriginZ, S = EnvWorld.Size;
            int n = Mathf.RoundToInt(S / Cell);

            // ---- ảnh màu
            const int T = 1024;
            var img = new EnvImage(T, T);
            var forestDark = new Color(0.16f, 0.21f, 0.11f);
            var forestLight = new Color(0.26f, 0.32f, 0.16f);
            var grass = new Color(0.33f, 0.36f, 0.19f);
            var sand = new Color(0.56f, 0.50f, 0.38f);
            var mud = new Color(0.25f, 0.22f, 0.17f);
            var rock = new Color(0.47f, 0.45f, 0.41f);
            for (int y = 0; y < T; y++)
            for (int x = 0; x < T; x++)
            {
                float wx = W0 + (x + 0.5f) * S / T, wz = Z0 + (y + 0.5f) * S / T;
                float h = world.Sample(world.H, wx, wz);
                float f = world.Sample(world.Forest, wx, wz);
                float dw = world.Sample(world.DWater, wx, wz);
                // Tán cây: đốm tròn cỡ 3–5 đơn vị (từng gốc), sáng ở đỉnh tán, tối ở kẽ.
                float crowns = Mathf.PerlinNoise(wx * 0.28f, wz * 0.28f) * 0.65f + Mathf.PerlinNoise(wx * 0.9f + 7, wz * 0.9f) * 0.35f;
                var canopy = Color.Lerp(forestDark, forestLight, Mathf.SmoothStep(0.25f, 0.8f, crowns));
                float sea = Mathf.Clamp01((wx - 90f) / 25f);
                var low = h < 0.4f ? Color.Lerp(mud, sand, sea) : Color.Lerp(grass, sand, sea * Mathf.Clamp01(1.4f - h));
                var c = Color.Lerp(low, canopy, Mathf.SmoothStep(0.15f, 0.55f, f));
                if (h > 5f) c = Color.Lerp(c, canopy, 0.8f);   // chân núi phủ rừng (núi thật ở skybox)
                // Mảng màu lớn phá đều.
                c *= 0.88f + 0.24f * Mathf.PerlinNoise(wx * 0.02f + 3, wz * 0.02f - 5);
                if (dw < 2f && h > 0.3f) c = Color.Lerp(c, mud, 0.4f * (1 - dw / 2f));
                c.a = 1;
                img[x, y] = c;
            }
            EnvPaths.EnsureFolder(Dir);
            string tp = Dir + "/T_FarRing_Color.png";
            img.SavePng(tp);
            AssetDatabase.ImportAsset(tp, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(tp);
            imp.sRGBTexture = true; imp.wrapMode = TextureWrapMode.Clamp; imp.maxTextureSize = T;
            imp.textureCompression = TextureImporterCompression.CompressedHQ; imp.mipmapEnabled = true; imp.anisoLevel = 4;
            imp.SaveAndReimport();

            // ---- mesh: bỏ ô nằm hẳn trong vùng chunk thật, ô mép trong lún xuống dưới chunk
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            var index = new Dictionary<int, int>();
            int V(int i, int j)
            {
                int key = j * (n + 1) + i;
                if (index.TryGetValue(key, out int vi)) return vi;
                float wx = W0 + i * Cell, wz = Z0 + j * Cell;
                float h = world.Sample(world.H, wx, wz);
                float f = world.Sample(world.Forest, wx, wz);
                // Núi đá vôi KHÔNG dựng ở đây: lưới 8 đơn vị cho ra chóp tam giác thô.
                // Đồi thấp giữ dáng, núi cao để skybox (ảnh chụp dáng thật) lo.
                float hill = Mathf.Min(h, 5f);
                if (h > 5f) { f = Mathf.Max(f, 0.8f); h = hill + Mathf.Log(1f + (h - 5f) * 0.15f) * 2f; }
                // Tán rừng cao ~4 đơn vị, gồ theo nhiễu: đường chân rừng không phẳng như thảm.
                if (h > 0.3f) h += f * (3.2f + 1.6f * Mathf.PerlinNoise(wx * 0.07f, wz * 0.07f));
                // Sát / lọt vào vùng chunk thật: hạ thấp để nằm dưới địa hình thật, không chồng lên.
                bool insideInner = wx > inner.xMin && wx < inner.xMax && wz > inner.yMin && wz < inner.yMax;
                if (insideInner) h -= 1.5f;
                verts.Add(new Vector3(wx, h, wz));
                uvs.Add(new Vector2((wx - W0) / S, (wz - Z0) / S));
                index[key] = verts.Count - 1;
                return verts.Count - 1;
            }
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x0 = W0 + i * Cell, z0 = Z0 + j * Cell;
                // Giữ 1 ô gối vào trong vùng chunk thật để không hở khe.
                bool deepInside = x0 >= inner.xMin + Cell && x0 + Cell <= inner.xMax - Cell && z0 >= inner.yMin + Cell && z0 + Cell <= inner.yMax - Cell;
                if (deepInside) continue;
                int a = V(i, j), b = V(i + 1, j), c = V(i + 1, j + 1), d = V(i, j + 1);
                tris.AddRange(new[] { a, d, c, a, c, b });
            }
            var mesh = new Mesh { name = "FarRing", indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            mesh = EnvTreeFactory.SaveMesh(mesh, Dir + "/FarRing_Mesh.asset");

            string mp = Dir + "/M_FarRing.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Simple Lit")); AssetDatabase.CreateAsset(mat, mp); }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0f);
            mat.SetFloat("_SpecularHighlights", 0f); mat.DisableKeyword("_SPECULAR_COLOR");
            EditorUtility.SetDirty(mat);

            var root = GameObject.Find("Moi Truong").transform;
            var old = root.Find("Vien Xa");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject("Vien Xa");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true;
            go.layer = 2;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);

            // ---- nước kéo dài lại ra xa (8 đỉnh, rẻ)
            var water = GameObject.Find("Mat Nuoc/Nuoc Mo Rong");
            var c0 = new Vector3(48, 0, 28); const float half = 700f;
            var outer = new[] { c0 + new Vector3(-half, 0, -half), c0 + new Vector3(half, 0, -half), c0 + new Vector3(half, 0, half), c0 + new Vector3(-half, 0, half) };
            var play = EnvWorld.Play;
            var innerW = new[] { new Vector3(play.xMin, 0, play.yMin), new Vector3(play.xMax, 0, play.yMin), new Vector3(play.xMax, 0, play.yMax), new Vector3(play.xMin, 0, play.yMax) };
            var wv = new List<Vector3>(); wv.AddRange(outer); wv.AddRange(innerW);
            var wt = new List<int>();
            for (int k = 0; k < 4; k++) { int o0 = k, o1 = (k + 1) % 4, i0 = 4 + k, i1 = 4 + (k + 1) % 4; wt.AddRange(new[] { o0, i0, i1, o0, i1, o1 }); }
            var wm = new Mesh { name = "Water_Ring_Far" };
            wm.SetVertices(wv); wm.SetTriangles(wt, 0);
            var wn = new Vector3[8]; for (int i = 0; i < 8; i++) wn[i] = Vector3.up; wm.normals = wn; wm.RecalculateBounds();
            water.GetComponent<MeshFilter>().sharedMesh = EnvTreeFactory.SaveMesh(wm, Dir + "/Water_Ring_Far.asset");

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            return $"Viền xa: {tris.Count / 3} tam giác, mép trong {inner}";
        }
    }
}
