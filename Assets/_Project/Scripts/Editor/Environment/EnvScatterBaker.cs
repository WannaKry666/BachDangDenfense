using System.Collections.Generic;
using BachDang.Core;
using BachDang.Gameplay.Environment;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Rải cây cỏ theo luật sinh cảnh + luật gameplay.
    ///
    /// Luật gameplay (không được phá):
    ///  - Không che/không chắn 4 luồng lạch: cây cao cách tim luồng ≥ 5 đơn vị.
    ///  - (Bỏ) Không còn chừa chỗ quanh bệ xây: ô xây vô hình, cỏ dọn lúc dựng.
    ///  - Trong vùng chơi, cây gỗ chỉ mọc trên ô Blocked: Ngô Quyền đi trên ô
    ///    Bank/Reed/HighGround và không có va chạm với cây, nên cây trên đường đi
    ///    sẽ bị đi xuyên qua. Bụi thấp, cỏ, lau thì được (lội qua là tự nhiên).
    ///  - Không mọc dưới lòng sông sâu (bãi cọc ở cao độ -2,6).
    /// </summary>
    public static class EnvScatterBaker
    {
        public sealed class Rule
        {
            public string layer;
            public float spacing;
            public float hMin, hMax;
            public float minUp = 0.7f;           // pháp tuyến.y tối thiểu (độ dốc)
            public float laneClear;              // khoảng cách tối thiểu tới tim luồng
            public float padClear;
            public float radius = 1e9f;          // chỉ rải trong bán kính quanh tâm map
            public System.Func<Ctx, float> density;   // xác suất giữ 0..1
            public System.Func<TileType, bool> playTiles;
            public Vector2 scale = new(0.85f, 1.2f);
            public float tiltDeg = 3f;
            public float sink = 0.05f;
        }

        public struct Ctx
        {
            public Vector3 p; public float h, up, dWater, forest, noise, sea;
            public bool inPlay; public TileType tile;
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        public static EnvScatterSet Bake(EnvWorld world, List<EnvTreeFactory.Variant> variants,
                                         Dictionary<string, (Mesh mesh, Material mat)> impostors,
                                         EnvScatterSet target)
        {
            var grid = Object.FindFirstObjectByType<GridManager>();
            var lanes = SampleLanes();

            // Vị trí 138 bụi lau cũ: giữ nguyên để map đọc như trước.
            var oldReeds = new List<Matrix4x4>();
            var deco = GameObject.Find("Trang Tri");
            if (deco != null)
                foreach (Transform c in deco.transform)
                {
                    var mr = c.GetComponent<MeshRenderer>();
                    if (mr != null && mr.sharedMaterial != null && mr.sharedMaterial.name.StartsWith("M_BuiLau"))
                    {
                        float s = mr.bounds.size.y / 1.55f * 1.15f;
                        oldReeds.Add(Matrix4x4.TRS(new Vector3(c.position.x, mr.bounds.min.y - 0.05f, c.position.z),
                            Quaternion.Euler(0, Random.Range(0, 360f), 0), Vector3.one * Mathf.Clamp(s, 0.6f, 1.6f)));
                    }
                }

            var rules = new List<Rule>
            {
                new Rule { layer = "Forest", spacing = 3.3f, hMin = 1.15f, hMax = 32f, minUp = 0.78f, laneClear = 5.5f, padClear = 3.8f,
                           density = c => c.forest, playTiles = t => t == TileType.Blocked, scale = new(0.8f, 1.25f), tiltDeg = 4f, sink = 0.15f },
                new Rule { layer = "Mangrove", spacing = 2.2f, hMin = -1.05f, hMax = 0.95f, minUp = 0.6f, laneClear = 4.8f, padClear = 3.2f,
                           density = c => (1 - c.sea) * Smooth(0.3f, 0.5f, c.noise) * Smooth(14f, 3f, c.dWater),
                           playTiles = t => t == TileType.River || t == TileType.Blocked, scale = new(0.8f, 1.2f), tiltDeg = 5f, sink = 0.0f },
                new Rule { layer = "Nipa", spacing = 3.0f, hMin = -0.45f, hMax = 0.85f, minUp = 0.6f, laneClear = 4.2f, padClear = 2.8f,
                           density = c => (1 - c.sea) * 0.45f * Smooth(0.35f, 0.5f, 1 - c.noise) * Smooth(7f, 1f, c.dWater),
                           playTiles = t => t != TileType.Bank && t != TileType.HighGround, scale = new(0.8f, 1.15f) },
                new Rule { layer = "Bamboo", spacing = 4.5f, hMin = 1.3f, hMax = 12f, minUp = 0.8f, laneClear = 6f, padClear = 4f,
                           density = c => Smooth(0.6f, 0.7f, c.noise) * (1 - c.forest * 0.6f),
                           playTiles = t => t == TileType.Blocked, scale = new(0.85f, 1.15f), tiltDeg = 2f, sink = 0.1f },
                new Rule { layer = "Shrub", spacing = 2.1f, hMin = 0.85f, hMax = 30f, minUp = 0.7f, laneClear = 3f, padClear = 2.2f,
                           density = c => 0.18f + Smooth(0.15f, 0.45f, c.forest) * 0.5f * (1 - Smooth(0.75f, 1f, c.forest)),
                           playTiles = t => t != TileType.River, scale = new(0.75f, 1.3f) },
                new Rule { layer = "Grass", spacing = 0.8f, hMin = 0.45f, hMax = 20f, minUp = 0.72f, laneClear = 2.5f, padClear = 1.7f, radius = 140f,
                           density = c => 0.7f * (1 - c.forest * 0.75f) * Smooth(0.3f, 0.5f, Mathf.PerlinNoise(c.p.x * 0.2f, c.p.z * 0.2f) * 0.6f + 0.4f),
                           playTiles = t => t != TileType.River, scale = new(0.7f, 1.3f), sink = 0.04f },
                new Rule { layer = "Reed", spacing = 1.7f, hMin = -0.35f, hMax = 1.05f, minUp = 0.6f, laneClear = 3.5f, padClear = 2.2f, radius = 220f,
                           density = c => 0.5f * Smooth(6f, 1.5f, c.dWater) * Smooth(0.3f, 0.5f, c.noise),
                           playTiles = t => t == TileType.Reed || t == TileType.Bank || t == TileType.River, scale = new(0.8f, 1.25f), tiltDeg = 6f },
            };

            // Biến thể theo lớp và tỉ lệ chọn.
            var pick = new Dictionary<string, (string name, float w)[]>
            {
                ["Forest"] = new[] { ("Broadleaf_A", 0.42f), ("Broadleaf_B", 0.36f), ("HeartLeaf_A", 0.22f) },
                ["Mangrove"] = new[] { ("Mangrove_A", 0.5f), ("Mangrove_B", 0.5f) },
                ["Nipa"] = new[] { ("Nipa_A", 1f) },
                ["Bamboo"] = new[] { ("Bamboo_A", 1f) },
                ["Shrub"] = new[] { ("Shrub_A", 0.6f), ("Shrub_B", 0.4f) },
                ["Grass"] = new[] { ("Grass_A", 1f) },
                ["Reed"] = new[] { ("Reed_A", 1f) },
            };

            var buckets = new Dictionary<string, List<Matrix4x4>>();
            foreach (var v in variants) buckets[v.name] = new List<Matrix4x4>();
            buckets["Reed_A"].AddRange(oldReeds);

            var rng = new System.Random(20260929);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var centre = new Vector2(48, 28);
            world.OpenPlayCollider();
            try
            {
                foreach (var rule in rules)
                {
                    float x0 = EnvWorld.OriginX + 2, z0 = EnvWorld.OriginZ + 2;
                    float x1 = EnvWorld.OriginX + EnvWorld.Size - 2, z1 = EnvWorld.OriginZ + EnvWorld.Size - 2;
                    for (float z = z0; z < z1; z += rule.spacing)
                    for (float x = x0; x < x1; x += rule.spacing)
                    {
                        var p2 = new Vector2(x + R(-0.45f, 0.45f) * rule.spacing, z + R(-0.45f, 0.45f) * rule.spacing);
                        if ((p2 - centre).sqrMagnitude > rule.radius * rule.radius) continue;
                        float roll = (float)rng.NextDouble();

                        var c = new Ctx();
                        c.inPlay = EnvWorld.Play.Contains(p2);
                        c.h = world.HeightAt(p2.x, p2.y);
                        if (c.h < rule.hMin || c.h > rule.hMax) continue;
                        c.up = world.NormalAt(p2.x, p2.y).y;
                        if (c.up < rule.minUp) continue;
                        c.p = new Vector3(p2.x, c.h, p2.y);
                        c.dWater = world.Sample(world.DWater, p2.x, p2.y);
                        c.forest = world.Sample(world.Forest, p2.x, p2.y);
                        c.noise = Mathf.PerlinNoise(p2.x * 0.045f + 3.1f, p2.y * 0.045f - 7.7f);
                        c.sea = Smooth(90f, 118f, p2.x);
                        if (c.inPlay && grid != null)
                        {
                            c.tile = grid.GetTile(grid.WorldToCell(c.p));
                            if (!rule.playTiles(c.tile)) continue;
                        }
                        if (EnvWorld.DistToPlay(p2.x, p2.y) < 30f)
                        {
                            if (LaneDistance(lanes, p2) < rule.laneClear) continue;
                            // Không chừa chỗ quanh ô xây nữa: ô vô hình và phủ khắp bờ.
                            // Cỏ bụi dưới chân công trình được dọn lúc chạy
                            // (EnvScatterRenderer.Carve) khi công trình mọc lên.
                        }
                        // Làng, trại: khoảng trống cho nhà/lều; làng có lũy tre bao quanh.
                        bool tall = rule.layer == "Forest" || rule.layer == "Bamboo" || rule.layer == "Mangrove" || rule.layer == "Shrub";
                        if (tall && EnvLayout.InClearing(p2, rule.layer == "Shrub" ? -3f : 1f)) continue;
                        if (rule.layer == "Bamboo" && EnvLayout.InBambooRing(p2)) { if (roll > 0.55f) continue; }
                        else if (roll > rule.density(c)) continue;

                        string variant = Pick(pick[rule.layer], (float)rng.NextDouble());
                        float s = R(rule.scale.x, rule.scale.y);
                        var rot = Quaternion.Euler(R(-rule.tiltDeg, rule.tiltDeg), R(0, 360), R(-rule.tiltDeg, rule.tiltDeg));
                        buckets[variant].Add(Matrix4x4.TRS(c.p - Vector3.up * rule.sink, rot, Vector3.one * s));
                    }
                }
            }
            finally { world.ClosePlayCollider(); }

            // Mức chi tiết theo loại. Khoảng cách tính theo đơn vị thế giới; camera
            // chơi thường cách mặt đất 40–100.
            target.layers.Clear();
            foreach (var v in variants)
            {
                var inst = buckets[v.name];
                if (inst.Count == 0) continue;
                var layer = new EnvScatterLayer { name = v.name, instances = inst.ToArray() };
                bool tree = v.bakeImpostor;
                bool small = v.species == EnvTreeFactory.Species.Grass || v.species == EnvTreeFactory.Species.Reed;
                var lods = new List<EnvScatterLod>
                {
                    new EnvScatterLod { mesh = v.lods[0], materials = v.materials, maxDistance = tree ? 22f : small ? 28f : 40f,
                                        shadows = small ? ShadowCastingMode.Off : ShadowCastingMode.On },
                    new EnvScatterLod { mesh = v.lods[1], materials = v.materials, maxDistance = tree ? 55f : small ? 60f : 110f,
                                        // Chỉ LOD0 đổ bóng: bóng cây xa vẽ lại cả rừng vào shadow map (đo: 21 FPS ở góc rừng Tây Nam).
                                        shadows = ShadowCastingMode.Off },
                };
                if (tree && impostors.TryGetValue(v.name, out var imp))
                    lods.Add(new EnvScatterLod { mesh = imp.mesh, materials = new[] { imp.mat }, maxDistance = 1200f, shadows = ShadowCastingMode.Off });
                layer.lods = lods.ToArray();
                layer.cullDistance = tree ? 1200f : small ? 65f : v.species == EnvTreeFactory.Species.Nipa ? 220f : 160f;
                layer.lowQualityThinning = small ? 0.5f : v.species == EnvTreeFactory.Species.Shrub ? 0.4f : 0f;
                target.layers.Add(layer);
            }
            UnityEditor.EditorUtility.SetDirty(target);
            return target;
        }

        static string Pick((string name, float w)[] opts, float r)
        {
            float acc = 0;
            foreach (var o in opts) { acc += o.w; if (r <= acc) return o.name; }
            return opts[opts.Length - 1].name;
        }

        static List<Vector2> SampleLanes()
        {
            var pts = new List<Vector2>();
            for (int i = 1; i <= 4; i++)
            {
                var go = GameObject.Find("Luong Lach " + i);
                var sc = go != null ? go.GetComponent<SplineContainer>() : null;
                if (sc == null) continue;
                for (int k = 0; k <= 240; k++)
                {
                    Vector3 p = (Vector3)sc.EvaluatePosition(k / 240f);
                    pts.Add(new Vector2(p.x, p.z));
                }
            }
            return pts;
        }

        static float LaneDistance(List<Vector2> lanes, Vector2 p)
        {
            float best = float.MaxValue;
            foreach (var q in lanes) best = Mathf.Min(best, (q - p).sqrMagnitude);
            return Mathf.Sqrt(best);
        }
    }
}
