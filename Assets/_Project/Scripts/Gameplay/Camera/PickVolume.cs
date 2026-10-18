using System.Collections.Generic;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Bấm trúng một vật bằng HỘP BAO của chính mô hình, không cần collider.
    ///
    /// Các phép chọn cũ chiếu tia xuống mặt đất hoặc so pixel quanh một điểm,
    /// nên chỉ đúng khi camera nhìn gần thẳng xuống. Zoom sát thì CameraRig hạ
    /// góc cúi còn 24°: bấm vào đỉnh tháp thì tia cắt đất ở tít sau lưng tháp,
    /// còn thuyền to cả trăm pixel mà vùng bấm vẫn chỉ 36 pixel quanh mũi.
    ///
    /// Ở đây gộp mọi renderer dưới gốc thành một hộp TRONG KHÔNG GIAN CỦA GỐC
    /// (nên thuyền nằm chéo vẫn khít, không phình như hộp theo trục thế giới),
    /// rồi cắt tia với hộp ấy. Tính lại mỗi lần hỏi — bấm thì hiếm, và nhờ vậy
    /// tháp đổi mô hình khi nâng cấp vẫn đúng mà không phải xoá bộ đệm nào.
    /// </summary>
    public static class PickVolume
    {
        static readonly List<Renderer> buffer = new();
        static readonly Vector3[] corners = new Vector3[8];

        /// <summary>
        /// Tia có cắt hộp bao của <paramref name="root"/> không.
        /// <paramref name="distance"/> là quãng dọc tia tới chỗ cắt, đơn vị thế giới —
        /// dùng để chọn vật gần camera nhất khi nhiều vật chồng nhau trên màn hình.
        /// Renderer nằm dưới <paramref name="ignore"/> (vd. vòng đánh dấu đang chọn) bị bỏ qua.
        /// </summary>
        public static bool Raycast(Transform root, Ray ray, out float distance,
                                   float padding = 0.3f, Transform ignore = null)
        {
            distance = float.MaxValue;
            if (root == null) return false;

            if (!TryLocalBounds(root, ignore, out Bounds bounds)) return false;
            bounds.Expand(padding * 2f);

            var local = new Ray(root.InverseTransformPoint(ray.origin),
                                root.InverseTransformDirection(ray.direction));
            if (!bounds.IntersectRay(local, out float enter)) return false;

            // Đổi điểm cắt về thế giới: gốc có scale thì quãng local không phải quãng thật.
            Vector3 hit = root.TransformPoint(local.GetPoint(enter));
            distance = Vector3.Dot(hit - ray.origin, ray.direction);
            return distance > 0f;
        }

        static bool TryLocalBounds(Transform root, Transform ignore, out Bounds bounds)
        {
            bounds = default;
            bool any = false;

            root.GetComponentsInChildren(false, buffer);
            Matrix4x4 toRoot = root.worldToLocalMatrix;

            for (int i = 0; i < buffer.Count; i++)
            {
                var r = buffer[i];
                if (r == null || !r.enabled) continue;
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (ignore != null && r.transform.IsChildOf(ignore)) continue;

                Bounds lb = r.localBounds;
                Matrix4x4 m = toRoot * r.localToWorldMatrix;
                Vector3 c = lb.center, e = lb.extents;

                corners[0] = m.MultiplyPoint3x4(c + new Vector3(-e.x, -e.y, -e.z));
                corners[1] = m.MultiplyPoint3x4(c + new Vector3(e.x, -e.y, -e.z));
                corners[2] = m.MultiplyPoint3x4(c + new Vector3(-e.x, e.y, -e.z));
                corners[3] = m.MultiplyPoint3x4(c + new Vector3(e.x, e.y, -e.z));
                corners[4] = m.MultiplyPoint3x4(c + new Vector3(-e.x, -e.y, e.z));
                corners[5] = m.MultiplyPoint3x4(c + new Vector3(e.x, -e.y, e.z));
                corners[6] = m.MultiplyPoint3x4(c + new Vector3(-e.x, e.y, e.z));
                corners[7] = m.MultiplyPoint3x4(c + new Vector3(e.x, e.y, e.z));

                for (int k = 0; k < 8; k++)
                {
                    if (!any) { bounds = new Bounds(corners[k], Vector3.zero); any = true; }
                    else bounds.Encapsulate(corners[k]);
                }
            }

            buffer.Clear();
            return any;
        }
    }
}
