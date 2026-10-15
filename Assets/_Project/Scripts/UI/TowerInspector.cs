using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Bấm vào một công trình đã đặt để xem, nâng cấp hoặc bán.
    ///
    /// Đây là mảnh cuối của nhóm "viết xong nhưng không gọi tới được".
    /// Tower.TryUpgrade() có từ tuần 2 và dữ liệu có 12 bậc nâng cấp — 2 bậc
    /// cho mỗi tháp, kèm giá và chỉ số — nhưng chưa từng có gì gọi nó. Cả một
    /// trục chiều sâu của lối chơi nằm im. sellRefund cũng vậy: khai báo rồi
    /// bỏ đó, không có hàm bán nào trong dự án.
    ///
    /// Bấm trái chỉ thuộc về bảng này khi người chơi KHÔNG đang cầm tháp để
    /// đặt — nếu không thì hai chức năng giành nhau cùng một cú bấm.
    /// </summary>
    public sealed class TowerInspector : MonoBehaviour
    {
        [SerializeField] TowerPlacer placer;
        [SerializeField] Camera worldCamera;

        [Header("Thành phần")]
        [SerializeField] RectTransform panel;
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text statText;
        [SerializeField] Button upgradeButton;
        [SerializeField] TMP_Text upgradeText;
        [SerializeField] Button sellButton;
        [SerializeField] TMP_Text sellText;

        [Header("Vòng tầm")]
        [Tooltip("Màu vòng tầm bắn hiện khi chọn một tháp.")]
        [SerializeField] Color rangeColor = new(0.96f, 0.80f, 0.38f, 0.6f);
        [Tooltip("Màu vòng 'xông ra' quanh điểm tập kết khi chọn doanh trại.")]
        [SerializeField] Color engageColor = new(0.45f, 0.78f, 0.95f, 0.6f);
        [Min(0.02f)][SerializeField] float rangeRingWidth = 0.22f;

        BuildPad pad;
        IUpgradeable building;   // tháp bắn hoặc doanh trại
        TowerData data;
        GroundRing rangeRing;

        /// <summary>Bảng đang mở. Menu tạm dừng hỏi để nhường phím Esc.</summary>
        public bool IsBusy => panel != null && panel.gameObject.activeSelf;

        void Start()
        {
            if (placer == null) placer = Object.FindFirstObjectByType<TowerPlacer>();
            if (worldCamera == null) worldCamera = Camera.main;

            if (upgradeButton != null) upgradeButton.onClick.AddListener(Upgrade);
            if (sellButton != null) sellButton.onClick.AddListener(Sell);

            rangeRing = GroundRing.Create("Vong Tam Ban", null);
            rangeRing.SetDrape(true);

            Close();
        }

        void Update()
        {
            if (worldCamera == null) worldCamera = Camera.main;

            var mouse = Mouse.current;
            var keys = Keyboard.current;

            if (keys != null && keys.escapeKey.wasPressedThisFrame) Close();

            // Mục tiêu bị phá giữa chừng thì đóng bảng, đừng để treo thông tin
            // của một cái tháp không còn tồn tại.
            if ((pad == null || pad.IsFree) && panel != null && panel.gameObject.activeSelf) Close();

            // Cờ tập kết dời được trong lúc bảng mở — vòng phải đi theo.
            if (IsBusy) RefreshRange();

            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            // Vòng chọn công trình đang mở thì cú bấm thuộc về nó.
            if (PointerArbiter.MenuOpen) return;

            // Cú bấm đã có người nhận — chọn Ngô Quyền hoặc ra lệnh cho ông đi.
            // CommanderSelection chạy trước nhờ DefaultExecutionOrder âm.
            if (PointerArbiter.LeftClickConsumed) return;

            // Bấm vào chính bảng này thì bỏ qua, không thì mở bảng xong là đóng ngay.
            if (EventSystem.current != null
                && EventSystem.current.IsPointerOverGameObject()) return;

            Pick(mouse.position.ReadValue());
        }

        void Pick(Vector2 screen)
        {
            if (worldCamera == null) { Close(); return; }

            // Tra theo BỆ XÂY chứ không theo ô lưới: công trình nay chỉ mọc trên
            // bệ, và bệ biết chính xác cái gì đang đứng trên nó cùng bậc nâng cấp.
            var found = BuildPad.Under(worldCamera.ScreenPointToRay(screen));
            if (found == null || found.IsFree) { Close(); return; }

            pad = found;
            building = pad.Occupant != null ? pad.Occupant.GetComponent<IUpgradeable>() : null;
            data = pad.OccupantData;

            if (data == null) { Close(); return; }

            Open();
        }

        void Open()
        {
            if (panel != null) panel.gameObject.SetActive(true);
            Refresh();
        }

        void Close()
        {
            pad = null;
            building = null;
            data = null;
            if (panel != null) panel.gameObject.SetActive(false);
            if (rangeRing != null) rangeRing.Hide();
        }

        void Refresh()
        {
            if (data == null) return;

            int level = building != null ? building.UpgradeLevel : 0;
            if (nameText != null)
                nameText.text = (building != null ? building.DisplayName : data.displayName)
                              + (level > 0 ? "  ·  bậc " + level : "");

            if (statText != null)
                statText.text = building != null ? building.StatLine : data.description;

            RefreshUpgrade(level);
            RefreshSell(level);
            RefreshRange();
        }

        /// <summary>
        /// Vòng tầm trên mặt đất. Luật người chơi không nhìn thấy là luật họ phải
        /// đoán — nhất là tầm bắn, thứ quyết định đặt tháp ở bệ nào.
        /// Tháp bắn: tầm bắn quanh tháp (đổi theo nâng cấp, nên vẽ lại mỗi Refresh).
        /// Doanh trại: vùng "xông ra" quanh điểm tập kết — địch vào vòng này thì
        /// thuyền ta lao ra chặn.
        /// </summary>
        void RefreshRange()
        {
            if (rangeRing == null) return;

            // Nâng cấp kiểu đổi hình (cung → nỏ liên châu) huỷ công trình cũ: `is` không
            // bắt được đối tượng Unity đã huỷ, phải so == null.
            if (building is Object gone && gone == null) return;

            if (building is Tower tower)
            {
                rangeRing.SetFollow(tower.transform);
                rangeRing.Show(tower.RangeWorld, rangeRingWidth, rangeColor);
            }
            else if (building is Barracks barracks)
            {
                rangeRing.SetFollow(null);
                rangeRing.transform.position = barracks.RallyPoint;
                rangeRing.Show(barracks.EngageRadiusWorld, rangeRingWidth, engageColor);
            }
            else rangeRing.Hide();
        }

        void RefreshUpgrade(int level)
        {
            // Hết bậc thì ẩn hẳn nút thay vì để nút xám — nút xám khiến người
            // chơi đi tìm điều kiện mở khoá không tồn tại.
            var next = building?.NextUpgrade;
            bool can = next != null;

            if (upgradeButton != null) upgradeButton.gameObject.SetActive(can);
            if (!can)
            {
                if (upgradeText != null && building != null && upgradeButton != null)
                    upgradeText.text = "";
                return;
            }

            var economy = EconomySystem.Instance;
            bool afford = economy == null || economy.CanAfford(next.cost);

            if (upgradeText != null) upgradeText.text = next.label + "  " + next.cost;
            if (upgradeButton != null) upgradeButton.interactable = afford;
        }

        void RefreshSell(int level)
        {
            if (sellText == null) return;

            float spent = data.cost;
            if (data.upgrades != null)
                for (int i = 0; i < level && i < data.upgrades.Length; i++)
                    spent += data.upgrades[i].cost;

            sellText.text = "Bán  +" + Mathf.RoundToInt(spent * data.sellRefund);
        }

        void Upgrade()
        {
            if (building == null || placer == null || pad == null) return;

            // TowerPlacer lo tiền, ghi bậc lên bệ (bệ tính tiền hoàn khi bán), và
            // dựng lại tháp nếu bậc này đổi hình — nên phải cầm lại thứ nó trả về.
            var upgraded = placer.Upgrade(pad);
            if (upgraded == null) return;

            building = upgraded;
            Refresh();
        }

        void Sell()
        {
            if (placer == null || pad == null) return;

            placer.Sell(pad);
            Close();
        }
    }
}
