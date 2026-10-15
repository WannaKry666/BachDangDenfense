using System;
using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// A* trên một lưới mịn <see cref="Step"/> đơn vị phủ cả bản đồ, với luật
    /// "đi được" do bên dùng đưa vào. Hai bên dùng:
    /// - <see cref="WalkPathfinder"/>: Ngô Quyền đi trên đất, né đá và bệ.
    /// - <see cref="WaterPathfinder"/>: thuyền ta đi trên nước, né bờ và cồn.
    ///
    /// Lưới mịn chứ không dùng lưới ô 2 đơn vị: một ô có thể bị che nửa này mà
    /// nửa kia vẫn lọt qua — chặn cả ô là bịt mất những khe có thật.
    ///
    /// Đường ra được KÉO THẲNG: bỏ mọi điểm giữa khi hai đầu nhìn thấy nhau, để
    /// không đi răng cưa theo lưới. Đích không tới được (bên kia sông, trong hốc
    /// kín, trên cạn) thì đi tới điểm tới được gần đích nhất thay vì đứng im.
    ///
    /// Luật đi được phải TĨNH trong một trận (đất, đá, bệ, loại ô) — lưới dựng
    /// một lần rồi dùng lại. Thứ động như thuyền khác thì bên dùng tự né.
    /// </summary>
    public sealed class GridPathfinder
    {
        /// <summary>Cạnh một nút, đơn vị thế giới.</summary>
        public const float Step = 0.5f;

        readonly Func<Vector3, bool> passable;

        bool[] open;
        int width, height;
        Vector3 origin;
        GridManager builtFor;

        static readonly Vector2Int[] Neighbours =
        {
            new(1, 0), new(-1, 0), new(0, 1), new(0, -1),
            new(1, 1), new(1, -1), new(-1, 1), new(-1, -1),
        };

        public GridPathfinder(Func<Vector3, bool> passable) => this.passable = passable;

        /// <summary>Điểm này đi được theo luật của lưới (không cần lưới đã dựng).</summary>
        public bool Passable(Vector3 world) => passable(world);

        /// <summary>
        /// Tìm đường; ghi các điểm cần đi qua (không gồm điểm xuất phát) vào
        /// <paramref name="path"/>, điểm cuối là đích hoặc chỗ gần đích nhất.
        /// Trả về false nếu chưa có lưới — bên gọi đi thẳng như cũ.
        /// </summary>
        public bool TryFind(Vector3 from, Vector3 to, List<Vector3> path)
        {
            path.Clear();
            if (!EnsureBuilt()) return false;

            var start = Nearest(ToNode(from));
            var goal = ToNode(to);
            if (start.x < 0) return false;

            var cameFrom = new Dictionary<int, int>();
            var gScore = new Dictionary<int, float> { [Index(start)] = 0f };
            var frontier = new SortedSet<(float f, int id)> { (Heuristic(start, goal), Index(start)) };

            int best = Index(start);
            float bestH = Heuristic(start, goal);

            while (frontier.Count > 0)
            {
                var (_, current) = frontier.Min;
                frontier.Remove(frontier.Min);

                var node = FromIndex(current);
                float h = Heuristic(node, goal);
                if (h < bestH) { bestH = h; best = current; }
                if (node == goal) { best = current; break; }

                float g = gScore[current];
                foreach (var d in Neighbours)
                {
                    var next = node + d;
                    if (!IsOpen(next)) continue;
                    // Đi chéo không được cắt góc.
                    if (d.x != 0 && d.y != 0 && (!IsOpen(node + new Vector2Int(d.x, 0)) || !IsOpen(node + new Vector2Int(0, d.y))))
                        continue;

                    int id = Index(next);
                    float cost = g + (d.x != 0 && d.y != 0 ? 1.4142f : 1f);
                    if (gScore.TryGetValue(id, out float old) && cost >= old) continue;

                    if (gScore.ContainsKey(id)) frontier.Remove((old + Heuristic(next, goal), id));
                    gScore[id] = cost;
                    cameFrom[id] = current;
                    frontier.Add((cost + Heuristic(next, goal), id));
                }
            }

            var nodes = new List<Vector2Int>();
            for (int id = best; ; id = cameFrom[id])
            {
                nodes.Add(FromIndex(id));
                if (!cameFrom.ContainsKey(id)) break;
            }
            nodes.Reverse();

            Vector3 anchor = from;
            for (int i = 1; i < nodes.Count; i++)
            {
                if (!Clear(anchor, ToWorld(nodes[i])))
                {
                    anchor = ToWorld(nodes[i - 1]);
                    path.Add(anchor);
                }
            }

            Vector3 last = nodes.Count > 0 ? ToWorld(nodes[nodes.Count - 1]) : from;
            bool reached = FromIndex(best) == goal && passable(to);
            path.Add(reached && Clear(anchor, to) ? to : last);
            return true;
        }

        /// <summary>Đường thẳng giữa hai điểm có đi được hết không (lấy mẫu mỗi 1/4 bước).</summary>
        public bool Clear(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            d.y = 0f;
            int samples = Mathf.CeilToInt(d.magnitude / (Step * 0.25f));
            for (int i = 1; i <= samples; i++)
                if (!passable(a + d * (i / (float)samples))) return false;
            return true;
        }

        bool EnsureBuilt()
        {
            var grid = GridManager.Instance;
            if (grid == null) return false;
            if (builtFor == grid && open != null) return true;

            builtFor = grid;
            origin = grid.Origin;
            width = Mathf.CeilToInt(grid.Width * grid.CellSize / Step);
            height = Mathf.CeilToInt(grid.Height * grid.CellSize / Step);
            open = new bool[width * height];
            for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
                open[z * width + x] = passable(ToWorld(new Vector2Int(x, z)));
            return true;
        }

        Vector2Int ToNode(Vector3 world) => new(
            Mathf.FloorToInt((world.x - origin.x) / Step),
            Mathf.FloorToInt((world.z - origin.z) / Step));

        Vector3 ToWorld(Vector2Int n) =>
            new(origin.x + (n.x + 0.5f) * Step, origin.y, origin.z + (n.y + 0.5f) * Step);

        int Index(Vector2Int n) => n.y * width + n.x;
        Vector2Int FromIndex(int id) => new(id % width, id / width);

        bool IsOpen(Vector2Int n) =>
            n.x >= 0 && n.y >= 0 && n.x < width && n.y < height && open[Index(n)];

        static float Heuristic(Vector2Int a, Vector2Int b)
        {
            int dx = Mathf.Abs(a.x - b.x), dz = Mathf.Abs(a.y - b.y);
            return Mathf.Max(dx, dz) + 0.4142f * Mathf.Min(dx, dz);
        }

        /// <summary>Nút đi được gần nhất (xoắn ốc ra ngoài), hoặc (-1,-1).</summary>
        Vector2Int Nearest(Vector2Int n)
        {
            if (IsOpen(n)) return n;
            for (int r = 1; r <= 8; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r) continue;
                var m = new Vector2Int(n.x + dx, n.y + dz);
                if (IsOpen(m)) return m;
            }
            return new Vector2Int(-1, -1);
        }
    }

    /// <summary>
    /// Đường nước cho thuyền ta: chỉ ô River. Cồn đá giữa sông là ô gò cao nên
    /// tự bị tránh. Không dùng WalkMask — mặt nạ ấy là của người đi bộ trên cạn.
    /// </summary>
    public static class WaterPathfinder
    {
        static readonly GridPathfinder Grid = new(IsWater);

        public static bool IsWater(Vector3 world)
        {
            var grid = GridManager.Instance;
            return grid != null && grid.GetTile(grid.WorldToCell(world)) == TileType.River;
        }

        public static bool TryFind(Vector3 from, Vector3 to, List<Vector3> path) => Grid.TryFind(from, to, path);
        public static bool Clear(Vector3 a, Vector3 b) => Grid.Clear(a, b);
    }

    /// <summary>
    /// Đường nước cho thuyền soái: như <see cref="WaterPathfinder"/>, nhưng
    /// phải có nước cả QUANH thân chứ không chỉ dưới tâm.
    ///
    /// Thuyền soái rộng ~4,6 đơn vị. Chỉ kiểm tâm thì nó áp sát bờ được tới
    /// mức nửa thân cạ lên đất, lầu chỉ huy chọc vào lùm cây. Thuyền doanh trại
    /// rộng 1,5 nên luật cũ vẫn đủ cho nó.
    /// </summary>
    public static class HullPathfinder
    {
        /// <summary>Bán kính phải có nước quanh tâm thân, đơn vị thế giới.</summary>
        public const float Clearance = 1.8f;

        static readonly GridPathfinder Grid = new(IsClear);

        static readonly Vector3[] Ring =
        {
            new(1f, 0f, 0f), new(-1f, 0f, 0f), new(0f, 0f, 1f), new(0f, 0f, -1f),
            new(0.7071f, 0f, 0.7071f), new(0.7071f, 0f, -0.7071f),
            new(-0.7071f, 0f, 0.7071f), new(-0.7071f, 0f, -0.7071f),
        };

        public static bool IsClear(Vector3 world)
        {
            if (!WaterPathfinder.IsWater(world)) return false;
            for (int i = 0; i < Ring.Length; i++)
                if (!WaterPathfinder.IsWater(world + Ring[i] * Clearance)) return false;
            return true;
        }

        public static bool TryFind(Vector3 from, Vector3 to, List<Vector3> path) => Grid.TryFind(from, to, path);
        public static bool Clear(Vector3 a, Vector3 b) => Grid.Clear(a, b);
    }
}
