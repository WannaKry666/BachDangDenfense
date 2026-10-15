using System.Collections.Generic;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Danh sách địch đang sống. Tháp hỏi ở đây thay vì quét Physics mỗi khung hình.
    /// </summary>
    public static class EnemyRegistry
    {
        static readonly List<EnemyShip> active = new();

        public static IReadOnlyList<EnemyShip> Active => active;

        public static void Register(EnemyShip ship)
        {
            if (!active.Contains(ship)) active.Add(ship);
        }

        public static void Unregister(EnemyShip ship) => active.Remove(ship);

        public static void Clear() => active.Clear();
    }
}
