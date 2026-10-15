using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Bãi cọc Bạch Đằng — nay là ĐỊA HÌNH, không còn là tháp mua được.
    ///
    /// Cọc đã cắm sẵn kín lòng sông từ trước khi trận bắt đầu. Người chơi không
    /// mua, không đặt, không bán. Việc của họ là cầm cự cho tới lúc nước rút.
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
    ///    thì kỳ hạm 2500 máu cần 116 giây mới chết, trong khi cao trào chỉ dài
    ///    45 giây — cả cú kết sẽ hụt.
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
            public byte Tier;      // 0 thường, 1-2 đã gia cố
            public bool Struck;    // đã đâm trong lần nước rút này chưa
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
        [Tooltip("Sát thương một nhát đâm ở bậc 0. Loại Impact nên bỏ qua giáp.")]
        [Min(1f)] public float baseDamage = 120f;

        [Tooltip("Mỗi bậc gia cố cộng thêm bấy nhiêu sát thương.")]
        [Min(0f)] public float damagePerTier = 80f;

        [Tooltip("Thuyền còn mắc cạn bấy nhiêu giây sau mỗi lần chạm cọc.")]
        [Min(0.05f)] public float groundingHold = 0.25f;

        [Header("Nước Rút Lớn")]
        [Tooltip("Lúc nước rút lớn, cọc xé liên tục thay vì đâm một nhát. " +
                 "Sát thương mỗi giây = sát thương nhát đâm × hệ số này. " +
                 "0.35 → kỳ hạm chết trong ~20 giây, vừa một cao trào.")]
        [Range(0.05f, 1f)] public float greatEbbDpsFactor = 0.35f;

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

        Cell[] cells;
        Band[] bands;
        readonly List<GameObject> bandObjects = new List<GameObject>();
        int width, height;
        TideSystem boundTide;
        int drawnStakes;

        public int Count { get; private set; }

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
        /// Dựng bãi cọc từ lưới: mọi ô River đều có cọc.
        ///
        /// Đây là chỗ thay thế cho việc người chơi tự cắm từng cây. Vì bãi cọc
        /// sinh ra từ chính dữ liệu lưới, nó không bao giờ lệch khỏi hình dạng
        /// lòng sông — kể cả sau này bản đồ được sơn lại.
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

            int count = 0;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (grid.GetTile(new Vector2Int(x, y)) != TileType.River) continue;
                if (!HasStake(x, y)) continue;

                cells[y * width + x] = new Cell { Present = true };
                count++;
            }

            Count = count;
            BuildVisuals(grid);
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

                    int baseIndex = vertices[band].Count;

                    for (int v = 0; v < sourceVertices.Length; v++)
                    {
                        vertices[band].Add(matrix.MultiplyPoint3x4(sourceVertices[v]));
                        normals[band].Add(v < sourceNormals.Length
                            ? matrix.MultiplyVector(sourceNormals[v]).normalized
                            : Vector3.up);
                    }

                    for (int s = 0; s < sourceTriangles.Length; s++)
                        triangles[band].Add(baseIndex + sourceTriangles[s]);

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

        void ClearVisuals()
        {
            for (int i = 0; i < bandObjects.Count; i++)
                if (bandObjects[i] != null) Destroy(bandObjects[i]);

            bandObjects.Clear();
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

                if (bands[b].Renderer.enabled != show) bands[b].Renderer.enabled = show;
            }
        }

        void Update()
        {
            var tide = TideSystem.Instance;
            var grid = GridManager.Instance;
            if (tide == null || grid == null || cells == null) return;

            Bind(tide);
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

            bool greatEbb = tide.IsGreatEbb;
            var ships = EnemyRegistry.Active;

            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship == null || !ship.IsAlive) continue;

                // Bộ binh đi trên bờ, cọc không với tới.
                var cell = grid.WorldToCell(ship.transform.position);
                if (!InBounds(cell)) continue;

                int index = cell.y * width + cell.x;
                if (!cells[index].Present) continue;
                if (!bands[cells[index].Band].Revealed) continue;

                if (greatEbb) Tear(ship, index, severity);
                else Strike(ship, index, severity);
            }
        }

        bool InBounds(Vector2Int c) =>
            c.x >= 0 && c.x < width && c.y >= 0 && c.y < height;

        float DamageAt(int index) =>
            baseDamage + damagePerTier * cells[index].Tier;

        /// <summary>Triều rút thường: mỗi cọc đâm mỗi thuyền đúng một nhát.</summary>
        void Strike(EnemyShip ship, int index, float severity)
        {
            ship.Ground(groundingHold);

            if (cells[index].Struck) return;
            cells[index].Struck = true;

            ImpactVfx.Play(ImpactKind.StakeStrike, ship.transform.position + Vector3.up * 0.2f);
            Hit(ship, DamageAt(index) * severity);
        }

        /// <summary>
        /// Nước Rút Lớn: cọc xé liên tục. Thuyền mắc cạn nằm trên bãi và bị
        /// khoét thủng dần, thay vì ăn đúng một nhát rồi trôi qua.
        /// </summary>
        void Tear(EnemyShip ship, int index, float severity)
        {
            ship.Ground(groundingHold);
            Hit(ship, DamageAt(index) * greatEbbDpsFactor * severity * Time.deltaTime, continuous: true);

            // Xé liên tục thì bắn nước theo nhịp, không phải mỗi khung hình —
            // mười thuyền mắc cạn cùng lúc mà khung nào cũng phun là tụt hình.
            int id = ship.GetInstanceID();
            if (!tearVfxAt.TryGetValue(id, out float next) || Time.time >= next)
            {
                tearVfxAt[id] = Time.time + tearVfxInterval;
                ImpactVfx.Play(ImpactKind.StakeStrike, ship.transform.position + Vector3.up * 0.2f);
            }
        }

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
            // Kỳ hạm lúc tháo chạy chịu sát thương gấp ba.
            var flagship = ship.GetComponent<Flagship>();
            float vulnerability = flagship != null ? flagship.StakeVulnerability : 1f;

            ship.Health.TakeDamage(new DamagePacket(
                amount * vulnerability, DamageType.Impact, this, continuous));
        }

        /// <summary>
        /// Gia cố một vùng bãi cọc — quân lệnh "Đóng cọc cấp tốc" gọi hàm này.
        /// Trả về số ô vừa được nâng bậc.
        /// </summary>
        public int Reinforce(Vector2Int centre, int radiusInCells, int maxTier = 2)
            => VisitReinforceable(centre, radiusInCells, maxTier, raise: true);

        /// <summary>
        /// Trong vùng còn bao nhiêu ô cọc nâng bậc được. Quân lệnh hỏi trước khi
        /// ra, để không bắt người chơi trả uy tín cho một cú gia cố vào chỗ trống.
        /// </summary>
        public int CountReinforceable(Vector2Int centre, int radiusInCells, int maxTier = 2)
            => VisitReinforceable(centre, radiusInCells, maxTier, raise: false);

        int VisitReinforceable(Vector2Int centre, int radiusInCells, int maxTier, bool raise)
        {
            if (cells == null) return 0;

            int raised = 0;

            for (int dy = -radiusInCells; dy <= radiusInCells; dy++)
            for (int dx = -radiusInCells; dx <= radiusInCells; dx++)
            {
                var c = centre + new Vector2Int(dx, dy);
                if (!InBounds(c)) continue;
                if (dx * dx + dy * dy > radiusInCells * radiusInCells) continue;

                int index = c.y * width + c.x;
                if (!cells[index].Present || cells[index].Tier >= maxTier) continue;

                if (raise) cells[index].Tier++;
                raised++;
            }

            return raised;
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
            // Nước lên khỏi ngưỡng thì cả bãi cọc nạp lại cho chu kỳ sau.
            if (phase == TidePhase.Low || cells == null) return;

            for (int i = 0; i < cells.Length; i++)
                cells[i].Struck = false;
        }
    }
}
