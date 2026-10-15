using System.Collections.Generic;
using UnityEngine;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Đá thủ tục: khối cầu chia nhỏ (icosphere) đẩy lồi lõm bằng nhiễu 3D.
    ///  - Boulder: tảng đá bờ, cồn đá — dẹt, nhiều mặt vát.
    ///  - KarstTower: tháp đá vôi ngoài khơi — cao, vách có rãnh dọc do nước mưa
    ///    khoét, chân thắt lại (ngấn sóng vỗ) như đảo đá ở Hạ Long.
    /// Mesh đưa về hộp bao đơn vị (-0,5..0,5, đáy tại y = -0,5) để đặt bằng
    /// scale theo kích thước mong muốn.
    /// </summary>
    public static class EnvRockFactory
    {
        public enum Kind { Boulder, KarstTower }

        public static Mesh Build(Kind kind, int seed, int subdiv = 3)
        {
            var verts = new List<Vector3>(); var tris = new List<int>();
            Icosphere(subdiv, verts, tris);
            var rng = new System.Random(seed);
            var off = new Vector3((float)rng.NextDouble() * 100, (float)rng.NextDouble() * 100, (float)rng.NextDouble() * 100);

            for (int i = 0; i < verts.Count; i++)
            {
                var d = verts[i];
                float r;
                if (kind == Kind.Boulder)
                {
                    // Nhiễu gờ (ridged) tạo mặt vát, cộng nhiễu mịn cho sần.
                    float n = Fbm3(d * 1.6f + off, 4);
                    float ridge = 1 - Mathf.Abs(Noise3(d * 2.4f + off * 1.3f) * 2 - 1);
                    r = 1f + (n - 0.5f) * 0.55f + ridge * 0.12f;
                    var p = d * r;
                    p.y *= 0.62f;                                  // dẹt
                    if (p.y < -0.25f) p.y = Mathf.Lerp(p.y, -0.3f, 0.7f); // đáy phẳng để đặt xuống đất
                    verts[i] = p;
                }
                else
                {
                    float h = d.y;                                 // -1..1
                    float ang = Mathf.Atan2(d.z, d.x);
                    float flute = Mathf.Sin(ang * 9f + Noise3(d * 3 + off) * 4f) * 0.07f;
                    float n = Fbm3(new Vector3(d.x * 1.3f, d.y * 3.5f, d.z * 1.3f) + off, 4);
                    // Chân thắt: ngấn sóng ở gần đáy.
                    float notch = Mathf.Exp(-Mathf.Pow((h + 0.78f) / 0.09f, 2)) * 0.28f;
                    r = 0.72f + (n - 0.5f) * 0.6f + flute - notch;
                    // Đỉnh bo tròn, thân gần như trụ đứng.
                    var horiz = new Vector3(d.x, 0, d.z).normalized;
                    float body = Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow(Mathf.Max(0, h - 0.35f) / 0.65f, 2)));
                    var p = horiz * (r * (h > 0.35f ? body : 1f) * 0.5f) + Vector3.up * (h * 1.6f);
                    if (h < -0.9f) p.y = -1.6f * 0.9f;
                    verts[i] = p;
                }
            }

            // Đưa về hộp đơn vị, đáy ở -0,5.
            var b = new Bounds(verts[0], Vector3.zero);
            foreach (var v in verts) b.Encapsulate(v);
            for (int i = 0; i < verts.Count; i++)
            {
                var v = verts[i] - b.center;
                verts[i] = new Vector3(v.x / b.size.x, v.y / b.size.y, v.z / b.size.z);
            }

            var m = new Mesh { name = $"{kind}_{seed}" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            // Bảng icosphere gốc quấn ngược chiều Unity; kiểm pháp tuyến có hướng
            // ra ngoài không, nếu không thì đảo thứ tự tam giác.
            var ns = m.normals; float outward = 0;
            for (int i = 0; i < verts.Count; i++) outward += Vector3.Dot(ns[i], verts[i]);
            if (outward < 0)
            {
                for (int i = 0; i < tris.Count; i += 3) (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
                m.SetTriangles(tris, 0);
                m.RecalculateNormals();
            }
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------ nhiễu 3D
        static float Hash3(int x, int y, int z)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177);
            h = (h ^ (h >> 13)) * 1103515245u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
        }

        static float Noise3(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            float L(float a, float b, float t) => a + (b - a) * t;
            return L(L(L(Hash3(x, y, z), Hash3(x + 1, y, z), fx), L(Hash3(x, y + 1, z), Hash3(x + 1, y + 1, z), fx), fy),
                     L(L(Hash3(x, y, z + 1), Hash3(x + 1, y, z + 1), fx), L(Hash3(x, y + 1, z + 1), Hash3(x + 1, y + 1, z + 1), fx), fy), fz);
        }

        static float Fbm3(Vector3 p, int oct)
        {
            float v = 0, a = 0.5f, s = 0;
            for (int i = 0; i < oct; i++) { v += a * Noise3(p); s += a; p = p * 2.03f + new Vector3(17, 31, 7); a *= 0.5f; }
            return v / s;
        }

        // ------------------------------------------------------------ icosphere
        static void Icosphere(int subdiv, List<Vector3> v, List<int> t)
        {
            float g = (1 + Mathf.Sqrt(5)) / 2;
            v.AddRange(new[]
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
            });
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            t.AddRange(new[]
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            });
            for (int s = 0; s < subdiv; s++)
            {
                var cache = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out int m)) return m;
                    v.Add(((v[a] + v[b]) * 0.5f).normalized);
                    cache[key] = v.Count - 1;
                    return v.Count - 1;
                }
                var nt = new List<int>();
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                t.Clear(); t.AddRange(nt);
            }
        }
    }
}
