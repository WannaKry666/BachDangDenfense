using System.Collections.Generic;
using System.Text;
using BachDang.Core;
using BachDang.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BachDang.EditorTools
{
    /// <summary>
    /// Áp kế "gameplay bám sử" (docs/PLAN-Gameplay-BamSu-TD.md) lên DỮ LIỆU và CẢNH:
    /// hồi của 8 đợt, con nước dài hơn, bốn quân lệnh của chủ soái, Ngô Quyền
    /// neo thuyền soái ở thượng nguồn, HUD 4 ô quân lệnh. Chạy lại bao nhiêu lần
    /// cũng được — mỗi bước tự kiểm tra trước khi sửa.
    /// </summary>
    public static class HistoryMigration
    {
        const string AbilityDir = "Assets/_Project/Data/Abilities/";
        const string WaveDir = "Assets/_Project/Data/Waves/";
        const string TidePath = "Assets/_Project/Data/Tide/TideProfile_BachDang.asset";
        const string BoatPrefab = "Assets/_Project/Prefabs/ThuyenNhoQuanTa.prefab";

        static readonly (int act, string label)[] Waves =
        {
            (1, "Đợt 1 — Tiền quân dò đường"),
            (1, "Đợt 2 — Thuyền chiến thăm dò"),
            (1, "Đợt 3 — Triều lên, giặc tràn vào"),
            (2, "Đợt 4 — Chủ lực Nam Hán"),
            (2, "Đợt 5 — Tràn bốn lạch"),
            (2, "Đợt 6 — Lâu thuyền áp sát"),
            (2, "Đợt 7 — Đỉnh triều"),
            (3, "Đợt 8 — KỲ HẠM HOẰNG THÁO"),
        };

        [MenuItem("Bach Dang/Lich su/Ap dung ke Bach Dang (du lieu + canh)")]
        public static void ApplyMenu() => Debug.Log(Apply());

        public static string Apply()
        {
            var log = new StringBuilder();
            ApplyWaves(log);
            ApplyTide(log);
            var abilities = ApplyAbilities(log);
            ApplyScene(abilities, log);
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static void ApplyWaves(StringBuilder log)
        {
            for (int i = 0; i < Waves.Length; i++)
            {
                var path = WaveDir + $"Wave{i + 1:00}.asset";
                var wave = AssetDatabase.LoadAssetAtPath<WaveData>(path);
                if (wave == null) { log.Append("thiếu ").Append(path).Append('\n'); continue; }
                wave.act = Waves[i].act;
                wave.label = Waves[i].label;
                EditorUtility.SetDirty(wave);
            }
            log.Append("8 đợt: gán hồi I(1–3) II(4–7) III(8) + tên theo sử\n");
        }

        static void ApplyTide(StringBuilder log)
        {
            var tide = AssetDatabase.LoadAssetAtPath<TideProfile>(TidePath);
            if (tide == null) { log.Append("thiếu TideProfile\n"); return; }
            tide.scripted = true;
            tide.greatEbbFall = 20f;
            tide.greatEbbHold = 50f;
            EditorUtility.SetDirty(tide);
            log.Append("triều: con nước kịch bản, Nước Rút Lớn 20 s rút + 50 s cạn\n");
        }

        static AbilityData[] ApplyAbilities(StringBuilder log)
        {
            var fire = AssetDatabase.LoadAssetAtPath<AbilityData>(AbilityDir + "Ability_HoaCong.asset");
            var drum = AssetDatabase.LoadAssetAtPath<AbilityData>(AbilityDir + "Ability_TrongThucQuan.asset");

            // Cân lại 2026-10-23 (TIEN-DO 30). Hỏa công: lửa 28/s — gần gấp đôi tháp Hỏa tiễn
            // (15/s), vì BurningStatus chỉ giữ mức cao hơn: bằng tháp thì đốt thuyền đang
            // cháy là phí. Đánh đầu 40 cho trừ giáp xong vẫn còn (Lâu thuyền giáp 20).
            // Đổi lại hồi 35 s — khoảng một lần mỗi đợt.
            if (fire is FireAttackAbility f)
            {
                f.cooldown = 35f;
                f.radiusInCells = 5f;
                f.impactDamage = 40f;
                f.burnDps = 28f;
                f.burnDuration = 5f;
                f.fieldDuration = 8f;
                f.description = "Máy phóng ném vò lửa xuống khúc sông chỉ định: thuyền trong 5 ô bén lửa 28/giây, mặt sông cháy 8 giây. Thuyền bọc đá gần như không cháy.";
                EditorUtility.SetDirty(f);
            }
            // Trống vang cả trận: bấm là ra, mọi tháp và thuyền ta trên bản đồ. Phủ cả bản đồ
            // nên là nút cứu nguy: mạnh hơn (+50%, 10 s) nhưng hồi lâu (45 s).
            if (drum is WarDrumAbility d)
            {
                d.targeting = AbilityTargeting.Global;
                d.cooldown = 45f;
                d.fireRateBonus = 0.5f;
                d.duration = 10f;
                d.description = "Trống trận vang khắp phòng tuyến: mọi tháp +50% nhịp bắn, mọi thuyền ta hồi đầy máu và không chìm trong 10 giây.";
                EditorUtility.SetDirty(d);
            }

            // Khiêu chiến → đoạn phim (LureCinematic), Tổng phản công → tự động (MatchDirector);
            // hai asset cũ đã xoá cùng Ngô Quyền (2026-10-23).
            log.Append("quân lệnh trên thanh: Hỏa công (vùng), Trống thúc quân (toàn bản đồ)\n");
            return new AbilityData[] { fire, drum };
        }

        static T LoadOrCreate<T>(string path, StringBuilder log) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            log.Append("tạo ").Append(path).Append('\n');
            return asset;
        }

        static void ApplyScene(AbilityData[] abilities, StringBuilder log)
        {
            var commander = Object.FindFirstObjectByType<CommanderAbilities>();
            if (commander == null) { log.Append("cảnh không có CommanderAbilities — bỏ qua phần cảnh\n"); return; }

            var so = new SerializedObject(commander);
            var list = so.FindProperty("abilities");
            list.arraySize = abilities.Length;
            for (int i = 0; i < abilities.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = abilities[i];
            so.FindProperty("globalRange").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            log.Append("CommanderAbilities: ").Append(abilities.Length).Append(" quân lệnh, thả toàn bản đồ\n");

            var counter = Object.FindFirstObjectByType<Counterattack>();
            if (counter == null)
            {
                counter = new GameObject("Tong Phan Cong").AddComponent<Counterattack>();
                log.Append("thêm Tong Phan Cong vào cảnh\n");
            }
            var cso = new SerializedObject(counter);
            var boat = AssetDatabase.LoadAssetAtPath<GameObject>(BoatPrefab);
            if (boat != null) cso.FindProperty("boatPrefab").objectReferenceValue = boat.GetComponent<AlliedUnit>();
            cso.ApplyModifiedPropertiesWithoutUndo();

            if (EditorApplication.ExecuteMenuItem("Bach Dang/UI/Mac da HUD Dynasty Warriors"))
                log.Append("HUD: dựng lại khối chủ soái theo số quân lệnh\n");

            EditorSceneManager.MarkSceneDirty(commander.gameObject.scene);
            EditorSceneManager.SaveScene(commander.gameObject.scene);
            log.Append("đã lưu cảnh\n");
        }

    }
}
