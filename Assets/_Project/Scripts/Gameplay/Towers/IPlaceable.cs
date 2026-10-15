using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Mọi thứ đặt được lên lưới. Tháp bắn, cọc và tháp hỗ trợ hành xử
    /// khác hẳn nhau, nên TowerPlacer chỉ biết tới giao diện này.
    /// </summary>
    public interface IPlaceable
    {
        void Initialize(TowerData data, Vector2Int cell);
    }
}
