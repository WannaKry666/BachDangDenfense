using System;
using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Bộ quân lệnh của Ngô Quyền: hồi chiêu, chọn mục tiêu.
    ///
    /// Cố tình TÁCH KHỎI CommanderController. Bản chủ soái đứng yên và bản
    /// anh hùng di động dùng chung y hệt lớp này — khác biệt duy nhất là có
    /// gắn NavMeshAgent hay không. Nhờ vậy cho ông chạy được sau này là phần
    /// cộng thêm, không phải viết lại.
    /// </summary>
    public sealed class CommanderAbilities : MonoBehaviour
    {
        [SerializeField] AbilityData[] abilities = new AbilityData[5];
        [SerializeField] Camera worldCamera;

        [Tooltip("Quân lệnh chỉ ra được trong bấy nhiêu ô quanh Ngô Quyền.\n\n" +
                 "Đây là một dòng luật làm cho toàn bộ việc di chuyển có nghĩa: " +
                 "muốn thả quân lệnh ở cửa sông thì phải thân chinh đi tới đó. " +
                 "Ông vẫn không chém ai — ông thắng bằng quyết định về thời điểm " +
                 "VÀ VỊ TRÍ. Quân lệnh toàn cục thì miễn, lệnh toàn quân ra được " +
                 "từ bất cứ đâu.")]
        [Min(1f)] public float commandRadiusInCells = 8f;

        [Tooltip("Bật: quân lệnh thả được ở bất kỳ đâu trên bản đồ — Ngô Quyền là chủ soái " +
                 "đứng trên đài chỉ huy, không thân chinh (docs/PLAN-Gameplay-BamSu-TD.md).\n" +
                 "Tắt: chỉ trong commandRadiusInCells quanh ông, như bản anh hùng lái thuyền.")]
        public bool globalRange = true;

        public float CommandRadiusWorld =>
            commandRadiusInCells * (GridManager.Instance != null ? GridManager.Instance.CellSize : 1f);

        float[] cooldowns;

        public IReadOnlyList<AbilityData> Abilities => abilities;

        /// <summary>Tham số: chỉ số quân lệnh, và thời gian hồi còn lại.</summary>
        public event Action<int, float> CooldownChanged;

        /// <summary>Tham số: chỉ số quân lệnh vừa dùng.</summary>
        public event Action<int> Cast;

        [Tooltip("Màu vòng sáng lan ra khi quân lệnh rơi xuống.")]
        [SerializeField] Color castPulseColor = new(1f, 0.85f, 0.45f, 0.8f);

        /// <summary>Tham số: chỉ số, và lý do không dùng được.</summary>
        public event Action<int, string> CastRejected;

        [Header("Ngắm bằng chuột")]
        [Tooltip("Màu vòng vùng tác dụng bám theo con trỏ khi đang ngắm.")]
        [SerializeField] Color aimColor = new(1f, 0.85f, 0.45f, 0.7f);
        [Tooltip("Màu vòng khi con trỏ nằm ngoài tầm ra lệnh.")]
        [SerializeField] Color aimFarColor = new(0.9f, 0.3f, 0.25f, 0.7f);
        [Min(0.02f)][SerializeField] float aimRingWidth = 0.25f;

        /// <summary>Bộ quân lệnh trong trận — thanh xây gọi để huỷ ngắm khi người chơi cầm công trình.</summary>
        public static CommanderAbilities Current { get; private set; }

        /// <summary>Khung hình mà phím Esc đã dùng để huỷ ngắm — menu tạm dừng nhường.</summary>
        public static int EscapeConsumedFrame { get; private set; } = -1;

        /// <summary>Quân lệnh đang chờ người chơi chỉ chỗ thả, hoặc -1.</summary>
        public int Aiming => aiming;

        int aiming = -1;
        GroundRing aimRing;

        void Awake()
        {
            cooldowns = new float[abilities != null ? abilities.Length : 0];
            if (worldCamera == null) worldCamera = Camera.main;
            Current = this;
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (aiming >= 0) PointerArbiter.MenuOpen = false;
            if (aimRing != null) Destroy(aimRing.gameObject);
        }

        void Update()
        {
            TickCooldowns();
            ReadInput();
            UpdateAim();
        }

        void TickCooldowns()
        {
            for (int i = 0; i < cooldowns.Length; i++)
            {
                if (cooldowns[i] <= 0f) continue;

                cooldowns[i] -= Time.deltaTime;
                if (cooldowns[i] <= 0f)
                {
                    cooldowns[i] = 0f;
                    CooldownChanged?.Invoke(i, 0f);
                }
            }
        }

        void ReadInput()
        {
            var keys = Keyboard.current;
            if (keys == null) return;
            // Menu / màn kết thúc / phim đang chiếu: phím số không ra quân lệnh.
            if (MatchDirector.InputLocked) return;

            if (keys.digit1Key.wasPressedThisFrame) QuickCast(0);
            if (keys.digit2Key.wasPressedThisFrame) QuickCast(1);
            if (keys.digit3Key.wasPressedThisFrame) QuickCast(2);
            if (keys.digit4Key.wasPressedThisFrame) QuickCast(3);
            if (keys.digit5Key.wasPressedThisFrame) QuickCast(4);
        }

        // Phím số vẫn thả ngay tại con trỏ như cũ; đang ngắm dở thì bỏ ngắm.
        void QuickCast(int index)
        {
            CancelAim();
            TryCast(index);
        }

        // ------------------------------------------------------------ ngắm bằng chuột

        /// <summary>
        /// Bấm vào ô quân lệnh trên HUD. Quân lệnh toàn cục thì ra luôn; còn lại
        /// vào chế độ ngắm — vòng vùng tác dụng bám theo con trỏ, bấm trái lên
        /// bản đồ để thả, chuột phải hoặc Esc để huỷ, bấm lại đúng ô cũng huỷ.
        /// Lúc bấm ô thì con trỏ đang nằm trên HUD, nên không thể thả ngay tại
        /// con trỏ như phím số.
        /// </summary>
        public void BeginAim(int index)
        {
            var ability = Get(index);
            if (ability == null) return;
            if (aiming == index) { CancelAim(); return; }

            CancelAim();
            if (ability.targeting == AbilityTargeting.Global) { TryCast(index); return; }

            // Từ chối sớm những gì không cần chỗ thả cũng biết — đỡ phải ngắm xong mới bị báo.
            if (cooldowns[index] > 0f)
            {
                CastRejected?.Invoke(index, L.F("Còn hồi {0:F0}s", cooldowns[index]));
                return;
            }

            aiming = index;
            // Giữ cú bấm kế tiếp cho việc thả: không chọn tháp, không chọn ông.
            PointerArbiter.MenuOpen = true;
        }

        public void CancelAim()
        {
            if (aiming < 0) return;
            aiming = -1;
            PointerArbiter.MenuOpen = false;
            if (aimRing != null) aimRing.Hide();
        }

        void UpdateAim()
        {
            if (aiming < 0) return;

            // Nơi khác (thanh xây huỷ cầm) đã nhả cờ — thôi ngắm.
            if (!PointerArbiter.MenuOpen)
            {
                aiming = -1;
                if (aimRing != null) aimRing.Hide();
                return;
            }

            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame)
            {
                EscapeConsumedFrame = Time.frameCount;
                CancelAim();
                return;
            }
            if (PointerArbiter.RightClicked) { CancelAim(); return; }

            var ability = Get(aiming);
            if (ability == null || cooldowns[aiming] > 0f) { CancelAim(); return; }

            ShowAimRing(ability);

            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            if (PointerArbiter.IsOverUI || PointerArbiter.RightDragging) return;

            int index = aiming;
            PointerArbiter.ConsumeLeftClick();
            // Thả hụt (quá tầm, ngoài bản đồ) thì vẫn giữ ngắm để người chơi chỉ lại.
            if (TryCast(index)) CancelAim();
        }

        void ShowAimRing(AbilityData ability)
        {
            if (aimRing == null)
            {
                aimRing = GroundRing.Create("Vong Ngam Quan Lenh", null);
                aimRing.SetDrape(true);
            }

            if (PointerArbiter.IsOverUI || !TryResolveTarget(ability, out var context))
            {
                aimRing.Hide();
                return;
            }

            aimRing.transform.position = context.Point;
            aimRing.Show(ability.RadiusWorld, aimRingWidth,
                         OutOfCommandRange(context.Point) ? aimFarColor : aimColor);
        }

        public float CooldownRemaining(int index) =>
            cooldowns != null && index >= 0 && index < cooldowns.Length ? cooldowns[index] : 0f;

        public bool IsReady(int index) => Get(index) != null && CooldownRemaining(index) <= 0f;

        AbilityData Get(int index) =>
            abilities != null && index >= 0 && index < abilities.Length ? abilities[index] : null;

        /// <summary>Ra quân lệnh, lấy mục tiêu từ vị trí con trỏ.</summary>
        public bool TryCast(int index)
        {
            var ability = Get(index);
            if (ability == null) return false;

            if (!TryResolveTarget(ability, out var context))
            {
                CastRejected?.Invoke(index, L.T("Chỉ vào trong bản đồ"));
                return false;
            }

            // Quá tầm thì từ chối ở ĐÂY, trước khi vào hồi chiêu.
            if (ability.targeting != AbilityTargeting.Global && OutOfCommandRange(context.Point))
            {
                CastRejected?.Invoke(index, L.T("Quá xa soái kỳ"));
                return false;
            }

            return TryCastAt(index, context);
        }

        /// <summary>
        /// Ra quân lệnh vào một điểm chỉ định. Tách riêng để kịch bản thử,
        /// màn hướng dẫn và sau này là AI đều gọi được mà không cần con trỏ.
        /// </summary>
        public bool TryCastAt(int index, in AbilityContext context)
        {
            var ability = Get(index);
            if (ability == null) return false;
            if (MatchDirector.InputLocked) return false;

            var director = MatchDirector.Instance;
            if (director != null && (director.State == MatchState.Planting || director.State == MatchState.Rising))
            {
                CastRejected?.Invoke(index, L.T("Chưa vào trận"));
                return false;
            }

            if (cooldowns[index] > 0f)
            {
                CastRejected?.Invoke(index, L.F("Còn hồi {0:F0}s", cooldowns[index]));
                return false;
            }

            if (!ability.CanExecute(context, out string reason))
            {
                CastRejected?.Invoke(index, string.IsNullOrEmpty(reason) ? L.T("Chưa dùng được") : reason);
                return false;
            }

            ability.Execute(context);

            cooldowns[index] = ability.cooldown;
            CooldownChanged?.Invoke(index, ability.cooldown);
            Cast?.Invoke(index);

            // Vòng lan ra đúng bằng vùng tác dụng, để người chơi thấy nó phủ tới đâu.
            // Quân lệnh toàn cục phủ cả bản đồ và tự vẽ sóng riêng (Trống: WarDrumVfx).
            if (ability.targeting != AbilityTargeting.Global)
                ImpactVfx.CastPulse(context.Point, ability.RadiusWorld, castPulseColor);
            return true;
        }

        /// <summary>Điểm chỉ định có nằm ngoài tầm ra lệnh không.</summary>
        public bool OutOfCommandRange(Vector3 point)
        {
            if (globalRange) return false;
            Vector3 flat = point - transform.position;
            flat.y = 0f;
            return flat.sqrMagnitude > CommandRadiusWorld * CommandRadiusWorld;
        }

        /// <summary>Quân lệnh toàn cục thì không cần chỉ đâu; còn lại lấy điểm dưới con trỏ.</summary>
        bool TryResolveTarget(AbilityData ability, out AbilityContext context)
        {
            if (ability.targeting == AbilityTargeting.Global)
            {
                context = new AbilityContext(transform.position, default, false);
                return true;
            }

            var grid = GridManager.Instance;
            var mouse = Mouse.current;
            if (grid == null || worldCamera == null || mouse == null)
            {
                context = default;
                return false;
            }

            var ray = worldCamera.ScreenPointToRay(mouse.position.ReadValue());
            if (!grid.TryRaycastCell(ray, out var cell))
            {
                context = default;
                return false;
            }

            context = new AbilityContext(grid.CellToWorld(cell), cell, true);
            return true;
        }
    }
}
