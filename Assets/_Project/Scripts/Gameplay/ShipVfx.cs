using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Hai hiệu ứng cho thuyền: lửa cháy khi dính hoả tiễn, và mảnh vỡ khi chìm.
    ///
    /// Cả hai đều là TÍN HIỆU chứ không phải trang trí:
    ///
    ///  · Lửa nói cho người chơi biết con thuyền này đang mất máu dần và không
    ///    cần bắn thêm. Không có nó thì tháp cứ dồn đạn vào một mục tiêu đằng
    ///    nào cũng chết, trong khi con bên cạnh đi lọt.
    ///  · Mảnh vỡ xác nhận cú giết. Thuyền biến mất trong một khung hình thì
    ///    mắt không kịp ghi nhận, và con số thưởng bay lên trông như vô cớ.
    ///
    /// Hệ hạt dựng bằng mã lúc chạy thay vì prefab: mỗi loại thuyền một kích
    /// thước, mà một prefab dùng chung thì lửa trên mông đồng to bằng lửa trên
    /// kỳ hạm. Dựng tại chỗ thì đo được thân thuyền rồi co theo.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public sealed class ShipVfx : MonoBehaviour
    {
        [Tooltip("Hạt lửa mỗi giây trên mỗi đơn vị chiều dài thân.")]
        [SerializeField] float fireDensity = 7f;

        [Tooltip("Số mảnh văng ra khi chìm.")]
        [SerializeField] int debrisCount = 26;

        static Material fireMaterial;
        static Material debrisMaterial;

        Health health;
        BurningStatus burning;
        ParticleSystem fire;
        float bodyLength = 1f;
        float bodyHeight = 1f;

        void Awake()
        {
            health = GetComponent<Health>();
            burning = GetComponent<BurningStatus>();
            Measure();
            BuildFire();
        }

        void OnEnable()
        {
            if (health != null) health.Died += OnDied;
        }

        void OnDisable()
        {
            if (health != null) health.Died -= OnDied;
        }

        /// <summary>BurningStatus.Apply gọi khi vừa gắn vệt cháy lên thuyền này.</summary>
        public void Bind(BurningStatus status) => burning = status;

        void Update()
        {
            if (fire == null) return;

            bool shouldBurn = burning != null && burning.IsBurning;

            if (shouldBurn == fire.isEmitting) return;
            if (shouldBurn) fire.Play();
            else fire.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        void Measure()
        {
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            bodyLength = Mathf.Max(bounds.size.x, bounds.size.z);
            bodyHeight = Mathf.Max(bounds.size.y, 0.2f);
        }

        void BuildFire()
        {
            var go = new GameObject("Lua");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * (bodyHeight * 0.35f);

            fire = go.AddComponent<ParticleSystem>();
            fire.Stop();

            var main = fire.main;
            main.startLifetime = 0.75f;
            main.startSpeed = 1.1f;
            main.startSize = bodyHeight * 0.30f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.72f, 0.24f), new Color(0.92f, 0.34f, 0.12f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 120;

            var emission = fire.emission;
            emission.rateOverTime = fireDensity * bodyLength;

            // Rải dọc thân, không phun ra từ một điểm: cả con thuyền bốc cháy
            // chứ không phải có cái đuốc cắm trên boong.
            var shape = fire.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(bodyLength * 0.55f, bodyHeight * 0.3f, bodyLength * 0.22f);

            var overLifetime = fire.sizeOverLifetime;
            overLifetime.enabled = true;
            overLifetime.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.1f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = FireMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>
        /// Mảnh vỡ dựng thành một object RỜI, không phải con của thuyền: thuyền
        /// bị huỷ ngay sau khi chết, con của nó chết theo và hiệu ứng biến mất
        /// trước khi kịp thấy.
        /// </summary>
        void OnDied(Object killer)
        {
            GameAudio.Play(Sfx.ShipSink);

            var go = new GameObject("Manh Vo");
            go.transform.position = transform.position + Vector3.up * (bodyHeight * 0.3f);

            var burst = go.AddComponent<ParticleSystem>();
            burst.Stop();

            var main = burst.main;
            main.startLifetime = 1.5f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(
                bodyHeight * 0.08f, bodyHeight * 0.22f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.32f, 0.24f, 0.16f), new Color(0.52f, 0.42f, 0.30f));
            main.gravityModifier = 1.4f;      // mảnh gỗ rơi xuống nước
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = false;
            main.duration = 0.3f;
            main.maxParticles = 64;

            var emission = burst.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)debrisCount) });

            var shape = burst.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = bodyLength * 0.25f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = DebrisMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            burst.Play();
            Destroy(go, main.startLifetime.constantMax + main.duration);
        }

        static Material FireMaterial() => fireMaterial != null
            ? fireMaterial
            : fireMaterial = VfxMaterials.Particle(new Color(1f, 0.6f, 0.2f), additive: true);

        static Material DebrisMaterial() => debrisMaterial != null
            ? debrisMaterial
            : debrisMaterial = VfxMaterials.Particle(new Color(0.42f, 0.33f, 0.22f), additive: false);
    }
}
