using System.Collections.Generic;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Sổ đăng ký quân ta. Gương của EnemyRegistry — cùng một lý do tồn tại:
    /// quét một danh sách rẻ hơn nhiều so với FindObjectsByType mỗi khung hình.
    /// </summary>
    public static class AllyRegistry
    {
        static readonly List<AlliedUnit> active = new();

        public static IReadOnlyList<AlliedUnit> Active => active;

        public static void Register(AlliedUnit unit)
        {
            if (unit != null && !active.Contains(unit)) active.Add(unit);
        }

        public static void Unregister(AlliedUnit unit) => active.Remove(unit);
    }
}
