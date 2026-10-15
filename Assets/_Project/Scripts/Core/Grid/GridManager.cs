using UnityEngine;

namespace BachDang.Core
{
    /// <summary>
    /// Lưới ô vuông phủ lên bản đồ. Giữ loại ô và ai đang chiếm ô đó.
    /// Quy đổi toạ độ thế giới sang ô bằng raycast xuống mặt phẳng lưới —
    /// không suy ra từ toạ độ màn hình, vì camera nghiêng 50 độ làm phép đó sai.
    /// </summary>
    public sealed class GridManager : MonoBehaviour
    {
        public static GridManager Instance { get; private set; }

        [Header("Kích thước")]
        [SerializeField] int width = 20;
        [SerializeField] int height = 14;
        [SerializeField] float cellSize = 2f;

        [Header("Dữ liệu ô")]
        [SerializeField] TileType[] tiles;

        [Header("Hiển thị khi thiết kế")]
        [SerializeField] bool drawGizmos = true;

        readonly System.Collections.Generic.Dictionary<Vector2Int, Object> occupants = new();

        public int Width => width;
        public int Height => height;
        public float CellSize => cellSize;
        public Vector3 Origin => transform.position;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            EnsureTileArray();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnValidate()
        {
            width = Mathf.Max(1, width);
            height = Mathf.Max(1, height);
            cellSize = Mathf.Max(0.1f, cellSize);
            EnsureTileArray();
        }

        void EnsureTileArray()
        {
            int need = width * height;
            if (tiles != null && tiles.Length == need) return;

            var next = new TileType[need];
            if (tiles != null)
            {
                int copy = Mathf.Min(tiles.Length, need);
                System.Array.Copy(tiles, next, copy);
            }
            tiles = next;
        }

        public bool InBounds(Vector2Int c) =>
            c.x >= 0 && c.x < width && c.y >= 0 && c.y < height;

        public TileType GetTile(Vector2Int c) =>
            InBounds(c) ? tiles[c.y * width + c.x] : TileType.Blocked;

        public void SetTile(Vector2Int c, TileType type)
        {
            if (!InBounds(c)) return;
            EnsureTileArray();
            tiles[c.y * width + c.x] = type;
        }

        /// <summary>Tâm ô trong toạ độ thế giới.</summary>
        public Vector3 CellToWorld(Vector2Int c) => Origin + new Vector3(
            (c.x + 0.5f) * cellSize,
            0f,
            (c.y + 0.5f) * cellSize);

        public Vector2Int WorldToCell(Vector3 world)
        {
            Vector3 local = world - Origin;
            return new Vector2Int(
                Mathf.FloorToInt(local.x / cellSize),
                Mathf.FloorToInt(local.z / cellSize));
        }

        /// <summary>
        /// Chiếu tia xuống mặt phẳng lưới, trả về điểm chạm trong toạ độ thế giới.
        /// False khi tia song song với mặt phẳng hoặc chỉ ra xa nó.
        ///
        /// Không kiểm biên lưới: camera cần nắm-kéo được cả ở chỗ ngoài rìa,
        /// còn việc đặt công trình thì đã có TryRaycastCell lo.
        /// </summary>
        public bool TryRaycastPoint(Ray ray, out Vector3 point)
        {
            point = default;
            var plane = new Plane(Vector3.up, Origin);
            if (!plane.Raycast(ray, out float dist)) return false;

            point = ray.GetPoint(dist);
            return true;
        }

        /// <summary>
        /// Chiếu tia xuống mặt phẳng lưới. Trả về false nếu tia song song
        /// hoặc điểm chạm nằm ngoài lưới.
        /// </summary>
        public bool TryRaycastCell(Ray ray, out Vector2Int cell)
        {
            cell = default;
            if (!TryRaycastPoint(ray, out Vector3 point)) return false;

            cell = WorldToCell(point);
            return InBounds(cell);
        }

        /// <summary>
        /// Người trên bộ đi qua được ô này hay không. Ngô Quyền không lội sông,
        /// nên lòng sông không tính — và cũng nhờ vậy mà việc chọn đứng bờ nào
        /// trở thành một quyết định thật.
        /// </summary>
        public bool IsWalkable(Vector2Int c) => GetTile(c) switch
        {
            TileType.Bank => true,
            TileType.Reed => true,
            TileType.HighGround => true,
            _ => false
        };

        public bool IsFree(Vector2Int c) =>
            InBounds(c) && !occupants.ContainsKey(c);

        public Object GetOccupant(Vector2Int c) =>
            occupants.TryGetValue(c, out var o) ? o : null;

        public bool Occupy(Vector2Int c, Object owner)
        {
            if (!IsFree(c)) return false;
            occupants[c] = owner;
            return true;
        }

        public void Release(Vector2Int c)
        {
            occupants.Remove(c);
        }

        void OnDrawGizmos()
        {
            if (!drawGizmos) return;
            EnsureTileArray();

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var c = new Vector2Int(x, y);
                Gizmos.color = ColorFor(GetTile(c));
                Gizmos.DrawWireCube(CellToWorld(c), new Vector3(cellSize * 0.96f, 0.02f, cellSize * 0.96f));
            }
        }

        static Color ColorFor(TileType t) => t switch
        {
            TileType.River      => new Color(0.18f, 0.49f, 0.47f, 0.85f),
            TileType.Bank       => new Color(0.62f, 0.58f, 0.36f, 0.75f),
            TileType.Reed       => new Color(0.45f, 0.60f, 0.30f, 0.75f),
            TileType.HighGround => new Color(0.55f, 0.29f, 0.18f, 0.85f),
            _                   => new Color(0.35f, 0.35f, 0.35f, 0.25f)
        };
    }
}
