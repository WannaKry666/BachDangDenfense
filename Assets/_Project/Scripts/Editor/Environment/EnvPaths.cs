using System.IO;
using UnityEngine;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Đường dẫn dùng chung cho các công cụ môi trường.
    ///
    /// Texture gốc CC0 (ambientCG, Poly Haven) tải về <c>research/_downloads</c>,
    /// NẰM NGOÀI project: mỗi bộ 2K nặng 15–40 MB, đưa cả vào Assets thì project
    /// phình vài GB mà game chỉ dùng bản đã ghép. Công cụ đọc từ đó và chỉ ghi
    /// kết quả đã ghép (Texture2DArray, chùm lá, mask) vào Art/Environment.
    /// </summary>
    public static class EnvPaths
    {
        public const string Root = "Assets/_Project/Art/Environment";
        public const string Textures = Root + "/Textures";
        public const string Materials = Root + "/Materials";
        public const string Meshes = Root + "/Meshes";
        public const string Vegetation = Root + "/Vegetation";
        public const string Rocks = Root + "/Rocks";
        public const string Data = Root + "/Data";
        public const string Hdri = Root + "/HDRI";

        /// <summary>Thư mục chứa các bộ texture đã giải nén (mỗi bộ một thư mục con).</summary>
        public static string DownloadRoot =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "../../_downloads"));

        public static string SetDir(string assetId) => Path.Combine(DownloadRoot, "x", assetId);

        /// <summary>Tìm file của một bộ ambientCG theo hậu tố, ví dụ "Color", "NormalGL".</summary>
        public static string SetFile(string assetId, string suffix)
        {
            string dir = SetDir(assetId);
            if (!Directory.Exists(dir)) return null;
            foreach (var f in Directory.GetFiles(dir, "*_" + suffix + ".*"))
                if (f.EndsWith(".jpg") || f.EndsWith(".png")) return f;
            return null;
        }

        public static void EnsureFolder(string assetFolder)
        {
            string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetFolder));
            Directory.CreateDirectory(full);
        }

        public static string ToFull(string assetPath) =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
    }
}
