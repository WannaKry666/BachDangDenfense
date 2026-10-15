using UnityEngine;

namespace BachDang.Core
{
    /// <summary>
    /// Mặt nạ vật cản cho người đi bộ, in sẵn trong Editor và lưu vào cảnh.
    ///
    /// Lưới ô chỉ biết loại ô, không biết gì về cồn đá rải lên trên: một khối đá
    /// rộng tới 4 đơn vị tràn qua mấy ô bờ bên cạnh, mà ô bờ thì "đi được" — nên
    /// Ngô Quyền đi xuyên qua đá. Chặn theo ô thì không khớp hình (đá méo, không
    /// nằm gọn trong ô), nên ở đây in HÌNH CHIẾU THẬT của từng khối
    /// <see cref="WalkBlocker"/> xuống một lưới mịn <see cref="Resolution"/> đơn vị.
    ///
    /// Vì sao in trong Editor chứ không in lúc chạy — cả hai đường lúc chạy đều hỏng:
    /// - Đá là vật tĩnh nên bị static batching gộp lại; vào Play mode thì
    ///   MeshFilter.sharedMesh là "Combined Mesh" của cả cảnh, không còn là khối đá.
    /// - Mesh nhập qua glTFast không bật Read/Write, nên bản build không dựng
    ///   MeshCollider hay đọc đỉnh từ nó được.
    /// Lúc chạy chỉ còn tra một mảng bit: không vật lý, không phụ thuộc mesh.
    /// </summary>
    public sealed class WalkMask : MonoBehaviour
    {
        const int IgnoreRaycastLayer = 2;
        const string TerrainName = "Dia Hinh";

        /// <summary>Cạnh một điểm của mặt nạ, đơn vị thế giới.</summary>
        public const float Resolution = 0.25f;

        [Tooltip("Mặt đá cao hơn mặt đất bấy nhiêu thì tính là chắn đường. Thấp quá thì " +
                 "chân đá thoai thoải cũng chặn, người đứng cách đá cả mét.")]
        [Min(0f)] public float clearance = 0.3f;

        [Tooltip("Nửa bề ngang thân người. Mặt nạ nới ra bằng này để thân không lẹm vào mép đá.")]
        [Min(0f)] public float bodyRadius = 0.35f;

        [SerializeField, HideInInspector] Vector2 origin;
        [SerializeField, HideInInspector] int width;
        [SerializeField, HideInInspector] int height;
        [SerializeField, HideInInspector] byte[] bits;

        static WalkMask instance;

        void OnEnable()  { instance = this; }
        void OnDisable() { if (instance == this) instance = null; }

        /// <summary>Điểm này có nằm trong (hoặc sát) một vật cản không.</summary>
        public static bool Blocks(Vector3 world) => instance != null && instance.IsBlocked(world);

        public bool IsBlocked(Vector3 world)
        {
            if (bits == null || bits.Length == 0) return false;
            int x = Mathf.FloorToInt((world.x - origin.x) / Resolution);
            int z = Mathf.FloorToInt((world.z - origin.y) / Resolution);
            if (x < 0 || z < 0 || x >= width || z >= height) return false;
            int i = z * width + x;
            return (bits[i >> 3] & (1 << (i & 7))) != 0;
        }

        /// <summary>Số điểm đang bị chặn — để kiểm từ công cụ.</summary>
        public int BlockedSamples
        {
            get
            {
                if (bits == null) return 0;
                int n = 0;
                foreach (byte b in bits) for (int k = 0; k < 8; k++) if ((b & (1 << k)) != 0) n++;
                return n;
            }
        }

#if UNITY_EDITOR
        /// <summary>
        /// In lại mặt nạ từ mọi WalkBlocker trong cảnh. Dựng MeshCollider tạm từ
        /// mesh của từng vật và của địa hình, bắn tia thẳng xuống bằng
        /// Collider.Raycast (không dính Physics toàn cục): điểm nào mặt vật cao hơn
        /// mặt đất quá <see cref="clearance"/> thì chặn.
        /// </summary>
        [ContextMenu("In lại mặt nạ")]
        public void Bake()
        {
            var blockers = FindObjectsByType<WalkBlocker>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var filters = new System.Collections.Generic.List<MeshFilter>();
            Bounds all = default;
            foreach (var blocker in blockers)
            foreach (var f in blocker.GetComponentsInChildren<MeshFilter>())
            {
                var r = f.GetComponent<Renderer>();
                if (f.sharedMesh == null || r == null) continue;
                if (filters.Count == 0) all = r.bounds; else all.Encapsulate(r.bounds);
                filters.Add(f);
            }

            bits = null; width = height = 0;
            if (filters.Count > 0)
            {
                float pad = bodyRadius + Resolution;
                origin = new Vector2(all.min.x - pad, all.min.z - pad);
                width = Mathf.CeilToInt((all.size.x + 2f * pad) / Resolution);
                height = Mathf.CeilToInt((all.size.z + 2f * pad) / Resolution);
                var raw = Rasterize(filters);
                bits = Pack(Dilate(raw));
            }

            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }

