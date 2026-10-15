using UnityEditor;
using UnityEngine;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Tạo/cập nhật vật liệu môi trường. Gọi lại nhiều lần vẫn giữ GUID (sửa
    /// vật liệu có sẵn chứ không tạo mới), nên scatter set và cảnh không mất
    /// tham chiếu khi chỉnh thông số rồi dựng lại.
    ///
    /// Bảng màu earthy/muted (PLAN mục 0.5): lá nhuộm về xanh rêu, giảm bão hoà;
    /// điểm nhấn màu để dành cho lửa và cờ.
    /// </summary>
    public static class EnvMaterials
    {
        public const string VegetationShader = "BachDang/Vegetation";
        public const string GroundShader = "BachDang/Ground";
        public const string RockShader = "BachDang/Rock";

        public static Material GetOrCreate(string name, string shaderName)
        {
            EnvPaths.EnsureFolder(EnvPaths.Materials);
            string path = $"{EnvPaths.Materials}/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new System.Exception("Không thấy shader " + shaderName);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != shader) m.shader = shader;
            m.enableInstancing = true;
            return m;
        }

        static Texture2D Tex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        static string Surf(string id, string kind) => $"{EnvPaths.Textures}/Surfaces/T_{id}_{kind}.png";
        static string Card(string id, string kind) => $"{EnvPaths.Vegetation}/Textures/T_{id}_{kind}.png";

        /// <summary>Vật liệu vỏ cây / thân tre (không cắt alpha).</summary>
        public static Material Bark(string name, string surfaceId, Color tint, float wet)
        {
            var m = GetOrCreate(name, VegetationShader);
            m.SetTexture("_BaseMap", Tex(Surf(surfaceId, "Color")));
            m.SetTexture("_BumpMap", Tex(Surf(surfaceId, "Normal")));
            m.SetTexture("_MaskMap", Tex(Surf(surfaceId, "Mask")));
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_AlphaClip", 0); m.DisableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Smoothness", 0.35f);
            m.SetFloat("_Translucency", 0f);
            m.SetFloat("_VariationAmount", 0.15f);
            m.SetColor("_ColorVariation", new Color(0.8f, 0.75f, 0.7f));
            m.SetFloat("_WetAmount", wet);
            m.SetFloat("_Cull", 2);
            m.renderQueue = 2000;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Vật liệu lá từ một tấm chùm lá của EnvTexturePacker.</summary>
        public static Material Leaf(string name, string cardId, Color tint, Color variation, float translucency,
                                    float bend = 0.12f, float flutter = 0.03f)
        {
            var m = GetOrCreate(name, VegetationShader);
            m.SetTexture("_BaseMap", Tex(Card(cardId, "Color")));
            m.SetTexture("_BumpMap", Tex(Card(cardId, "Normal")));
            m.SetTexture("_MaskMap", Tex(Card(cardId, "Mask")));
            m.SetColor("_BaseColor", tint);
            m.SetColor("_ColorVariation", variation);
            m.SetFloat("_VariationAmount", 0.35f);
            m.SetFloat("_AlphaClip", 1); m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cutoff", 0.42f);
            m.SetFloat("_Smoothness", 0.4f);
            m.SetFloat("_Translucency", translucency);
            m.SetFloat("_WindBend", bend);
            m.SetFloat("_WindFlutter", flutter);
            m.SetFloat("_WetAmount", 0f);
            m.SetFloat("_Cull", 0);
            m.renderQueue = 2450;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Vật liệu impostor: atlas nướng sẵn, không rung lá.</summary>
        public static Material Impostor(string name, Texture2D albedo, Texture2D normal, Color tint)
        {
            var m = GetOrCreate(name, VegetationShader);
            m.SetTexture("_BaseMap", albedo);
            m.SetTexture("_BumpMap", normal);
            m.SetTexture("_MaskMap", null);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_VariationAmount", 0.25f);
            m.SetColor("_ColorVariation", new Color(0.92f, 0.88f, 0.7f));
            m.SetFloat("_AlphaClip", 1); m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cutoff", 0.45f);
            m.SetFloat("_Smoothness", 0.2f);
            m.SetFloat("_Translucency", 0.35f);
            m.SetFloat("_VertexAO", 0f);
            m.SetFloat("_OccluderFade", 1f);
            m.SetFloat("_WindBend", 0.04f);
            m.SetFloat("_WindFlutter", 0f);
            m.SetFloat("_Cull", 0);
            m.renderQueue = 2450;
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Material Rock(string name, string surfaceId, float tile, Color tint, float moss, float strata)
        {
            var m = GetOrCreate(name, RockShader);
            m.SetTexture("_BaseMap", Tex(Surf(surfaceId, "Color")));
            m.SetTexture("_BumpMap", Tex(Surf(surfaceId, "Normal")));
            m.SetTexture("_MaskMap", Tex(Surf(surfaceId, "Mask")));
            m.SetTexture("_MossMap", Tex(Surf("Moss002", "Color")));
            m.SetTexture("_MossNormal", Tex(Surf("Moss002", "Normal")));
            m.SetFloat("_Tile", tile);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_MossAmount", moss);
            m.SetFloat("_Strata", strata);
            m.SetColor("_MossColor", new Color(0.7f, 0.74f, 0.55f));
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Material Ground(string name)
        {
            var m = GetOrCreate(name, GroundShader);
            string g = EnvPaths.Textures + "/Ground";
            m.SetTexture("_AlbedoArr", AssetDatabase.LoadAssetAtPath<Texture2DArray>(g + "/T_GroundAlbedo_Array.png"));
            m.SetTexture("_NormalArr", AssetDatabase.LoadAssetAtPath<Texture2DArray>(g + "/T_GroundNormal_Array.png"));
            m.SetTexture("_MaskArr", AssetDatabase.LoadAssetAtPath<Texture2DArray>(g + "/T_GroundMask_Array.png"));
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
