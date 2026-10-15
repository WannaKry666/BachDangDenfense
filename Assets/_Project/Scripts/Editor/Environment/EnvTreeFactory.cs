using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Sinh cây thủ tục cho cửa sông Bạch Đằng, mỗi loại vài biến thể, mỗi
    /// biến thể 2 mức chi tiết + 1 impostor (EnvImpostorBaker).
    ///
    /// Tỉ lệ GAME (PLAN mục 0.5, đã chốt): thuyền chiến cao 3,35, tháp cung
    /// 4,8 đơn vị ⇒ cây rừng 4,5–6,5; đước 3,5–4,5; tre 5–7; dừa nước 3–4.
    ///
    /// Loài chọn theo sinh cảnh cửa sông Quảng Ninh – Hải Phòng thế kỷ 10:
    ///  - Cây tán rộng (đa, si, gạo, bàng) trên gò và rừng hai bờ.
    ///  - Đước (Rhizophora) với rễ chống lộ ra khi triều rút — thứ nhận diện
    ///    bãi Bạch Đằng rõ nhất, và khớp với cơ chế triều của game.
    ///  - Dừa nước ven lạch, tre quanh làng và trại quân.
    /// </summary>
    public static class EnvTreeFactory
    {
        public enum Species { Broadleaf, HeartLeaf, Mangrove, Bamboo, Nipa, Shrub, Grass, Reed }

        public sealed class Variant
        {
            public Species species;
            public string name;
            public Mesh[] lods;           // LOD0, LOD1
            public Material[] materials;  // theo submesh: 0 thân, 1 lá
            public bool bakeImpostor;
        }

        static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        static Vector3 OnUnitSphere(System.Random r)
        {
            float z = R(r, -1, 1), a = R(r, 0, Mathf.PI * 2), s = Mathf.Sqrt(1 - z * z);
            return new Vector3(s * Mathf.Cos(a), z, s * Mathf.Sin(a));
        }

        // =========================================================== vật liệu
        public sealed class MaterialSet
        {
            public Material barkForest, barkMangrove, bamboo;
            public Material leafBroad, leafHeart, leafMangrove, leafShrub, grass, reed, nipa, bambooLeaf;
        }

        public static MaterialSet BuildMaterials()
        {
            var set = BuildMaterialsRaw();
            // Cây cao làm mờ khi che tầm nhìn; bụi, cỏ, lau thấp thì không cần.
            foreach (var m in new[] { set.barkForest, set.barkMangrove, set.bamboo, set.leafBroad, set.leafHeart, set.leafMangrove, set.bambooLeaf })
            { m.SetFloat("_OccluderFade", 1f); UnityEditor.EditorUtility.SetDirty(m); }
            foreach (var m in new[] { set.leafShrub, set.grass, set.reed, set.nipa }) m.SetFloat("_OccluderFade", 0f);
            return set;
        }

        static MaterialSet BuildMaterialsRaw()
        {
            // Màu nhuộm: xanh rêu hơi xám, lệch ngẫu nhiên về vàng khô (bảng màu mục 0.5).
            var dry = new Color(0.95f, 0.85f, 0.58f);
            return new MaterialSet
            {
                barkForest = EnvMaterials.Bark("M_Env_Bark_Forest", "Bark012", new Color(0.78f, 0.72f, 0.66f), 0f),
                barkMangrove = EnvMaterials.Bark("M_Env_Bark_Mangrove", "Bark006", new Color(0.72f, 0.66f, 0.6f), 1f),
                bamboo = EnvMaterials.Bark("M_Env_Bamboo_Culm", "Bamboo001A", new Color(0.6f, 0.62f, 0.46f), 0f),
                leafBroad = EnvMaterials.Leaf("M_Env_Leaf_Broadleaf", "Canopy_Broadleaf", new Color(0.48f, 0.56f, 0.38f), dry, 0.55f),
                leafHeart = EnvMaterials.Leaf("M_Env_Leaf_Heart", "Canopy_Heart", new Color(0.64f, 0.7f, 0.54f), dry, 0.5f),
                leafMangrove = EnvMaterials.Leaf("M_Env_Leaf_Mangrove", "Canopy_Mangrove", new Color(0.5f, 0.6f, 0.42f), new Color(0.85f, 0.9f, 0.6f), 0.45f, 0.08f),
                leafShrub = EnvMaterials.Leaf("M_Env_Leaf_Shrub", "Shrub_Round", new Color(0.74f, 0.8f, 0.6f), dry, 0.4f, 0.06f),
                grass = EnvMaterials.Leaf("M_Env_Grass", "Grass_Tuft", new Color(1.25f, 1.2f, 0.88f), new Color(1f, 0.9f, 0.6f), 0.35f, 0.1f, 0.02f),
                reed = EnvMaterials.Leaf("M_Env_Reed", "Reed_Plume", new Color(0.82f, 0.8f, 0.66f), new Color(1f, 0.92f, 0.72f), 0.5f, 0.16f, 0.03f),
                nipa = EnvMaterials.Leaf("M_Env_Leaf_Nipa", "Frond_Nipa", new Color(0.66f, 0.72f, 0.5f), dry, 0.5f, 0.1f),
                bambooLeaf = EnvMaterials.Leaf("M_Env_Leaf_Bamboo", "Spray_Bamboo", new Color(0.7f, 0.76f, 0.52f), dry, 0.55f, 0.18f, 0.05f),
            };
        }

        // ============================================================ dựng
        public static List<Variant> BuildAll(MaterialSet m)
        {
            EnvPaths.EnsureFolder(EnvPaths.Vegetation + "/Meshes");
            var list = new List<Variant>
            {
                Make(Species.Broadleaf, "Broadleaf_A", 101, m.barkForest, m.leafBroad, true),
                Make(Species.Broadleaf, "Broadleaf_B", 202, m.barkForest, m.leafBroad, true),
                Make(Species.HeartLeaf, "HeartLeaf_A", 303, m.barkForest, m.leafHeart, true),
                Make(Species.Mangrove, "Mangrove_A", 404, m.barkMangrove, m.leafMangrove, true),
                Make(Species.Mangrove, "Mangrove_B", 505, m.barkMangrove, m.leafMangrove, true),
                Make(Species.Bamboo, "Bamboo_A", 606, m.bamboo, m.bambooLeaf, true),
                Make(Species.Nipa, "Nipa_A", 707, null, m.nipa, false),
                Make(Species.Shrub, "Shrub_A", 808, null, m.leafShrub, false),
                Make(Species.Shrub, "Shrub_B", 909, null, m.leafHeart, false),
                Make(Species.Grass, "Grass_A", 111, null, m.grass, false),
                Make(Species.Reed, "Reed_A", 121, null, m.reed, false),
            };
            AssetDatabase.SaveAssets();
            return list;
        }

        static Variant Make(Species sp, string name, int seed, Material bark, Material leaf, bool impostor)
        {
            var lods = new Mesh[2];
            for (int lod = 0; lod < 2; lod++)
            {
                var b = new EnvMeshBuilder(2);
                var rng = new System.Random(seed);   // cùng hạt: LOD1 cùng dáng LOD0
                switch (sp)
                {
                    case Species.Broadleaf: BuildBroadleaf(b, rng, lod, 1f); break;
                    case Species.HeartLeaf: BuildBroadleaf(b, rng, lod, 0.85f); break;
                    case Species.Mangrove: BuildMangrove(b, rng, lod); break;
                    case Species.Bamboo: BuildBamboo(b, rng, lod); break;
                    case Species.Nipa: BuildNipa(b, rng, lod); break;
                    case Species.Shrub: BuildShrub(b, rng, lod); break;
                    case Species.Grass: BuildTuft(b, rng, lod, 0.7f, 1.15f, lod == 0 ? 3 : 2); break;
                    case Species.Reed: BuildTuft(b, rng, lod, 1.55f, 1.05f, lod == 0 ? 4 : 2); break;
                }
                lods[lod] = SaveMesh(b.ToMesh($"{name}_LOD{lod}"), $"{EnvPaths.Vegetation}/Meshes/{name}_LOD{lod}.asset");
            }
            return new Variant
            {
                species = sp, name = name, lods = lods,
                materials = new[] { bark, leaf },
                bakeImpostor = impostor,
            };
        }

        public static Mesh SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                // Giữ GUID: chép dữ liệu vào asset cũ.
                existing.Clear();
                EditorUtility.CopySerialized(mesh, existing);
                existing.name = mesh.name;
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        // ------------------------------------------------------ cây tán rộng
        /// <summary>
        /// Đa/si/gạo: thân ngắn chắc có bạnh gốc, 5–7 cành chính vươn xiên,
        /// tán rộng dẹt hình ô. Lá: chùm ở đầu cành + chùm phủ mặt tán.
        /// </summary>
        static void BuildBroadleaf(EnvMeshBuilder b, System.Random r, int lod, float sizeScale)
        {
            float trunkH = R(r, 1.8f, 2.4f) * sizeScale;
            float baseR = R(r, 0.2f, 0.26f) * sizeScale;
            int sides = lod == 0 ? 9 : 5;
            Vector3 lean = new Vector3(R(r, -0.12f, 0.12f), 1, R(r, -0.12f, 0.12f)).normalized;

            var trunk = new List<Vector3>(); var tr = new List<float>(); var ts = new List<float>();
            int segs = lod == 0 ? 7 : 4;
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                var p = lean * (trunkH * t) + new Vector3(Mathf.Sin(t * 3.1f + 1) * 0.06f, 0, Mathf.Cos(t * 2.7f) * 0.06f) - Vector3.up * 0.15f;
                trunk.Add(p);
                // Bạnh gốc: phình to ở đoạn đầu.
                tr.Add(Mathf.Lerp(baseR, baseR * 0.55f, t) * (1f + 0.9f * Mathf.Pow(1 - t, 5)));
                ts.Add(t * 0.12f);
            }
            b.Tube(0, trunk, tr, sides, 2f, 1.2f, ts, R(r, 0, 1), 0.55f);

            if (lod == 0)
            {
                // Rễ bạnh nổi trên mặt đất.
                int roots = 5;
                for (int k = 0; k < roots; k++)
                {
                    float a = k / (float)roots * Mathf.PI * 2 + R(r, -0.3f, 0.3f);
                    var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    var path = new List<Vector3> { d * baseR * 0.6f + Vector3.up * 0.35f, d * (baseR + 0.25f) + Vector3.up * 0.08f, d * (baseR + 0.55f) - Vector3.up * 0.1f };
                    b.Tube(0, path, new[] { baseR * 0.45f, baseR * 0.3f, baseR * 0.12f }, 5, 1f, 1f, new[] { 0f, 0f, 0f }, 0, 0.5f);
                }
            }

            Vector3 top = trunk[trunk.Count - 1];
            var crownC = top + Vector3.up * 1.0f * sizeScale;
            var crownR = new Vector3(R(r, 2.1f, 2.6f), R(r, 1.15f, 1.45f), R(r, 2.1f, 2.6f)) * sizeScale;

            int mains = lod == 0 ? r.Next(5, 8) : 5;
            var tips = new List<(Vector3 p, Vector3 d, float sway)>();
            for (int k = 0; k < mains; k++)
            {
                float az = k / (float)mains * Mathf.PI * 2 + R(r, -0.35f, 0.35f);
                float el = Mathf.Deg2Rad * R(r, 28f, 55f);
                var dir = new Vector3(Mathf.Cos(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(az) * Mathf.Cos(el));
                float start = R(r, 0.62f, 1f);
                Vector3 p0 = Vector3.Lerp(trunk[0], top, start);
                float L = R(r, 1.5f, 2.2f) * sizeScale;
                var path = new List<Vector3>(); var rad = new List<float>(); var sw = new List<float>();
                int bs = lod == 0 ? 5 : 3;
                for (int i = 0; i <= bs; i++)
                {
                    float t = i / (float)bs;
                    // Cành vươn lên rồi xoè ngang ở ngọn (dáng tán ô).
                    var p = p0 + dir * (L * t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.25f) - Vector3.up * (t * t * 0.35f);
                    path.Add(p); rad.Add(Mathf.Lerp(baseR * 0.45f, 0.025f, t)); sw.Add(Mathf.Lerp(0.15f, 0.55f, t));
                }
                b.Tube(0, path, rad, lod == 0 ? 6 : 4, 1f, 1f, sw, R(r, 0, 1), 0.6f);
                tips.Add((path[path.Count - 1], (path[path.Count - 1] - path[path.Count - 2]).normalized, 0.55f));

                if (lod == 0)
                {
                    int subs = r.Next(2, 4);
                    for (int s = 0; s < subs; s++)
                    {
                        float t0 = R(r, 0.45f, 0.85f);
                        int idx = Mathf.Clamp(Mathf.RoundToInt(t0 * bs), 1, bs - 1);
                        var sp = path[idx];
                        var sd = (dir + OnUnitSphere(r) * 0.8f + Vector3.up * 0.4f).normalized;
                        float sl = R(r, 0.6f, 1.0f) * sizeScale;
                        var sp1 = sp + sd * sl * 0.5f;
                        var sp2 = sp + sd * sl - Vector3.up * 0.1f;
                        b.Tube(0, new[] { sp, sp1, sp2 }, new[] { rad[idx] * 0.6f, 0.02f, 0.01f }, 4, 1f, 1f, new[] { sw[idx], 0.62f, 0.7f }, R(r, 0, 1), 0.7f);
                        tips.Add((sp2, sd, 0.7f));
                    }
                }
            }

            // Lá: chùm ở mỗi đầu cành, rồi phủ đều mặt tán.
            int perTip = lod == 0 ? 4 : 2;
            float cardS = (lod == 0 ? 1.15f : 1.7f) * sizeScale;
            foreach (var tip in tips)
                for (int i = 0; i < perTip; i++)
                    CrownCard(b, r, tip.p, (tip.d + OnUnitSphere(r) * 0.7f + Vector3.up * 0.4f).normalized, crownC, crownR, cardS, tip.sway);

            int fill = lod == 0 ? 150 : 45;
            for (int i = 0; i < fill; i++)
            {
                var d = OnUnitSphere(r);
                if (d.y < -0.35f) d.y = -d.y * 0.4f;   // dưới tán thưa hơn
                var pOnShell = crownC + Vector3.Scale(d, crownR) * R(r, 0.62f, 0.9f);
                CrownCard(b, r, pOnShell, (d + Vector3.up * 0.5f + OnUnitSphere(r) * 0.4f).normalized, crownC, crownR, cardS * R(r, 0.85f, 1.15f), 0.6f);
            }
        }

        static void CrownCard(EnvMeshBuilder b, System.Random r, Vector3 root, Vector3 dir, Vector3 crownC, Vector3 crownR,
                              float size, float sway)
        {
            Vector3 rel = root - crownC;
            Vector3 soft = new Vector3(rel.x / crownR.x, rel.y / crownR.y, rel.z / crownR.z).normalized;
            Vector3 facing = (soft + OnUnitSphere(r) * 0.5f).normalized;
            // Lá ngoài tán sáng, lá sâu trong tán và phía dưới tối.
            float depth = new Vector3(rel.x / crownR.x, rel.y / crownR.y, rel.z / crownR.z).magnitude;
            float ao = Mathf.Clamp01(0.35f + depth * 0.55f + soft.y * 0.2f);
            b.Card(1, root, dir, facing, size, size, R(r, 0.15f, 0.45f), soft, 0.72f,
                   sway, Mathf.Min(1f, sway + 0.25f), 1f, R(r, 0, 1), ao * 0.85f, ao, new Rect(0, 0, 1, 1));
        }

        // ------------------------------------------------------------ đước
        /// <summary>
        /// Đước: thân nhỏ đứng trên chùm rễ chống cong hình vòm cắm xuống bùn.
        /// Gốc cây (y = 0) đặt ở mặt bùn; rễ cắm xuống dưới 0,3 để không hở
        /// khi đặt trên mặt dốc. Vỏ dùng vật liệu ướt theo triều.
        /// </summary>
        static void BuildMangrove(EnvMeshBuilder b, System.Random r, int lod)
        {
            float junction = R(r, 0.8f, 1.05f);
            float trunkH = R(r, 1.3f, 1.7f);
            int sides = lod == 0 ? 7 : 4;
            var trunk = new List<Vector3>(); var tr = new List<float>(); var ts = new List<float>();
            for (int i = 0; i <= 5; i++)
            {
                float t = i / 5f;
                trunk.Add(new Vector3(Mathf.Sin(t * 2.3f) * 0.08f, junction * 0.55f + (trunkH + junction * 0.45f) * t, Mathf.Cos(t * 1.9f) * 0.05f));
                tr.Add(Mathf.Lerp(0.11f, 0.06f, t)); ts.Add(t * 0.12f);
            }
            b.Tube(0, trunk, tr, sides, 1.5f, 1f, ts, R(r, 0, 1), 0.6f);

            int roots = lod == 0 ? r.Next(10, 15) : 6;
            for (int k = 0; k < roots; k++)
            {
                float a = k / (float)roots * Mathf.PI * 2 + R(r, -0.25f, 0.25f);
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float h = R(r, junction * 0.6f, junction * 1.5f);
                float dist = R(r, 0.8f, 1.6f);
                Vector3 p0 = new Vector3(trunk[0].x, h, trunk[0].z) + d * 0.04f;
                Vector3 ctrl = p0 + d * dist * 0.55f + Vector3.up * R(r, 0.25f, 0.5f);
                Vector3 p2 = d * dist - Vector3.up * 0.3f;
                int n = lod == 0 ? 7 : 4;
                var path = new List<Vector3>(); var rad = new List<float>(); var sw = new List<float>();
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n;
                    var p = (1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * ctrl + t * t * p2;
                    path.Add(p); rad.Add(Mathf.Lerp(0.05f, 0.032f, t)); sw.Add(0f);
                }
                b.Tube(0, path, rad, lod == 0 ? 5 : 3, 0.5f, 0.8f, sw, 0, 0.7f);
            }

            Vector3 top = trunk[trunk.Count - 1];
            var crownC = top + Vector3.up * 0.55f;
            var crownR = new Vector3(R(r, 1.6f, 2.0f), R(r, 0.95f, 1.2f), R(r, 1.6f, 2.0f));
            int mains = lod == 0 ? 5 : 3;
            var tips = new List<Vector3>();
            for (int k = 0; k < mains; k++)
            {
                float az = k / (float)mains * Mathf.PI * 2 + R(r, -0.4f, 0.4f);
                var dir = new Vector3(Mathf.Cos(az) * 0.75f, R(r, 0.5f, 0.9f), Mathf.Sin(az) * 0.75f).normalized;
                var p0 = Vector3.Lerp(trunk[2], top, R(r, 0.3f, 1f));
                var p1 = p0 + dir * R(r, 1.0f, 1.5f);
                b.Tube(0, new[] { p0, Vector3.Lerp(p0, p1, 0.5f) + Vector3.up * 0.1f, p1 }, new[] { 0.045f, 0.03f, 0.012f }, 4, 1, 1, new[] { 0.15f, 0.4f, 0.6f }, R(r, 0, 1), 0.7f);
                tips.Add(p1);
            }
            float cardS = lod == 0 ? 1.0f : 1.5f;
            foreach (var tp in tips)
                for (int i = 0; i < (lod == 0 ? 5 : 2); i++)
                    CrownCard(b, r, tp, (OnUnitSphere(r) + Vector3.up * 0.6f).normalized, crownC, crownR, cardS, 0.6f);
            int fill = lod == 0 ? 110 : 35;
            for (int i = 0; i < fill; i++)
            {
                var d = OnUnitSphere(r);
                if (d.y < -0.2f) d.y = -d.y * 0.3f;
                var p = crownC + Vector3.Scale(d, crownR) * R(r, 0.6f, 0.9f);
                CrownCard(b, r, p, (d + Vector3.up * 0.6f).normalized, crownC, crownR, cardS * R(r, 0.85f, 1.15f), 0.55f);
            }
        }

        // ------------------------------------------------------------- tre
        /// <summary>Bụi tre: 14–22 thân vút cao cong ra ngoài, cành lá rủ ở nửa trên.</summary>
        static void BuildBamboo(EnvMeshBuilder b, System.Random r, int lod)
        {
            int culms = lod == 0 ? r.Next(14, 22) : 8;
            for (int k = 0; k < culms; k++)
            {
                float a = R(r, 0, Mathf.PI * 2);
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var basePos = d * R(r, 0.05f, 0.4f) - Vector3.up * 0.1f;
                float H = R(r, 4.8f, 6.8f);
                float arch = R(r, 0.5f, 1.8f);
                int n = lod == 0 ? 8 : 4;
                var path = new List<Vector3>(); var rad = new List<float>(); var sw = new List<float>();
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n;
                    path.Add(basePos + Vector3.up * (H * t) + d * (arch * t * t) - Vector3.up * (arch * t * t * 0.25f));
                    rad.Add(Mathf.Lerp(0.055f, 0.022f, t)); sw.Add(t);
                }
                b.Tube(0, path, rad, lod == 0 ? 6 : 4, 0.08f, 0.9f, sw, R(r, 0, 1), 0.6f);

                // Cành lá: nửa trên thân, so le hai bên, rủ ra ngoài.
                int sprays = lod == 0 ? 9 : 4;
                for (int s = 0; s < sprays; s++)
                {
                    float t = Mathf.Lerp(0.42f, 0.98f, s / (float)(sprays - 1));
                    int idx = Mathf.Clamp(Mathf.RoundToInt(t * n), 1, n);
                    var at = Vector3.Lerp(path[idx - 1], path[idx], t * n - (idx - 1));
                    float side = (s % 2 == 0) ? 1 : -1;
                    var outward = Quaternion.AngleAxis(side * R(r, 40, 90), Vector3.up) * d;
                    var dir = (outward * 0.85f - Vector3.up * 0.25f + Vector3.up * (1 - t) * 0.3f).normalized;
                    var face = Vector3.Cross(dir, Vector3.up).normalized;
                    float size = (lod == 0 ? 1.0f : 1.5f) * R(r, 0.85f, 1.15f);
                    b.Card(1, at, dir, face, size, size, R(r, 0.3f, 0.6f), (outward + Vector3.up * 0.3f).normalized, 0.55f,
                           t, Mathf.Min(1, t + 0.15f), 1f, R(r, 0, 1), 0.7f, 1f, new Rect(0, 0, 1, 1));
                }
            }
        }

        // ------------------------------------------------------- dừa nước
        /// <summary>Dừa nước: không thân, 8–12 tàu lá mọc thẳng từ bùn rồi cong võng.</summary>
        static void BuildNipa(EnvMeshBuilder b, System.Random r, int lod)
        {
            int fronds = lod == 0 ? r.Next(8, 13) : 6;
            int n = lod == 0 ? 7 : 4;
            for (int k = 0; k < fronds; k++)
            {
                float az = k / (float)fronds * Mathf.PI * 2 + R(r, -0.3f, 0.3f);
                var dh = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
                float el = Mathf.Deg2Rad * R(r, 58f, 80f);
                float L = R(r, 3.0f, 4.2f);
                var path = new List<Vector3>(); var width = new List<float>(); var sw = new List<float>();
                for (int i = 0; i <= n; i++)
                {
                    float s = i / (float)n;
                    path.Add(dh * (s * L * Mathf.Cos(el) + s * s * 0.4f) + Vector3.up * (s * L * Mathf.Sin(el) - s * s * L * 0.38f) + Vector3.up * 0.05f);
                    width.Add(Mathf.Lerp(0.25f, 1.15f, Mathf.Sin(Mathf.PI * Mathf.Lerp(0.05f, 0.62f, s))) * (s > 0.85f ? Mathf.Lerp(1, 0.4f, (s - 0.85f) / 0.15f) : 1));
                    sw.Add(s * 0.9f);
                }
                b.Ribbon(1, path, width, Vector3.Cross(Vector3.up, dh), sw, 1f, R(r, 0, 1), R(r, -25, 25));
            }
        }

        // ------------------------------------------------------------- bụi
        static void BuildShrub(EnvMeshBuilder b, System.Random r, int lod)
        {
            var c = Vector3.up * R(r, 0.4f, 0.55f);
            var cr = new Vector3(R(r, 0.7f, 0.95f), R(r, 0.5f, 0.65f), R(r, 0.7f, 0.95f));
            int cards = lod == 0 ? 24 : 9;
            float size = lod == 0 ? 0.8f : 1.1f;
            for (int i = 0; i < cards; i++)
            {
                var d = OnUnitSphere(r);
                if (d.y < 0) d.y *= 0.3f;
                var root = c + Vector3.Scale(d, cr) * R(r, 0.2f, 0.6f) - Vector3.up * 0.2f;
                CrownCard(b, r, root, (d + Vector3.up * 0.7f).normalized, c, cr, size * R(r, 0.85f, 1.15f), 0.2f);
            }
        }

        // --------------------------------------------------------- cỏ, lau
        /// <summary>Bụi cỏ/lau: vài tấm dựng chéo nhau quanh một gốc.</summary>
        static void BuildTuft(EnvMeshBuilder b, System.Random r, int lod, float height, float width, int cards)
        {
            float a0 = R(r, 0, 180);
            for (int i = 0; i < cards; i++)
            {
                float a = (a0 + i * 180f / cards) * Mathf.Deg2Rad;
                var face = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var tilt = new Vector3(R(r, -0.12f, 0.12f), 1, R(r, -0.12f, 0.12f)).normalized;
                b.Card(1, Vector3.down * 0.05f, tilt, face, width * R(r, 0.85f, 1.1f), height * R(r, 0.85f, 1.1f),
                       R(r, 0.1f, 0.3f), Vector3.up, 0.6f, 0f, 0.8f, 0.4f, R(r, 0, 1), 0.55f, 1f, new Rect(0, 0, 1, 1));
            }
        }
    }
}
