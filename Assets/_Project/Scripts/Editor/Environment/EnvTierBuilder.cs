using System.IO;
using BachDang.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Dựng đồ trang trí theo bậc nâng cấp vào prefab công trình (xem
    /// TowerTierDressing). Cờ mang hoa văn mặt trống đồng Đông Sơn — cờ nước
    /// Việt thời Ngô Quyền, không dùng rồng hay chữ Hán kiểu phương Bắc.
    ///
    ///   Bac 1: hai cờ đỏ trước mặt
    ///   Bac 2: thêm hai cờ đỏ phía sau + hai lò lửa
    ///   Bac 3: cờ soái vàng cao trên đỉnh
    ///   Bac 4: hào quang tàn lửa vàng quanh chân
    /// Công trình có ít bậc hơn thì chỉ thấy tới bậc của nó.
    /// Chạy lại được: xoá nhóm "Bac n" cũ rồi dựng lại.
    /// </summary>
    public static class EnvTierBuilder
    {
        const string Dir = "Assets/_Project/Art/Models/V2/Tier";

        static readonly string[] Prefabs =
        {
            "Towers/ThapCungThu", "Towers/ThapHoaTien", "Towers/NoLienChau", "Towers/MayBanDa", "Towers/DoanhTrai",
        };

        public static string BuildAll()
        {
            EnvPaths.EnsureFolder(Dir);
            var red = BannerMaterial("M_Co_Do", "co_do.png", 0.035f);
            var yellow = BannerMaterial("M_Co_Soai", "co_vang.png", 0.02f);
            var pole = Lit("M_Can_Co", new Color(0.35f, 0.22f, 0.14f), 0.3f, 0f);
            var gold = Lit("M_Dong_Vang", new Color(0.78f, 0.58f, 0.25f), 0.65f, 0.9f);
            var banner = EnvTreeFactory.SaveMesh(BannerMesh(0.7f, 1.7f, 3.6f), $"{Dir}/Banner_Mesh.asset");
            var bigBanner = EnvTreeFactory.SaveMesh(BannerMesh(1.0f, 2.3f, 2.8f), $"{Dir}/BannerSoai_Mesh.asset");
            var brazier = EnvTreeFactory.SaveMesh(BrazierMesh(), $"{Dir}/Brazier_Mesh.asset");
            AssetDatabase.SaveAssets();

            var log = new System.Text.StringBuilder();
            foreach (var p in Prefabs) log.AppendLine(Dress(p, banner, bigBanner, brazier, red, yellow, pole, gold));
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static string Dress(string prefab, Mesh banner, Mesh bigBanner, Mesh brazier,
                            Material red, Material yellow, Material pole, Material gold)
        {
            string path = $"Assets/_Project/Prefabs/{prefab}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                for (int i = root.transform.childCount - 1; i >= 0; i--)
                    if (root.transform.GetChild(i).name.StartsWith("Bac ")) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

                // Khuôn = hộp bao hình công trình (bỏ lính, thanh máu).
                var toRoot = root.transform.worldToLocalMatrix;
                Bounds? box = null;
                foreach (var mr in root.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!mr.enabled || mr.GetComponentInParent<CrewMember>() != null) continue;
                    if (mr.sharedMaterial != null && mr.sharedMaterial.name.StartsWith("M_Health")) continue;
                    var b = mr.bounds;
                    for (int c = 0; c < 8; c++)
                    {
                        var p = toRoot.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((c & 1) * 2 - 1, (c & 2) - 1, ((c & 4) >> 1) - 1)));
                        if (box == null) box = new Bounds(p, Vector3.zero); else { var bb = box.Value; bb.Encapsulate(p); box = bb; }
                    }
                }
                if (box == null) return prefab + ": không có hình";
                var bx = box.Value;
                float ground = Mathf.Min(0f, bx.min.y);
                float hx = bx.extents.x + 0.35f, hz = bx.extents.z + 0.35f;
                float scale = Mathf.Clamp(bx.size.y / 4.2f, 0.7f, 1.15f);

                Transform Group(int n)
                {
                    var g = new GameObject("Bac " + n).transform;
                    g.SetParent(root.transform, false);
                    return g;
                }
                void Banner(Transform parent, Vector3 at, float yaw, Mesh m, Material cloth, float s)
                {
                    var go = new GameObject("Co");
                    go.transform.SetParent(parent, false);
                    go.transform.localPosition = at;
                    go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
                    go.transform.localScale = Vector3.one * s;
                    go.AddComponent<MeshFilter>().sharedMesh = m;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterials = new[] { pole, cloth, gold };
                    r.shadowCastingMode = ShadowCastingMode.On;
                    go.layer = 2;
                }

                // Mặt trước = phía +Z của công trình (hướng tháp nhìn ra sông khi đặt).
                var c0 = new Vector3(bx.center.x, ground, bx.center.z);
                var g1 = Group(1);
                Banner(g1, c0 + new Vector3(-hx, 0, hz), 20, banner, red, scale);
                Banner(g1, c0 + new Vector3(hx, 0, hz), -20, banner, red, scale);

                var g2 = Group(2);
                Banner(g2, c0 + new Vector3(-hx, 0, -hz), 160, banner, red, scale);
                Banner(g2, c0 + new Vector3(hx, 0, -hz), -160, banner, red, scale);
                foreach (float sx in new[] { -0.55f, 0.55f })
                {
                    var b = new GameObject("Lo Lua");
                    b.transform.SetParent(g2, false);
                    b.transform.localPosition = c0 + new Vector3(hx * sx, 0, hz + 0.45f);
                    b.transform.localScale = Vector3.one * scale;
                    b.AddComponent<MeshFilter>().sharedMesh = brazier;
                    b.AddComponent<MeshRenderer>().sharedMaterials = new[] { gold, pole };
                    b.layer = 2;
                    var fire = new GameObject("Lua").transform;
                    fire.SetParent(b.transform, false);
                    fire.localPosition = new Vector3(0, 0.95f, 0);
                }

                var g3 = Group(3);
                Banner(g3, new Vector3(bx.center.x + bx.extents.x * 0.3f, bx.max.y - 0.25f, bx.center.z - bx.extents.z * 0.3f), 0, bigBanner, yellow, scale);

                var g4 = Group(4);
                var aura = new GameObject("Hao Quang").transform;
                aura.SetParent(g4, false);
                aura.localPosition = c0 + Vector3.up * 0.1f;
                aura.localScale = Vector3.one * Mathf.Max(hx, hz);

                if (!root.TryGetComponent<TowerTierDressing>(out var dress)) dress = root.AddComponent<TowerTierDressing>();
                dress.burstCentre = new Vector3(bx.center.x, bx.center.y, bx.center.z);
                dress.burstRadius = Mathf.Max(hx, hz);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return $"{prefab}: 4 bậc trang trí, khuôn {bx.size}";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>
        /// Cờ đứng kiểu cờ chiến: cán dọc, xà ngang trên đỉnh, lá cờ treo dọc
        /// theo cán (mép trong buộc vào cán, mép ngoài bay theo gió), chóp đồng.
        /// Submesh: 0 cán + xà, 1 lá cờ, 2 chóp đồng.
        /// Màu đỉnh lá cờ: R lắc tăng theo khoảng cách tới cán và tới xà.
        /// </summary>
        static Mesh BannerMesh(float w, float h, float poleH)
        {
            var b = new EnvMeshBuilder(3);
            var zero3 = new[] { 0f, 0f, 0f };
            b.Tube(0, new[] { new Vector3(0, -0.3f, 0), new Vector3(0, poleH * 0.5f, 0), new Vector3(0, poleH, 0) },
                   new[] { 0.045f, 0.04f, 0.035f }, 6, 0.1f, 1f, zero3, 0);
            float top = poleH - 0.12f;
            b.Tube(0, new[] { new Vector3(0, top, 0), new Vector3(w + 0.05f, top, 0) }, new[] { 0.022f, 0.02f }, 5, 0.1f, 1f, new[] { 0f, 0f }, 0);
            // Chóp giáo đồng.
            b.Tube(2, new[] { new Vector3(0, poleH, 0), new Vector3(0, poleH + 0.08f, 0), new Vector3(0, poleH + 0.32f, 0) },
                   new[] { 0.05f, 0.06f, 0.002f }, 6, 1f, 1f, zero3, 0);

            int nx = 6, ny = 12;
            int start = -1;
            for (int j = 0; j <= ny; j++)
            for (int i = 0; i <= nx; i++)
            {
                float u = i / (float)nx, v = j / (float)ny;
                var p = new Vector3(0.05f + u * w, top - 0.02f - (1 - v) * h, 0);
                float sway = Mathf.Clamp01(u * 0.8f + (1 - v) * 0.5f);
                int idx = b.Add(p, Vector3.back, new Vector4(1, 0, 0, -1), new Vector2(u, v), new Color(sway, u, 0.2f + u * 0.5f, 1));
                if (start < 0) start = idx;
            }
            for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                int a = start + j * (nx + 1) + i;
                b.Quad(1, a, a + nx + 1, a + nx + 2, a + 1);
            }
            return b.ToMesh("Banner");
        }

        /// <summary>Lò lửa: chân ba cột gỗ, chậu đồng. Submesh 0 đồng, 1 gỗ.</summary>
        static Mesh BrazierMesh()
        {
            var b = new EnvMeshBuilder(2);
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI * 2 / 3f;
                var foot = new Vector3(Mathf.Cos(a) * 0.32f, -0.05f, Mathf.Sin(a) * 0.32f);
                b.Tube(1, new[] { foot, new Vector3(foot.x * 0.4f, 0.8f, foot.z * 0.4f) }, new[] { 0.035f, 0.03f }, 5, 0.2f, 1f, new[] { 0f, 0f }, 0);
            }
            b.Tube(0, new[] { new Vector3(0, 0.72f, 0), new Vector3(0, 0.82f, 0), new Vector3(0, 0.95f, 0) },
                   new[] { 0.12f, 0.26f, 0.3f }, 10, 1f, 1f, new[] { 0f, 0f, 0f }, 0, 1f, false);
            return b.ToMesh("Brazier");
        }

        static Material BannerMaterial(string name, string file, float crop)
        {
            string src = Path.Combine(EnvPaths.DownloadRoot, "meshy", file);
            string to = $"{Dir}/T_{name}.png";
            // Cắt viền xám của ảnh sinh ra.
            var img = EnvImage.Load(src);
            int cx = Mathf.RoundToInt(img.Width * crop), cy = Mathf.RoundToInt(img.Height * crop * 0.6f);
            var outImg = new EnvImage(img.Width - cx * 2, img.Height - cy * 2);
            for (int y = 0; y < outImg.Height; y++)
            for (int x = 0; x < outImg.Width; x++) { var c = img[x + cx, y + cy]; c.a = 1; outImg[x, y] = c; }
            outImg.Resize(512, 1024).SavePng(to);
            AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(to);
            imp.sRGBTexture = true; imp.wrapMode = TextureWrapMode.Clamp; imp.maxTextureSize = 1024; imp.SaveAndReimport();

            var m = EnvMaterials.GetOrCreate(name, EnvMaterials.VegetationShader);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(to));
            m.SetTexture("_BumpMap", null); m.SetTexture("_MaskMap", null);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_VariationAmount", 0f);
            m.SetFloat("_AlphaClip", 0); m.DisableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Smoothness", 0.25f);
            m.SetFloat("_Translucency", 0.7f);
            m.SetColor("_TranslucencyColor", new Color(1f, 0.55f, 0.35f));
            m.SetFloat("_VertexAO", 0f);
            // Cờ vải nặng: biên độ lớn, nhịp chậm.
            m.SetFloat("_WindBend", 0.45f); m.SetFloat("_WindFlutter", 0.08f); m.SetFloat("_WindFrequency", 1.2f);
            m.SetFloat("_OccluderFade", 0f);
            m.SetFloat("_Cull", 0);
            m.renderQueue = 2000;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Lit(string name, Color c, float smooth, float metal)
        {
            string mp = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, mp); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
