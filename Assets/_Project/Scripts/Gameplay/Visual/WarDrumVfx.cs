using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Sóng trống của Trống thúc quân — ba hồi trống, mỗi hồi một vòng sáng
    /// vàng lan từ giữa bản đồ ra tới mép. Trống tác dụng lên MỌI tháp, nên
    /// sóng cũng phải phủ hết bản đồ để người chơi thấy nó tới đâu.
    ///
    /// Vòng nằm phẳng trên mặt nước (theo thuỷ triều). Trên bờ, mỗi tháp tự có
    /// sóng nhỏ và hào quang riêng (<see cref="DrumRallyAura"/>).
    /// </summary>
    public sealed class WarDrumVfx : MonoBehaviour
    {
        public const float BeatGap = DrumRallyAura.BeatPeriod;   // cùng nhịp dùi trống trên WarDrumProp
        const int Beats = 3;
        const float WaveSeconds = 1.4f;
        const float FloatAbove = 0.08f;

        public static readonly Color Gold = new(1f, 0.78f, 0.32f, 0.9f);

        static Texture2D shockwave, aura;
        static bool texturesLoaded;

        Transform[] rings;
        Material[] materials;
        float reach;
        float age;

        /// <summary>Đánh ba hồi trống từ <paramref name="centre"/>, sóng lan xa <paramref name="reach"/>.</summary>
        public static void Pulse(Vector3 centre, float reach)
        {
            if (!Application.isPlaying || reach <= 0f) return;

            var go = new GameObject("Song Trong");
            go.transform.position = centre;
            var vfx = go.AddComponent<WarDrumVfx>();
            vfx.reach = reach;
            vfx.Build();
        }

        /// <summary>
        /// Chỗ sóng trống lan ra: cái trống trận nếu có trong cảnh, không thì giữa
        /// bản đồ. Bán kính đủ chạm góc bản đồ xa nhất tính từ chỗ đó.
        /// </summary>
        public static bool MapCircle(out Vector3 centre, out float reach)
        {
            var grid = GridManager.Instance;
            if (grid == null) { centre = default; reach = 0f; return false; }

            float w = grid.Width * grid.CellSize, h = grid.Height * grid.CellSize;
            var drum = WarDrumProp.Current;
            centre = drum != null ? drum.transform.position : grid.Origin + new Vector3(w * 0.5f, 0f, h * 0.5f);

            reach = 0f;
            for (int i = 0; i < 4; i++)
            {
                var corner = grid.Origin + new Vector3((i & 1) * w, 0f, (i >> 1) * h);
                Vector3 d = corner - centre; d.y = 0f;
                reach = Mathf.Max(reach, d.magnitude);
            }
            return true;
        }

        void Build()
        {
            rings = new Transform[Beats];
            materials = new Material[Beats];
            for (int i = 0; i < Beats; i++)
            {
                materials[i] = Textured(Gold, Shockwave);
                rings[i] = FlatQuad("Vong Trong " + (i + 1), transform, materials[i]);
                rings[i].gameObject.SetActive(false);
            }
            SnapToWater();
        }

        void Update()
        {
            age += Time.deltaTime;
            SnapToWater();

            for (int i = 0; i < Beats; i++)
            {
                float t = (age - i * BeatGap) / WaveSeconds;
                bool on = t > 0f && t < 1f;
                rings[i].gameObject.SetActive(on);
                if (!on) continue;

                // Bật ra nhanh rồi chậm dần, mỏng và mờ khi lan xa.
                float eased = 1f - (1f - t) * (1f - t) * (1f - t);
                rings[i].localScale = Vector3.one * (2f * reach * Mathf.Lerp(0.04f, 1f, eased));
                var c = Gold;
                c.a *= (1f - t) * (i == 0 ? 1f : 0.75f);
                VfxMaterials.SetColor(materials[i], c);
            }

            if (age >= (Beats - 1) * BeatGap + WaveSeconds) Destroy(gameObject);
        }

        void SnapToWater()
        {
            var tide = TideSystem.Instance;
            if (tide == null) return;
            var p = transform.position;
            p.y = tide.WaterY + FloatAbove;
            transform.position = p;
        }

        void OnDestroy()
        {
            if (materials == null) return;
            foreach (var m in materials) if (m != null) Destroy(m);
        }

        // ------------------------------------------------------------ dùng chung với DrumRallyAura

        static void LoadTextures()
        {
            if (texturesLoaded) return;
            texturesLoaded = true;
            shockwave = Resources.Load<Texture2D>("VFX/Drum_Shockwave");
            aura = Resources.Load<Texture2D>("VFX/Drum_Aura");
            if (shockwave != null) shockwave.wrapMode = TextureWrapMode.Clamp;
            if (aura != null) aura.wrapMode = TextureWrapMode.Clamp;
        }

        internal static Texture2D Shockwave { get { LoadTextures(); return shockwave; } }
        internal static Texture2D Aura { get { LoadTextures(); return aura; } }

        /// <summary>Vật liệu cộng màu riêng cho một hiệu ứng (để tự đổi độ mờ), texture nếu có.</summary>
        internal static Material Textured(Color color, Texture2D texture)
        {
            var material = VfxMaterials.Particle(color, additive: true);
            material.SetFloat("_Cull", 0f);
            if (texture != null)
            {
                material.SetTexture("_BaseMap", texture);
                material.SetTexture("_MainTex", texture);
            }
            return material;
        }

        /// <summary>Quad nằm phẳng, không collider, không đổ bóng.</summary>
        internal static Transform FlatQuad(string name, Transform parent, Material material)
        {
            var quad = Quad(name, parent, material);
            quad.localRotation = Quaternion.Euler(90f, 0f, 0f);
            return quad;
        }

        internal static Transform Quad(string name, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }
    }
}
