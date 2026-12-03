using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Doanh trại — căn cứ duy nhất không gây sát thương đáng kể.
    ///
    /// Đặt trên bờ, thả THUỶ QUÂN xuống sông áp mạn chặn thuyền địch.
    ///
    /// Con số phải canh kỹ nhất trong cả hệ thống là HIỆU SUẤT CHẶN: quân ta
    /// sống được bao lâu chia cho thời gian thả lại. Nếu ba chiếc chặn được ba
    /// con thuyền mãi mãi thì game vỡ. Đường cong leo thang của EnemyData.meleeDps
    /// là thứ giữ cho điều đó không xảy ra: trước Lâu thuyền (25 dps) quân ta
    /// chỉ trụ 3,6 giây trong khi phải chờ 12 giây mới có lại, tức dưới 25%.
    /// </summary>
    public sealed class Barracks : MonoBehaviour, IPlaceable, IUpgradeable
    {
        [SerializeField] TowerData data;

        [Header("Quân")]
        [SerializeField] AlliedUnit unitPrefab;
        [Min(1)] public int unitCount = 3;
        [Min(1f)] public float respawnSeconds = 12f;

        [Header("Tầm")]
        [Tooltip("Địch vào trong bấy nhiêu ô quanh điểm tập kết thì quân ta xông ra.")]
        [Min(0.5f)] public float engageRadiusInCells = 2f;

        [Tooltip("Dây xích: quân ta không đuổi xa điểm tập kết quá bấy nhiêu ô. " +
                 "Xích ngắn giữ cho đường đi thẳng không bao giờ cắt qua bờ.")]
        [Min(1f)] public float leashInCells = 3f;

        [Tooltip("Hai chiếc cạnh nhau cách nhau bấy nhiêu đơn vị khi dàn hàng ngang. " +
                 "Thuyền rộng 1,5 nên để dưới 2 là chúng chồng mạn vào nhau.")]
        [Min(0.5f)] public float formationSpacing = 2.4f;

        [Tooltip("Điểm tập kết đặt được xa doanh trại tối đa bấy nhiêu ô.")]
        [Min(1f)] public float rallyRangeInCells = 4f;

        [Header("Hiển thị")]
        [Tooltip("Cờ hiệu hiện ở điểm tập kết. Có thể bỏ trống.")]
        [SerializeField] Transform rallyMarker;

        readonly List<AlliedUnit> units = new();
        readonly List<float> respawnTimers = new();

        Vector2Int cell;
        Vector3 rallyPoint;
        bool rallySet;

        public TowerData Data => data;
        public Vector2Int Cell => cell;

        // ---- nâng cấp: thêm thuyền, dày máu ----

        int upgradeLevel;
        float bonusUnitHealth;

        public int UpgradeLevel => upgradeLevel;
        public string DisplayName => data != null ? data.displayName : name;

        /// <summary>Máu tối đa của mỗi thuyền sau nâng cấp.</summary>
        public float UnitMaxHealth
        {
            get
            {
                var h = unitPrefab != null ? unitPrefab.GetComponent<Health>() : null;
                return (h != null ? h.MaxHealth : 0f) + bonusUnitHealth;
            }
        }

        public string StatLine =>
            unitCount + " thuyền   ·   " + Mathf.RoundToInt(UnitMaxHealth) + " máu mỗi thuyền";

        public TowerUpgrade NextUpgrade =>
            data != null && data.upgrades != null && upgradeLevel < data.upgrades.Length
                ? data.upgrades[upgradeLevel]
                : null;

        public bool TryUpgrade()
        {
            var next = NextUpgrade;
            if (next == null) return false;

            if (next.unitHealthBonus > 0f)
            {
                bonusUnitHealth += next.unitHealthBonus;
                // Cả những chiếc đang ở ngoài sông: người chơi vừa trả tiền, phải
                // thấy thanh máu dài ra ngay chứ không chờ chúng chết rồi thả lại.
                foreach (var unit in units)
                    if (unit != null && unit.Health != null) unit.Health.SetMaxHealth(UnitMaxHealth);
            }

            if (next.extraUnits > 0)
            {
                unitCount += next.extraUnits;

                // Đội hình hàng ngang căn giữa theo SỐ thuyền, nên thêm một chiếc
                // là mọi chỗ canh đều dịch. Restation chứ không OrderTo: chiếc
                // đang cặp mạn giữ nguyên trận, xong việc mới về chỗ mới.
                var stations = Stations(RallyPoint);
                for (int i = 0; i < units.Count; i++)
                    if (units[i] != null && i < stations.Count) units[i].Restation(stations[i]);

                for (int i = unitCount - next.extraUnits; i < unitCount; i++)
                {
                    respawnTimers.Add(0f);
                    Spawn(i);
                }
            }

            upgradeLevel++;
            return true;
        }

        float CellSize => GridManager.Instance != null ? GridManager.Instance.CellSize : 1f;

        WaveRunner runner;

        /// <summary>Tìm WaveRunner một lần — GuardFacing chạy mỗi lần sinh quân.</summary>
        WaveRunner Runner => runner != null ? runner : runner = Object.FindFirstObjectByType<WaveRunner>();

        /// <summary>Prefab thuyền của doanh trại — đội Tổng phản công mượn khi chưa gán prefab riêng.</summary>
        public AlliedUnit UnitPrefab => unitPrefab;

        public float EngageRadiusWorld => engageRadiusInCells * CellSize;
        public float LeashWorld => leashInCells * CellSize;
        public float RallyRangeWorld => rallyRangeInCells * CellSize;

        /// <summary>
        /// Nửa bề rộng hàng ngang: từ tâm tới chiếc ở rìa. Bán kính xông ra và dây
        /// xích tính quanh chỗ canh của TỪNG chiếc, nên phải cộng thêm khoảng này —
        /// không thì chiếc ở rìa không thấy con địch đồng đội đang vây ngay giữa hàng.
        /// </summary>
        public float FormationSpread => formationSpacing * Mathf.Max(0, unitCount - 1) * 0.5f;

        public Vector3 RallyPoint => rallySet ? rallyPoint : DefaultRally();

        /// <summary>Start đã chạy và đã thả quân chưa. Dùng để chẩn đoán.</summary>
        public bool HasDeployed => units.Count > 0;

        public void Initialize(TowerData towerData, Vector2Int gridCell)
        {
            data = towerData;
            cell = gridCell;
        }

        void Start()
        {
            var grid = GridManager.Instance;
            if (grid != null && cell == Vector2Int.zero)
                cell = grid.WorldToCell(transform.position);

            for (int i = 0; i < unitCount; i++)
            {
                respawnTimers.Add(0f);
                if (!DeferInitialSpawn) Spawn(i);
            }

            // Doanh trại không thả được quân nào là hỏng câm: công trình vẫn
            // đứng đó, vẫn tốn tiền, mà chẳng chặn ai. Phải kêu lên.
            if (units.Count == 0 && !DeferInitialSpawn)
                Debug.LogWarning($"[Barracks] {name} không thả được quân nào — "
                               + "kiểm tra trường unitPrefab.", this);

            RefreshMarker();
        }

        /// <summary>
        /// Bán (hay mất) doanh trại: thuyền của nó rút theo. Bản trước thuyền ở lại mãi,
        /// mất chủ nên không chọn, không xích được — xây-bán liên tục là gom thuyền miễn phí.
        /// </summary>
        void OnDestroy()
        {
            for (int i = 0; i < units.Count; i++)
                if (units[i] != null) Destroy(units[i].gameObject);
            units.Clear();
        }

        /// <summary>
        /// Điểm tập kết mặc định: chỗ gần nhất TRÊN MỘT LUỒNG THUYỀN.
        ///
        /// Bản đầu chọn "ô nước gần nhất", và chơi thử cho thấy nó hỏng nặng:
        /// xây ba doanh trại thay vì ba tháp làm người chơi mất thêm 14 lá cờ.
        /// Lý do là quân ta ngồi ở một khúc sông chẳng ai đi qua — lòng sông
        /// rộng tới 21 đơn vị, còn thuyền thì chỉ chạy trên bốn làn hẹp.
        /// Chặn nước trống thì chặn được ai.
        ///
        /// Ngắm vào chính cái luồng mới là mặc định tử tế. Người chơi vẫn dời
        /// được cờ hiệu, nhưng cái doanh trại đầu tiên của họ phải có tác dụng
        /// ngay — chứ không phải chờ họ tự đoán ra là nó đang đứng nhầm chỗ.
        /// </summary>
        Vector3 DefaultRally()
        {
            if (TryNearestLanePoint(out Vector3 onLane)) return onLane;

            return NearestTile(TileType.River);
        }

        /// <summary>
        /// Điểm gần nhất trên bất kỳ luồng thuyền nào, trong tầm đặt cờ hiệu.
        /// Lấy mẫu dọc spline — rẻ, và chỉ chạy một lần lúc dựng doanh trại.
        /// </summary>
        bool TryNearestLanePoint(out Vector3 point)
        {
            point = default;

            var runner = Runner;
            if (runner == null) return false;

            Vector3 here = transform.position;
            float best = RallyRangeWorld * RallyRangeWorld;
            bool found = false;

            for (int lane = 0; lane < runner.RiverRouteCount; lane++)
            {
                var route = runner.PickRiverRoute(lane);
                if (route == null) break;

                const int Samples = 60;
                for (int i = 0; i <= Samples; i++)
                {
                    Vector3 sample = route.EvaluatePosition(i / (float)Samples);
                    sample.y = here.y;

                    float d = (sample - here).sqrMagnitude;
                    if (d >= best) continue;

                    best = d;
                    point = sample;
                    found = true;
                }
            }

            return found;
        }

        Vector3 NearestTile(TileType want)
        {
            var grid = GridManager.Instance;
            if (grid == null) return transform.position;

            for (int radius = 1; radius <= Mathf.CeilToInt(rallyRangeInCells); radius++)
            for (int dx = -radius; dx <= radius; dx++)
            for (int dy = -radius; dy <= radius; dy++)
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != radius) continue;

                var c = cell + new Vector2Int(dx, dy);
                if (grid.GetTile(c) == want) return grid.CellToWorld(c);
            }

            return transform.position;
        }

        /// <summary>
        /// Đặt điểm tập kết. Trả về false nếu quá xa hoặc sai loại ô —
        /// bên gọi dùng để báo cho người chơi biết vì sao không được.
        /// </summary>
        public bool TrySetRally(Vector3 point)
        {
            Vector3 flat = point - transform.position;
            flat.y = 0f;
            if (flat.magnitude > RallyRangeWorld) return false;

            var grid = GridManager.Instance;
            if (grid != null && grid.GetTile(grid.WorldToCell(point)) != TileType.River)
                return false;

            rallyPoint = point;
            rallySet = true;

            var stations = Stations(RallyPoint);

            for (int i = 0; i < units.Count; i++)
                if (units[i] != null && i < stations.Count) units[i].Restation(stations[i]);

            RefreshMarker();
            return true;
        }

        /// <summary>Dàn quân thành hàng ngang quanh điểm tập kết, khỏi chồng lên nhau.</summary>
        /// <summary>
        /// Hướng thuỷ quân nhìn khi đứng chờ: NGƯỢC DÒNG, về phía địch sẽ tới.
        ///
        /// Thuyền địch chạy từ cửa sông (tiến độ 0) về phòng tuyến (tiến độ 1),
        /// nên hướng canh là tiếp tuyến của luồng ĐẢO NGƯỢC.
        ///
        /// Không có cái này thì thuyền ta sinh ra với Quaternion.identity — tức
        /// mũi chỉ về trục Z thế giới, chẳng liên quan gì tới dòng sông — và cả
        /// đội đỗ quay ngang giữa dòng như vừa bị bỏ lại.
        /// </summary>
        public Vector3 GuardFacing(Vector3 at)
        {
            var runner = Runner;
            if (runner == null) return Vector3.forward;

            Vector3 best = Vector3.forward;
            float bestDistance = float.PositiveInfinity;

            for (int lane = 0; lane < runner.RiverRouteCount; lane++)
            {
                var route = runner.PickRiverRoute(lane);
                if (route == null) break;

                const int Samples = 60;
                for (int i = 0; i <= Samples; i++)
                {
                    float t = i / (float)Samples;
                    Vector3 sample = route.EvaluatePosition(t);
                    sample.y = at.y;

                    float d = (sample - at).sqrMagnitude;
                    if (d >= bestDistance) continue;

                    bestDistance = d;
                    Vector3 tangent = route.EvaluateTangent(t);
                    tangent.y = 0f;

                    if (tangent.sqrMagnitude > 0.0001f) best = -tangent.normalized;
                }
            }

            return best;
        }

        /// <summary>
        /// Chỗ đứng của chiếc thứ `index` quanh một điểm, dàn HÀNG NGANG.
        ///
        /// Lệch sang bên theo hướng canh chứ không theo trục Z thế giới. Bản đầu
        /// dùng trục Z, nên ở khúc sông chảy ngang thì ba chiếc xếp thành hàng
        /// DỌC chắn nhau, còn chỗ sông chảy dọc thì lại thành hàng ngang — cùng
        /// một đoạn mã cho ra hai đội hình khác hẳn nhau tuỳ khúc sông.
        /// </summary>
        Vector3 FormationOffset(int index, Vector3 facing)
        {
            if (unitCount <= 1) return Vector3.zero;

            Vector3 side = Vector3.Cross(Vector3.up, facing);
            if (side.sqrMagnitude < 0.0001f) side = Vector3.right;

            return side.normalized * ((index - (unitCount - 1) * 0.5f) * formationSpacing);
        }

        Vector3 StationFor(int index)
        {
            var stations = Stations(RallyPoint);
            return index < stations.Count ? stations[index] : RallyPoint;
        }

        Vector3? launchPoint;

        /// <summary>
        /// Chỗ hạ thuỷ: ô nước gần doanh trại nhất. Thuyền mới xuất hiện ở đây rồi
        /// chèo ra điểm tập kết, thay vì hiện ra ngay tại chỗ canh — người chơi
        /// phải thấy được lính mới từ đâu tới. Doanh trại không dời, nên tính một lần.
        /// </summary>
        public Vector3 LaunchPoint
        {
            get
            {
                if (launchPoint.HasValue) return launchPoint.Value;
                Vector3 here = transform.position;
                Vector3 best = RallyPoint;
                float bestD = float.MaxValue;
                for (float r = 0.5f; r <= 12f; r += 0.5f)
                {
                    for (int k = 0; k < 24; k++)
                    {
                        float a = k / 24f * Mathf.PI * 2f;
                        Vector3 p = here + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                        if (!WaterPathfinder.IsWater(p)) continue;
                        // Lùi ra xa bờ thêm một chút để thân thuyền không lẹm vào đất.
                        Vector3 inward = p + (p - here).normalized * 0.75f;
                        if (!WaterPathfinder.IsWater(inward)) continue;
                        float d = (p - here).sqrMagnitude;
                        if (d < bestD) { bestD = d; best = inward; }
                    }
                    if (bestD < float.MaxValue) break;
                }
                launchPoint = best;
                // Không có nước trong 12 đơn vị: thuyền sẽ hạ thuỷ ở điểm tập kết, xa doanh
                // trại — người chơi dễ tưởng là không sinh thuyền. Kêu lên để biết ô nào.
                if (bestD == float.MaxValue)
                    Debug.LogWarning($"[Barracks] {name} không có nước trong 12 đơn vị — thuyền hạ thuỷ ở điểm tập kết {best}.", this);
                return best;
            }
        }

        /// <summary>Hai chỗ canh gần nhau tối thiểu bấy nhiêu — thân rộng ~1,5.</summary>
        const float MinStationGap = 1.8f;

        /// <summary>
        /// Chỗ canh cho CẢ ĐỘI quanh <paramref name="centre"/>, tính cùng lúc.
        /// Tính riêng từng chiếc thì mỗi chiếc không biết chỗ của đồng đội, và ở
        /// khúc sông hẹp hai chiếc bị kéo vào cùng một chỗ (đo được: 5 cặp cách
        /// nhau dưới 1,5 trên 20 doanh trại). Mỗi chỗ phải là ô nước và cách mọi
        /// chỗ đã xếp ít nhất <see cref="MinStationGap"/>.
        /// </summary>
        List<Vector3> Stations(Vector3 centre)
        {
            Vector3 facing = GuardFacing(centre);
            var chosen = new List<Vector3>(unitCount);

            for (int i = 0; i < unitCount; i++)
            {
                Vector3 ideal = OnWater(centre, FormationOffset(i, facing));
                chosen.Add(FreeWaterSpot(ideal, chosen) ?? ideal);
            }
            return chosen;
        }

        /// <summary>Điểm nước gần <paramref name="ideal"/> nhất, đủ xa mọi chỗ đã xếp. Null nếu không có.</summary>
        static Vector3? FreeWaterSpot(Vector3 ideal, List<Vector3> taken)
        {
            if (IsFreeWater(ideal, taken)) return ideal;

            for (float r = 0.5f; r <= 4f; r += 0.5f)
            {
                Vector3? best = null;
                float bestD = float.MaxValue;
                for (int k = 0; k < 16; k++)
                {
                    float a = k / 16f * Mathf.PI * 2f;
                    Vector3 p = ideal + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (!IsFreeWater(p, taken)) continue;
                    float d = (p - ideal).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = p; }
                }
                if (best.HasValue) return best;
            }
            return null;
        }

        static bool IsFreeWater(Vector3 p, List<Vector3> taken)
        {
            if (!WaterPathfinder.IsWater(p)) return false;
            foreach (var t in taken)
            {
                Vector3 d = p - t; d.y = 0f;
                if (d.magnitude < MinStationGap) return false;
            }
            return true;
        }

        /// <summary>
        /// Chỗ canh phải là ô NƯỚC. Hàng ngang dàn vuông góc dòng chảy — tức thẳng
        /// về phía hai bờ — nên điểm tập kết sát bờ là chiếc ở rìa rơi lên cạn
        /// (đo được: thuyền 1 đứng trên đất). Kéo dần về tâm đội hình tới khi gặp
        /// nước.
        ///
        /// Kéo thẳng về tâm thì dồn các chiếc vào nhau (đo được: hai chiếc cách
        /// nhau 1,2 trong khi thân rộng 1,5). Nên trước khi kéo, thử quay chỗ ấy
        /// 90° — đứng DỌC theo dòng thay vì ngang dòng, lòng sông dài hơn rộng.
        /// </summary>
        static Vector3 OnWater(Vector3 centre, Vector3 offset)
        {
            if (WaterPathfinder.IsWater(centre + offset)) return centre + offset;

            // Quay theo MỘT chiều cố định: hai chiếc ở hai rìa có offset ngược dấu
            // nên quay xong vẫn ngược dấu — không bao giờ trùng chỗ nhau.
            Vector3 along = new Vector3(offset.z, 0f, -offset.x);
            if (WaterPathfinder.IsWater(centre + along)) return centre + along;

            for (int i = 9; i >= 0; i--)
            {
                Vector3 p = centre + offset * (i / 10f);
                if (WaterPathfinder.IsWater(p)) return p;
            }
            return centre;
        }

        /// <summary>Danh sách quân đang sống của doanh trại này.</summary>
        public IReadOnlyList<AlliedUnit> Units => units;

        /// <summary>Người chơi đang chọn cả nhóm này.</summary>
        public bool SquadSelected { get; private set; }

        /// <summary>
        /// Bật/tắt vòng sáng cho CẢ NHÓM.
        ///
        /// Nhớ trạng thái trên doanh trại chứ không chỉ trên từng chiếc: chiếc
        /// mới thả ra sau đó cũng phải sáng lên, nếu không thì người chơi thấy
        /// nhóm mình đang chọn tự rụng dần từng chiếc một.
        /// </summary>
        public void SetSquadSelected(bool selected)
        {
            SquadSelected = selected;

            for (int i = 0; i < units.Count; i++)
                if (units[i] != null) units[i].SetSelected(selected);
        }

        /// <summary>
        /// Sai CẢ NHÓM tới một chỗ, giữ nguyên đội hình hàng ngang.
        ///
        /// Tính hướng canh một lần rồi dùng chung: GuardFacing quét 480 điểm trên
        /// các luồng, gọi lại cho từng chiếc là làm cùng một việc ba lần cho ba
        /// kết quả gần như y hệt.
        /// </summary>
        public void OrderSquad(Vector3 point)
        {
            var stations = Stations(point);
            for (int i = 0; i < units.Count; i++)
                if (units[i] != null) units[i].OrderTo(i < stations.Count ? stations[i] : point);
        }

        /// <summary>
        /// Đặt TRƯỚC Start: khoan thả lứa thuyền đầu — doanh trại tặng sẵn chờ ba thuyền
        /// nhẹ khiêu chiến về nhập (AdoptAt), chỗ nào không ai về thì ReleaseDeferred thả.
        /// </summary>
        public bool DeferInitialSpawn { get; set; }

        /// <summary>Số chỗ thuyền của doanh trại.</summary>
        public int SlotCount => unitCount;

        /// <summary>Một thuyền từ ngoài về nhập doanh trại vào chỗ <paramref name="slot"/>: hạ thủy ngay tại <paramref name="at"/> rồi tự chèo về vị trí.</summary>
        public AlliedUnit AdoptAt(Vector3 at, int slot)
        {
            if (slot < 0 || slot >= unitCount) return null;
            while (units.Count <= slot) units.Add(null);
            if (units[slot] != null) return units[slot];
            Spawn(slot, at);
            return units[slot];
        }

        /// <summary>Thả những chỗ còn trống của lứa đầu (thuyền khiêu chiến không về đủ).</summary>
        public void ReleaseDeferred()
        {
            if (!DeferInitialSpawn) return;
            // Scene đang đóng (LureCinematic.OnDestroy gọi tới): sinh thuyền lúc này là
            // để lại vật mồ côi sau khi scene đã dỡ.
            if (!gameObject.scene.isLoaded) return;
            DeferInitialSpawn = false;
            for (int i = 0; i < unitCount; i++)
                if (i >= units.Count || units[i] == null) Spawn(i);
        }

        void Spawn(int index) => Spawn(index, null);

        void Spawn(int index, Vector3? launchAt)
        {
            if (unitPrefab == null) return;

            while (units.Count <= index) units.Add(null);

            Vector3 at = StationFor(index);
            Vector3 launch = launchAt ?? LaunchPoint;
            var unit = Instantiate(unitPrefab, launch, Quaternion.LookRotation(GuardFacing(at), Vector3.up));
            unit.name = (data != null ? data.displayName : "Quan ta") + " " + (index + 1);
            unit.Deploy(this, at, launch);
            if (bonusUnitHealth > 0f && unit.Health != null)
            {
                unit.Health.SetMaxHealth(UnitMaxHealth);
                unit.Health.ResetHealth();
            }

            unit.SetSelected(SquadSelected);
            units[index] = unit;
        }

        /// <summary>Quân ta tử trận — đặt đồng hồ thả lại.</summary>
        public void ReportLost(AlliedUnit unit)
        {
            int index = units.IndexOf(unit);
            if (index < 0) return;

            units[index] = null;
            respawnTimers[index] = respawnSeconds;
        }

        void Update()
        {
            for (int i = 0; i < respawnTimers.Count; i++)
            {
                if (respawnTimers[i] <= 0f) continue;

                respawnTimers[i] -= Time.deltaTime;
                if (respawnTimers[i] <= 0f) Spawn(i);
            }
        }

        void RefreshMarker()
        {
            if (rallyMarker == null) return;
            rallyMarker.position = RallyPoint;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.28f, 0.58f, 0.72f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, RallyRangeWorld);

            Gizmos.color = new Color(0.86f, 0.72f, 0.30f, 0.7f);
            Gizmos.DrawWireSphere(RallyPoint, EngageRadiusWorld);
        }
    }
}
