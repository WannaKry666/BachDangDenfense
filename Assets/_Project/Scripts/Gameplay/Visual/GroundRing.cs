using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Một vòng khuyên phẳng vẽ sát mặt đất: tầm ra lệnh, vùng bị trấn áp,
    /// cú lan của quân lệnh.
    ///
    /// Trước đây mọi bán kính trong game chỉ tồn tại dưới dạng Gizmo — người
    /// làm game thấy trong Editor, người chơi thì không bao giờ thấy. Một luật
    /// mà người chơi không nhìn thấy là một luật họ phải đoán.
    ///
    /// Vòng là một GameObject RỜI, không phải con của thứ nó bám theo. Ngô
    /// Quyền nhấp nhô theo animation chạy và xoay theo hướng bước; làm
    /// con thì vòng nhún và nghiêng theo, trông như cái đĩa lắc trên khay.
    /// </summary>
    public sealed class GroundRing : MonoBehaviour
    {
        [Tooltip("Nhô lên khỏi mặt lưới bấy nhiêu để khỏi chìm vào địa hình.")]
        [SerializeField] float lift = 0.08f;

        Transform follow;
        MeshFilter meshFilter;
        MeshRenderer meshRenderer;
        Material material;
        Mesh mesh;

        float radius = -1f;
        float width = -1f;
        Color color = Color.white;
        float pulseSpeed;
        float pulseDepth;

        public bool Visible => meshRenderer != null && meshRenderer.enabled;

        /// <summary>Dựng một vòng mới bám theo một transform (null thì đứng yên).</summary>
        public static GroundRing Create(string name, Transform follow)
        {
            var go = new GameObject(name);
            var ring = go.AddComponent<GroundRing>();
            ring.follow = follow;
            ring.Build();
            return ring;
        }

        void Build()
        {
            meshFilter = gameObject.AddComponent<MeshFilter>();
            meshRenderer = gameObject.AddComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;

            material = VfxMaterials.Overlay(color);
            meshRenderer.sharedMaterial = material;
            meshRenderer.enabled = false;

            mesh = new Mesh { name = "GroundRing" };
            meshFilter.sharedMesh = mesh;
        }

        /// <summary>Hiện vòng với bán kính, bề dày và màu cho trước.</summary>
        public void Show(float ringRadius, float ringWidth, Color ringColor)
        {
            if (!Mathf.Approximately(ringRadius, radius) || !Mathf.Approximately(ringWidth, width))
            {
                radius = ringRadius;
                width = ringWidth;
                Rebuild();
            }

            color = ringColor;
            if (pulseSpeed <= 0f) VfxMaterials.SetColor(material, color);

            meshRenderer.enabled = true;
            Place();
        }

        /// <summary>Nhấp nháy độ đậm. speed 0 là tắt nhấp nháy.</summary>
        public void SetPulse(float speed, float depth = 0.5f)
        {
            pulseSpeed = speed;
            pulseDepth = Mathf.Clamp01(depth);
            if (speed <= 0f) VfxMaterials.SetColor(material, color);
        }

        public void Hide()
        {
            if (meshRenderer != null) meshRenderer.enabled = false;
        }

        public void SetFollow(Transform target) => follow = target;

        bool drape;
        Vector3[] flat;
        Vector3[] draped;

        /// <summary>
        /// Cho vòng ÔM THEO mặt đất thay vì nằm phẳng ở cao độ tâm. Cần cho vòng
        /// rộng — tầm máy bắn đá 28 đơn vị cắt qua cả gò lẫn lòng sông: nằm phẳng
        /// thì gò cao nuốt mất từng đoạn vòng (shader Unlit của URP không cho vẽ
        /// đè qua material), còn trên sông thì vòng lơ lửng. Mỗi đỉnh lấy cao độ
        /// lớn hơn giữa mặt đất và mặt nước lúc đó (nước lên xuống theo triều).
        /// </summary>
        public void SetDrape(bool on)
        {
            drape = on;
            if (!on && flat != null && mesh != null)
            {
                mesh.vertices = flat;
                mesh.RecalculateBounds();
            }
        }

        void Drape()
        {
            if (flat == null || flat.Length != mesh.vertexCount) flat = mesh.vertices;
            if (draped == null || draped.Length != flat.Length) draped = new Vector3[flat.Length];

            var tide = TideSystem.Instance;
            float gridY = GridManager.Instance != null ? GridManager.Instance.Origin.y : 0f;
            float waterY = tide != null ? tide.WaterY : float.NegativeInfinity;
            Vector3 centre = transform.position;

            for (int i = 0; i < flat.Length; i++)
            {
                Vector3 world = centre + flat[i];
                float y = Mathf.Max(TerrainSurface.Height(world, gridY), waterY) + lift;
                draped[i] = new Vector3(flat[i].x, y - centre.y, flat[i].z);
            }

            mesh.vertices = draped;
            mesh.RecalculateBounds();
        }

        void LateUpdate()
        {
            if (!Visible) return;

            Place();
            if (drape) Drape();

            if (pulseSpeed > 0f)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed * Mathf.PI * 2f);
                var c = color;
                c.a *= 1f - pulseDepth * wave;
                VfxMaterials.SetColor(material, c);
            }
        }

        void Place()
        {
            Vector3 p = follow != null ? follow.position : transform.position;
            // Mặt đất thật dưới tâm vòng, không phải mặt phẳng lưới: Ngô Quyền
            // đứng trên gò thì vòng phải nằm trên gò, không chìm dưới đất.
            float gridY = GridManager.Instance != null ? GridManager.Instance.Origin.y : 0f;
            p.y = Mathf.Max(gridY, TerrainSurface.Height(p, gridY)) + lift;
            transform.SetPositionAndRotation(p, Quaternion.identity);
        }

        void Rebuild()
        {
            BuildAnnulus(mesh, radius, width, Mathf.Clamp(Mathf.CeilToInt(radius * 6f), 32, 128));
            flat = null; // mesh phẳng mới — Drape lấy lại khuôn ở lần kế
        }

        /// <summary>Vòng khuyên phẳng trên mặt XZ, tâm tại gốc.</summary>
        public static void BuildAnnulus(Mesh target, float outerRadius, float ringWidth, int segments)
        {
            float inner = Mathf.Max(0f, outerRadius - ringWidth);

            var vertices = new Vector3[segments * 2];
            var uvs = new Vector2[segments * 2];
            var triangles = new int[segments * 6];

            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));

                vertices[i * 2] = dir * outerRadius;
                vertices[i * 2 + 1] = dir * inner;
                uvs[i * 2] = new Vector2(i / (float)segments, 1f);
                uvs[i * 2 + 1] = new Vector2(i / (float)segments, 0f);

                int next = (i + 1) % segments;
                int t = i * 6;
                triangles[t] = i * 2;
                triangles[t + 1] = next * 2;
                triangles[t + 2] = i * 2 + 1;
                triangles[t + 3] = i * 2 + 1;
                triangles[t + 4] = next * 2;
                triangles[t + 5] = next * 2 + 1;
            }

            target.Clear();
            target.vertices = vertices;
            target.uv = uvs;
            target.triangles = triangles;
            target.RecalculateNormals();
            target.RecalculateBounds();
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }
    }
}
