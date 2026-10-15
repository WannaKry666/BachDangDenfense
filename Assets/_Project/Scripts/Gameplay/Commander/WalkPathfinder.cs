using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Tìm đường cho người đi bộ (Ngô Quyền) quanh cồn đá và bệ xây.
    ///
    /// Trước đây ông chỉ đi thẳng tới đích, vướng thì trượt dọc mép, kẹt hẳn
    /// thì đứng lại — người chơi phải tự bấm từng chặng vòng qua đá. Nay dùng
    /// A* của <see cref="GridPathfinder"/>, cùng luật "đi được" với
    /// CommanderMotor: loại ô đi được (GridManager) và không vướng WalkMask.
    /// </summary>
    public static class WalkPathfinder
    {
        /// <summary>Cạnh một nút, đơn vị thế giới.</summary>
        public const float Step = GridPathfinder.Step;

        static readonly GridPathfinder Grid = new(Walkable);

        public static bool TryFind(Vector3 from, Vector3 to, List<Vector3> path) => Grid.TryFind(from, to, path);

        /// <summary>Đường thẳng giữa hai điểm có đi được hết không.</summary>
        public static bool Clear(Vector3 a, Vector3 b) => Grid.Clear(a, b);

        static bool Walkable(Vector3 world)
        {
            if (WalkMask.Blocks(world)) return false;
            var grid = GridManager.Instance;
            return grid == null || grid.IsWalkable(grid.WorldToCell(world));
        }
    }
}
