using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Ghép texture môi trường từ các bộ CC0 đã tải (xem <see cref="EnvPaths"/>).
    ///
    /// - Mặt đất: 6 lớp gộp thành 3 Texture2DArray (màu, pháp tuyến, mask) cho
    ///   shader BachDang/Ground. Mask: R độ bóng, G AO, B chiều cao.
    /// - Chùm lá: atlas lá rời của ambientCG được tách từng chiếc rồi xếp lại
    ///   quanh một cành nhỏ thành "chùm" — một tấm card có 15–30 lá. Cây sinh
    ///   thủ tục dùng các tấm này, nên mỗi tam giác mang nhiều lá: tán dày mà ít
    ///   đa giác, đúng cách SpeedTree làm.
    /// - Vỏ cây, tre, đá, rêu: thu nhỏ và đóng gói mask.
    ///
    /// Chạy: <c>unity cmd eval 'BachDang.EditorTools.Environment.EnvTexturePacker.BuildAll(); return 0;'</c>
    /// </summary>
    public static class EnvTexturePacker
    {
        // Thứ tự lớp phải khớp shader BachDang/Ground.
        public static readonly string[] GroundLayers =
        {
            "Grass004",   // 0 cỏ
            "Ground037",  // 1 đất rừng, lá mục
            "Ground087",  // 2 cát
            "Ground036",  // 3 bùn ướt
            "Ground042",  // 4 đất sẫm
            "Rock030",    // 5 đá
        };

        const int GroundRes = 2048;

        public static string BuildAll()
        {
            var log = new System.Text.StringBuilder();
            log.AppendLine(BuildGroundArrays());
            log.AppendLine(BuildSurfaceSets());
            log.AppendLine(BuildFoliageCards());
            log.AppendLine(ImportHdri());
            return log.ToString();
        }

        // =========================================================== mặt đất
        public static string BuildGroundArrays()
        {
            string dir = EnvPaths.Textures + "/Ground";
            EnvPaths.EnsureFolder(dir);
            int n = GroundLayers.Length;
            string pa = dir + "/T_GroundAlbedo_Array.png";
            string pn = dir + "/T_GroundNormal_Array.png";
            string pm = dir + "/T_GroundMask_Array.png";
            // Ghi từng lớp thẳng vào texture đích: giữ cả dải 6 lớp ở dạng float
            // thì mỗi ảnh tốn 400 MB RAM.
            SaveStrip(pa, n, i => EnvImage.Load(EnvPaths.SetFile(GroundLayers[i], "Color")).Resize(GroundRes, GroundRes));
            SaveStrip(pn, n, i => EnvImage.Load(EnvPaths.SetFile(GroundLayers[i], "NormalGL")).Resize(GroundRes, GroundRes));
            SaveStrip(pm, n, i => PackMask(GroundLayers[i], GroundRes));
            ImportArray(pa, TexKind.Color, n);
            ImportArray(pn, TexKind.Normal, n);
            ImportArray(pm, TexKind.Linear, n);
            return $"Ground arrays: {n} lớp {GroundRes}px";
        }

        static void SaveStrip(string assetPath, int n, Func<int, EnvImage> layer)
        {
            var t = new Texture2D(GroundRes, GroundRes * n, TextureFormat.RGBA32, false, true);
            for (int i = 0; i < n; i++)
            {
                // Ô 0 của flipbook là hàng TRÊN CÙNG, còn toạ độ ảnh tính từ dưới lên.
                t.SetPixels(0, (n - 1 - i) * GroundRes, GroundRes, GroundRes, layer(i).Px);
                GC.Collect();
            }
            t.Apply(false);
            File.WriteAllBytes(EnvPaths.ToFull(assetPath), t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
        }

        /// <summary>R = 1 - độ nhám, G = AO, B = độ cao (displacement), A = 1.</summary>
        static EnvImage PackMask(string id, int res)
        {
            var r = EnvImage.LoadOr(EnvPaths.SetFile(id, "Roughness"), new Color(0.8f, 0.8f, 0.8f), res, res).Resize(res, res);
            var ao = EnvImage.LoadOr(EnvPaths.SetFile(id, "AmbientOcclusion"), Color.white, res, res).Resize(res, res);
            var h = EnvImage.LoadOr(EnvPaths.SetFile(id, "Displacement"), Color.gray, res, res).Resize(res, res);
            var o = new EnvImage(res, res);
            for (int i = 0; i < o.Px.Length; i++)
                o.Px[i] = new Color(1f - r.Px[i].r, ao.Px[i].r, h.Px[i].r, 1f);
            return o;
        }

        // ============================================ vỏ cây, tre, đá, rêu
        public static string BuildSurfaceSets()
        {
            var sets = new (string id, int res)[]
            {
                ("Bark012", 1024),     // vỏ cây rừng nâu
                ("Bark006", 1024),     // vỏ đước xám sẫm
                ("Bamboo001A", 1024),  // thân tre
                ("Rock030", 2048),     // đá bờ, cồn đá
                ("Rock051", 2048),     // đá vôi phân tầng (núi)
                ("Moss002", 1024),     // rêu
            };
            string dir = EnvPaths.Textures + "/Surfaces";
            EnvPaths.EnsureFolder(dir);
            foreach (var (id, res) in sets)
            {
                string pc = $"{dir}/T_{id}_Color.png", pn = $"{dir}/T_{id}_Normal.png", pm = $"{dir}/T_{id}_Mask.png";
                EnvImage.Load(EnvPaths.SetFile(id, "Color")).Resize(res, res).SavePng(pc);
                EnvImage.Load(EnvPaths.SetFile(id, "NormalGL")).Resize(res, res).SavePng(pn);
                PackMask(id, res).SavePng(pm);
                Import(pc, TexKind.Color, res);
                Import(pn, TexKind.Normal, res);
                Import(pm, TexKind.Linear, res);
            }
            return $"Surface sets: {sets.Length}";
        }

        // ======================================================== chùm lá
        enum Layout { Twig, Tuft, Frond, Spray }

        struct CardRecipe
        {
            public string name, source;
            public Layout layout;
            public int width, height, leaves, seed;
            public float leafLength;      // theo tỉ lệ chiều cao card
            public float spreadDeg;       // góc lá so với cành
            public float cup;             // độ khum lá (pháp tuyến)
            public Color twigColor;
        }

        static readonly CardRecipe[] Cards =
        {
            // Tán cây đa / si / gạo — lá bầu nhọn dày.
            new CardRecipe { name = "Canopy_Broadleaf", source = "LeafSet023", layout = Layout.Twig, width = 1024, height = 1024,
                             leaves = 40, seed = 11, leafLength = 0.26f, spreadDeg = 55, cup = 0.45f, twigColor = new Color(0.24f, 0.18f, 0.12f) },
            // Biến thể lá tim (cây bàng, cây gạo) để rừng không một kiểu lá.
            new CardRecipe { name = "Canopy_Heart", source = "LeafSet004", layout = Layout.Twig, width = 1024, height = 1024,
                             leaves = 30, seed = 23, leafLength = 0.30f, spreadDeg = 60, cup = 0.4f, twigColor = new Color(0.22f, 0.17f, 0.11f) },
            // Đước: lá bầu dục dày, xếp thành cụm ở đầu cành.
            new CardRecipe { name = "Canopy_Mangrove", source = "LeafSet022", layout = Layout.Twig, width = 1024, height = 1024,
                             leaves = 36, seed = 37, leafLength = 0.27f, spreadDeg = 42, cup = 0.55f, twigColor = new Color(0.20f, 0.16f, 0.12f) },
            // Bụi thấp, lá tròn.
            new CardRecipe { name = "Shrub_Round", source = "LeafSet024", layout = Layout.Twig, width = 1024, height = 1024,
                             leaves = 40, seed = 41, leafLength = 0.22f, spreadDeg = 65, cup = 0.35f, twigColor = new Color(0.25f, 0.2f, 0.13f) },
            // Cỏ: bụi ngọn toả từ gốc.
            new CardRecipe { name = "Grass_Tuft", source = "Foliage001", layout = Layout.Tuft, width = 1024, height = 1024,
                             leaves = 38, seed = 53, leafLength = 0.85f, spreadDeg = 28, cup = 0.25f },
            // Lau sậy: ngọn cao có bông.
            new CardRecipe { name = "Reed_Plume", source = "Foliage004", layout = Layout.Tuft, width = 1024, height = 1024,
                             leaves = 26, seed = 59, leafLength = 0.95f, spreadDeg = 14, cup = 0.2f },
            // Tàu dừa nước: lá chét mọc so le hai bên sống lá.
            new CardRecipe { name = "Frond_Nipa", source = "Foliage008", layout = Layout.Frond, width = 512, height = 1024,
                             leaves = 44, seed = 61, leafLength = 0.44f, spreadDeg = 62, cup = 0.3f, twigColor = new Color(0.36f, 0.34f, 0.18f) },
            // Cành tre: lá hẹp rủ xuống.
            new CardRecipe { name = "Spray_Bamboo", source = "Foliage006", layout = Layout.Spray, width = 1024, height = 1024,
                             leaves = 46, seed = 67, leafLength = 0.3f, spreadDeg = 120, cup = 0.2f, twigColor = new Color(0.40f, 0.42f, 0.22f) },
        };

        sealed class Source
        {
            public EnvImage color, opacity, normal, rough;
            public List<EnvImage.Piece> pieces;
        }

        public static string BuildFoliageCards()
        {
            string dir = EnvPaths.Vegetation + "/Textures";
            EnvPaths.EnsureFolder(dir);
            var cache = new Dictionary<string, Source>();
            var log = new System.Text.StringBuilder();
            foreach (var r in Cards)
            {
                if (!cache.TryGetValue(r.source, out var src))
                {
                    src = new Source
                    {
                        color = EnvImage.Load(EnvPaths.SetFile(r.source, "Color")),
                        opacity = EnvImage.Load(EnvPaths.SetFile(r.source, "Opacity")),
                    };
                    src.normal = EnvImage.LoadOr(EnvPaths.SetFile(r.source, "NormalGL"), new Color(0.5f, 0.5f, 1f), src.color.Width, src.color.Height);
                    src.rough = EnvImage.LoadOr(EnvPaths.SetFile(r.source, "Roughness"), new Color(0.6f, 0.6f, 0.6f), src.color.Width, src.color.Height);
                    src.pieces = EnvImage.ExtractPieces(src.opacity);
                    cache[r.source] = src;
                }
                if (src.pieces.Count == 0) { log.AppendLine($"{r.name}: không tách được lá nào từ {r.source}"); continue; }
                BuildCard(r, src, dir);
                log.AppendLine($"{r.name}: {r.leaves} lá từ {src.pieces.Count} mẫu ({r.source})");
            }
            return log.ToString();
        }

        sealed class Canvas
        {
            public EnvImage color, normal, mask;
            public Canvas(int w, int h, Color bg)
            {
                // Nền mang màu lá (alpha 0) để mip không viền đen quanh lá.
                color = new EnvImage(w, h, new Color(bg.r, bg.g, bg.b, 0f));
                normal = new EnvImage(w, h, new Color(0.5f, 0.5f, 1f, 1f));
                mask = new EnvImage(w, h, new Color(0.2f, 1f, 0f, 1f));
            }
        }

        static void BuildCard(CardRecipe r, Source src, string dir)
        {
            var rng = new System.Random(r.seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            // Màu nền = màu trung bình của lá, lấy thô.
            Color avg = default; int cnt = 0;
            for (int i = 0; i < src.color.Px.Length; i += 97)
                if (src.opacity.Px[i].r > 0.5f) { avg += src.color.Px[i]; cnt++; }
            avg = cnt > 0 ? avg / cnt : new Color(0.25f, 0.35f, 0.15f);

            var cv = new Canvas(r.width, r.height, avg);
            float W = r.width, H = r.height;

            switch (r.layout)
            {
                case Layout.Twig:
                {
                    // Đầu cành: 3–4 cành nhỏ toả hình quạt từ gốc card, lá mọc so
                    // le dọc từng cành, mỗi ngọn một lá. Quạt phủ kín card nên mỗi
                    // tấm mang nhiều lá nhất có thể — chùm hẹp thì phí điểm ảnh.
                    var root = new Vector2(W * 0.5f, H * 0.02f);
                    int twigs = r.leaves > 28 ? 4 : 3;
                    var tips = new Vector2[twigs];
                    for (int k = 0; k < twigs; k++)
                    {
                        float a = Mathf.Deg2Rad * Mathf.Lerp(-38f, 38f, k / (float)(twigs - 1)) + R(-0.08f, 0.08f);
                        float l = H * R(0.72f, 0.86f) * (1f - Mathf.Abs(a) * 0.35f);
                        tips[k] = root + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * l;
                        StampTwig(cv, root, tips[k], W * 0.011f, W * 0.004f, r.twigColor);
                    }
                    for (int i = 0; i < r.leaves; i++)
                    {
                        int k = i % twigs;
                        int onTwig = i / twigs, perTwig = Mathf.CeilToInt(r.leaves / (float)twigs);
                        float t = Mathf.Lerp(0.3f, 1f, onTwig / (float)Mathf.Max(1, perTwig - 1)) + R(-0.04f, 0.04f);
                        var at = Vector2.Lerp(root, tips[k], Mathf.Clamp01(t));
                        var twigDir = (tips[k] - root).normalized;
                        float twigAng = Mathf.Atan2(twigDir.x, twigDir.y);
                        float side = (onTwig % 2 == 0) ? 1 : -1;
                        bool terminal = onTwig == perTwig - 1;
                        float ang = terminal ? twigAng + R(-0.15f, 0.15f)
                                             : twigAng + side * Mathf.Deg2Rad * (r.spreadDeg + R(-12, 12));
                        float len = H * r.leafLength * 0.78f * Mathf.Lerp(0.85f, 1.05f, t) * R(0.85f, 1.1f);
                        // Lá phía trong chùm (gần gốc) tối hơn: AO giả theo lớp.
                        float shade = Mathf.Lerp(0.62f, 1f, t) * R(0.9f, 1.08f);
                        StampLeaf(cv, src, src.pieces[rng.Next(src.pieces.Count)], at, ang, len, shade, r.cup, rng.Next(2) == 0);
                    }
                    break;
                }
                case Layout.Tuft:
                {
                    // Ngọn cỏ/lau toả từ một gốc; ngọn ngoài nghiêng nhiều hơn.
                    for (int i = 0; i < r.leaves; i++)
                    {
                        var at = new Vector2(W * (0.5f + R(-0.12f, 0.12f)), H * 0.0f);
                        float ang = Mathf.Deg2Rad * R(-r.spreadDeg, r.spreadDeg);
                        float len = H * r.leafLength * R(0.55f, 1f) * (1f - Mathf.Abs(ang) * 0.5f);
                        float shade = Mathf.Lerp(0.7f, 1.05f, (float)rng.NextDouble());
                        StampLeaf(cv, src, src.pieces[rng.Next(src.pieces.Count)], at, ang, len, shade, r.cup, rng.Next(2) == 0);
                    }
                    break;
                }
                case Layout.Frond:
                {
                    // Sống lá dọc giữa card, lá chét hai bên dài ở giữa, ngắn hai đầu.
                    var p0 = new Vector2(W * 0.5f, 0); var p1 = new Vector2(W * 0.5f, H * 0.99f);
                    StampTwig(cv, p0, p1, W * 0.018f, W * 0.006f, r.twigColor);
                    for (int i = 0; i < r.leaves; i++)
                    {
                        float t = Mathf.Lerp(0.04f, 0.97f, i / (float)(r.leaves - 1));
                        var at = Vector2.Lerp(p0, p1, t);
                        float side = (i % 2 == 0) ? 1 : -1;
                        float ang = side * Mathf.Deg2Rad * (r.spreadDeg - t * 25f + R(-5, 5));
                        float len = H * r.leafLength * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Lerp(0.12f, 0.95f, t)), 0.6f) * R(0.9f, 1.05f);
                        StampLeaf(cv, src, src.pieces[rng.Next(src.pieces.Count)], at, ang, len, R(0.85f, 1.05f), r.cup, rng.Next(2) == 0);
                    }
                    break;
                }
                case Layout.Spray:
                {
                    // Cành tre mảnh chéo lên, lá hẹp rủ xuống theo chùm 3–5.
                    var p0 = new Vector2(W * 0.2f, H * 0.35f); var p1 = new Vector2(W * 0.85f, H * 0.95f);
                    StampTwig(cv, p0, p1, W * 0.007f, W * 0.004f, r.twigColor);
                    for (int i = 0; i < r.leaves; i++)
                    {
                        float t = R(0.1f, 1f);
                        var at = Vector2.Lerp(p0, p1, t);
                        float side = rng.Next(2) == 0 ? 1 : -1;
                        float ang = Mathf.Deg2Rad * (45f + side * R(60, r.spreadDeg));
                        float len = H * r.leafLength * R(0.7f, 1.1f);
                        StampLeaf(cv, src, src.pieces[rng.Next(src.pieces.Count)], at, ang, len, R(0.75f, 1.05f), r.cup, rng.Next(2) == 0);
                    }
                    break;
                }
            }

            string pc = $"{dir}/T_{r.name}_Color.png", pn = $"{dir}/T_{r.name}_Normal.png", pm = $"{dir}/T_{r.name}_Mask.png";
            cv.color.SavePng(pc); cv.normal.SavePng(pn); cv.mask.SavePng(pm);
            Import(pc, TexKind.Foliage, Mathf.Max(r.width, r.height));
            Import(pn, TexKind.Normal, Mathf.Max(r.width, r.height));
            Import(pm, TexKind.Linear, Mathf.Max(r.width, r.height));
        }

        /// <summary>
        /// Dán một chiếc lá: cuống đặt tại <paramref name="at"/>, hướng lá theo
        /// góc <paramref name="ang"/> (0 = thẳng lên), dài <paramref name="len"/> điểm ảnh.
        /// Pháp tuyến được xoay theo cùng phép quay và khum theo bề ngang lá.
        /// </summary>
        static void StampLeaf(Canvas cv, Source s, EnvImage.Piece pc, Vector2 at, float ang, float len,
                              float shade, float cup, bool mirror)
        {
            Vector2 sdir = (pc.tipUV - pc.baseUV);
            float srcLen = sdir.magnitude;
            if (srcLen < 2) return;
            sdir /= srcLen;
            var sperp = new Vector2(sdir.y, -sdir.x);
            float k = len / srcLen;
            var d = new Vector2(Mathf.Sin(ang), Mathf.Cos(ang));
            var p = new Vector2(d.y, -d.x);
            float flip = mirror ? -1 : 1;
            float halfW = Mathf.Max(pc.width * 0.5f, 1);

            // Khung chữ nhật đích: biến đổi bốn góc khung nguồn.
            float xmin = 1e9f, xmax = -1e9f, ymin = 1e9f, ymax = -1e9f;
            var rc = pc.rect;
            foreach (var c in new[] { new Vector2(rc.xMin, rc.yMin), new Vector2(rc.xMax, rc.yMin), new Vector2(rc.xMin, rc.yMax), new Vector2(rc.xMax, rc.yMax) })
            {
                var rel = c - pc.baseUV;
                var q = at + d * (Vector2.Dot(rel, sdir) * k) + p * (Vector2.Dot(rel, sperp) * k * flip);
                xmin = Mathf.Min(xmin, q.x); xmax = Mathf.Max(xmax, q.x);
                ymin = Mathf.Min(ymin, q.y); ymax = Mathf.Max(ymax, q.y);
            }
            int x0 = Mathf.Max(0, (int)xmin), x1 = Mathf.Min(cv.color.Width - 1, (int)xmax + 1);
            int y0 = Mathf.Max(0, (int)ymin), y1 = Mathf.Min(cv.color.Height - 1, (int)ymax + 1);

            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var rel = new Vector2(x + 0.5f, y + 0.5f) - at;
                float along = Vector2.Dot(rel, d) / k;
                float across = Vector2.Dot(rel, p) / k * flip;
                var sp = pc.baseUV + sdir * along + sperp * across;
                if (!rc.Contains(sp)) continue;
                float a = s.opacity.Sample(sp.x, sp.y).r;
                if (a < 0.02f) continue;

                Color col = s.color.Sample(sp.x, sp.y) * shade;
                Color dst = cv.color[x, y];
                float outA = a + dst.a * (1 - a);
                var mixed = Color.Lerp(dst, col, a);
                mixed.a = outA;
                cv.color[x, y] = mixed;

                // Pháp tuyến: xoay xy từ khung nguồn sang khung đích, cộng độ khum.
                Color ns = s.normal.Sample(sp.x, sp.y);
                var v = new Vector2(ns.r * 2 - 1, ns.g * 2 - 1);
                float vAlong = Vector2.Dot(v, sdir), vAcross = Vector2.Dot(v, sperp) * flip;
                float t = Mathf.Clamp(across / halfW, -1, 1);
                var vd = d * vAlong + p * (vAcross + t * cup * flip);
                float nz = Mathf.Sqrt(Mathf.Max(0.05f, 1 - vd.sqrMagnitude));
                var n3 = new Vector3(vd.x, vd.y, nz).normalized;
                if (a > 0.4f)
                {
                    cv.normal[x, y] = new Color(n3.x * 0.5f + 0.5f, n3.y * 0.5f + 0.5f, n3.z * 0.5f + 0.5f, 1);
                    float rough = s.rough.Sample(sp.x, sp.y).r;
                    cv.mask[x, y] = new Color((1 - rough) * 0.85f, Mathf.Clamp01(shade), 0, 1);
                }
            }
        }

        /// <summary>Vẽ một đoạn cành thuôn, pháp tuyến hình trụ.</summary>
        static void StampTwig(Canvas cv, Vector2 a, Vector2 b, float r0, float r1, Color col)
        {
            int x0 = Mathf.Max(0, (int)(Mathf.Min(a.x, b.x) - r0 - 2)), x1 = Mathf.Min(cv.color.Width - 1, (int)(Mathf.Max(a.x, b.x) + r0 + 2));
            int y0 = Mathf.Max(0, (int)(Mathf.Min(a.y, b.y) - r0 - 2)), y1 = Mathf.Min(cv.color.Height - 1, (int)(Mathf.Max(a.y, b.y) + r0 + 2));
            var ab = b - a; float L2 = Mathf.Max(ab.sqrMagnitude, 1e-3f);
            var perp = new Vector2(ab.y, -ab.x).normalized;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var pp = new Vector2(x + 0.5f, y + 0.5f);
                float t = Mathf.Clamp01(Vector2.Dot(pp - a, ab) / L2);
                float r = Mathf.Lerp(r0, r1, t);
                var closest = a + ab * t;
                float sd = Vector2.Dot(pp - closest, perp);
                float dist = (pp - closest).magnitude;
                float cover = Mathf.Clamp01(r - dist + 0.5f);
                if (cover <= 0) continue;
                float u = Mathf.Clamp(sd / r, -1, 1);
                float light = 0.8f + 0.2f * Mathf.Sqrt(1 - u * u);
                var c = col * light; c.a = 1;
                Color dst = cv.color[x, y];
                var mixed = Color.Lerp(dst, c, cover); mixed.a = Mathf.Max(dst.a, cover);
                cv.color[x, y] = mixed;
                var n = new Vector3(perp.x * u, perp.y * u, Mathf.Sqrt(1 - u * u));
                if (cover > 0.5f)
                {
                    cv.normal[x, y] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1);
                    cv.mask[x, y] = new Color(0.1f, 0.8f, 0, 1);
                }
            }
        }

        // ============================================================ HDRI
        public static string ImportHdri()
        {
            string src = Path.Combine(EnvPaths.DownloadRoot, "kloppenheim_06_puresky_4k.hdr");
            if (!File.Exists(src)) return "HDRI: chưa tải";
            EnvPaths.EnsureFolder(EnvPaths.Hdri);
            string dst = EnvPaths.Hdri + "/kloppenheim_06_puresky_4k.hdr";
            if (!File.Exists(EnvPaths.ToFull(dst))) File.Copy(src, EnvPaths.ToFull(dst));
            AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(dst);
            imp.textureShape = TextureImporterShape.TextureCube;
            imp.sRGBTexture = false;
            imp.maxTextureSize = 4096;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            return "HDRI: " + dst;
        }

        // ========================================================= import
        enum TexKind { Color, Foliage, Normal, Linear }

        static void Import(string path, TexKind kind, int maxSize)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            Apply(imp, kind, maxSize);
            imp.SaveAndReimport();
        }

        static void ImportArray(string path, TexKind kind, int layers)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            Apply(imp, kind, 16384);
            imp.textureShape = TextureImporterShape.Texture2DArray;
            var s = new TextureImporterSettings();
            imp.ReadTextureSettings(s);
            s.flipbookRows = layers;
            s.flipbookColumns = 1;
            imp.SetTextureSettings(s);
            imp.SaveAndReimport();
        }

        static void Apply(TextureImporter imp, TexKind kind, int maxSize)
        {
            imp.textureType = kind == TexKind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = kind == TexKind.Color || kind == TexKind.Foliage;
            imp.alphaSource = kind == TexKind.Foliage ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            imp.alphaIsTransparency = kind == TexKind.Foliage;
            imp.mipmapEnabled = true;
            imp.wrapMode = kind == TexKind.Foliage ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.anisoLevel = kind == TexKind.Foliage ? 1 : 8;
            imp.maxTextureSize = maxSize;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.isReadable = false;
            if (kind == TexKind.Foliage)
            {
                // Giữ độ phủ alpha qua các mip: không có thì cây xa trụi lá.
                imp.mipMapsPreserveCoverage = true;
                imp.alphaTestReferenceValue = 0.4f;
            }
        }
    }
}