        bool[] Rasterize(System.Collections.Generic.List<MeshFilter> filters)
        {
            var raw = new bool[width * height];
            var holder = new GameObject("WalkMask (tam)") { layer = IgnoreRaycastLayer, hideFlags = HideFlags.HideAndDontSave };
            try
            {
                MeshCollider ground = null;
                var terrain = GameObject.Find(TerrainName);
                var terrainFilter = terrain != null ? terrain.GetComponent<MeshFilter>() : null;
                if (terrainFilter != null && terrainFilter.sharedMesh != null)
                    ground = AddProbe(holder, terrainFilter);

                foreach (var f in filters)
                {
                    var col = AddProbe(holder, f);
                    Bounds b = f.GetComponent<Renderer>().bounds;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt((b.min.x - origin.x) / Resolution));
                    int x1 = Mathf.Min(width - 1, Mathf.CeilToInt((b.max.x - origin.x) / Resolution));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt((b.min.z - origin.y) / Resolution));
                    int z1 = Mathf.Min(height - 1, Mathf.CeilToInt((b.max.z - origin.y) / Resolution));
                    float top = b.max.y + 1f;

                    for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector3(origin.x + (x + 0.5f) * Resolution, top, origin.y + (z + 0.5f) * Resolution);
                        var ray = new Ray(p, Vector3.down);
                        if (!col.Raycast(ray, out RaycastHit hit, top - b.min.y + 1f)) continue;

                        float groundY = b.min.y;
                        if (ground != null && ground.Raycast(new Ray(new Vector3(p.x, 200f, p.z), Vector3.down),
                                                             out RaycastHit g, 400f))
                            groundY = g.point.y;

                        if (hit.point.y - groundY > clearance) raw[z * width + x] = true;
                    }
                }
            }
            finally
            {
                DestroyImmediate(holder);
            }
            return raw;
        }

        static MeshCollider AddProbe(GameObject holder, MeshFilter source)
        {
            var probe = new GameObject("probe") { layer = IgnoreRaycastLayer, hideFlags = HideFlags.HideAndDontSave };
            probe.transform.SetParent(holder.transform, false);
            probe.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            probe.transform.localScale = source.transform.lossyScale;
            var col = probe.AddComponent<MeshCollider>();
            col.sharedMesh = source.sharedMesh;
            return col;
        }

        /// <summary>Nới ra bằng bề ngang thân người: tâm người cách mép đá ít nhất bodyRadius.</summary>
        bool[] Dilate(bool[] raw)
        {
            int reach = Mathf.CeilToInt(bodyRadius / Resolution);
            var result = new bool[raw.Length];
            for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
            {
                if (!raw[z * width + x]) continue;
                for (int dz = -reach; dz <= reach; dz++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    if (dx * dx + dz * dz > reach * reach) continue;
                    int nx = x + dx, nz = z + dz;
                    if (nx < 0 || nz < 0 || nx >= width || nz >= height) continue;
                    result[nz * width + nx] = true;
                }
            }
            return result;
        }

        static byte[] Pack(bool[] flags)
        {
            var packed = new byte[(flags.Length + 7) / 8];
            for (int i = 0; i < flags.Length; i++)
                if (flags[i]) packed[i >> 3] |= (byte)(1 << (i & 7));
            return packed;
        }
#endif
    }
}
