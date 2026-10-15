using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>Nơi người chơi chỉ khi ra quân lệnh.</summary>
    public readonly struct AbilityContext
    {
        public readonly Vector3 Point;
        public readonly Vector2Int Cell;
        public readonly bool HasCell;

        public AbilityContext(Vector3 point, Vector2Int cell, bool hasCell)
        {
            Point = point;
            Cell = cell;
            HasCell = hasCell;
        }
    }
}
