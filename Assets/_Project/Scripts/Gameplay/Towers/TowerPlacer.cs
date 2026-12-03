using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Dựng và bán công trình. Thuần tuý là DỊCH VỤ — không giữ trạng thái,
    /// không đọc chuột, không có Update.
    ///
    /// Trước đây nó ôm cả việc chọn loại, rê xem trước và bắt phím: người chơi
    /// chọn loại ở panel đáy màn hình rồi đi tìm bệ nhận nó. Thứ tự ấy bắt họ
    /// quyết định trước khi biết mình có chỗ nào — và sinh ra đúng nỗi bực
    /// "sao tháp này không đặt được".
    ///
    /// Nay BuildRing (thanh xây) lo việc chọn: cầm một loại thì chỉ những bệ
    /// nhận loại ấy hiện lên, nên không còn bệ đỏ. Việc chọn thuộc về giao
    /// diện, việc dựng thuộc về đây, và hai thứ không còn dính vào nhau.
    /// </summary>
    public sealed class TowerPlacer : MonoBehaviour
    {
        /// <summary>
        /// Dựng một công trình lên bệ. Trả về false nếu không dựng được —
        /// bên gọi đã lọc sẵn, nên false ở đây nghĩa là có chuyện bất thường.
        ///
        /// Bọc trong try/catch, và đó là một quyết định chứ không phải sự lười:
        /// hàm này khởi tạo một prefab do người thiết kế gán, nên nó là ranh giới
        /// giữa code và DỮ LIỆU. Một prefab thiếu component, một trường bỏ trống,
        /// một Awake() ném lỗi — bất cứ thứ nào trong đó cũng làm hỏng cả lượt
        /// dựng, và nếu không bắt thì lỗi lan ra ngoài làm chết cả giao diện gọi nó.
        ///
        /// Bắt ở đây thì hỏng một lần dựng chứ không hỏng cả ván, thông báo nói
        /// thẳng loại nào hỏng — thứ stack trace trần của Unity không nói — và
        /// tiền đã trừ được hoàn lại.
        /// </summary>
        /// <summary>Trận đã phân thắng thua: thôi xây, nâng, bán — kể cả khi màn tổng kết không che chuột.</summary>
        static bool MatchOver
        {
            get
            {
                var d = MatchDirector.Instance;
                return d != null && d.IsOver;
            }
        }

        public bool Build(BuildPad pad, TowerData data) => Build(pad, data, false);

        /// <param name="free">Không trừ quân lương (doanh trại tặng đầu trận); ô ghi FreeBuilt để bán không hoàn giá gốc.</param>
        public bool Build(BuildPad pad, TowerData data, bool free)
        {
            if (pad == null || data == null || !pad.IsFree || MatchOver) return false;

            if (!pad.AvailableFor(data))
            {
                Debug.LogWarning($"[TowerPlacer] Ô này không dựng được {data.displayName} "
                               + "(sai loại hoặc quá sát công trình khác).", pad);
                return false;
            }

            if (data.prefab == null)
            {
                Debug.LogWarning($"[TowerPlacer] {data.displayName} chưa gán prefab.", data);
                return false;
            }

            bool ambush = pad.AmbushFor(data);
            int price = free ? 0 : data.Price(data.cost, ambush);

            var economy = EconomySystem.Instance;
            if (economy != null && price > 0 && !economy.TrySpend(price)) return false;

            GameObject instance = null;

            try
            {
                instance = Instantiate(data.prefab, pad.AnchorPosition, pad.transform.rotation);

                var placeable = instance.GetComponent<IPlaceable>() ?? AddBehaviourFor(instance, data);
                if (placeable == null)
                    throw new System.InvalidOperationException(
                        "không gắn được component điều khiển cho loại " + data.kind);

                placeable.Initialize(data, pad.Cell);
                // Phục binh lau sậy: nấp tới khi triều rút (MatchDirector ra hiệu lệnh).
                if (ambush && placeable is Tower tower)
                {
                    tower.MakeAmbush();
                    // Dựng muộn, khi hiệu lệnh phục kích đã phát: vào trận là phục kích luôn.
                    var director = MatchDirector.Instance;
                    if (director != null && director.AmbushSignalled) tower.RevealAmbush(0f);
                }
                pad.Place(instance, data);
                pad.FreeBuilt = free;
                GameAudio.Play(Sfx.TowerBuild);
                BuildPop.Play(instance);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[TowerPlacer] Dựng {data.displayName} "
                             + $"({data.kind}, prefab {data.prefab.name}) hỏng: {e}", data);

                if (instance != null) Destroy(instance);
                economy?.Refund(price);
                pad.ResetState();
                return false;
            }
        }

        /// <summary>
        /// Nâng tháp trên bệ lên bậc kế tiếp, trừ tiền. Bậc nào có hình mới
        /// (<see cref="TowerUpgrade.model"/>) thì dựng lại tháp từ prefab mới tại
        /// chỗ — Cung thủ hoá thành Nỏ liên châu — trả lại đủ các bậc đã mua và
        /// giữ nguyên phần máu đã mất. Trả về công trình sau nâng cấp, hoặc null.
        /// </summary>
        public IUpgradeable Upgrade(BuildPad pad)
        {
            if (pad == null || pad.Occupant == null || MatchOver) return null;
            var target = pad.Occupant.GetComponent<IUpgradeable>();
            var next = target?.NextUpgrade;
            if (next == null) return null;

            var tower = target as Tower;
            bool ambush = tower != null && tower.IsAmbush;
            int price = pad.OccupantData != null ? pad.OccupantData.Price(next.cost, ambush) : next.cost;

            var economy = EconomySystem.Instance;
            if (economy != null && !economy.TrySpend(price)) return null;
            if (next.model == null || tower == null)
            {
                target.TryUpgrade();
                pad.UpgradeLevel = target.UpgradeLevel;
                GameAudio.Play(Sfx.TowerUpgrade);
                BuildPop.Play(pad.Occupant);
                return target;
            }

            // Đổi hình: cùng ranh giới dữ liệu như Build(), nên cùng cách bọc.
            var data = pad.OccupantData;
            int level = tower.UpgradeLevel + 1;
            var oldHealth = pad.Occupant.GetComponent<Health>();
            float health = oldHealth != null ? oldHealth.Normalized : 1f;
            GameObject instance = null;

            try
            {
                instance = Instantiate(next.model, pad.AnchorPosition, pad.transform.rotation);
                var fresh = instance.GetComponent<Tower>();
                if (fresh == null) fresh = instance.AddComponent<Tower>();

                fresh.Initialize(data, pad.Cell);
                fresh.RestoreUpgrades(level);
                // Đổi hình vẫn giữ phục binh — và giữ cả trạng thái đã phục kích.
                if (ambush)
                {
                    fresh.MakeAmbush();
                    if (tower.AmbushStruck) fresh.RevealAmbush(0f);
                }

                var newHealth = instance.GetComponent<Health>();
                if (newHealth != null) newHealth.SetNormalized(health);

                var old = pad.Occupant;
                bool free = pad.FreeBuilt;   // Place() xoá cờ tặng — đổi hình không phải xây mới
                pad.Place(instance, data);
                pad.FreeBuilt = free;
                pad.UpgradeLevel = fresh.UpgradeLevel;
                Destroy(old);
                GameAudio.Play(Sfx.TowerUpgrade);
                BuildPop.Play(instance);
                return fresh;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[TowerPlacer] Nâng {data.displayName} lên \"{next.label}\" "
                             + $"(prefab {next.model.name}) hỏng: {e}", data);

                if (instance != null) Destroy(instance);
                economy?.Refund(price);
                return null;
            }
        }

        /// <summary>
        /// Bán một công trình: trả lại quân lương theo tỷ lệ hoàn, nhả bệ rồi huỷ.
        /// </summary>
        public int Sell(BuildPad pad)
        {
            if (pad == null || pad.IsFree || pad.OccupantData == null || MatchOver) return 0;

            var data = pad.OccupantData;

            // Hoàn cả tiền nâng cấp đã bỏ ra, cùng một tỷ lệ. Không hoàn thì
            // nâng cấp thành cái bẫy: lỡ xây nhầm chỗ là mất trắng.
            var builtTower = pad.Occupant != null ? pad.Occupant.GetComponent<Tower>() : null;
            bool ambush = builtTower != null && builtTower.IsAmbush;
            // Công trình được tặng: chỉ hoàn phần nâng cấp, không hoàn giá gốc chưa từng trả.
            float spent = pad.FreeBuilt ? 0f : data.Price(data.cost, ambush);
            if (data.upgrades != null)
                for (int i = 0; i < pad.UpgradeLevel && i < data.upgrades.Length; i++)
                    spent += data.Price(data.upgrades[i].cost, ambush);

            int refund = Mathf.RoundToInt(spent * data.sellRefund);
            EconomySystem.Instance?.Refund(refund);

            var structure = pad.Occupant;
            pad.Clear();
            if (structure != null) Destroy(structure);
            GameAudio.Play(Sfx.TowerSell);

            return refund;
        }

        /// <summary>Prefab thiếu component thì gắn theo loại công trình.</summary>
        static IPlaceable AddBehaviourFor(GameObject instance, TowerData data) => data.kind switch
        {
            TowerKind.Barracks => instance.AddComponent<Barracks>(),
            _                  => instance.AddComponent<Tower>()
        };
    }
}
