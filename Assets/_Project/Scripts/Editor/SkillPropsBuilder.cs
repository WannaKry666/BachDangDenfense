using System.IO;
using System.Text;
using BachDang.EditorTools.Environment;
using BachDang.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools
{
    /// <summary>
    /// Dựng hình cho hai quân lệnh từ mô hình Meshy (2026-10-23):
    ///  · máy phóng vò lửa (Hỏa công) — to hơn hẳn tháp, đứng ở mũi tây cù lao;
    ///  · trống trận (Trống thúc quân) — cạnh soái kỳ;
    ///  · vò lửa — đạn máy phóng ném.
    ///
    /// GLB đã remesh nằm ở _downloads/meshy/&lt;tên&gt;.glb, texture ở &lt;tên&gt;_textures
    /// (tách từ GLB). Chạy lại được: mesh, material, prefab giữ GUID; bản đặt
    /// trong cảnh được thay mới theo tên.
    /// </summary>
    public static class SkillPropsBuilder
    {
        const string ModelDir = "Assets/_Project/Art/Models/V2";
        const string PrefabDir = "Assets/_Project/Prefabs/Skills";
        const string ModelChild = "Hinh";

        const string LauncherName = "May Phong Vo Lua";
        const string DrumName = "Trong Tran";

        // Tháp cao khoảng 4–6 m; máy phóng phải trội hẳn lên.
        public static float LauncherHeight = 9f;
        public static float DrumHeight = 3.2f;
        public static float PotHeight = 1.1f;   // to hơn thật cho đọc được từ camera TD

        public static Vector3 LauncherPos = new(45f, 1.2f, 28f);
        public static float LauncherYaw = 0f;
        // Tây doanh trại tặng sẵn (ô 5,15) — đặt sau nó thì camera bị mái nhà che.
        public static Vector3 DrumPos = new(1.4f, 0.7f, 14.6f);
        public static float DrumYaw = 150f;

        [MenuItem("Bach Dang/Quan lenh/Dung may phong vo lua + trong tran")]
        static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            var log = new StringBuilder();

            var pot = MakePrefab("VoLua", "VoLua_V2", PotHeight, centred: true, null, log);
            var launcher = MakePrefab("MayPhongVo", "MayPhongVo_V2", LauncherHeight, centred: false, typeof(FireLauncher), log,
                so => so.FindProperty("potPrefab").objectReferenceValue = pot);
            var drum = MakePrefab("TrongTran", "TrongTran_V2", DrumHeight, centred: false, typeof(WarDrumProp), log);
            if (pot == null || launcher == null || drum == null) return log.ToString();

            Place(launcher, LauncherName, LauncherPos, LauncherYaw, log);
            Place(drum, DrumName, DrumPos, DrumYaw, log);

            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            log.Append("đã lưu cảnh ").Append(scene.name);
            return log.ToString();
        }

        /// <summary>Đổi vị trí / hướng của bản đã đặt mà không dựng lại mesh.</summary>
        public static string Move(string which, Vector3 pos, float yaw)
        {
            var go = GameObject.Find(which == "drum" ? DrumName : LauncherName);
            if (go == null) return "không thấy " + which;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return go.name + " → " + pos + " yaw " + yaw;
        }

        static GameObject MakePrefab(string prefabName, string model, float height, bool centred, System.Type component,
                                     StringBuilder log, System.Action<SerializedObject> wire = null)
        {
            string glb = $"{ModelDir}/{model}.glb";
            string src = Path.Combine(EnvPaths.DownloadRoot, "meshy", model + ".glb");
            if (!File.Exists(EnvPaths.ToFull(glb)))
            {
                if (!File.Exists(src)) { log.Append("thiếu ").Append(src).Append('\n'); return null; }
                EnvPaths.EnsureFolder(ModelDir);
                File.Copy(src, EnvPaths.ToFull(glb));
                AssetDatabase.ImportAsset(glb, ImportAssetOptions.ForceSynchronousImport);
            }
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(glb);
            if (source == null) { log.Append("không nạp được ").Append(glb).Append('\n'); return null; }

            // Khuôn chỉ cần chiều cao (Fit.Height); tâm XZ ở gốc, đáy ở 0 — hoặc tâm ở gốc với vò bay.
            var box = new Bounds(new Vector3(0f, centred ? 0f : height * 0.5f, 0f), Vector3.one * height);
            var mesh = EnvAssetUpgrader.BuildFitted(source, box, Matrix4x4.identity, EnvAssetUpgrader.Fit.Height, false, model);
            var material = EnvAssetUpgrader.Material(model);

            EnvPaths.EnsureFolder(PrefabDir);
            string path = $"{PrefabDir}/{prefabName}.prefab";
            var root = new GameObject(prefabName);
            try
            {
                var shape = new GameObject(ModelChild);
                shape.transform.SetParent(root.transform, false);
                shape.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = shape.AddComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.On;

                if (component != null)
                {
                    var c = root.AddComponent(component);
                    var so = new SerializedObject(c);
                    var modelProp = so.FindProperty("model");
                    if (modelProp != null) modelProp.objectReferenceValue = shape.transform;
                    wire?.Invoke(so);
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                log.Append(path).Append(": ").Append(mesh.triangles.Length / 3).Append(" tam giác, cao ")
                   .Append(mesh.bounds.size.y.ToString("F1")).Append(" m\n");
                return prefab;
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void Place(GameObject prefab, string name, Vector3 pos, float yaw, StringBuilder log)
        {
            var old = GameObject.Find(name);
            if (old != null)
            {
                pos = old.transform.position;
                yaw = old.transform.eulerAngles.y;
                Object.DestroyImmediate(old);
            }

            var parent = GameObject.Find("Quan Lenh");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, EditorSceneManager.GetActiveScene());
            go.name = name;
            if (parent != null) go.transform.SetParent(parent.transform, true);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            log.Append("đặt ").Append(name).Append(" tại ").Append(pos).Append('\n');
        }
    }
}
