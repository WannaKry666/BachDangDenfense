using BachDang.Core;
using UnityEditor;
using UnityEngine;

namespace BachDang.EditorTools
{
    /// <summary>
    /// Tô loại ô trực tiếp trong Scene view. Không có công cụ này thì mọi ô
    /// đều là Blocked và không đặt được tháp nào.
    /// </summary>
    [CustomEditor(typeof(GridManager))]
    public sealed class GridManagerEditor : Editor
    {
        static TileType brush = TileType.Bank;
        static bool painting;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Công cụ tô ô", EditorStyles.boldLabel);

            brush = (TileType)EditorGUILayout.EnumPopup("Loại ô đang chọn", brush);
            painting = EditorGUILayout.Toggle("Bật chế độ tô", painting);

            EditorGUILayout.HelpBox(
                painting
                    ? "Giữ chuột trái và rê trong Scene view để tô ô."
                    : "Bật chế độ tô rồi rê chuột trong Scene view.",
                MessageType.Info);

            EditorGUILayout.Space(4);
            if (GUILayout.Button($"Tô toàn bộ lưới thành {brush}"))
            {
                var grid = (GridManager)target;
                Undo.RecordObject(grid, "Tô toàn bộ lưới");

                for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                    grid.SetTile(new Vector2Int(x, y), brush);

                EditorUtility.SetDirty(grid);
            }
        }

        void OnSceneGUI()
        {
            if (!painting) return;

            var grid = (GridManager)target;
            var e = Event.current;

            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));

            bool stroke = e.type == EventType.MouseDown || e.type == EventType.MouseDrag;
            if (!stroke || e.button != 0 || e.alt) return;

            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            if (!grid.TryRaycastCell(ray, out Vector2Int cell)) return;

            Undo.RecordObject(grid, "Tô ô lưới");
            grid.SetTile(cell, brush);
            EditorUtility.SetDirty(grid);

            e.Use();
        }
    }
}
