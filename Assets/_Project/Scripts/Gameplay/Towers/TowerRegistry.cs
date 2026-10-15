using System.Collections.Generic;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Danh sách tháp đang hoạt động. Hào quang và quân lệnh hỏi ở đây thay vì
    /// quét toàn scene mỗi khung hình.
    /// </summary>
    public static class TowerRegistry
    {
        static readonly List<Tower> active = new();

        public static IReadOnlyList<Tower> Active => active;

        public static void Register(Tower tower)
        {
            if (!active.Contains(tower)) active.Add(tower);
        }

        public static void Unregister(Tower tower) => active.Remove(tower);

        public static void Clear() => active.Clear();
    }
}
