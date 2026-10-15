using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Dựng mesh thủ tục: ống thuôn (thân, cành, rễ, thân tre), tấm lá (card)
    /// uốn hai đoạn, dải cong (tàu dừa nước). Màu đỉnh theo quy ước của shader
    /// BachDang/Vegetation: R lắc cành, G rung lá, B lệch pha, A AO.
    /// </summary>
    public sealed class EnvMeshBuilder
    {
        readonly List<Vector3> v = new();
        readonly List<Vector3> n = new();
        readonly List<Vector4> t = new();
        readonly List<Vector2> uv = new();
        readonly List<Color> c = new();
        readonly List<List<int>> subs = new();

        public EnvMeshBuilder(int submeshes)
        {
            for (int i = 0; i < submeshes; i++) subs.Add(new List<int>());
        }

        public int VertexCount => v.Count;
        public int TriangleCount { get { int s = 0; foreach (var l in subs) s += l.Count / 3; return s; } }

        public int Add(Vector3 p, Vector3 normal, Vector4 tangent, Vector2 texcoord, Color col)
        {
            v.Add(p); n.Add(normal); t.Add(tangent); uv.Add(texcoord); c.Add(col);
            return v.Count - 1;
        }

        public void Tri(int sub, int a, int b, int d) { var l = subs[sub]; l.Add(a); l.Add(b); l.Add(d); }
        public void Quad(int sub, int a, int b, int cc, int d) { Tri(sub, a, b, cc); Tri(sub, a, cc, d); }

        /// <summary>
        /// Ống thuôn dọc một đường gấp khúc. Khung quay theo "parallel
        /// transport" để ống không bị xoắn ở chỗ cong.
        /// </summary>
        /// <param name="sway">Độ lắc cành (màu R) tại từng điểm.</param>
        public void Tube(int sub, IList<Vector3> path, IList<float> radius, int sides, float uTile, float vTile,
                         IList<float> sway, float phase, float aoBase = 1f, bool capEnd = false)
        {
            int count = path.Count;
            if (count < 2) return;
            Vector3 dir0 = (path[1] - path[0]).normalized;
            Vector3 up = Mathf.Abs(Vector3.Dot(dir0, Vector3.up)) > 0.95f ? Vector3.right : Vector3.up;
            Vector3 side = Vector3.Cross(dir0, up).normalized;
            float len = 0;
            int ring0 = v.Count;
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = i < count - 1 ? (path[i + 1] - path[i]).normalized : (path[i] - path[i - 1]).normalized;
                if (i > 0)
                {
                    Vector3 prevDir = (path[i] - path[i - 1]).normalized;
                    Quaternion q = Quaternion.FromToRotation(prevDir, dir);
                    side = (q * side).normalized;
                    len += Vector3.Distance(path[i], path[i - 1]);
                }
                Vector3 bin = Vector3.Cross(side, dir).normalized;
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    Vector3 nr = side * Mathf.Cos(a) + bin * Mathf.Sin(a);
                    Vector3 p = path[i] + nr * radius[i];
                    // Tiếp tuyến theo chiều u (vòng quanh ống); w = -1 để phó
                    // tiếp tuyến trùng chiều v (dọc ống) — xem shader Vegetation.
                    Vector3 tu = -side * Mathf.Sin(a) + bin * Mathf.Cos(a);
                    Vector4 tan = new Vector4(tu.x, tu.y, tu.z, -1);
                    float ao = Mathf.Lerp(aoBase, 1f, i / (float)(count - 1));
                    Add(p, nr, tan, new Vector2(s / (float)sides * uTile, len / vTile), new Color(sway[i], 0, phase, ao));
                }
            }
            int stride = sides + 1;
            for (int i = 0; i < count - 1; i++)
            for (int s = 0; s < sides; s++)
            {
                int a = ring0 + i * stride + s;
                Quad(sub, a, a + stride, a + stride + 1, a + 1);
            }
            if (capEnd)
            {
                Vector3 tip = path[count - 1] + (path[count - 1] - path[count - 2]).normalized * radius[count - 1];
                int ti = Add(tip, (path[count - 1] - path[count - 2]).normalized, Vector4.zero, new Vector2(0.5f, len / vTile), new Color(sway[count - 1], 0, phase, 1));
                int last = ring0 + (count - 1) * stride;
                for (int s = 0; s < sides; s++) Tri(sub, last + s, ti, last + s + 1);
            }
        }

        /// <summary>
        /// Tấm lá uốn: chân ở <paramref name="root"/>, mọc theo <paramref name="dir"/>,
        /// mặt quay về <paramref name="facing"/>. Hai đoạn, đoạn ngoài gập xuống
        /// theo <paramref name="droop"/> để không phẳng như tấm bìa.
        /// Pháp tuyến trộn với <paramref name="softNormal"/> (hướng từ tâm tán ra)
        /// để cả tán sáng tối liền một khối như tán cây thật.
        /// </summary>
        public void Card(int sub, Vector3 root, Vector3 dir, Vector3 facing, float width, float height,
                         float droop, Vector3 softNormal, float softness, float swayRoot, float swayTip,
                         float flutter, float phase, float aoRoot, float aoTip, Rect uvRect)
        {
            dir = dir.normalized;
            Vector3 right = Vector3.Cross(facing, dir).normalized;
            if (right.sqrMagnitude < 1e-4f) right = Vector3.Cross(Vector3.up, dir).normalized;
            Vector3 face = Vector3.Cross(dir, right).normalized;
            Vector3 mid = root + dir * height * 0.5f;
            Vector3 dir2 = (dir - face * droop).normalized;
            Vector3 top = mid + dir2 * height * 0.5f;

            Vector3 N(Vector3 geo) => Vector3.Lerp(geo, softNormal, softness).normalized;
            Vector3 f1 = Vector3.Cross(dir2, right).normalized;
            // w = -1: phó tiếp tuyến = cross(n, t) * w trùng chiều v (dọc tấm lá).
            Vector4 tan = new Vector4(right.x, right.y, right.z, -1);
            float hw = width * 0.5f;

            int b0 = Add(root - right * hw, N(face), tan, new Vector2(uvRect.xMin, uvRect.yMin), new Color(swayRoot, flutter * 0.3f, phase, aoRoot));
            int b1 = Add(root + right * hw, N(face), tan, new Vector2(uvRect.xMax, uvRect.yMin), new Color(swayRoot, flutter * 0.3f, phase, aoRoot));
            float swayMid = Mathf.Lerp(swayRoot, swayTip, 0.5f);
            float aoMid = Mathf.Lerp(aoRoot, aoTip, 0.5f);
            int m0 = Add(mid - right * hw, N((face + f1).normalized), tan, new Vector2(uvRect.xMin, uvRect.center.y), new Color(swayMid, flutter * 0.7f, phase, aoMid));
            int m1 = Add(mid + right * hw, N((face + f1).normalized), tan, new Vector2(uvRect.xMax, uvRect.center.y), new Color(swayMid, flutter * 0.7f, phase, aoMid));
            int t0 = Add(top - right * hw, N(f1), tan, new Vector2(uvRect.xMin, uvRect.yMax), new Color(swayTip, flutter, phase, aoTip));
            int t1 = Add(top + right * hw, N(f1), tan, new Vector2(uvRect.xMax, uvRect.yMax), new Color(swayTip, flutter, phase, aoTip));
            Quad(sub, b0, m0, m1, b1);
            Quad(sub, m0, t0, t1, m1);
        }

        /// <summary>Dải cong nhiều đoạn (tàu lá), bề rộng thay đổi theo chiều dài.</summary>
        public void Ribbon(int sub, IList<Vector3> path, IList<float> width, Vector3 sideHint,
                           IList<float> sway, float flutter, float phase, float twistDeg)
        {
            int count = path.Count;
            int start = v.Count;
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = i < count - 1 ? (path[i + 1] - path[i]).normalized : (path[i] - path[i - 1]).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, dir);
                if (right.sqrMagnitude < 1e-4f) right = sideHint;
                right = Quaternion.AngleAxis(twistDeg * i / (count - 1f), dir) * right.normalized;
                Vector3 face = Vector3.Cross(dir, right).normalized;
                Vector4 tan = new Vector4(right.x, right.y, right.z, -1);
                float vv = i / (count - 1f);
                // Tàu lá khum hình máng: hai mép hơi cụp xuống.
                Vector3 edgeDrop = -face * width[i] * 0.12f;
                Add(path[i] - right * width[i] * 0.5f + edgeDrop, face, tan, new Vector2(0, vv), new Color(sway[i], flutter * vv, phase, Mathf.Lerp(0.55f, 1f, vv)));
                Add(path[i], face, tan, new Vector2(0.5f, vv), new Color(sway[i], flutter * vv * 0.5f, phase, Mathf.Lerp(0.6f, 1f, vv)));
                Add(path[i] + right * width[i] * 0.5f + edgeDrop, face, tan, new Vector2(1, vv), new Color(sway[i], flutter * vv, phase, Mathf.Lerp(0.55f, 1f, vv)));
            }
            for (int i = 0; i < count - 1; i++)
            {
                int a = start + i * 3;
                Quad(sub, a, a + 3, a + 4, a + 1);
                Quad(sub, a + 1, a + 4, a + 5, a + 2);
            }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTangents(t);
            m.SetUVs(0, uv);
            m.SetColors(c);
            m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i, false);
            m.RecalculateBounds();
            m.UploadMeshData(false);
            return m;
        }
    }
}
