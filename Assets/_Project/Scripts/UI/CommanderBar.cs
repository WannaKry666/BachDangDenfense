using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Thanh quân lệnh và thanh uy tín.
    ///
    /// Hệ thống kỹ năng bấm phím số là chạy, nhưng không có gì trên màn hình
    /// nói rằng các phím đó tồn tại — nên phải có thanh này. Ô nào không có
    /// quân lệnh (nay chỉ còn hai: Nghi binh, Trống thúc quân) thì ẩn đi.
    ///
    /// Phần quan trọng nhất ở đây là DÒNG BÁO TỪ CHỐI. CommanderAbilities đã
    /// phát sẵn CastRejected kèm lý do ("Còn hồi 12s", "Thiếu 15 uy tín",
    /// "Thuyền soái bị đánh chìm"). Không hiện ra thì người chơi bấm phím, thấy
    /// không có gì xảy ra, và kết luận là game hỏng.
    /// </summary>
    public sealed class CommanderBar : MonoBehaviour
    {
        [SerializeField] CommanderAbilities abilities;

        [Header("Uy tín")]
        [SerializeField] RectTransform prestigeFill;
        [SerializeField] Image prestigeImage;
        [SerializeField] TMP_Text prestigeText;

        [Header("Báo từ chối")]
        [SerializeField] TMP_Text messageText;
        [SerializeField] float messageSeconds = 2f;

        [Header("Màu thanh uy tín")]
        [SerializeField] Color normal = new(0.78f, 0.62f, 0.28f);
        [SerializeField] Color boosted = new(0.92f, 0.78f, 0.35f);
        [SerializeField] Color suppressed = new(0.62f, 0.26f, 0.24f);

        AbilitySlot[] slots;
        PrestigeSystem prestige;
        float fullWidth;
        float messageTimer;

        void Start()
        {
            slots = GetComponentsInChildren<AbilitySlot>(true);
            if (abilities == null) abilities = Object.FindFirstObjectByType<CommanderAbilities>();

            if (prestigeFill != null && prestigeFill.parent is RectTransform track)
                fullWidth = track.rect.width;

            if (abilities != null)
            {
                foreach (var slot in slots)
                    slot.Fill(AbilityAt(slot.Index));

                abilities.CastRejected += OnRejected;
            }

            prestige = PrestigeSystem.Instance;
            if (messageText != null) messageText.enabled = false;
        }

        void OnDestroy()
        {
            if (abilities != null) abilities.CastRejected -= OnRejected;
        }

        void Update()
        {
            if (prestige == null) prestige = PrestigeSystem.Instance;
            if (combat == null && abilities != null) abilities.TryGetComponent(out combat);

            // Thuyền soái bị đánh chìm: mọi quân lệnh khoá tới khi ông ra lại.
            bool isDown = combat != null && combat.IsDown;

            if (abilities != null)
                foreach (var slot in slots)
                {
                    var data = AbilityAt(slot.Index);
                    if (data == null) continue;

                    bool afford = prestige == null || prestige.Current >= data.prestigeCost;
                    slot.Refresh(data, abilities.CooldownRemaining(slot.Index), afford, isDown);
                }

            UpdatePrestige(isDown);
            UpdateMessage();
        }

        CommanderCombat combat;

        void UpdatePrestige(bool isDown)
        {
            if (prestige == null) return;

            if (prestigeFill != null)
                prestigeFill.sizeDelta =
                    new Vector2(fullWidth * prestige.Normalized, prestigeFill.sizeDelta.y);

            if (prestigeImage != null)
                prestigeImage.color = isDown ? suppressed
                                    : prestige.IsBoosted ? boosted : normal;

            if (prestigeText == null) return;

            prestigeText.text = isDown
                ? "THUYỀN CHÌM  " + Mathf.CeilToInt(combat.RespawnRemaining) + "s"
                : "UY TÍN  " + Mathf.FloorToInt(prestige.Current)
                  + "/" + Mathf.RoundToInt(prestige.maximum);
        }

        void UpdateMessage()
        {
            if (messageText == null || messageTimer <= 0f) return;

            messageTimer -= Time.unscaledDeltaTime;
            if (messageTimer > 0f) return;

            messageText.enabled = false;
        }

        void OnRejected(int index, string reason)
        {
            if (messageText == null) return;

            var data = AbilityAt(index);
            messageText.text = (data != null ? data.displayName + ": " : "") + reason;
            messageText.enabled = true;

            // Đếm bằng unscaled: trận chạy ở timeScale 8 lúc thử nghiệm, dùng
            // deltaTime thường thì dòng báo nháy qua trong một phần tám giây.
            messageTimer = messageSeconds;
        }

        AbilityData AbilityAt(int index)
        {
            if (abilities == null) return null;
            var list = abilities.Abilities;
            return list != null && index >= 0 && index < list.Count ? list[index] : null;
        }
    }
}
