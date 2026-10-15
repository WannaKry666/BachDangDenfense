using UnityEngine;

namespace BachDang.Core
{
    /// <summary>
    /// Độ cao mặt đất thật tại một điểm — đọc từ lưới địa hình "Dia Hinh".
    ///
    /// Lưới ô (GridManager) là một mặt phẳng phẳng lì ở y = 0, còn địa hình
    /// nhìn thấy thì có gò, có dốc, bờ cao gần một đơn vị. Thứ gì đứng trên đất
    /// mà lấy y của lưới thì lún chân xuống đất: soái kỳ, Ngô Quyền khi đi lên
    /// gò. Lớp này trả về đúng mặt đất người chơi nhìn thấy.
    ///
    /// Bắn tia vào một MeshCollider riêng dựng từ chính mesh địa hình, gọi
    /// thẳng Collider.Raycast nên không dính tới Physics toàn cục. Collider nằm
    /// ở layer Ignore Raycast để các phép chọn bằng Physics.Raycast khác (chọn
    /// tháp, chọn thuyền) không bị mặt đất chặn mất.
    /// </summary>
    public sealed class TerrainSurface : MonoBehaviour
    {
        const string DefaultName = "Dia Hinh";
        const int IgnoreRaycastLayer = 2;

        static TerrainSurface instance;
        static int searchedScene = -1;

        MeshCollider surface;

        public static TerrainSurface Instance
        {
            get
            {
                if (instance != null) return instance;
                if (!Application.isPlaying) return null;

                // Tìm một lần mỗi cảnh: menu chính không có địa hình, đừng để lần
                // tìm hụt ở đó chặn luôn lần tìm ở cảnh trận đấu.
                int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
                if (searchedScene == scene) return null;
                searchedScene = scene;

                // Cảnh chưa gắn component thì tự tìm địa hình theo tên.
                var go = GameObject.Find(DefaultName);
                if (go != null && go.GetComponent<MeshFilter>() != null)
                    instance = go.AddComponent<TerrainSurface>();
                return instance;
            }
        }

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }
            instance = this;

            var filter = GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return;

            var holder = new GameObject("Mat Dat (va cham)");
            holder.layer = IgnoreRaycastLayer;
            holder.hideFlags = HideFlags.HideInHierarchy;
            holder.transform.SetParent(transform, false);

            surface = holder.AddComponent<MeshCollider>();
            surface.sharedMesh = filter.sharedMesh;
        }

        void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
                searchedScene = -1;
            }
        }

        /// <summary>Cao độ mặt đất tại (x, z). Ngoài địa hình thì trả fallback.</summary>
        public float HeightAt(Vector3 world, float fallback)
        {
            if (surface == null) return fallback;

            var ray = new Ray(new Vector3(world.x, 200f, world.z), Vector3.down);
            return surface.Raycast(ray, out RaycastHit hit, 400f) ? hit.point.y : fallback;
        }

        /// <summary>Tiện dụng: không có địa hình thì trả fallback.</summary>
        public static float Height(Vector3 world, float fallback)
        {
            var s = Instance;
            return s != null ? s.HeightAt(world, fallback) : fallback;
        }
    }
}
