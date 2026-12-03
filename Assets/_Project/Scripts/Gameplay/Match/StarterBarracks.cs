using System.Collections;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Doanh trại thủy quân tặng sẵn đầu trận (2026-10-23).
    ///
    /// Ba thuyền nhẹ khiêu chiến (LureCinematic) giả thua chạy về đây rồi nhập làm thuyền
    /// thật của doanh trại — trước đây chúng trôi thẳng một đoạn rồi chìm mất, chẳng vì
    /// lý do gì. Doanh trại khoan thả lứa đầu (Barracks.DeferInitialSpawn) để chờ chúng.
    ///
    /// Đặt ở ô dựng được gần SOÁI KỲ nhất mà vẫn sát luồng kỳ hạm (2026-10-23), hoặc ô gán tay. Dựng miễn phí; bán chỉ hoàn phần nâng cấp.
    /// MatchDirector tự gắn component này nếu cảnh chưa có.
    /// </summary>
    public sealed class StarterBarracks : MonoBehaviour
    {
        public static StarterBarracks Current { get; private set; }

        [Tooltip("Ô dựng doanh trại. Để trống thì tự chọn ô gần chỗ thuyền nhẹ chạy về.")]
        [SerializeField] BuildPad pad;

        [Tooltip("Tự chọn ô gần điểm này trên luồng kỳ hạm (0 = cửa sông). Khớp LureCinematic.retreatTo.")]
        [Range(0f, 1f)][SerializeField] float nearProgress = 0.35f;

        [Tooltip("Dựng gần điểm này (2026-10-23: gần soái kỳ). Để trống thì tìm GameObject 'SoaiKy'; " +
                 "không có thì quay về luồng kỳ hạm tại nearProgress.")]
        [SerializeField] Transform anchor;

        [Tooltip("Ô chọn phải cách luồng kỳ hạm không quá bấy nhiêu mét — lính còn ra sông được.")]
        [Min(1f)][SerializeField] float maxRiverDistance = 10f;

        [Tooltip("Loại công trình tặng. Để trống thì tìm Tower_DoanhTrai.")]
        [SerializeField] TowerData barracksData;

        /// <summary>Doanh trại đã dựng (null nếu không dựng được).</summary>
        public Barracks Barracks { get; private set; }

        void Awake() => Current = this;

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        IEnumerator Start()
        {
            // BuildPad.Start tính ô lưới — dựng trước đó thì ô (0,0) bị chiếm nhầm.
            yield return null;

            if (barracksData == null)
                foreach (var t in Resources.FindObjectsOfTypeAll<TowerData>())
                    if (t != null && t.kind == TowerKind.Barracks) { barracksData = t; break; }

            var placer = Object.FindFirstObjectByType<TowerPlacer>();
            var chosen = pad != null && pad.AvailableFor(barracksData) ? pad : PickPad();
            if (placer == null || barracksData == null || chosen == null)
            {
                Debug.LogWarning("[StarterBarracks] Không dựng được doanh trại tặng — thiếu TowerPlacer, dữ liệu hoặc ô trống.", this);
                yield break;
            }

            if (!placer.Build(chosen, barracksData, free: true)) yield break;

            // Barracks.Start chạy khung sau Instantiate — đặt cờ kịp trước đó.
            Barracks = chosen.Occupant != null ? chosen.Occupant.GetComponent<Barracks>() : null;
            if (Barracks != null) Barracks.DeferInitialSpawn = true;
            Debug.Log($"[StarterBarracks] Doanh trại tặng ở ô {chosen.name}.");
        }

        BuildPad PickPad()
        {
            var runner = Object.FindFirstObjectByType<WaveRunner>();
            var route = runner != null ? runner.RiverRoute : null;
            if (route == null || barracksData == null) return null;

            if (anchor == null)
            {
                var flag = GameObject.Find("SoaiKy");
                if (flag != null) anchor = flag.transform;
            }
            Vector3 target = anchor != null ? anchor.position : (Vector3)route.EvaluatePosition(nearProgress);

            // Gần soái kỳ mà vẫn sát sông; không ô nào sát sông thì lấy ô gần soái kỳ nhất.
            return Nearest(target, route, maxRiverDistance) ?? Nearest(target, null, 0f);
        }

        BuildPad Nearest(Vector3 target, UnityEngine.Splines.SplineContainer route, float riverDistance)
        {
            BuildPad best = null;
            float bestSqr = float.PositiveInfinity;
            var pads = BuildPad.Active;
            for (int i = 0; i < pads.Count; i++)
            {
                var p = pads[i];
                if (p == null || !p.AvailableFor(barracksData)) continue;
                if (route != null && RiverDistance(route, p.AnchorPosition) > riverDistance) continue;
                Vector3 d = p.AnchorPosition - target;
                d.y = 0f;
                if (d.sqrMagnitude < bestSqr) { bestSqr = d.sqrMagnitude; best = p; }
            }
            return best;
        }

        static float RiverDistance(UnityEngine.Splines.SplineContainer route, Vector3 point)
        {
            float best = float.PositiveInfinity;
            const int samples = 200;
            for (int i = 0; i <= samples; i++)
            {
                Vector3 q = route.EvaluatePosition(i / (float)samples);
                float dx = q.x - point.x, dz = q.z - point.z;
                best = Mathf.Min(best, dx * dx + dz * dz);
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>Thả nốt lứa đầu nếu thuyền khiêu chiến không về (phim bị bỏ, huỷ, hết giờ).</summary>
        public void ReleaseBoats()
        {
            if (Barracks != null) Barracks.ReleaseDeferred();
        }
    }
}
