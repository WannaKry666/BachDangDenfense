namespace BachDang.Gameplay
{
    /// <summary>
    /// Công trình nâng cấp được. Tháp bắn và doanh trại nâng cấp theo hai cách
    /// khác hẳn nhau (cộng hoả lực / thêm thuyền, dày máu), nên bảng thông tin
    /// và TowerPlacer chỉ biết tới giao diện này.
    /// </summary>
    public interface IUpgradeable
    {
        string DisplayName { get; }
        int UpgradeLevel { get; }

        /// <summary>Bậc kế tiếp, hoặc null nếu đã tối đa.</summary>
        TowerUpgrade NextUpgrade { get; }

        /// <summary>Áp bậc kế tiếp. Tiền do bên gọi lo.</summary>
        bool TryUpgrade();

        /// <summary>Một dòng chỉ số hiện tại cho bảng thông tin.</summary>
        string StatLine { get; }
    }
}
