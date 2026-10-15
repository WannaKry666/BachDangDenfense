using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Nướng impostor cho cây ở xa: chụp cây từ 2 mặt bên (0° và 90°) và từ
    /// trên xuống, ghép vào một atlas 1024 (màu + pháp tuyến). Mesh impostor là
    /// 2 tấm dựng chéo nhau + 1 tấm nằm ngang ở tầm tán.
    ///
    /// Vì sao cần tấm ngang: camera RTS nhìn chéo xuống tới 64–78°. Chỉ có tấm
    /// dựng thì từ trên cao thấy toàn cạnh mỏng — rừng xa trông như hàng rào.
    ///
    /// Pháp tuyến nướng trong không gian camera chụp = không gian tiếp tuyến của
    /// tấm tương ứng, nên impostor vẫn nhận nắng đúng hướng.
    /// </summary>
    public static class EnvImpostorBaker
    {
        const int Cell = 512;
        const int Atlas = 1024;

        public static (Mesh mesh, Material mat) Bake(string name, Mesh source, Material[] materials, Color tint)
        {
            var b = source.bounds;
            float horiz = Mathf.Max(b.extents.x, b.extents.z);
            float side = Mathf.Max(horiz, b.extents.y) * 2f * 1.02f;
            float top = horiz * 2f * 1.02f;

            var albedo = new Texture2D(Atlas, Atlas, TextureFormat.RGBA32, false, false);
            var normal = new Texture2D(Atlas, Atlas, TextureFormat.RGBA32, false, true);
            Fill(albedo, new Color(0.23f, 0.28f, 0.16f, 0f));
            Fill(normal, new Color(0.5f, 0.5f, 1f, 1f));

            // Ô (0,1) mặt bên 0°, ô (1,1) mặt bên 90°, ô (0,0) nhìn từ trên xuống.
            Capture(source, materials, b.center, Vector3.forward, Vector3.up, side, albedo, normal, 0, Cell);
            Capture(source, materials, b.center, Vector3.right, Vector3.up, side, albedo, normal, Cell, Cell);
            Capture(source, materials, b.center, Vector3.down, Vector3.forward, top, albedo, normal, 0, 0);

            string dir = EnvPaths.Vegetation + "/Impostors";
            EnvPaths.EnsureFolder(dir);
            string pa = $"{dir}/T_{name}_Impostor_Color.png", pn = $"{dir}/T_{name}_Impostor_Normal.png";
            File.WriteAllBytes(EnvPaths.ToFull(pa), albedo.EncodeToPNG());
            File.WriteAllBytes(EnvPaths.ToFull(pn), normal.EncodeToPNG());
            Object.DestroyImmediate(albedo); Object.DestroyImmediate(normal);
            ImportTex(pa, false); ImportTex(pn, true);

            var mat = EnvMaterials.Impostor($"M_Env_Impostor_{name}",
                AssetDatabase.LoadAssetAtPath<Texture2D>(pa), AssetDatabase.LoadAssetAtPath<Texture2D>(pn), tint);

            var mb = new EnvMeshBuilder(1);
            float bottom = b.min.y;
            var c = b.center;
            // Hai tấm dựng: khung chụp vuông cạnh 'side' quanh tâm hộp bao.
            AddQuad(mb, c, Vector3.right, Vector3.up, side, side, -Vector3.forward, new Rect(0, 0.5f, 0.5f, 0.5f));
            AddQuad(mb, c, -Vector3.forward, Vector3.up, side, side, -Vector3.right, new Rect(0.5f, 0.5f, 0.5f, 0.5f));
            // Tấm ngang ở 2/3 chiều cao tán.
            var topC = new Vector3(c.x, Mathf.Lerp(bottom, b.max.y, 0.72f), c.z);
            AddQuad(mb, topC, Vector3.right, Vector3.forward, top, top, Vector3.up, new Rect(0, 0, 0.5f, 0.5f));
            var mesh = EnvTreeFactory.SaveMesh(mb.ToMesh(name + "_Impostor"), $"{EnvPaths.Vegetation}/Meshes/{name}_Impostor.asset");
            // Hộp bao phải bằng cây thật để culling và chọn LOD khớp các mức khác.
            mesh.bounds = b;
            EditorUtility.SetDirty(mesh);
            return (mesh, mat);
        }

        static void AddQuad(EnvMeshBuilder mb, Vector3 center, Vector3 right, Vector3 up, float w, float h, Vector3 n, Rect uv)
        {
            var tan = new Vector4(right.x, right.y, right.z, -1);
            // R nhỏ: impostor chỉ lắc nhẹ phần trên cho khỏi đứng im giữa rừng lắc.
            var cb = new Color(0f, 0, 0.5f, 1); var ct = new Color(0.5f, 0, 0.5f, 1);
            int a = mb.Add(center - right * w * 0.5f - up * h * 0.5f, n, tan, new Vector2(uv.xMin, uv.yMin), cb);
            int b = mb.Add(center + right * w * 0.5f - up * h * 0.5f, n, tan, new Vector2(uv.xMax, uv.yMin), cb);
            int c = mb.Add(center + right * w * 0.5f + up * h * 0.5f, n, tan, new Vector2(uv.xMax, uv.yMax), ct);
            int d = mb.Add(center - right * w * 0.5f + up * h * 0.5f, n, tan, new Vector2(uv.xMin, uv.yMax), ct);
            mb.Quad(0, a, d, c, b);
        }

        static void Capture(Mesh mesh, Material[] mats, Vector3 center, Vector3 forward, Vector3 up, float size,
                            Texture2D albedoAtlas, Texture2D normalAtlas, int ox, int oy)
        {
            var camPos = center - forward * 50f;
            var view = Matrix4x4.TRS(camPos, Quaternion.LookRotation(forward, up), new Vector3(1, 1, -1)).inverse;
            var proj = Matrix4x4.Ortho(-size * 0.5f, size * 0.5f, -size * 0.5f, size * 0.5f, 0.1f, 100f);

            for (int mode = 0; mode < 2; mode++)
            {
                var desc = new RenderTextureDescriptor(Cell, Cell, RenderTextureFormat.ARGB32, 24)
                {
                    sRGB = mode == 0, msaaSamples = 4,
                };
                var rt = RenderTexture.GetTemporary(desc);
                var cmd = new CommandBuffer { name = "EnvImpostorBake" };
                cmd.SetRenderTarget(rt);
                cmd.ClearRenderTarget(true, true, mode == 0 ? new Color(0.23f, 0.28f, 0.16f, 0f) : new Color(0.5f, 0.5f, 1f, 0f));
                cmd.SetViewProjectionMatrices(view, GL.GetGPUProjectionMatrix(proj, true));
                cmd.SetGlobalFloat("_EnvBakeMode", mode);
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    if (mats[s] == null) continue;
                    int pass = mats[s].FindPass("EnvBake");
                    if (pass < 0) continue;
                    cmd.DrawMesh(mesh, Matrix4x4.identity, mats[s], s, pass);
                }
                Graphics.ExecuteCommandBuffer(cmd);
                cmd.Release();

                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tmp = new Texture2D(Cell, Cell, TextureFormat.RGBA32, false, mode == 1);
                tmp.ReadPixels(new Rect(0, 0, Cell, Cell), 0, 0);
                tmp.Apply();
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);

                var px = tmp.GetPixels();
                // Trên D3D, dựng vào RenderTexture với ma trận chiếu "renderIntoTexture"
                // cho ảnh lộn ngược khi đọc lại bằng ReadPixels: lật hàng cho đúng chiều.
                for (int y = 0; y < Cell / 2; y++)
                for (int x = 0; x < Cell; x++)
                {
                    int a = y * Cell + x, b = (Cell - 1 - y) * Cell + x;
                    (px[a], px[b]) = (px[b], px[a]);
                }
                if (mode == 0) Dilate(px, Cell);
                (mode == 0 ? albedoAtlas : normalAtlas).SetPixels(ox, oy, Cell, Cell, px);
                Object.DestroyImmediate(tmp);
            }
            albedoAtlas.Apply(); normalAtlas.Apply();
        }

        /// <summary>Loang màu lá ra nền trong suốt để mip không viền tối.</summary>
        static void Dilate(Color[] px, int size)
        {
            for (int pass = 0; pass < 6; pass++)
            {
                var src = (Color[])px.Clone();
                for (int y = 1; y < size - 1; y++)
                for (int x = 1; x < size - 1; x++)
                {
                    int i = y * size + x;
                    if (src[i].a > 0.5f) continue;
                    Color acc = default; int n = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        var c = src[i + dy * size + dx];
                        if (c.a > 0.5f) { acc += c; n++; }
                    }
                    if (n > 0) { var c2 = acc / n; c2.a = 0.01f; px[i] = c2; }
                }
                for (int i = 0; i < px.Length; i++) if (px[i].a == 0.01f) px[i].a = 0.6f;   // đánh dấu để vòng sau loang tiếp
            }
            for (int i = 0; i < px.Length; i++) if (px[i].a > 0.55f && px[i].a < 0.65f) px[i].a = 0f;
        }

        static void Fill(Texture2D t, Color c)
        {
            var px = new Color[t.width * t.height];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            t.SetPixels(px);
        }

        static void ImportTex(string path, bool isNormal)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !isNormal;
            imp.alphaIsTransparency = !isNormal;
            imp.alphaSource = isNormal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            if (!isNormal) { imp.mipMapsPreserveCoverage = true; imp.alphaTestReferenceValue = 0.45f; }
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.maxTextureSize = Atlas;
            imp.SaveAndReimport();
        }
    }
}
