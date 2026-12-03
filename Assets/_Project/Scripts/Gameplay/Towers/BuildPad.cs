using System.Collections.Generic;
using BachDang.Core;
using BachDang.Gameplay.Environment;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>Ô xây đang ở trạng thái nào — quyết định màu ô vuông.</summary>
    public enum PadState
    {
        Idle,     // không làm gì
        Hover,    // con trỏ đang rê tới
        Valid,    // đặt được thứ đang cầm
        Invalid,  // không đặt được
        Occupied  // đã có công trình
    }

    /// <summary>
    /// Ô xây — một ô vuông ẩn trên bờ hoặc trên cồn, chỗ duy nhất dựng được
    /// công trình. (Tên lớp giữ là BuildPad cho cảnh và các hệ thống khác khỏi
    /// phải nối lại; trước đây nó là một khối đá "bệ xây".)
    ///
    /// Hai mươi khối đá rải khắp bờ sông biến bản đồ thành bàn cờ, nên nay
    /// không còn vật gì đứng sẵn. Ô xây VÔ HÌNH, và chỉ hiện thành ô vuông khi
    /// người chơi đang CẦM một loại công trình (<see cref="Holding"/>) mà ô ấy
    /// đặt được — tức đúng lúc họ cần biết chỗ đặt. Dựng xong thì công trình
    /// đứng thẳng trên mặt đất, ô vuông lặn mất.
    ///
    /// Các ô do <c>BuildSlotBaker</c> sinh ra trong editor (menu Bach Dang),
    /// khít nhau thành lưới 4×4 đơn vị trên đất bằng. Công trình to hơn một ô,
    /// nên dựng một cái thì các ô quá sát nó tự khoá (<see cref="AvailableFor"/>).
    ///
    /// Ô chỉ GIỮ ô lưới khi đã có công trình: nếu giữ ngay từ đầu trận như bệ
    /// đá cũ thì cả bờ sông thành chỗ Ngô Quyền không được lệnh tới.
    /// </summary>
    public sealed class BuildPad : MonoBehaviour
    {
        static readonly List<BuildPad> active = new();

        /// <summary>Mọi ô xây đang có trên bản đồ.</summary>
        public static IReadOnlyList<BuildPad> Active => active;

        static TowerData holding;

        /// <summary>
        /// Loại công trình người chơi đang cầm, hoặc null. Gán vào thì mọi ô
        /// đặt được loại ấy hiện lên; gán null thì chúng lặn mất.
        /// </summary>
        public static TowerData Holding
        {
            get => holding;
            set
            {
                if (holding == value) return;
                holding = value;
                for (int i = 0; i < active.Count; i++)
                {
                    var pad = active[i];
                    if (pad == null) continue;
                    pad.state = pad.IsFree ? PadState.Idle : PadState.Occupied;
                    pad.Refresh();
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => holding = null;

        /// <summary>
        /// Bán kính chân công trình trên mặt đất. Chòi bắn rộng chừng 4,3; máy
        /// bắn đá và doanh trại gần 7 — hai thứ này cần hẳn một khoảng trống.
        /// </summary>
        public static float Footprint(TowerData data) =>
            data != null && data.kind == TowerKind.Turret ? 2.1f : 3.3f;

        /// <summary>Hai chân công trình được phép lấn nhau chừng này.</summary>
        const float Overlap = 0.4f;

        [Header("Nhận loại nào")]
        [Tooltip("Bỏ trống thì nhận tất. Ô chật (sát mép nước) chỉ nhận chòi bắn.")]
        [SerializeField] TowerKind[] accepts = { TowerKind.Turret };

        [Header("Hình")]
        [Tooltip("Công trình mọc lên ở đây. Bỏ trống thì lấy chính gốc ô.")]
        [SerializeField] Transform anchor;

        [Tooltip("Ô vuông sáng hiện khi đang cầm công trình.")]
        [SerializeField] Renderer highlight;

        [Tooltip("Bán kính bắt con trỏ, tính bằng đơn vị thế giới.")]
        [Min(0.25f)] public float pickRadius = 2f;

        [Header("Màu ô vuông")]
        [SerializeField] Color idleColor = new(0.62f, 0.58f, 0.36f, 0.22f);
        [SerializeField] Color hoverColor = new(0.95f, 0.86f, 0.48f, 0.85f);
        [SerializeField] Color validColor = new(0.45f, 0.85f, 0.55f, 0.55f);
        [SerializeField] Color invalidColor = new(0.72f, 0.26f, 0.22f, 0.55f);
        [SerializeField] Color occupiedColor = new(0.35f, 0.35f, 0.35f, 0.18f);
        [Tooltip("Màu đỉnh nhịp khi hướng dẫn chỉ vào ô này.")]
        [SerializeField] Color beckonTint = new(1f, 0.55f, 0.12f, 0.9f);

        MaterialPropertyBlock block;
        PadState state = PadState.Idle;
        Vector2Int cell;
        bool claimedCell;
        Renderer[] visuals;

        /// <summary>Công trình đang đứng trên ô, hoặc null.</summary>
        public GameObject Occupant { get; private set; }

        /// <summary>Dữ liệu của công trình đang đứng trên ô.</summary>
        public TowerData OccupantData { get; private set; }

        /// <summary>Bậc nâng cấp của công trình. Bảng thông tin và việc bán đọc nó.</summary>
        public int UpgradeLevel { get; set; }

        public bool IsFree => Occupant == null;
        public Vector2Int Cell => cell;

        // ---- ô phục binh (docs/PLAN-Gameplay-BamSu-TD.md, mục 3) ----

        public enum AmbushMode { Auto, Always, Never }

        [Header("Phục binh")]
        [Tooltip("Auto: ô nằm cạnh lau sậy (TileType.Reed trong ambushReachCells ô) là ô phục " +
                 "binh — tháp dựng ở đây nấp tới khi triều rút. Always/Never để ép tay.")]
        [SerializeField] AmbushMode ambush = AmbushMode.Auto;

        [Tooltip("Auto: có ô lau sậy trong bấy nhiêu ô quanh tâm ô xây thì là ô phục binh.")]
        [Min(0f)] public float ambushReachCells = 1.5f;

        int ambushCached = -1;

        /// <summary>
        /// Ô phục binh — tháp (không phải doanh trại) dựng ở đây thành phục binh lau sậy:
        /// rẻ hơn, nấp suốt hồi I–II, bật dậy bắn mạnh gấp bội khi Nước Rút Lớn tới.
        /// </summary>
        public bool IsAmbush
        {
            get
            {
                if (ambush == AmbushMode.Always) return true;
                if (ambush == AmbushMode.Never) return false;
                if (ambushCached < 0)
                {
                    var grid = GridManager.Instance;
                    if (grid == null) return false;
                    ambushCached = NearReed(grid) ? 1 : 0;
                }
                return ambushCached == 1;
            }
        }

        /// <summary>Công trình loại này dựng ở đây có thành phục binh không.</summary>
        public bool AmbushFor(TowerData data) => data != null && data.kind != TowerKind.Barracks && IsAmbush;

        bool NearReed(GridManager grid)
        {
            var c = grid.WorldToCell(transform.position);
            int span = Mathf.CeilToInt(ambushReachCells);
            float reachSqr = ambushReachCells * ambushReachCells;
            for (int y = -span; y <= span; y++)
            for (int x = -span; x <= span; x++)
            {
                if (x * x + y * y > reachSqr) continue;
                if (grid.GetTile(new Vector2Int(c.x + x, c.y + y)) == TileType.Reed) return true;
            }
            return false;
        }

        /// <summary>
        /// Chỗ công trình mọc lên. Gốc toạ độ của ô đã được BuildSlotBaker đặt
        /// đúng cao độ mặt đất (hơi lún xuống phía thấp của dốc, để chân công
        /// trình không bao giờ lơ lửng).
        /// </summary>
        public Vector3 AnchorPosition => anchor != null ? anchor.position : transform.position;

        /// <summary>
        /// Ô có dựng được <paramref name="data"/> ngay lúc này không: trống,
        /// nhận loại ấy, và không công trình nào đứng quá sát.
        /// </summary>
        public bool AvailableFor(TowerData data)
        {
            if (data == null || !IsFree || !Accepts(data)) return false;

            float mine = Footprint(data);
            Vector3 here = transform.position;

            for (int i = 0; i < active.Count; i++)
            {
                var other = active[i];
                if (other == null || other == this || other.IsFree) continue;

                float need = mine + Footprint(other.OccupantData) - Overlap;
                Vector3 d = other.transform.position - here;
                if (d.x * d.x + d.z * d.z < need * need) return false;
            }
            return true;
        }

        /// <summary>
        /// Con trỏ bắt được ô này không: ô có công trình (để mở vòng nút công trình),
        /// hoặc ô trống đang hiện vì đặt được thứ người chơi cầm.
        /// </summary>
        public bool Pickable => !IsFree || (holding != null && AvailableFor(holding));

        void Awake()
        {
            visuals = GetComponentsInChildren<Renderer>(true);
            if (highlight != null) block = new MaterialPropertyBlock();
        }

        void OnEnable() => active.Add(this);

        void OnDisable()
        {
            active.Remove(this);
            ReleaseCell();
        }

        void Start()
        {
            var grid = GridManager.Instance;
            if (grid != null) cell = grid.WorldToCell(transform.position);
            Refresh();
        }

        public bool Accepts(TowerData data)
        {
            if (data == null) return false;
            if (accepts == null || accepts.Length == 0) return true;

            for (int i = 0; i < accepts.Length; i++)
                if (accepts[i] == data.kind) return true;

            return false;
        }

        /// <summary>Công trình trên ô được tặng (doanh trại đầu trận) — bán không hoàn giá gốc.</summary>
        public bool FreeBuilt { get; set; }

        /// <summary>Ghi nhận công trình vừa dựng lên ô.</summary>
        public void Place(GameObject structure, TowerData data)
        {
            Occupant = structure;
            OccupantData = data;
            UpgradeLevel = 0;
            FreeBuilt = false;

            // Giữ ô lưới để không ra lệnh cho Ngô Quyền đứng vào giữa công trình.
            var grid = GridManager.Instance;
            if (grid != null && !claimedCell) claimedCell = grid.Occupy(cell, this);

            // Dọn cỏ bụi dưới chân, không thì bụi cây đâm xuyên qua sàn công trình.
            EnvScatterRenderer.Carve(AnchorPosition, Footprint(data) * 0.8f);

            Refresh();
        }

        /// <summary>Ô trống trở lại — dùng khi bán hoặc khi công trình bị phá.</summary>
        public void Clear()
        {
            Occupant = null;
            OccupantData = null;
            UpgradeLevel = 0;
            FreeBuilt = false;
            ReleaseCell();
            Refresh();
        }

        void ReleaseCell()
        {
            if (claimedCell) GridManager.Instance?.Release(cell);
            claimedCell = false;
        }

        void Update()
        {
            // Lâu thuyền bắn sập công trình thì ô phải tự biết mà trống ra,
            // không thì nó khoá chỗ vĩnh viễn và người chơi không xây lại được.
            if (Occupant == null && OccupantData != null) Clear();

            if (holding == null) return;

            // Đang cầm: một công trình gần đó vừa sập hay vừa mọc thì ô này có
            // thể vừa mở ra hoặc vừa bị khoá — dò lại mỗi khung, rẻ.
            ApplyVisibility();

            if (beckon && state == PadState.Valid && highlight != null && block != null && highlight.enabled)
            {
                // Giờ thật: hướng dẫn vẫn phải gọi mời khi người chơi tạm dừng.
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
                highlight.GetPropertyBlock(block);
                block.SetColor(BaseColorId, Color.Lerp(validColor, beckonTint, pulse));
                highlight.SetPropertyBlock(block);
            }
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        bool beckon;

        /// <summary>
        /// Ô nhấp nháy mời bấm — hướng dẫn dùng để chỉ thẳng "bấm vào đây".
        /// Chỉ thấy được khi ô đang hiện, tức lúc người chơi đang cầm công trình.
        /// </summary>
        public bool Beckon
        {
            get => beckon;
            set
            {
                if (beckon == value) return;
                beckon = value;
                Refresh();
            }
        }

        public void SetState(PadState next)
        {
            if (state == next) return;
            state = next;
            Refresh();
        }

        /// <summary>Trả ô về trạng thái nghỉ, tuỳ theo đang có chủ hay chưa.</summary>
        public void ResetState() => SetState(IsFree ? PadState.Idle : PadState.Occupied);

        void Refresh()
        {
            ApplyVisibility();
            if (highlight == null || block == null) return;

            highlight.GetPropertyBlock(block);
            block.SetColor(BaseColorId, ColorFor(state));
            highlight.SetPropertyBlock(block);
        }

        /// <summary>Ô vuông chỉ hiện ở ô trống đặt được thứ đang cầm.</summary>
        void ApplyVisibility()
        {
            if (visuals == null) return;

            bool ring = IsFree && holding != null && AvailableFor(holding);

            for (int i = 0; i < visuals.Length; i++)
            {
                var r = visuals[i];
                if (r == null) continue;
                bool on = r == highlight ? ring : !IsFree;
                if (r.enabled != on) r.enabled = on;
            }
        }

        [Tooltip("Màu ô phục binh (cạnh lau sậy) khi đang cầm một tháp đặt được ở đó.")]
        [SerializeField] Color ambushColor = new(0.35f, 0.75f, 0.95f, 0.65f);

        Color ColorFor(PadState s) => s switch
        {
            PadState.Hover => hoverColor,
            PadState.Valid => AmbushFor(holding) ? ambushColor : validColor,
            PadState.Invalid => invalidColor,
            PadState.Occupied => occupiedColor,
            _ => IsFree ? idleColor : occupiedColor
        };

        /// <summary>
        /// Ô nằm dưới con trỏ, hoặc null. Ô đang ẩn (trống mà không đặt được
        /// thứ đang cầm) bị bỏ qua.
        ///
        /// Chiếu tia xuống MẶT PHẲNG NGANG ĐI QUA CHÍNH Ô ẤY, không phải mặt
        /// phẳng lưới ở y = 0: ô trên gò cao hơn lưới cả đơn vị, chiếu xuống
        /// y = 0 thì lệch `chiềuCao / tan(pitch)` — hạ camera xuống nhìn ngang
        /// là không bao giờ bấm trúng ô trên gò nữa. Mỗi ô một mặt phẳng riêng
        /// thì đúng ở mọi góc, và không cần collider hay layer nào.
        ///
        /// Riêng ô ĐÃ CÓ công trình thì thử trước bằng hộp bao của chính công
        /// trình (<see cref="PickVolume"/>): mặt phẳng chân ô chỉ bắt được phần
        /// chân, còn bấm vào thân hay đỉnh tháp khi camera thấp thì tia cắt đất
        /// ở tít phía sau. Trúng hộp bao thì thắng mọi cú trúng mặt phẳng, và
        /// giữa các hộp thì cái gần camera nhất thắng — tháp trước che tháp sau.
        /// </summary>
        public static BuildPad Under(Ray ray)
        {
            BuildPad best = null;
            float bestDistance = float.MaxValue;

            BuildPad bestBody = null;
            float bestBodyDistance = float.MaxValue;

            for (int i = 0; i < active.Count; i++)
            {
                var pad = active[i];
                if (pad == null || !pad.Pickable) continue;

                if (pad.Occupant != null &&
                    PickVolume.Raycast(pad.Occupant.transform, ray, out float along) &&
                    along < bestBodyDistance)
                {
                    bestBodyDistance = along;
                    bestBody = pad;
                }

                Vector3 centre = pad.transform.position;

                var plane = new Plane(Vector3.up, centre);
                if (!plane.Raycast(ray, out float enter)) continue;

                Vector3 flat = centre - ray.GetPoint(enter);
                flat.y = 0f;

                // Công trình to hơn ô: bấm vào thân tháp cũng phải trúng.
                float radius = pad.IsFree ? pad.pickRadius : Mathf.Max(pad.pickRadius, Footprint(pad.OccupantData));
                float distance = flat.sqrMagnitude;
                if (distance > radius * radius || distance >= bestDistance) continue;

                bestDistance = distance;
                best = pad;
            }

            return bestBody != null ? bestBody : best;
        }

        /// <summary>Trả mọi ô về trạng thái nghỉ. Gọi khi người chơi bỏ chọn.</summary>
        public static void ResetAll()
        {
            for (int i = 0; i < active.Count; i++)
                if (active[i] != null) active[i].ResetState();
        }

        void OnDrawGizmos()
        {
            // Vàng: ô rộng, nhận mọi loại. Xanh: ô chật, chỉ nhận chòi bắn.
            Gizmos.color = accepts == null || accepts.Length == 0
                ? new Color(0.95f, 0.75f, 0.30f, 0.6f)
                : new Color(0.55f, 0.85f, 0.55f, 0.6f);
            Gizmos.DrawWireCube(transform.position, new Vector3(3.8f, 0.05f, 3.8f));
        }
    }
}
