using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.Gameplay.Environment
{
    /// <summary>
    /// Vẽ các <see cref="EnvScatterSet"/> bằng GPU instancing.
    ///
    /// Instance được chia vào các ô vuông (chunk) cạnh <see cref="chunkSize"/>.
    /// Mỗi camera, mỗi khung hình: loại chunk ngoài tầm nhìn, chọn mức chi tiết
    /// theo khoảng cách tới chunk, rồi gửi một lệnh RenderMeshInstanced cho mỗi
    /// (chunk, submesh). Chọn LOD theo chunk chứ không theo từng cây — rẻ hơn
    /// hàng nghìn phép tính mỗi khung, đổi lại cây trong một ô đổi LOD cùng lúc;
    /// với ô nhỏ và khoảng đổi xa thì mắt không bắt được.
    ///
    /// Vẽ trong beginCameraRendering để mỗi camera (game, scene view) tự chọn
    /// LOD theo vị trí của chính nó, và chạy cả ngoài Play mode để chỉnh cảnh.
    /// </summary>
    [ExecuteAlways]
    public sealed class EnvScatterRenderer : MonoBehaviour
    {
        public EnvScatterSet[] sets;
        [Min(4f)] public float chunkSize = 16f;

        [Tooltip("Nhân mọi khoảng đổi LOD/cắt bỏ. Thiết lập chất lượng Thấp đặt nhỏ hơn 1.")]
        [Range(0.3f, 2f)] public float distanceScale = 1f;

        [Tooltip("Bật chế độ chất lượng thấp: bỏ bớt instance theo lowQualityThinning của từng lớp.")]
        public bool lowQuality;

        /// <summary>Chất lượng toàn cục (SettingsPanel có thể đặt).</summary>
        public static float GlobalDistanceScale = 1f;

        /// <summary>Bật mức Thấp cho mọi renderer: bỏ bớt cỏ/bụi/lính nền, rút khoảng LOD.</summary>
        public static bool GlobalLowQuality;

        /// <summary>Một chỗ gọi cho menu thiết lập: Thấp = true.</summary>
        public static void SetQuality(bool low)
        {
            GlobalLowQuality = low;
            GlobalDistanceScale = low ? 0.7f : 1f;
        }

        bool LowNow => lowQuality || GlobalLowQuality;

        static readonly List<EnvScatterRenderer> live = new();
        static readonly List<Vector4> clearings = new();   // xyz = tâm, w = bán kính

        /// <summary>
        /// Dọn sạch cây cỏ trong một vòng tròn — gọi khi dựng công trình, để bụi
        /// cây không đâm xuyên qua sàn. Chỉ sửa bản chạy, asset nướng sẵn giữ nguyên;
        /// vòng dọn được nhớ tới hết trận nên dựng lại chunk cũng không mọc lại.
        /// </summary>
        public static void Carve(Vector3 centre, float radius)
        {
            if (radius <= 0f) return;
            clearings.Add(new Vector4(centre.x, centre.y, centre.z, radius));
            foreach (var r in live) r.CarveRuntime(centre, radius);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => clearings.Clear();

        static bool Cleared(Vector3 p)
        {
            for (int i = 0; i < clearings.Count; i++)
            {
                var c = clearings[i];
                float dx = p.x - c.x, dz = p.z - c.z;
                if (dx * dx + dz * dz < c.w * c.w) return true;
            }
            return false;
        }

        void CarveRuntime(Vector3 centre, float radius)
        {
            float r2 = radius * radius;
            foreach (var rl in runtime)
                foreach (var c in rl.chunks)
                {
                    var b = c.bounds;
                    if (centre.x + radius < b.min.x || centre.x - radius > b.max.x ||
                        centre.z + radius < b.min.z || centre.z - radius > b.max.z) continue;

                    c.matrices.RemoveAll(m =>
                    {
                        float dx = m.m03 - centre.x, dz = m.m23 - centre.z;
                        return dx * dx + dz * dz < r2;
                    });
                }
        }

        const int MaxPerCall = 511;

        sealed class Chunk
        {
            public Bounds bounds;
            public List<Matrix4x4> matrices = new();
        }

        sealed class RuntimeLayer
        {
            public EnvScatterLayer source;
            public List<Chunk> chunks = new();
        }

        readonly List<RuntimeLayer> runtime = new();
        readonly Plane[] planes = new Plane[6];
        bool built;
        int builtHash;

        public int DrawCallsLastFrame { get; private set; }
        public int InstancesLastFrame { get; private set; }

        void OnEnable()
        {
            // Áp thiết lập đã lưu khi vào trận (ngoài Play thì giữ mức cao để chỉnh cảnh).
            if (Application.isPlaying) SetQuality(GameSettings.LowGraphics);
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            built = false;
            live.Add(this);
        }

        void OnDisable()
        {
            live.Remove(this);
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            runtime.Clear();
            built = false;
        }

        void OnValidate() => built = false;

        /// <summary>Gọi sau khi nướng lại để dựng lại các chunk.</summary>
        public void Rebuild() => built = false;

        int ComputeHash()
        {
            int h = sets == null ? 0 : sets.Length;
            if (sets != null)
                foreach (var s in sets)
                    if (s != null) h = h * 31 + s.InstanceCount + s.layers.Count * 7;
            return h * 17 + (LowNow ? 1 : 0);
        }

        void Build()
        {
            runtime.Clear();
            built = true;
            builtHash = ComputeHash();
            if (sets == null) return;

            foreach (var set in sets)
            {
                if (set == null) continue;
                foreach (var layer in set.layers)
                {
                    if (layer.lods == null || layer.lods.Length == 0 || layer.lods[0].mesh == null) continue;
                    var rl = new RuntimeLayer { source = layer };
                    var map = new Dictionary<Vector2Int, Chunk>();
                    Bounds mb = layer.lods[0].mesh.bounds;
                    int step = 0;
                    foreach (var m in layer.instances)
                    {
                        step++;
                        if (LowNow && layer.lowQualityThinning > 0f &&
                            Hash(step) < layer.lowQualityThinning) continue;

                        Vector3 p = m.GetColumn(3);
                        if (clearings.Count > 0 && Application.isPlaying && Cleared(p)) continue;
                        var key = new Vector2Int(Mathf.FloorToInt(p.x / chunkSize), Mathf.FloorToInt(p.z / chunkSize));
                        if (!map.TryGetValue(key, out var c))
                        {
                            c = new Chunk { bounds = TransformBounds(mb, m) };
                            map[key] = c;
                            rl.chunks.Add(c);
                        }
                        else c.bounds.Encapsulate(TransformBounds(mb, m));
                        c.matrices.Add(m);
                    }
                    runtime.Add(rl);
                }
            }
        }

        static float Hash(int i)
        {
            uint x = (uint)i * 2654435761u;
            x ^= x >> 13; x *= 1274126177u;
            return (x & 0xFFFF) / 65535f;
        }

        static Bounds TransformBounds(Bounds b, Matrix4x4 m)
        {
            Vector3 c = m.MultiplyPoint3x4(b.center);
            Vector3 e = b.extents;
            Vector3 ax = m.MultiplyVector(new Vector3(e.x, 0, 0));
            Vector3 ay = m.MultiplyVector(new Vector3(0, e.y, 0));
            Vector3 az = m.MultiplyVector(new Vector3(0, 0, e.z));
            var ext = new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            return new Bounds(c, ext * 2f);
        }

        void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if (!built || builtHash != ComputeHash()) Build();
            if (runtime.Count == 0) return;

            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            Vector3 camPos = cam.transform.position;
            float scale = distanceScale * GlobalDistanceScale;
            int calls = 0, drawn = 0;
            int layerIndex = gameObject.layer;

            foreach (var rl in runtime)
            {
                var lods = rl.source.lods;
                float cull = rl.source.cullDistance * scale;
                foreach (var c in rl.chunks)
                {
                    float dist = Mathf.Sqrt(c.bounds.SqrDistance(camPos));
                    if (dist > cull) continue;
                    // Chunk nằm ngoài khung nhìn vẫn có thể đổ bóng vào trong
                    // khung; nới hộp theo chiều nắng thì tốn, nên chỉ nới đều.
                    var test = c.bounds; test.Expand(6f);
                    if (!GeometryUtility.TestPlanesAABB(planes, test)) continue;

                    EnvScatterLod lod = null;
                    for (int i = 0; i < lods.Length; i++)
                        if (dist <= lods[i].maxDistance * scale) { lod = lods[i]; break; }
                    if (lod == null) lod = lods[lods.Length - 1];
                    if (lod.mesh == null) continue;

                    int sub = Mathf.Min(lod.mesh.subMeshCount, lod.materials.Length);
                    for (int s = 0; s < sub; s++)
                    {
                        var mat = lod.materials[s];
                        if (mat == null) continue;
                        var rp = new RenderParams(mat)
                        {
                            camera = cam,
                            worldBounds = c.bounds,
                            shadowCastingMode = lod.shadows,
                            receiveShadows = true,
                            layer = layerIndex,
                            lightProbeUsage = LightProbeUsage.Off,
                        };
                        for (int start = 0; start < c.matrices.Count; start += MaxPerCall)
                        {
                            int count = Mathf.Min(MaxPerCall, c.matrices.Count - start);
                            Graphics.RenderMeshInstanced(rp, lod.mesh, s, c.matrices, count, start);
                            calls++;
                        }
                    }
                    drawn += c.matrices.Count;
                }
            }
            DrawCallsLastFrame = calls;
            InstancesLastFrame = drawn;
        }
    }
}
