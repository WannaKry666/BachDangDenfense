using System;
using System.Collections.Generic;
using BachDang.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Bộ quân lệnh của Ngô Quyền: hồi chiêu, trừ uy tín, chọn mục tiêu.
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

        void Awake()
        {
            cooldowns = new float[abilities != null ? abilities.Length : 0];
            if (worldCamera == null) worldCamera = Camera.main;
        }

        void Update()
        {
            TickCooldowns();
            ReadInput();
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

            if (keys.digit1Key.wasPressedThisFrame) TryCast(0);
            if (keys.digit2Key.wasPressedThisFrame) TryCast(1);
            if (keys.digit3Key.wasPressedThisFrame) TryCast(2);
            if (keys.digit4Key.wasPressedThisFrame) TryCast(3);
            if (keys.digit5Key.wasPressedThisFrame) TryCast(4);
        }

        public float CooldownRemaining(int index) =>
            cooldowns != null && index >= 0 && index < cooldowns.Length ? cooldowns[index] : 0f;

        public bool IsReady(int index)
        {
            var ability = Get(index);
            if (ability == null || CooldownRemaining(index) > 0f) return false;

            var prestige = PrestigeSystem.Instance;
            return prestige == null || prestige.CanAfford(ability.prestigeCost);
        }

        AbilityData Get(int index) =>
            abilities != null && index >= 0 && index < abilities.Length ? abilities[index] : null;

        /// <summary>Ra quân lệnh, lấy mục tiêu từ vị trí con trỏ.</summary>
        public bool TryCast(int index)
        {
            var ability = Get(index);
            if (ability == null) return false;

            if (!TryResolveTarget(ability, out var context))
            {
                CastRejected?.Invoke(index, "Chỉ vào trong bản đồ");
                return false;
            }

            // Quá tầm thì từ chối ở ĐÂY, trước khi trừ uy tín và vào hồi chiêu.
            if (ability.targeting != AbilityTargeting.Global && OutOfCommandRange(context.Point))
            {
                CastRejected?.Invoke(index, "Quá xa soái kỳ");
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

            var prestige = PrestigeSystem.Instance;

            if (TryGetComponent(out CommanderCombat combat) && combat.IsDown)
            {
                CastRejected?.Invoke(index, $"Thuyền soái bị đánh chìm — ra lại sau {combat.RespawnRemaining:F0}s");
                return false;
            }

            if (cooldowns[index] > 0f)
            {
                CastRejected?.Invoke(index, $"Còn hồi {cooldowns[index]:F0}s");
                return false;
            }

            if (prestige != null && !prestige.CanAfford(ability.prestigeCost))
            {
                float missing = ability.prestigeCost - prestige.Current;
                CastRejected?.Invoke(index, $"Thiếu {missing:F0} uy tín");
                return false;
            }

            if (!ability.CanExecute(context, out string reason))
            {
                CastRejected?.Invoke(index, string.IsNullOrEmpty(reason) ? "Chưa dùng được" : reason);
                return false;
            }

            prestige?.TrySpend(ability.prestigeCost);
            ability.Execute(context);

            cooldowns[index] = ability.cooldown;
            CooldownChanged?.Invoke(index, ability.cooldown);
            Cast?.Invoke(index);

            // Quân lệnh toàn cục lan ra từ chỗ ông đứng, còn lại từ điểm chỉ định —
            // cả hai đều đúng bằng vùng tác dụng, để người chơi thấy nó phủ tới đâu.
            bool global = ability.targeting == AbilityTargeting.Global;
            ImpactVfx.CastPulse(
                global ? transform.position : context.Point,
                ability.RadiusWorld,
                castPulseColor);
            return true;
        }

        /// <summary>Điểm chỉ định có nằm ngoài tầm ra lệnh không.</summary>
        public bool OutOfCommandRange(Vector3 point)
        {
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
