using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.Gameplay.Environment
{
    /// <summary>
    /// Đàn cò trắng lượn vòng chậm trên bãi bồi — chi tiết nhỏ làm cửa sông
    /// "sống". Mỗi con là 3 mảnh (thân + 2 cánh) tự dựng lúc chạy, không cần
    /// asset. Cò bay chậm, vỗ cánh thưa rồi lượn (grounded, không lăng xăng).
    /// Bay cao hơn tầm camera gần nhất để không che thuyền.
    /// </summary>
    public sealed class EnvBirdFlock : MonoBehaviour
    {
        [Min(1)] public int count = 14;
        public float radius = 26f;
        public Vector2 heightRange = new(18f, 28f);
        public float speed = 5.5f;
        public float scale = 0.9f;
        public Color color = new(0.93f, 0.92f, 0.88f);

        sealed class Bird
        {
            public Transform body, left, right;
            public float angle, radius, height, phase, speedMul, bank;
        }

        readonly List<Bird> birds = new();
        static Mesh bodyMesh, wingMesh;
        Material mat;

        void Start()
        {
            if (bodyMesh == null) BuildMeshes();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader) { color = color, enableInstancing = true };
            mat.SetFloat("_Smoothness", 0.1f);
            var rng = new System.Random(GetInstanceID());
            for (int i = 0; i < count; i++)
            {
                var b = new Bird
                {
                    angle = (float)rng.NextDouble() * Mathf.PI * 2,
                    radius = radius * (0.55f + (float)rng.NextDouble() * 0.45f),
                    height = Mathf.Lerp(heightRange.x, heightRange.y, (float)rng.NextDouble()),
                    phase = (float)rng.NextDouble() * 10f,
                    speedMul = 0.85f + (float)rng.NextDouble() * 0.3f,
                };
                b.body = Part("Co", bodyMesh, transform);
                b.body.localScale = Vector3.one * scale;
                b.left = Part("Canh T", wingMesh, b.body);
                b.right = Part("Canh P", wingMesh, b.body);
                b.right.localScale = new Vector3(-1, 1, 1);
                birds.Add(b);
            }
        }

        Transform Part(string n, Mesh m, Transform parent)
        {
            var go = new GameObject(n);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            go.layer = 2;
            return go.transform;
        }

        void Update()
        {
            float t = Time.time;
            foreach (var b in birds)
            {
                float w = speed * b.speedMul / Mathf.Max(b.radius, 1f);
                b.angle += w * Time.deltaTime;
                // Vòng lượn méo, lên xuống nhẹ.
                float r = b.radius * (1f + 0.18f * Mathf.Sin(b.angle * 2f + b.phase));
                var p = transform.position + new Vector3(Mathf.Cos(b.angle) * r,
                                                         b.height + Mathf.Sin(t * 0.3f + b.phase) * 1.5f,
                                                         Mathf.Sin(b.angle) * r);
                var tangent = new Vector3(-Mathf.Sin(b.angle), 0, Mathf.Cos(b.angle));
                b.body.SetPositionAndRotation(p, Quaternion.LookRotation(tangent) * Quaternion.Euler(0, 0, -18f));

                // Vỗ cánh theo chu kỳ: 3 nhịp vỗ rồi lượn ~2 giây.
                float cycle = Mathf.Repeat(t * 0.35f + b.phase, 1f);
                float flap = cycle < 0.45f ? Mathf.Sin(cycle / 0.45f * Mathf.PI * 6f) * 32f : 6f;
                b.left.localRotation = Quaternion.Euler(0, 0, flap);
                b.right.localRotation = Quaternion.Euler(0, 0, -flap);
            }
        }

        static void BuildMeshes()
        {
            // Thân: hình thoi dài có cổ; cánh: tam giác thuôn, gốc ở trục thân.
            bodyMesh = new Mesh { name = "Bird_Body" };
            bodyMesh.vertices = new[]
            {
                new Vector3(0, 0, 0.55f), new Vector3(0.06f, 0, 0), new Vector3(-0.06f, 0, 0),
                new Vector3(0, 0.06f, 0), new Vector3(0, -0.05f, 0), new Vector3(0, 0, -0.45f),
            };
            bodyMesh.triangles = new[] { 0, 1, 3, 0, 3, 2, 0, 4, 1, 0, 2, 4, 5, 3, 1, 5, 2, 3, 5, 1, 4, 5, 4, 2 };
            bodyMesh.RecalculateNormals(); bodyMesh.RecalculateBounds();

            // Cánh hai mặt phải có đỉnh RIÊNG cho mặt dưới: dùng chung đỉnh thì
            // RecalculateNormals cộng hai pháp tuyến ngược chiều thành ~0 → cò đen kịt.
            wingMesh = new Mesh { name = "Bird_Wing" };
            var w = new[] { new Vector3(0, 0, 0.16f), new Vector3(0, 0, -0.14f), new Vector3(0.75f, 0.02f, -0.1f), new Vector3(0.45f, 0.01f, 0.08f) };
            wingMesh.vertices = new[] { w[0], w[1], w[2], w[3], w[0], w[1], w[2], w[3] };
            wingMesh.triangles = new[] { 0, 3, 1, 3, 2, 1, 4, 5, 7, 7, 5, 6 };
            wingMesh.RecalculateNormals(); wingMesh.RecalculateBounds();
        }
    }
}
