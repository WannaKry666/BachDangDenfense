using System.Collections.Generic;
using UnityEngine;

namespace BachDang.Gameplay.Environment
{
    /// <summary>
    /// Đẩy vị trí + vận tốc của các thuyền đang chạy xuống shader nước
    /// (BachDang/Water vẽ vệt sóng chữ V sau đuôi). Tối đa 16 thuyền, ưu tiên
    /// những chiếc gần camera — ngoài tầm đó vệt sóng nhỏ hơn một điểm ảnh.
    ///
    /// Vận tốc đo bằng hiệu vị trí giữa hai khung, làm mượt: không phụ thuộc
    /// EnemyShip/AlliedUnit có public tốc độ hay không.
    /// </summary>
    public sealed class WaterWakes : MonoBehaviour
    {
        const int Max = 16;
        static readonly int PointsId = Shader.PropertyToID("_WakePoints");
        static readonly int CountId = Shader.PropertyToID("_WakeCount");

        readonly Vector4[] points = new Vector4[Max];
        readonly Dictionary<Transform, (Vector3 pos, Vector2 vel)> last = new();
        readonly List<(float d, Vector4 p)> candidates = new();
        readonly HashSet<Transform> seen = new();

        void OnDisable()
        {
            Shader.SetGlobalFloat(CountId, 0f);
        }

        void LateUpdate()
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            candidates.Clear();
            seen.Clear();

            // for có chỉ số: foreach trên IReadOnlyList cấp phát bộ duyệt mỗi khung hình.
            var enemies = EnemyRegistry.Active;
            for (int i = 0; i < enemies.Count; i++) { var e = enemies[i]; if (e != null && e.IsAlive) Track(e.transform, dt, camPos); }
            var allies = AllyRegistry.Active;
            for (int i = 0; i < allies.Count; i++) { var a = allies[i]; if (a != null && a.IsAlive) Track(a.transform, dt, camPos); }

            // Bỏ thuyền đã chết / huỷ khỏi bộ nhớ vận tốc.
            if (last.Count > seen.Count * 2 + 8)
            {
                var drop = new List<Transform>();
                foreach (var k in last.Keys) if (k == null || !seen.Contains(k)) drop.Add(k);
                foreach (var k in drop) last.Remove(k);
            }

            candidates.Sort((x, y) => x.d.CompareTo(y.d));
            int n = Mathf.Min(Max, candidates.Count);
            for (int i = 0; i < n; i++) points[i] = candidates[i].p;
            Shader.SetGlobalVectorArray(PointsId, points);
            Shader.SetGlobalFloat(CountId, n);
        }

        void Track(Transform t, float dt, Vector3 camPos)
        {
            seen.Add(t);
            Vector3 p = t.position;
            Vector2 vel = Vector2.zero;
            if (last.TryGetValue(t, out var prev))
            {
                var raw = new Vector2(p.x - prev.pos.x, p.z - prev.pos.z) / dt;
                // Bỏ cú nhảy (dịch chuyển tức thời khi sinh ra / đặt lại).
                if (raw.sqrMagnitude > 400f) raw = prev.vel;
                vel = Vector2.Lerp(prev.vel, raw, 1f - Mathf.Exp(-6f * dt));
            }
            last[t] = (p, vel);
            candidates.Add(((p - camPos).sqrMagnitude, new Vector4(p.x, p.z, vel.x, vel.y)));
        }
    }
}
