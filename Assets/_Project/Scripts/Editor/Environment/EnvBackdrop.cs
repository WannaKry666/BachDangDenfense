using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Phông nền "thung lũng" (chốt 2026-10-01): hai bờ Bắc/Nam và thượng nguồn
    /// khép bằng núi, bầu trời chỉ còn trời, phía biển vẫn thấy biển nhưng chân
    /// trời mờ và điểm sinh thuyền địch chìm trong dải mù sát mặt nước.
    ///
    /// Chạy theo thứ tự (mỗi bước chạy lại được):
    ///   EnvBackdrop.ApplySky()      — skybox chỉ trời, mù chân trời đúng màu sương
    ///   EnvBackdrop.ApplySeaHaze()  — sương cửa biển thành dải mù thấp, bỏ vách sương
    ///   EnvMountains.Build()        — núi ba phía, cắt đất / cây thừa
    /// </summary>
    public static class EnvBackdrop
    {
        const string Dir = EnvPaths.Root + "/Sky";
        const string SkyMat = Dir + "/M_Sky_BachDang_Horizon.mat";

        public static string ApplySky()
        {
            var hdri = AssetDatabase.LoadAssetAtPath<Cubemap>(EnvPaths.Hdri + "/kloppenheim_06_puresky_4k.hdr");
            if (hdri == null) return "Thiếu HDRI kloppenheim_06_puresky_4k";
            var shader = Shader.Find("BachDang/SkyHorizon");
            if (shader == null) return "Thiếu shader BachDang/SkyHorizon";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SkyMat);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, SkyMat); }
            mat.shader = shader;
            mat.SetTexture("_Tex", hdri);
            // Cùng thông số với M_Env_Sky (EnvSceneBuilder.ApplyLighting) để trời giữ đúng tông chiều.
            mat.SetColor("_Tint", new Color(0.52f, 0.5f, 0.47f));
            mat.SetFloat("_Exposure", 1.05f);
            mat.SetFloat("_Rotation", 250f);
            mat.SetFloat("_HazeBottom", -2f);
            mat.SetFloat("_HazeTop", 13f);
            mat.SetFloat("_HazeCurve", 1.3f);
            mat.SetFloat("_HazeLift", 1f);
            mat.SetFloat("_SunGlow", 0.7f);
            mat.SetFloat("_SunGlowPower", 6f);
            EditorUtility.SetDirty(mat);
            RenderSettings.skybox = mat;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            DynamicGI.UpdateEnvironment();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            return "Skybox: " + SkyMat;
        }

        /// <summary>
        /// Điểm sinh ngoài khơi (x) — tận chân trời, trong dải sương xa 270–300. Cửa sông
        /// ở x = 96. Từng là 230 (2026-10-07); 2026-10-20 dời ra 285 vì ở 230 người chơi
        /// vẫn thấy thuyền bỗng mọc ra giữa biển.
        /// </summary>
        public const float SeaSpawnX = 285f;

        /// <summary>
        /// Dải mù CHÂN TRỜI ngoài khơi (chốt 2026-10-07, phương án "sinh ngoài biển"):
        /// thuyền sinh ở x = 230 rồi tự chạy vào cửa sông, nên cửa sông và khúc sông
        /// cuối giờ thoáng hẳn. Mù chỉ còn làm việc của chân trời: đặc từ x ≈ 200
        /// (mép 165→192, lồi lõm ±9), đỉnh 10–16, tan về phía x 270–300 vào sương
        /// chung của cảnh.
        ///
        /// Vì sao che được điểm sinh: camera xa nhất (tâm nhìn x 115, cúi 62°) thì
        /// x 230 nằm trên mép khung hình; cúi thấp (ngẩng tay) thì tia nhìn tới x 230
        /// đi xuyên ≥ 30 đơn vị mù sát mặt nước.
        /// </summary>
        public static string ApplySeaHaze()
        {
            var t = GameObject.Find("Moi Truong/Suong/Suong Cua Bien");
            if (t == null) return "Không thấy Suong Cua Bien";
            t.transform.position = new Vector3(225f, 7f, 30f);
            t.transform.localScale = new Vector3(150f, 20f, 220f);
            var mat = t.GetComponent<Renderer>().sharedMaterial;
            mat.SetFloat("_RampStart", 165f);
            mat.SetFloat("_RampEnd", 192f);
            mat.SetFloat("_EdgeWobble", 7f);
            mat.SetFloat("_TopWobble", 3f);
            mat.SetColor("_Color", new Color(0.74f, 0.74f, 0.72f));
            mat.SetFloat("_Density", 0.7f);
            mat.SetFloat("_NoiseStrength", 0.4f);   // nhiễu mạnh thì thủng lỗ ngay tại điểm sinh
            mat.SetFloat("_WallStart", 100000f);
            mat.SetFloat("_WallEnd", 100001f);
            mat.SetFloat("_FarStart", 270f);
            mat.SetFloat("_FarEnd", 300f);
            EditorUtility.SetDirty(mat);
            EditorSceneManager.MarkSceneDirty(t.scene);
            AssetDatabase.SaveAssets();
            return $"Suong Cua Bien: hộp {t.GetComponent<Renderer>().bounds}";
        }

        /// <summary>
        /// Bốn đường biển "Luong Bien 1..4": từ x = SeaSpawnX ngoài khơi tới ĐÚNG điểm đầu
        /// từng lạch sông, tiếp tuyến khớp với lạch (điểm phụ 10 đơn vị trước cửa
        /// sông nằm trên phương lạch) để thuyền vào sông không bẻ lái. Ngoài khơi bốn
        /// đường xoè rộng gấp đôi rồi khép dần vào cửa sông — hạm đội dồn vào cửa.
        /// Đi giữa luồng biển chừa sẵn không có đảo đá (EnvWorld: |z − 28| &lt; (x − 110)·0,65).
        /// Gán vào WaveRunner.seaRoutes. Hạm đội nền dời ra hai bên luồng, ở mép mù.
        /// </summary>
        public static string BuildSeaLanes()
        {
            var runner = Object.FindFirstObjectByType<BachDang.Gameplay.WaveRunner>();
            if (runner == null) return "Không thấy WaveRunner";
            var so = new SerializedObject(runner);
            var rivers = so.FindProperty("riverRoutes");
            var seas = so.FindProperty("seaRoutes");
            seas.arraySize = rivers.arraySize;
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < rivers.arraySize; k++)
            {
                var river = rivers.GetArrayElementAtIndex(k).objectReferenceValue as UnityEngine.Splines.SplineContainer;
                if (river == null) continue;
                Vector3 p0 = river.EvaluatePosition(0f);
                Vector3 t0 = river.EvaluateTangent(0f); t0.y = 0f; t0.Normalize();   // hướng vào sông
                p0.y = 0f;
                float spread = p0.z - 28f;

                string name = $"Luong Bien {k + 1}";
                var old = GameObject.Find(name);
                if (old != null) Object.DestroyImmediate(old);
                var go = new GameObject(name);
                go.transform.SetParent(river.transform.parent, false);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var sc = go.AddComponent<UnityEngine.Splines.SplineContainer>();
                var spline = sc.Spline;
                spline.Clear();
                var knots = new[]
                {
                    new Vector3(SeaSpawnX, 0f, 28f + spread * 1.3f),   // cửa sông rộng: luồng biển loe ít lại cho khỏi đâm đảo đá
                    new Vector3(165f, 0f, 28f + spread * 1.0f),
                    p0 - t0 * 10f,
                    p0,
                };
                foreach (var p in knots)
                    spline.Add(new UnityEngine.Splines.BezierKnot((Unity.Mathematics.float3)p), UnityEngine.Splines.TangentMode.AutoSmooth);
                spline.Closed = false;
                seas.GetArrayElementAtIndex(k).objectReferenceValue = sc;
                Vector3 e = sc.EvaluatePosition(1f);
                sb.AppendLine($"{name}: dài {sc.CalculateLength():F0}, cuối {e:F1} (lạch bắt đầu {p0:F1})");
            }
            so.ApplyModifiedProperties();

            // Hạm đội nền: thả neo hai bên luồng, ở mép mù — "đại quân đang chờ".
            var fleet = GameObject.Find("Moi Truong/Ham Doi Nen");
            if (fleet != null)
            {
                var spots = new[]
                {
                    new Vector3(182f, 0f, -16f), new Vector3(197f, 0f, -27f), new Vector3(212f, 0f, -12f),
                    new Vector3(184f, 0f, 74f), new Vector3(199f, 0f, 84f), new Vector3(214f, 0f, 70f),
                };
                int i = 0;
                foreach (Transform c in fleet.transform)
                {
                    if (i >= spots.Length) break;
                    var p = spots[i];
                    c.position = new Vector3(p.x, c.position.y, p.z);
                    c.rotation = Quaternion.Euler(0f, -90f + (i * 37 % 30 - 15), 0f);   // mũi hướng về cửa sông, lệch nhau chút
                    i++;
                }
                // Tắt hẳn (2026-10-20): thuyền địch đứng yên giữa biển rồi thuyền thật
                // mọc ra cạnh đó làm lộ điểm sinh. Giữ lại để bật lại khi cần.
                fleet.SetActive(false);
                sb.AppendLine($"Hạm đội nền: dời {i} thuyền ra hai bên luồng (đang tắt)");
            }
            EditorSceneManager.MarkSceneDirty(runner.gameObject.scene);
            return sb.ToString();
        }
    }
}
