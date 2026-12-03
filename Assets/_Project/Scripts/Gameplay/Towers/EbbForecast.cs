using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;
using UnityEngine.Splines;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Dự đoán hạm đội đợt boss nằm đâu lúc Nước Rút Lớn — để bot (StakeField.AutoPlant)
    /// biết cắm cọc chỗ nào.
    ///
    /// Lịch là xác định: thuyền thứ i của một tốp vào sông lúc startDelay + i·spacing·SpawnSpacing
    /// (WaveRunner thả sớm đúng bằng đường biển, nên tới cửa sông đúng mốc), rồi đi
    /// speed·surgeSpeed đơn vị mỗi giây. Nước kiệt lúc kỳ hạm tới vùng hợp lưu (LowWaterSeconds).
    /// Sai số: tháp giết bớt, doanh trại cặp mạn giữ lại — nên đây là chỗ hạm đội nằm NẾU
    /// không ai cản, tức chỗ xa nhất cần chặn.
    /// </summary>
    public static class EbbForecast
    {
        public struct Ship
        {
            public Vector3 position;
            public bool flagship;
            public int lane;
            public float progress;
        }

        /// <summary>Đợt boss trong lịch, hoặc null.</summary>
        public static WaveData BossWave(WaveRunner runner)
        {
            if (runner == null || runner.Waves == null) return null;
            for (int i = runner.Waves.Count - 1; i >= 0; i--)
                if (runner.Waves[i] != null && runner.Waves[i].isBossWave) return runner.Waves[i];
            return null;
        }

        /// <summary>Vị trí từng thuyền của <paramref name="wave"/> sau <paramref name="seconds"/> giây kể từ đầu đợt. Thuyền đã lọt hoặc chưa vào sông bị bỏ.</summary>
        public static List<Ship> Predict(WaveRunner runner, WaveData wave, float seconds)
        {
            var result = new List<Ship>();
            if (runner == null || wave == null || wave.groups == null) return result;
            int lanes = Mathf.Max(1, runner.RiverRouteCount);
            var lengths = new Dictionary<SplineContainer, float>();

            // Đội hình hộ giá (EnemyShip.FormationLead): thuyền xung phong không vượt kỳ hạm quá
            // một quãng; kỳ hạm chưa vào sông thì chúng tụ ở cửa.
            float anchor = 1f;
            if (wave.surge)
                foreach (var g in wave.groups)
                {
                    if (g == null || g.enemy == null || g.enemy.prefab == null || g.enemy.prefab.GetComponent<Flagship>() == null) continue;
                    var fr = runner.PickRiverRoute(g.routeIndex >= 0 ? g.routeIndex : 1);
                    float fl = fr != null ? Mathf.Max(1f, fr.CalculateLength()) : 1f;
                    anchor = Mathf.Clamp01(g.enemy.speed * Mathf.Max(0f, seconds - g.startDelay) / fl);
                    break;
                }

            foreach (var g in wave.groups)
            {
                if (g == null || g.enemy == null) continue;
                bool flagship = g.enemy.prefab != null && g.enemy.prefab.GetComponent<Flagship>() != null;
                float speed = g.enemy.speed * (wave.surge && !flagship ? wave.surgeSpeed : 1f);
                for (int i = 0; i < g.count; i++)
                {
                    float entry = g.startDelay + i * g.spacing * DifficultySettings.SpawnSpacing;
                    float sailed = seconds - entry;
                    if (sailed <= 0f) continue;

                    int lane = g.routeIndex >= 0 ? g.routeIndex : i % lanes;   // ngẫu nhiên thì coi như chia đều
                    var route = runner.PickRiverRoute(lane);
                    if (route == null) continue;
                    if (!lengths.TryGetValue(route, out float length))
                        lengths[route] = length = Mathf.Max(1f, route.CalculateLength());

                    float progress = speed * sailed / length;
                    if (!flagship && wave.surge) progress = Mathf.Min(progress, anchor + EnemyShip.FormationLead);
                    if (progress >= 1f) continue;
                    result.Add(new Ship
                    {
                        position = route.EvaluatePosition(progress),
                        flagship = flagship,
                        lane = lane,
                        progress = progress
                    });
                }
            }
            return result;
        }

        /// <summary>
        /// Hạm đội đợt boss lúc NƯỚC KIỆT — tức lúc kỳ hạm tới vùng hợp lưu (đợt 8 cho
        /// nước rút theo tiến độ kỳ hạm, xem WaveRunner.ScriptedTideLevel). Cọc mạnh nhất
        /// đúng lúc này, nên đây là chỗ cần cắm.
        /// </summary>
        public static List<Ship> AtGreatEbb(WaveRunner runner)
        {
            var wave = BossWave(runner);
            return wave != null ? Predict(runner, wave, LowWaterSeconds(runner, wave)) : new List<Ship>();
        }

        /// <summary>Giây kể từ đầu đợt boss tới lúc kỳ hạm tới vùng hợp lưu. Không có kỳ hạm thì hết phaseSeconds.</summary>
        public static float LowWaterSeconds(WaveRunner runner, WaveData wave)
        {
            if (runner == null || wave == null || wave.groups == null) return wave != null ? wave.phaseSeconds : 0f;
            foreach (var g in wave.groups)
            {
                if (g == null || g.enemy == null || g.enemy.prefab == null || g.enemy.prefab.GetComponent<Flagship>() == null) continue;
                var route = runner.PickRiverRoute(g.routeIndex >= 0 ? g.routeIndex : 1);
                if (route == null || g.enemy.speed <= 0f) break;
                // Điểm nước kiệt (marker Ô Nước Kiệt), không phải vùng hợp lưu đo tự động —
                // triều đợt 8 cạn ở LowWaterProgress (nó tự lùi về hợp lưu khi không có marker).
                return g.startDelay + runner.LowWaterProgress * route.CalculateLength() / g.enemy.speed;
            }
            return wave.phaseSeconds;
        }
    }
}
