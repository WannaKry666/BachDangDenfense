using System.Collections.Generic;
using BachDang.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Nướng bản đồ dòng chảy (flow map) cho shader nước BachDang/Water.
    ///
    /// Hướng dòng lấy từ chính các luồng thuyền: lạch sông (WaveRunner.riverRoutes) và
    /// đường biển (seaRoutes) đều chạy từ biển VÀO sông, nên dòng xuôi ra biển là chiều
    /// ngược tiếp tuyến. Mỗi điểm ảnh trộn hướng của các luồng gần nhất theo khoảng cách;
    /// sông thượng nguồn ngoài vùng chơi (x &lt; 0) lấy theo tim sông EnvWorld.RiverCenterZ.
    /// Độ mạnh giảm dần khi xa luồng (vũng, mép bờ chảy chậm hơn giữa dòng).
    ///
    /// Ảnh RG mã hoá vector 0..1 (0,5 = đứng yên), B = độ mạnh. Shader nhân thêm hệ số
    /// toàn cục _TideFlow (TideShaderBridge): triều lên thì nước chảy ngược vào sông.
    ///
    /// Chạy: <c>EnvFlowMapBaker.Bake()</c> (chạy lại được).
    /// </summary>
    public static class EnvFlowMapBaker
    {
        const string TexPath = EnvPaths.Textures + "/T_RiverFlow.asset";
        const string WaterMat = "Assets/_Project/Art/Materials/M_Water.mat";
        public static readonly Rect Area = Rect.MinMaxRect(-80f, -50f, 160f, 110f);
        const int W = 384, H = 256;
        const float Reach = 14f;   // luồng ảnh hưởng tới bấy nhiêu đơn vị quanh nó

        struct Sample { public Vector2 p, dir; }

        public static string Bake()
        {
            var runner = Object.FindFirstObjectByType<WaveRunner>();
            if (runner == null) return "Không thấy WaveRunner trong cảnh";
            var so = new SerializedObject(runner);
            var samples = new List<Sample>();
            int routes = 0;
            foreach (var prop in new[] { "riverRoutes", "seaRoutes" })
            {
                var arr = so.FindProperty(prop);
                for (int i = 0; arr != null && i < arr.arraySize; i++)
                {
                    var sc = arr.GetArrayElementAtIndex(i).objectReferenceValue as SplineContainer;
                    if (sc == null) continue;
                    routes++;
                    float len = sc.CalculateLength();
                    int n = Mathf.Max(8, Mathf.CeilToInt(len / 0.75f));
                    for (int k = 0; k <= n; k++)
                    {
                        float t = k / (float)n;
                        Vector3 pos = sc.EvaluatePosition(t);
                        Vector3 tan = sc.EvaluateTangent(t);
                        var d = new Vector2(-tan.x, -tan.z);   // ngược chiều thuyền = xuôi ra biển
                        if (d.sqrMagnitude < 1e-6f) continue;
                        samples.Add(new Sample { p = new Vector2(pos.x, pos.z), dir = d.normalized });
                    }
                }
            }

            // Lưới thô để tra điểm luồng gần — 384×256 điểm ảnh × vài nghìn mẫu thì vét cạn quá chậm.
            const float Bucket = 8f;
            var grid = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < samples.Count; i++)
            {
                var key = Vector2Int.FloorToInt(samples[i].p / Bucket);
                if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>();
                l.Add(i);
            }

            var px = new Color[W * H];
            int reach = Mathf.CeilToInt(Reach / Bucket);
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var p = new Vector2(Mathf.Lerp(Area.xMin, Area.xMax, (x + 0.5f) / W),
                                    Mathf.Lerp(Area.yMin, Area.yMax, (y + 0.5f) / H));
                Vector2 sum = Vector2.zero; float wsum = 0f, nearest = float.MaxValue;
                var key = Vector2Int.FloorToInt(p / Bucket);
                for (int bx = -reach; bx <= reach; bx++)
                for (int by = -reach; by <= reach; by++)
                {
                    if (!grid.TryGetValue(new Vector2Int(key.x + bx, key.y + by), out var l)) continue;
                    foreach (int i in l)
                    {
                        float d = Vector2.Distance(p, samples[i].p);
                        if (d > Reach) continue;
                        nearest = Mathf.Min(nearest, d);
                        float w = 1f / (0.5f + d * d);
                        sum += samples[i].dir * w; wsum += w;
                    }
                }

                Vector2 dir = wsum > 0 ? sum / wsum : Vector2.zero;
                float strength = wsum > 0 ? 1f - Smooth(3f, Reach, nearest) * 0.7f : 0f;

                // Sông thượng nguồn (ngoài vùng chơi, không có luồng thuyền): theo tim sông.
                if (p.x < 0f)
                {
                    float dz = (EnvWorld.RiverCenterZ(p.x + 0.5f) - EnvWorld.RiverCenterZ(p.x - 0.5f));
                    var up = new Vector2(1f, dz).normalized;
                    float onRiver = 1f - Smooth(6f, 16f, Mathf.Abs(p.y - EnvWorld.RiverCenterZ(p.x)));
                    float blend = Smooth(0f, -12f, p.x);
                    dir = Vector2.Lerp(dir, up, blend);
                    strength = Mathf.Lerp(strength, onRiver, blend);
                }

                if (dir.sqrMagnitude > 1e-6f) dir.Normalize();
                px[y * W + x] = new Color(dir.x * 0.5f + 0.5f, dir.y * 0.5f + 0.5f, strength, 1f);
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
            if (tex == null)
            {
                tex = new Texture2D(W, H, TextureFormat.RGBA32, false, true) { name = "T_RiverFlow" };
                AssetDatabase.CreateAsset(tex, TexPath);
            }
            else if (tex.width != W || tex.height != H) tex.Reinitialize(W, H);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.SetPixels(px);
            tex.Apply(false, false);
            EditorUtility.SetDirty(tex);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(WaterMat);
            if (mat != null)
            {
                mat.SetTexture("_FlowMap", tex);
                mat.SetVector("_FlowRect", new Vector4(Area.xMin, Area.yMin, 1f / Area.width, 1f / Area.height));
                EditorUtility.SetDirty(mat);
            }
            AssetDatabase.SaveAssets();
            return $"Flow map {W}×{H}: {routes} luồng, {samples.Count} mẫu; gán vào M_Water: {mat != null}";
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
    }
}
