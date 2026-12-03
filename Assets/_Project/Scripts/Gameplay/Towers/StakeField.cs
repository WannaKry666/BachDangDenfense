using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Bãi cọc Bạch Đằng — do NGƯỜI CHƠI cắm trong pha chuẩn bị (2026-10-21,
    /// docs/PLAN-Gameplay-BamSu-TD.md).
    ///
    /// Sử chép Ngô Quyền sai đẽo gỗ bịt sắt, nhân lúc nước cạn cắm ở cửa sông.
    /// Trận mở đầu lúc nước cạn: người chơi quét chuột cắm cọc với ngân sách Gỗ
    /// có hạn (PlantBrush/UprootBrush), rồi bấm "Xong — triều lên". Từ đó cọc
    /// cố định tới hết trận. autoLayout = true quay về bãi Perlin cắm sẵn cũ.
    ///
    /// Bốn quyết định kỹ thuật, và lý do của chúng:
    ///
    ///  · KHÔNG MỘT MONOBEHAVIOUR NÀO CHO MỖI CỌC. Bản đồ có ~580 ô sông; 580
    ///    GameObject có script là 580 lượt Update mỗi khung hình để làm một việc
    ///    mà một vòng lặp duy nhất làm xong. Dữ liệu nằm trong mảng struct,
    ///    phần nhìn gộp thành vài mesh tĩnh.
    ///
    ///  · QUÉT THEO ĐỊCH, KHÔNG QUÉT THEO CỌC. Địch thì vài chục, cọc thì gần
    ///    sáu trăm. Lấy ô của từng chiếc thuyền rồi tra mảng là O(số thuyền).
    ///
    ///  · HAI CHẾ ĐỘ SÁT THƯƠNG. Lúc triều rút thường: mỗi cọc đâm một nhát rồi
    ///    thôi. Lúc NƯỚC RÚT LỚN: xé liên tục theo giây. Không có chế độ thứ hai
    ///    thì kỳ hạm 4000 máu cần hàng trăm giây mới chết, trong khi cao trào chỉ dài
    ///    36 giây (8 giây rút + 28 giây cạn) — cả cú kết sẽ hụt.
    ///
    ///  · CỌC TRỒI LÊN THEO TỪNG DẢI, KHÔNG BẬT MỘT PHÁT. Ngọn cọc ở mép bờ cao
    ///    hơn ngọn cọc giữa dòng, nên khi nước hạ trong 8 giây, bãi cọc hiện dần
    ///    từ hai bên bờ quét vào giữa sông. Đây là khoảnh khắc người chơi chờ
    ///    suốt tám đợt; bật cả bãi trong một khung hình là phí nó.
    /// </summary>
    public sealed class StakeField : MonoBehaviour
    {
        /// <summary>Một ô cọc. Struct, nằm trong mảng phẳng theo chỉ số ô lưới.</summary>
        struct Cell
        {
            public bool Present;
            public byte Band;      // dải trồi lên: 0 nông nhất, hiện sớm nhất
        }

        /// <summary>
        /// Một dải cọc cùng độ sâu: một mesh, một renderer, một ngưỡng nước.
        ///
        /// Ngưỡng lấy theo cây THẤP NHẤT trong dải, không phải cây cao nhất —
        /// để không bao giờ có cây nào lộ ra trong khi ngọn nó còn chìm. Đó
        /// đúng là lỗi vừa phải sửa, nên đừng mở lại cửa cho nó.
        /// </summary>
        struct Band
        {
            public MeshRenderer Renderer;
            public float Threshold;    // nước phải thấp hơn mức này thì dải hiện
            public bool Revealed;
        }

        static StakeField instance;

        /// <summary>Trả về thể hiện có sẵn, không tự tạo. Dùng khi huỷ đối tượng.</summary>
        public static StakeField Existing => instance;

        public static StakeField Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("Bai Coc");
                    instance = go.AddComponent<StakeField>();
                }
                return instance;
            }
        }

        [Header("Sát thương")]
        [Tooltip("Sát thương một nhát đâm. Loại Impact nên bỏ qua giáp.")]
        [Min(1f)] public float baseDamage = 120f;

        [Tooltip("Thuyền còn mắc cạn bấy nhiêu giây sau mỗi lần chạm cọc.")]
        [Min(0.05f)] public float groundingHold = 0.25f;

        [Header("Triều rút")]
        [Tooltip("Cọc đã trồi xé liên tục thuyền đi qua. Sát thương mỗi giây = baseDamage × hệ số " +
                 "này × độ cạn (TideSystem.StakeSeverity: 0 khi dải đầu vừa lộ, 1 lúc nước kiệt). " +
                 "Triều rút dần từ đợt 6 nên cọc mạnh dần qua đợt 6 → 7 → 8 (2026-10-23).\n" +
                 "Kỳ hạm mắc cọc ăn gấp ba (Flagship.stakeVulnerability).")]
        [UnityEngine.Serialization.FormerlySerializedAs("greatEbbDpsFactor")]
        [Range(0.05f, 1f)] public float dpsFactor = 0.45f;

        [Header("Phần nhìn")]
        [Tooltip("Mesh một cây cọc. Cả bãi gộp lại thành vài mesh tĩnh.")]
        [SerializeField] Mesh stakeMesh;
        [SerializeField] Material stakeMaterial;

        [Tooltip("Vẽ bấy nhiêu cọc mỗi ô sông. Nhiều hơn thì dày hơn nhưng tốn hơn.")]
        [Range(1, 4)] public int stakesPerCell = 1;

        [Tooltip("Tỷ lệ ô sông thật sự có cọc. 0.4 nghĩa là chỉ 40% số ô.\n\n" +
                 "Cắm kín 100% thì bãi cọc thành một tấm thảm đặc, vừa xấu vừa nói dối: " +
                 "trông như không có đường nào lách qua. Thưa ra thì nó ra dáng bãi cọc " +
                 "đóng tay — và người chơi thấy được khoảng trống giữa các cụm.\n\n" +
                 "Đây là tỷ lệ của CẢ HÌNH LẪN LUẬT: ô nào không có cọc thì cũng không " +
                 "gây sát thương. Vẽ một đằng tính một nẻo là lừa người chơi.")]
        [Range(0.15f, 1f)] public float coverage = 0.4f;

        [Tooltip("Hiện cọc khi mặt nước hạ xuống dưới ngọn cọc cộng thêm bấy nhiêu.\n\n" +
                 "Nhờ vậy bãi cọc BỊ NƯỚC CHE HẲN suốt tám đợt rồi trồi lên đúng lúc " +
                 "nước rút — luật đọc được bằng mắt chỉ trong một câu: THẤY CỌC LÀ CỌC GIẾT.")]
        public float revealMargin = 0.05f;

        [Header("Cao độ cọc")]
        [Tooltip("Cao độ CHÂN cọc. Đáy sông ở -2,6 nên để hơi cao hơn một chút.")]
        public float stakeBaseY = -2.55f;

        [Tooltip("Cao độ NGỌN cọc SÁT BỜ — tức là cây cao nhất bãi.\n\n" +
                 "Phải THẤP HƠN mực nước thấp nhất lúc triều bình thường, nếu không cọc " +
                 "nhô ra giữa trận và mất hẳn hiệu quả bất ngờ.\n\n" +
                 "Hiệu số giữa ngọn cọc và mực nước lúc RÚT chính là chiều cao cọc nhô lên " +
                 "ở cao trào — đó là thứ người chơi chờ suốt tám phút.")]
        public float stakeTopY = -1.0f;

        [Header("Trồi lên theo dải")]
        [Tooltip("Ngọn cọc GIỮA DÒNG thấp hơn ngọn cọc SÁT BỜ bấy nhiêu.\n\n" +
                 "Đây là thứ làm nên cú quét: nước hạ trong 8 giây, cọc mép bờ trồi lên " +
                 "trước, rồi lan dần vào giữa sông theo mặt nước. Để 0 thì cả bãi bật " +
                 "cùng một khung hình — đúng luật nhưng phí mất cao trào.\n\n" +
                 "Đừng để quá lớn: cọc giữa dòng mà quá thấp thì lúc nước kiệt vẫn chỉ " +
                 "nhô lên một mẩu, trông như mấy cái mấu gỗ chứ không ra bãi cọc.")]
        [Range(0f, 1.2f)] public float deepTipDrop = 0.55f;

        [Tooltip("Cách bờ bao nhiêu ô thì coi là sâu nhất. Sông rộng ~21 ô nên 6 là vừa.")]
        [Range(1, 12)] public int depthSpreadCells = 6;

        [Tooltip("Chia bãi thành bấy nhiêu dải trồi lên. Nhiều dải thì cú quét mượt hơn " +
                 "nhưng tốn thêm bấy nhiêu lệnh vẽ — cọc là vật tĩnh nên rất rẻ.")]
        [Range(1, 16)] public int revealBands = 8;

        [Header("Biến thiên từng cây")]
        [Tooltip("Cao thấp lệch nhau bao nhiêu phần. Để 0 thì cả bãi cao bằng nhau, " +
                 "nhìn ra ngay là máy sinh.")]
        [Range(0f, 0.4f)] public float heightJitter = 0.16f;

        [Tooltip("Mập ốm lệch nhau bao nhiêu phần.")]
        [Range(0f, 0.5f)] public float girthJitter = 0.2f;

        [Tooltip("Độ nghiêng tối đa, tính bằng độ. Bãi cọc đóng tay thì cây nghiêng " +
                 "cây thẳng, không cây nào dựng đứng hoàn hảo.")]
        [Range(0f, 35f)] public float tiltJitter = 20f;

        [Header("Cắm cọc trước trận")]
        [Tooltip("Bật: bãi cọc Perlin cắm sẵn như bản cũ (thử nghiệm, hoặc khi tắt pha cắm cọc).\n" +
                 "Tắt: lòng sông trống, người chơi tự cắm trong pha chuẩn bị.")]
        public bool autoLayout = false;

        [Tooltip("Ngân sách Gỗ, tính bằng số ô cọc. 0 = tự tính bằng budgetFraction × số ô " +
                 "mà bãi Perlin (coverage) sẽ cắm.")]
        [Min(0)] public int budget = 0;

        [Tooltip("Khi budget = 0: ngân sách = tỷ lệ này × số ô của bãi Perlin cũ.")]
        [Range(0.1f, 1.5f)] public float budgetFraction = 0.75f;

        [Tooltip("Không cắm được trong bấy nhiêu ô quanh đầu và cuối mỗi lạch — cửa sông nơi " +
                 "địch vào và phòng tuyến nơi địch tới. Để không chặn kín được hai đầu.")]
        [Min(0f)] public float forbiddenRadiusCells = 4f;

        [Tooltip("Cọ cắm: bán kính tính bằng ô. 1 = cọ 3×3.")]
        [Range(0, 3)] public int brushRadius = 1;

        Cell[] cells;
        Band[] bands;
        readonly List<GameObject> bandObjects = new List<GameObject>();
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        bool[] forbidden;
        int computedBudget;
        bool dirty;
        float rebuildAt;
        const float RebuildDelay = 0.1f;

        /// <summary>Người chơi đang được cắm/nhổ cọc (MatchDirector mở trong pha cắm cọc).</summary>
        public bool PlantingOpen { get; set; }

        /// <summary>Ngân sách Gỗ, tính bằng ô cọc.</summary>
        public int Budget => budget > 0 ? budget : computedBudget;

        /// <summary>Gỗ còn lại.</summary>
        public int Remaining => Mathf.Max(0, Budget - Count);

        /// <summary>Bãi cọc vừa đổi (cắm, nhổ, dựng lại).</summary>
        public event System.Action Changed;
        int width, height;
        TideSystem boundTide;
        int drawnStakes;

        public int Count { get; private set; }

        /// <summary>Lưới bãi cọc đã dựng (BuildFromGrid ở Start) — cắm được từ đây.</summary>
        public bool Built => cells != null;

        /// <summary>Số cây cọc đã gộp vào mesh. Dùng để chẩn đoán.</summary>
        public int DrawnStakes => drawnStakes;

        /// <summary>Số dải cọc. Dùng để chẩn đoán.</summary>
        public int BandCount => bands != null ? bands.Length : 0;

        /// <summary>Bãi cọc đang lộ ra hay còn chìm hết dưới nước.</summary>
        public bool IsRevealed => RevealedBands > 0;

        /// <summary>Bao nhiêu dải đang lộ ra. 0 = chìm hết, BandCount = trồi hết.</summary>
        public int RevealedBands
        {
            get
            {
                if (bands == null) return 0;

                int n = 0;
                for (int i = 0; i < bands.Length; i++)
                    if (bands[i].Revealed) n++;

                return n;
            }
        }

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
        }

        void OnDestroy()
        {
            EndShowcase();
            Unbind();
            if (instance == this) instance = null;
        }

        void Start()
        {
            // Ở Start chứ không phải Awake: GridManager.Instance chỉ chắc chắn
            // có sau khi mọi Awake đã chạy xong.
            BuildFromGrid();
        }

        /// <summary>
        /// Dựng lưới bãi cọc. Mặc định lòng sông TRỐNG — người chơi tự cắm
        /// (PlantBrush). autoLayout thì cắm sẵn theo Perlin như bản cũ.
        ///
        /// Ngân sách tính theo số ô bãi Perlin sẽ cắm, nên sơn lại bản đồ thì
        /// ngân sách tự co giãn theo lòng sông.
        /// </summary>
        public void BuildFromGrid()
        {
            var grid = GridManager.Instance;
            if (grid == null)
            {
                Debug.LogError("[StakeField] Không có GridManager, bãi cọc rỗng.", this);
                return;
            }

            width = grid.Width;
            height = grid.Height;
            cells = new Cell[width * height];

            int perlin = 0, count = 0;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (grid.GetTile(new Vector2Int(x, y)) != TileType.River) continue;
                if (!HasStake(x, y)) continue;

                perlin++;
                if (!autoLayout) continue;
                cells[y * width + x] = new Cell { Present = true };
                count++;
            }

            computedBudget = Mathf.Max(1, Mathf.RoundToInt(perlin * budgetFraction));
            Count = count;
            BuildForbidden(grid);
            BuildVisuals(grid);
            Changed?.Invoke();
        }

        // ------------------------------------------------------------ cắm cọc

        /// <summary>Ô này cắm được cọc không (sông, chưa có cọc, ngoài vùng cấm, còn gỗ).</summary>
        public bool CanPlant(Vector2Int c)
        {
            if (cells == null || !InBounds(c)) return false;
            int i = c.y * width + c.x;
            if (cells[i].Present || (forbidden != null && forbidden[i])) return false;
            var grid = GridManager.Instance;
            return grid != null && grid.GetTile(c) == TileType.River && Remaining > 0;
        }

        /// <summary>Ô này nằm trong vùng cấm cắm (sát cửa sông hoặc phòng tuyến).</summary>
        public bool IsForbidden(Vector2Int c) =>
            forbidden != null && InBounds(c) && forbidden[c.y * width + c.x];

        public bool HasStakeAt(Vector2Int c) =>
            cells != null && InBounds(c) && cells[c.y * width + c.x].Present;

        /// <summary>Cắm cọc trong cọ quanh <paramref name="centre"/>. Trả về số ô vừa cắm.</summary>
        public int PlantBrush(Vector2Int centre)
        {
            if (!PlantingOpen || cells == null) return 0;
            int planted = 0;
            for (int dy = -brushRadius; dy <= brushRadius; dy++)
            for (int dx = -brushRadius; dx <= brushRadius; dx++)
            {
                var c = new Vector2Int(centre.x + dx, centre.y + dy);
                if (!CanPlant(c)) continue;
                cells[c.y * width + c.x].Present = true;
                Count++;
                planted++;
            }
            if (planted > 0) MarkDirty();
            return planted;
        }

        /// <summary>Nhổ cọc trong cọ quanh <paramref name="centre"/>, hoàn gỗ. Trả về số ô vừa nhổ.</summary>
        public int UprootBrush(Vector2Int centre)
        {
            if (!PlantingOpen || cells == null) return 0;
            int removed = 0;
            for (int dy = -brushRadius; dy <= brushRadius; dy++)
            for (int dx = -brushRadius; dx <= brushRadius; dx++)
            {
                var c = new Vector2Int(centre.x + dx, centre.y + dy);
                if (!HasStakeAt(c)) continue;
                cells[c.y * width + c.x].Present = false;
                Count--;
                removed++;
            }
            if (removed > 0) MarkDirty();
            return removed;
        }

        /// <summary>Nhổ hết cọc, hoàn đủ gỗ.</summary>
        /// <param name="force">Bỏ qua cửa pha (bot "nostakes" nhổ bãi cắm sẵn).</param>
        public void UprootAll(bool force = false)
        {
            if ((!PlantingOpen && !force) || cells == null) return;
            for (int i = 0; i < cells.Length; i++) cells[i].Present = false;
            Count = 0;
            MarkDirty();
        }

        /// <summary>
        /// Cắm thẳng một ô, bỏ qua ngân sách và cửa pha — cho kịch bản thử,
        /// hướng dẫn và EditMode test.
        /// </summary>
        public void ForcePlant(Vector2Int c)
        {
            if (cells == null || !InBounds(c) || cells[c.y * width + c.x].Present) return;
            cells[c.y * width + c.x].Present = true;
            Count++;
            MarkDirty();
        }

        /// <summary>
        /// Cắm tự động theo mẫu Perlin, ưu tiên ô gần luồng kỳ hạm, tới khi hết gỗ.
        /// Cho bot chơi thử và kịch bản kiểm tra — người chơi không có nút này.
        /// </summary>
        public int AutoPlant() => AutoPlant(1f);

        /// <param name="fraction">Chỉ dùng bấy nhiêu phần số gỗ còn lại (bot "người mới" cắm thưa).</param>
        /// <param name="fleetShare">
        /// Phần số gỗ cắm quanh chỗ hạm đội đợt boss nằm lúc nước rút (EbbForecast) — phần
        /// còn lại cắm dọc luồng kỳ hạm như bản cũ. 0 = chỉ cắm theo luồng kỳ hạm.
        /// </param>
        public int AutoPlant(float fraction, float fleetShare = 0f)
        {
            var grid = GridManager.Instance;
            if (cells == null || grid == null) return 0;
            int quota = Mathf.RoundToInt(Remaining * Mathf.Clamp01(fraction));

            var runner = Object.FindFirstObjectByType<WaveRunner>();
            var lane = runner != null ? runner.RiverRoute : null;
            var lanePts = new List<Vector3>();
            if (lane != null)
                for (int i = 0; i <= 80; i++) lanePts.Add(lane.EvaluatePosition(i / 80f));

            var fleetPts = new List<Vector3>();
            if (fleetShare > 0f)
                foreach (var s in EbbForecast.AtGreatEbb(runner)) fleetPts.Add(s.position);

            var byLane = new List<(float d, Vector2Int c)>();
            var byFleet = new List<(float d, Vector2Int c)>();
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var c = new Vector2Int(x, y);
                if (!HasStake(x, y) || !CanPlant(c)) continue;
                Vector3 w = grid.CellToWorld(c);
                byLane.Add((lanePts.Count > 0 ? NearestSq(lanePts, w) : 0f, c));
                if (fleetPts.Count > 0) byFleet.Add((NearestSq(fleetPts, w), c));
            }
            byLane.Sort((a, b) => a.d.CompareTo(b.d));
            byFleet.Sort((a, b) => a.d.CompareTo(b.d));

            int planted = 0;
            int fleetQuota = Mathf.RoundToInt(quota * Mathf.Clamp01(fleetShare));
            planted += PlantInOrder(byFleet, fleetQuota);
            planted += PlantInOrder(byLane, quota - planted);
            if (planted > 0) MarkDirty();
            return planted;
        }

        static float NearestSq(List<Vector3> pts, Vector3 w)
        {
            float d = float.PositiveInfinity;
            foreach (var p in pts) { var v = p - w; v.y = 0f; d = Mathf.Min(d, v.sqrMagnitude); }
            return d;
        }

        int PlantInOrder(List<(float d, Vector2Int c)> order, int quota)
        {
            int planted = 0;
            foreach (var (_, c) in order)
            {
                if (Remaining <= 0 || planted >= quota) break;
                if (!CanPlant(c)) continue;
                cells[c.y * width + c.x].Present = true;
                Count++;
                planted++;
            }
            return planted;
        }

        /// <summary>Vừa cắm/nhổ, hình cọc và dải chưa dựng lại (chờ nhịp gộp RebuildDelay).</summary>
        public bool PendingRebuild => dirty;

        void MarkDirty()
        {
            dirty = true;
            rebuildAt = Time.unscaledTime + RebuildDelay;
            Changed?.Invoke();
        }

        void RebuildIfDirty()
        {
            if (!dirty || Time.unscaledTime < rebuildAt) return;
            dirty = false;
            var grid = GridManager.Instance;
            if (grid != null) BuildVisuals(grid);
        }

        /// <summary>
        /// Vùng cấm: quanh đầu (cửa sông) và cuối (phòng tuyến) mỗi lạch.
        /// Lấy từ chính các lạch của WaveRunner, nên sửa lạch thì vùng cấm theo.
        /// </summary>
        void BuildForbidden(GridManager grid)
        {
            forbidden = new bool[width * height];
            var runner = Object.FindFirstObjectByType<WaveRunner>();
            if (runner == null || forbiddenRadiusCells <= 0f) return;

            float r = forbiddenRadiusCells * grid.CellSize;
            for (int k = 0; k < runner.RiverRouteCount; k++)
            {
                var route = runner.PickRiverRoute(k);
                if (route == null) continue;
                MarkForbidden(grid, (Vector3)route.EvaluatePosition(0f), r);
                MarkForbidden(grid, (Vector3)route.EvaluatePosition(1f), r);
            }
        }

        void MarkForbidden(GridManager grid, Vector3 centre, float radius)
        {
            var c = grid.WorldToCell(centre);
            int span = Mathf.CeilToInt(radius / grid.CellSize) + 1;
            for (int y = c.y - span; y <= c.y + span; y++)
            for (int x = c.x - span; x <= c.x + span; x++)
            {
                var cell = new Vector2Int(x, y);
                if (!InBounds(cell)) continue;
                Vector3 d = grid.CellToWorld(cell) - centre;
                d.y = 0f;
                if (d.sqrMagnitude <= radius * radius) forbidden[y * width + x] = true;
            }
        }

        /// <summary>
        /// Tiến độ (0..1, 0 = cửa sông) của ô cọc ĐẦU TIÊN dọc một lạch. Thuyền
        /// đã đi quá mốc này lúc nước rút là "sa bẫy": muốn về biển phải lết qua cọc.
        /// Không có cọc nào trên lạch thì trả về 1 — chẳng ai sa bẫy cả.
        /// </summary>
        public float FirstStakeProgress(UnityEngine.Splines.SplineContainer route, int samples = 240) =>
            FirstStakeProgress(route, 0f, samples);

        /// <summary>Như trên nhưng chỉ xét từ tiến độ <paramref name="from"/> trở lên (phía trước một con thuyền).</summary>
        public float FirstStakeProgress(UnityEngine.Splines.SplineContainer route, float from, int samples = 240)
        {
            if (route == null || cells == null) return 1f;
            for (int i = Mathf.FloorToInt(Mathf.Clamp01(from) * samples); i <= samples; i++)
            {
                float t = i / (float)samples;
                if (HasStakeAt((Vector3)route.EvaluatePosition(t))) return t;
            }
            return 1f;
        }

        /// <summary>
        /// Như <see cref="FirstStakeProgress(UnityEngine.Splines.SplineContainer, float, int)"/>,
        /// nhưng chỉ tính ô cọc ĐÃ KỊP TRỒI khi thuyền tới đó — cùng luật với Update:
        /// nước dưới stakeThreshold và dưới ngưỡng dải của ô. <paramref name="levelAt"/>
        /// cho mực nước chuẩn hoá lúc thuyền ở một tiến độ (WaveRunner.PredictedFlagshipTide).
        ///
        /// Có ô cọc trên lạch chưa đủ: cọc dải cao ở cửa sông mà kỳ hạm đi qua lúc nước
        /// còn sâu thì nó không mắc, không chìm được, và tới đài chỉ huy.
        /// </summary>
        public float FirstBitingStakeProgress(UnityEngine.Splines.SplineContainer route, float from,
                                              System.Func<float, float> levelAt, TideProfile profile,
                                              int samples = 240)
        {
            var grid = GridManager.Instance;
            if (route == null || cells == null || levelAt == null || profile == null || grid == null) return 1f;

            // Dải của từng ô chỉ có sau BuildVisuals — vừa cắm xong thì dựng ngay, không chờ nhịp gộp.
            if (dirty) { dirty = false; BuildVisuals(grid); }
            if (bands == null) return 1f;

            float ceiling = Mathf.Lerp(profile.waterYAtLow, profile.waterYAtHigh, profile.idleFloor) - 0.02f;

            for (int i = Mathf.FloorToInt(Mathf.Clamp01(from) * samples); i <= samples; i++)
            {
                float t = i / (float)samples;
                float level = levelAt(t);
                if (level >= profile.stakeThreshold) continue;

                var cell = grid.WorldToCell((Vector3)route.EvaluatePosition(t));
                if (!InBounds(cell)) continue;
                var c = cells[cell.y * width + cell.x];
                if (!c.Present || c.Band >= bands.Length) continue;

                float waterY = Mathf.LerpUnclamped(profile.waterYAtLow, profile.waterYAtHigh, level);
                if (waterY < Mathf.Min(bands[c.Band].Threshold, ceiling)) return t;
            }
            return 1f;
        }

        /// <summary>
        /// Ô này có cọc không.
        ///
        /// Dùng nhiễu Perlin chứ không phải bàn cờ hay ngẫu nhiên thuần: Perlin
        /// cho ra từng CỤM cọc dày xen kẽ khoảng trống, giống bãi cọc đóng tay
        /// ngoài đời. Bàn cờ thì đều tăm tắp như in, ngẫu nhiên thuần thì lốm
        /// đốm không ra hình gì.
        ///
        /// Tất định theo toạ độ ô, nên bãi cọc giữ nguyên hình qua mọi lần nạp.
        /// </summary>
        bool HasStake(int x, int y)
        {
            if (coverage >= 1f) return true;

            // Tần số 0.28 cho cụm rộng chừng 3-4 ô — đủ lớn để mắt đọc ra là
            // "từng đám", đủ nhỏ để không có mảng trống dài chạy suốt lòng sông.
            float noise = Mathf.PerlinNoise(x * 0.28f + 11.3f, y * 0.28f + 7.1f);
            return noise < coverage;
        }

        /// <summary>
        /// Khoảng cách từ mỗi ô sông tới bờ gần nhất, tính bằng số ô.
        ///
        /// Đây là thứ đứng sau cú quét: ô càng xa bờ thì nước càng sâu, cọc càng
        /// thấp, càng trồi lên muộn. Loang từ MỌI ô không phải sông cùng một lúc
        /// nên chỉ một lượt duyệt là xong, bất kể lòng sông uốn thế nào.
        ///
        /// KHÔNG coi mép bản đồ là bờ: sông chạy xuyên bản đồ nên hai đầu chạm
        /// rìa, mà chỗ ấy vẫn là giữa dòng.
        /// </summary>
        int[] BuildBankDistance(GridManager grid)
        {
            var dist = new int[width * height];
            var queue = new Queue<int>();

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                bool river = grid.GetTile(new Vector2Int(x, y)) == TileType.River;

                dist[i] = river ? -1 : 0;
                if (!river) queue.Enqueue(i);
            }

            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                int cx = i % width, cy = i / width;
                int next = dist[i] + 1;

                Spread(cx - 1, cy, next, dist, queue);
                Spread(cx + 1, cy, next, dist, queue);
                Spread(cx, cy - 1, next, dist, queue);
                Spread(cx, cy + 1, next, dist, queue);
            }

            // Ô sông không loang tới được (không có bờ nào) thì coi là sâu nhất.
            for (int i = 0; i < dist.Length; i++)
                if (dist[i] == -1) dist[i] = depthSpreadCells;

            return dist;
        }

        void Spread(int nx, int ny, int value, int[] dist, Queue<int> queue)
        {
            if (nx < 0 || nx >= width || ny < 0 || ny >= height) return;

            int j = ny * width + nx;
            if (dist[j] != -1) return;

            dist[j] = value;
            queue.Enqueue(j);
        }

        /// <summary>Ngọn cọc của ô này: sát bờ thì cao, giữa dòng thì thấp.</summary>
        float CellTopY(int[] bankDistance, int index)
        {
            float depth = Mathf.Clamp01(
                bankDistance[index] / (float)Mathf.Max(1, depthSpreadCells));

            return Mathf.Lerp(stakeTopY, stakeTopY - deepTipDrop, depth);
        }

        /// <summary>
        /// Tư thế của MỘT cây cọc, và cao độ ngọn của nó.
        ///
        /// Gom vào một chỗ vì cả hai lượt dựng đều gọi nó: lượt một để biết ngọn
        /// cọc cao bao nhiêu mà xếp dải, lượt hai để ghép mesh. Nếu tách ra hai
        /// bản sao thì chỉ cần sửa lệch một dòng là cọc nằm một dải nhưng hiện
        /// theo ngưỡng của dải khác — mà loại lỗi ấy không báo gì cả.
        /// </summary>
        void StakePose(GridManager grid, int x, int y, int i, Vector3 centre, float cellTopY,
                       out Matrix4x4 matrix, out float tipY)
        {
            float seed = x * 73.1f + y * 19.7f + i * 31.3f;

            float ox = (Mathf.PerlinNoise(seed, 0.5f) - 0.5f) * grid.CellSize * 0.7f;
            float oz = (Mathf.PerlinNoise(0.5f, seed) - 0.5f) * grid.CellSize * 0.7f;

            // Bốn con số này phải ĐỘC LẬP nhau. Bản cũ lấy độ nghiêng bằng
            // PerlinNoise(seed, seed) — tức lấy mẫu dọc đúng đường chéo, nơi nhiễu
            // Perlin trả về những giá trị sát nhau. Thành ra cả bãi nghiêng gần
            // như hệt nhau, và "đã có ngẫu nhiên rồi" hoá ra là không có.
            float tiltN   = Mathf.PerlinNoise(seed * 0.11f +  3.7f, seed * 0.07f + 91.2f);
            float heightN = Mathf.PerlinNoise(seed * 0.09f + 57.4f, seed * 0.13f + 12.8f);
            float girthN  = Mathf.PerlinNoise(seed * 0.17f + 23.9f, seed * 0.05f + 64.1f);
            float yaw     = Mathf.PerlinNoise(seed * 0.30f, 1.7f) * 360f;

            float tilt      = (tiltN   - 0.5f) * 2f * tiltJitter;
            float heightMul = 1f + (heightN - 0.5f) * 2f * heightJitter;
            float girthMul  = 1f + (girthN  - 0.5f) * 2f * girthJitter;

            float span = Mathf.Max(0.05f, (cellTopY - stakeBaseY) * heightMul);
            float meshHeight = Mathf.Max(0.01f, stakeMesh.bounds.size.y);
            float vScale = span / meshHeight;
            float hScale = vScale * girthMul;
            float foot = -stakeMesh.bounds.min.y * vScale;

            var position = new Vector3(centre.x + ox, stakeBaseY + foot, centre.z + oz);
            var rotation = Quaternion.Euler(tilt, yaw, tilt * 0.6f);
            matrix = Matrix4x4.TRS(position, rotation, new Vector3(hScale, vScale, hScale));

            // Cây nghiêng thì ngọn tụt xuống. Bỏ qua chỗ này thì cọc bị xếp vào
            // dải cao hơn thực tế, và nó hiện ra trong khi ngọn còn dưới nước —
            // đúng cái lỗi vừa sửa xong, chỉ khác đường vào.
            float lean = Mathf.Cos(tilt * Mathf.Deg2Rad) * Mathf.Cos(tilt * 0.6f * Mathf.Deg2Rad);
            tipY = stakeBaseY + span * lean;
        }

        /// <summary>
        /// Gộp bãi cọc thành MỘT MESH CHO MỖI DẢI, mỗi dải một object con.
        ///
        /// Bản đầu vẽ bằng Graphics.RenderMeshInstanced và nó HỎNG CÂM:
        /// BachDangWetLine.shader không khai báo hỗ trợ instancing (không có
        /// multi_compile_instancing, không có UNITY_SETUP_INSTANCE_ID), nên nó
        /// không đọc được ma trận của từng thể hiện và cả 1168 cây cọc bị dồn
        /// về gốc toạ độ. Không lỗi, không cảnh báo — chỉ là không thấy bãi cọc
        /// đâu cả. Bật `enableInstancing` trên material chỉ CHO PHÉP, chứ không
        /// LÀM CHO shader hỗ trợ.
        ///
        /// Gộp mesh không có cái bẫy đó: ~1200 cây × 13 đỉnh = 15k đỉnh, chia
        /// làm 8 mesh, tám lệnh vẽ, chạy với BẤT KỲ shader nào. Cọc là vật tĩnh
        /// nên chẳng mất gì, và vệt nước ướt vẫn đúng vì shader tính theo toạ độ
        /// Y thế giới của từng đỉnh.
        /// </summary>
        void BuildVisuals(GridManager grid)
        {
            ClearVisuals();
            if (stakeMesh == null || Count == 0) return;

            int bandCount = Mathf.Max(1, revealBands);
            var bankDistance = BuildBankDistance(grid);

            // LƯỢT MỘT: ngọn cọc cao nhất của từng ô, và khoảng cao độ của cả bãi.
            var cellTip = new float[width * height];
            float lowestTip = float.PositiveInfinity;
            float highestTip = float.NegativeInfinity;

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                if (!cells[index].Present) continue;

                Vector3 centre = grid.CellToWorld(new Vector2Int(x, y));
                float topY = CellTopY(bankDistance, index);
                float tallest = float.NegativeInfinity;

                for (int i = 0; i < stakesPerCell; i++)
                {
                    StakePose(grid, x, y, i, centre, topY, out _, out float tip);
                    if (tip > tallest) tallest = tip;
                }

                cellTip[index] = tallest;
                if (tallest < lowestTip) lowestTip = tallest;
                if (tallest > highestTip) highestTip = tallest;
            }

            // LƯỢT HAI: xếp dải theo ngọn cọc — cao nhất vào dải 0 để trồi trước.
            var vertices = new List<Vector3>[bandCount];
            var normals = new List<Vector3>[bandCount];
            var triangles = new List<int>[bandCount];
            var bandFloor = new float[bandCount];

            for (int b = 0; b < bandCount; b++)
            {
                vertices[b] = new List<Vector3>();
                normals[b] = new List<Vector3>();
                triangles[b] = new List<int>();
                bandFloor[b] = float.PositiveInfinity;
            }

            var sourceVertices = stakeMesh.vertices;
            var sourceNormals = stakeMesh.normals;
            var sourceTriangles = stakeMesh.triangles;
            int total = 0;

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                if (!cells[index].Present) continue;

                float t = highestTip > lowestTip
                    ? Mathf.InverseLerp(lowestTip, highestTip, cellTip[index])
                    : 1f;

                int band = Mathf.Clamp((int)((1f - t) * bandCount), 0, bandCount - 1);
                cells[index].Band = (byte)band;

                Vector3 centre = grid.CellToWorld(new Vector2Int(x, y));
                float topY = CellTopY(bankDistance, index);

                for (int i = 0; i < stakesPerCell; i++)
                {
                    StakePose(grid, x, y, i, centre, topY, out var matrix, out float tip);

                    // Ngưỡng của dải lấy theo cây THẤP NHẤT trong dải.
                    if (tip < bandFloor[band]) bandFloor[band] = tip;

                    AppendStake(matrix, sourceVertices, sourceNormals, sourceTriangles,
                                vertices[band], normals[band], triangles[band]);
                    total++;
                }
            }

            bands = new Band[bandCount];

            for (int b = 0; b < bandCount; b++)
            {
                if (vertices[b].Count == 0)
                {
                    // Dải rỗng: ngưỡng âm vô cùng thì nó không bao giờ "hiện", và
                    // RevealedBands không đếm nhầm một dải chẳng có cọc nào.
                    bands[b] = new Band { Renderer = null, Threshold = float.NegativeInfinity };
                    continue;
                }

                var merged = new Mesh { name = "Bai Coc (dai " + b + ")" };
                ownedMeshes.Add(merged);

                // 15k đỉnh vẫn lọt chỉ số 16 bit, nhưng để 32 bit cho chắc — đổi
                // stakesPerCell lên 3 hoặc 4 là vượt ngay.
                merged.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                merged.SetVertices(vertices[b]);
                merged.SetNormals(normals[b]);
                merged.SetTriangles(triangles[b], 0);
                merged.RecalculateBounds();

                var go = new GameObject("Hinh Coc - dai " + b);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = merged;

                var meshRenderer = go.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = stakeMaterial;
                meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                meshRenderer.enabled = false;

                bandObjects.Add(go);
                bands[b] = new Band
                {
                    Renderer = meshRenderer,
                    Threshold = bandFloor[b] + revealMargin
                };
            }

            drawnStakes = total;
        }

        /// <summary>Ghép một cây cọc (đã đặt tư thế) vào danh sách đỉnh của một mesh gộp.</summary>
        static void AppendStake(Matrix4x4 matrix, Vector3[] sourceVertices, Vector3[] sourceNormals,
                                int[] sourceTriangles, List<Vector3> vertices, List<Vector3> normals,
                                List<int> triangles)
        {
            int baseIndex = vertices.Count;

            for (int v = 0; v < sourceVertices.Length; v++)
            {
                vertices.Add(matrix.MultiplyPoint3x4(sourceVertices[v]));
                normals.Add(v < sourceNormals.Length
                    ? matrix.MultiplyVector(sourceNormals[v]).normalized
                    : Vector3.up);
            }

            for (int s = 0; s < sourceTriangles.Length; s++)
                triangles.Add(baseIndex + sourceTriangles[s]);
        }

        // ------------------------------------------------------------ phim đóng cọc

        /// <summary>Một cụm cọc trồi lên trong phim đóng cọc (StakeCinematic).</summary>
        public sealed class RiseGroup
        {
            public Transform Root;
            public Vector3 Centre;
            public readonly List<Vector3> Spots = new List<Vector3>();
        }

        readonly List<GameObject> riseObjects = new List<GameObject>();
        readonly List<Mesh> riseMeshes = new List<Mesh>();

        /// <summary>
        /// Phim đóng cọc đang chiếu: dải cọc thật bị giấu, phim tự vẽ cọc bằng các cụm tạm
        /// (BuildRiseGroups) để nâng từng cụm lên. Luật (dải lộ, sát thương) vẫn chạy như thường.
        /// </summary>
        public bool Showcase { get; private set; }

        /// <summary>
        /// Chia bãi cọc thành <paramref name="count"/> cụm theo trục cửa sông → thượng nguồn của
        /// <paramref name="route"/> (đầu → cuối lạch), mỗi cụm một mesh gộp tạm — cùng tư thế StakePose với
        /// bãi thật, nên lúc trả về bãi thật không cây nào xê dịch. Bật Showcase.
        /// </summary>
        public List<RiseGroup> BuildRiseGroups(int count, UnityEngine.Splines.SplineContainer route)
        {
            EndShowcase();
            var groups = new List<RiseGroup>();
            var grid = GridManager.Instance;
            if (grid == null || cells == null || stakeMesh == null || Count == 0) return groups;

            // Chiếu lên trục đầu → cuối lạch, KHÔNG lấy điểm gần nhất trên lạch: hai cửa sông song
            // song nên theo tiến độ lạch thì cụm kế tiếp nhảy qua lạch bên kia, máy quay lia qua lại
            // trên đảo giữa. Theo trục thì mỗi cụm là một khúc sông, máy đi một mạch ngược dòng.
            Vector3 axisFrom = route != null ? (Vector3)route.EvaluatePosition(0f) : Vector3.zero;
            Vector3 axis = route != null ? (Vector3)route.EvaluatePosition(1f) - axisFrom : Vector3.left;
            axis.y = 0f;
            axis = axis.sqrMagnitude > 1e-4f ? axis.normalized : Vector3.left;

            var order = new List<(float t, int x, int y)>();
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (!cells[y * width + x].Present) continue;
                Vector3 w = grid.CellToWorld(new Vector2Int(x, y));
                order.Add((Vector3.Dot(w - axisFrom, axis), x, y));
            }
            order.Sort((a, b) => a.t.CompareTo(b.t));

            var bankDistance = BuildBankDistance(grid);
            var sourceVertices = stakeMesh.vertices;
            var sourceNormals = stakeMesh.normals;
            var sourceTriangles = stakeMesh.triangles;
            count = Mathf.Clamp(count, 1, order.Count);

            for (int g = 0; g < count; g++)
            {
                int from = order.Count * g / count, to = order.Count * (g + 1) / count;
                var vertices = new List<Vector3>();
                var normals = new List<Vector3>();
                var triangles = new List<int>();
                var group = new RiseGroup();
                Vector3 sum = Vector3.zero;

                for (int k = from; k < to; k++)
                {
                    var (_, x, y) = order[k];
                    Vector3 centre = grid.CellToWorld(new Vector2Int(x, y));
                    float topY = CellTopY(bankDistance, y * width + x);
                    sum += centre;
                    group.Spots.Add(centre);
                    for (int i = 0; i < stakesPerCell; i++)
                    {
                        StakePose(grid, x, y, i, centre, topY, out var matrix, out _);
                        AppendStake(matrix, sourceVertices, sourceNormals, sourceTriangles,
                                    vertices, normals, triangles);
                    }
                }

                var mesh = new Mesh { name = "Coc Troi (cum " + g + ")" };
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                riseMeshes.Add(mesh);

                var go = new GameObject("Coc Troi - cum " + g);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var meshRenderer = go.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = stakeMaterial;
                meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                riseObjects.Add(go);

                group.Root = go.transform;
                // Trọng tâm khúc sông. Rơi lên đất (cụm trải cả hai lạch, trọng tâm nằm trên đảo giữa)
                // thì lấy ô cọc gần nó nhất — máy quay nhìn xuống nước, không nhìn bãi cỏ.
                Vector3 mean = sum / Mathf.Max(1, to - from);
                group.Centre = mean;
                if (grid.GetTile(grid.WorldToCell(mean)) != TileType.River)
                {
                    float bestSq = float.PositiveInfinity;
                    foreach (var spot in group.Spots)
                    {
                        var v = spot - mean; v.y = 0f;
                        if (v.sqrMagnitude < bestSq) { bestSq = v.sqrMagnitude; group.Centre = spot; }
                    }
                }
                groups.Add(group);
            }

            Showcase = true;
            if (bands != null)
                for (int b = 0; b < bands.Length; b++)
                    if (bands[b].Renderer != null) bands[b].Renderer.enabled = false;
            return groups;
        }

        /// <summary>Hết phim đóng cọc: huỷ các cụm tạm, bãi thật hiện lại theo mực nước.</summary>
        public void EndShowcase()
        {
            for (int i = 0; i < riseObjects.Count; i++)
                if (riseObjects[i] != null) Destroy(riseObjects[i]);
            for (int i = 0; i < riseMeshes.Count; i++)
                if (riseMeshes[i] != null) Destroy(riseMeshes[i]);
            riseObjects.Clear();
            riseMeshes.Clear();
            Showcase = false;
        }

        void ClearVisuals()
        {
            for (int i = 0; i < bandObjects.Count; i++)
                if (bandObjects[i] != null) Destroy(bandObjects[i]);
            for (int i = 0; i < ownedMeshes.Count; i++)
                if (ownedMeshes[i] != null) Destroy(ownedMeshes[i]);

            bandObjects.Clear();
            ownedMeshes.Clear();
            bands = null;
            drawnStakes = 0;
        }

        /// <summary>
        /// Giấu bãi cọc dưới nước, cho từng dải trồi lên khi mặt nước đi qua nó.
        ///
        /// Tắt hẳn renderer chứ không trông chờ vào độ trong của nước: nước trong
        /// thì cọc lờ mờ suốt trận, và người chơi mất mốc để biết khi nào nó
        /// nguy hiểm. Tắt/bật theo mực nước cho một luật đọc được trong một câu:
        /// THẤY CỌC LÀ CỌC GIẾT.
        ///
        /// Vì mỗi dải có ngưỡng riêng, nước hạ trong 8 giây sẽ kéo bãi cọc trồi
        /// dần từ mép bờ vào giữa dòng thay vì bật cả bãi trong một khung hình.
        /// </summary>
        void UpdateReveal(TideSystem tide)
        {
            if (bands == null) return;

            // CHẶN CỨNG: dù ai đặt revealMargin hay deepTipDrop bao nhiêu, không
            // dải nào được hiện khi triều còn trong khoảng bình thường.
            //
            // Đây là vá cho một lỗi đã xảy ra thật: revealMargin để 0,15 thì
            // ngưỡng thành -0,63, trong khi triều bình thường hạ tới -0,665 —
            // và cọc hiện ra ngay từ đợt 1, lù lù dưới mặt nước. Ba con số ở ba
            // nơi khác nhau, mỗi cái đều "hợp lý", cộng lại thành sai.
            //
            // Kẹp theo chính mực nước thấp nhất của triều thì lỗi ấy không thể
            // xảy ra lại, bất kể ai chỉnh gì trong Inspector.
            float ceiling = float.PositiveInfinity;
            var profile = tide.Profile;
            if (profile != null)
            {
                ceiling = Mathf.Lerp(profile.waterYAtLow, profile.waterYAtHigh,
                                     profile.idleFloor) - 0.02f;
            }

            for (int b = 0; b < bands.Length; b++)
            {
                if (bands[b].Renderer == null) continue;

                bool show = tide.WaterY < Mathf.Min(bands[b].Threshold, ceiling);
                bands[b].Revealed = show;

                // Phim đóng cọc tự vẽ cọc bằng các cụm tạm — dải thật nằm im cho tới hết phim.
                bool draw = show && !Showcase;
                if (bands[b].Renderer.enabled != draw) bands[b].Renderer.enabled = draw;
            }
        }

        void Update()
        {
            var tide = TideSystem.Instance;
            var grid = GridManager.Instance;
            if (tide == null || grid == null || cells == null) return;

            Bind(tide);
            RebuildIfDirty();
            UpdateReveal(tide);

            if (Count == 0 || bands == null) return;

            // Cọc chỉ giết khi ĐÃ TRỒI LÊN. Trước đây cổng này là tide.StakesActive,
            // tức cả bãi bật cùng một lúc; nay mỗi dải tự chịu trách nhiệm cho mình.
            //
            // Đây không phải chi tiết vặt: chính file này đã ghi "vẽ một đằng tính
            // một nẻo là lừa người chơi". Cọc giữa dòng còn chìm mà vẫn xé thuyền
            // thì đúng là vẽ một đằng tính một nẻo.
            float severity = tide.StakeSeverity;
            if (severity <= 0f) return;

            // Một chế độ duy nhất: cọc đã lộ thì xé liên tục, mạnh theo độ cạn. Bản trước
            // tách "đâm một nhát" với "xé lúc Nước Rút Lớn" — người chơi không đọc ra luật.
            // Duyệt ngược: thuyền chìm vì cọc tự rời danh sách, duyệt xuôi sẽ bỏ sót chiếc kế.
            var ships = EnemyRegistry.Active;

            for (int i = ships.Count - 1; i >= 0; i--)
            {
                if (i >= ships.Count) continue;
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;

                int index = StakeUnder(grid, ship);
                if (index < 0) continue;

                Tear(ship, index, severity);
            }
        }

        /// <summary>
        /// Ô cọc đã trồi nằm dưới thuyền, hoặc -1. Thuyền thường dò đúng ô tâm.
        /// Kỳ hạm dài hơn hai ô, nên dò thêm mũi và đuôi: chỉ dò tâm thì chuyện
        /// cọc có đâm trúng nó hay không thành trò may rủi theo nhiễu Perlin,
        /// trong khi thân nó rõ ràng đang đè lên cọc. Một khung chỉ tính một ô —
        /// dò nhiều điểm để khỏi trượt, không phải để nhân sát thương.
        /// </summary>
        int StakeUnder(GridManager grid, EnemyShip ship)
        {
            Vector3 centre = ship.transform.position;
            int index = RevealedStakeAt(grid, centre);
            if (index >= 0 || ship.Flagship == null) return index;

            Vector3 along = ship.transform.forward * (ship.HullHalfLength * 0.7f);
            index = RevealedStakeAt(grid, centre + along);
            return index >= 0 ? index : RevealedStakeAt(grid, centre - along);
        }

        int RevealedStakeAt(GridManager grid, Vector3 world)
        {
            // Ngoài lưới bãi cọc thì cọc không với tới.
            var cell = grid.WorldToCell(world);
            if (!InBounds(cell)) return -1;

            int index = cell.y * width + cell.x;
            if (!cells[index].Present || !bands[cells[index].Band].Revealed) return -1;
            return index;
        }

        bool InBounds(Vector2Int c) =>
            c.x >= 0 && c.x < width && c.y >= 0 && c.y < height;

        /// <summary>
        /// Cọc đã lộ xé liên tục thuyền đi qua. Thuyền mắc cạn nằm trên bãi và bị
        /// khoét thủng dần; lần đầu bị xé thì "mắc cọc" (Trapped) — mất đà xung phong.
        /// </summary>
        void Tear(EnemyShip ship, int index, float severity)
        {
            // Không ghim: Ground chỉ làm chậm (EnemyShip giữ sàn tốc độ), nên
            // thuyền vẫn lết về phòng tuyến — bãi cọc dày thì nó nằm lâu trong đó.
            ship.Ground(groundingHold);
            if (!ship.Trapped)
            {
                ship.Trapped = true;
                ship.EndSurge();   // cọc phá đà xung phong
                TrappedCount++;
            }
            Hit(ship, baseDamage * dpsFactor * severity * Time.deltaTime, continuous: true);

            // Xé liên tục thì bắn nước theo nhịp, không phải mỗi khung hình —
            // mười thuyền mắc cạn cùng lúc mà khung nào cũng phun là tụt hình.
            int id = ship.GetInstanceID();
            if (!tearVfxAt.TryGetValue(id, out float next) || Time.time >= next)
            {
                tearVfxAt[id] = Time.time + tearVfxInterval;
                ImpactVfx.Play(ImpactKind.StakeStrike, ship.transform.position + Vector3.up * 0.2f);
            }
        }

        /// <summary>Số thuyền từng bị cọc xé — "sa bẫy" trên bảng tổng kết.</summary>
        public int TrappedCount { get; private set; }

        const float tearVfxInterval = 0.35f;
        readonly System.Collections.Generic.Dictionary<int, float> tearVfxAt = new();

        /// <summary>
        /// Chỗ này (toạ độ thế giới) có cọc cắm dưới đáy không. Màn diễn tập
        /// của đợt 1 hỏi hàm này để biết lúc nào thuyền đầu tiên đã vào bãi.
        /// </summary>
        public bool HasStakeAt(Vector3 world)
        {
            var grid = GridManager.Instance;
            if (grid == null || cells == null) return false;

            var cell = grid.WorldToCell(world);
            return InBounds(cell) && cells[cell.y * width + cell.x].Present;
        }

        void Hit(EnemyShip ship, float amount, bool continuous = false)
        {
            // Kỳ hạm lúc nước rút chịu sát thương gấp ba.
            var flagship = ship.Flagship;
            float vulnerability = flagship != null ? flagship.StakeVulnerability : 1f;

            ship.Health.TakeDamage(new DamagePacket(
                amount * vulnerability, DamageType.Impact, this, continuous));
        }

        void Bind(TideSystem tide)
        {
            if (boundTide == tide) return;
            Unbind();
            boundTide = tide;
            boundTide.PhaseChanged += OnPhaseChanged;
        }

        void Unbind()
        {
            if (boundTide == null) return;
            boundTide.PhaseChanged -= OnPhaseChanged;
            boundTide = null;
        }

        void OnPhaseChanged(TidePhase phase)
        {
            if (phase == TidePhase.Low) return;
            tearVfxAt.Clear();
        }
    }
}
