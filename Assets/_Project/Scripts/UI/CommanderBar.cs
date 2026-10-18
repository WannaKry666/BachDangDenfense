using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Khối anh hùng: chân dung Ngô Quyền, máu thuyền soái và hai ô quân lệnh.
    ///
    /// Hệ thống kỹ năng bấm phím số là chạy, nhưng không có gì trên màn hình
    /// nói rằng các phím đó tồn tại — nên phải có thanh này. Ô nào không có
    /// quân lệnh thì ẩn đi. Quân lệnh chỉ bị giới hạn bởi hồi chiêu.
    ///
    /// Phần quan trọng nhất ở đây là DÒNG BÁO TỪ CHỐI. CommanderAbilities đã
    /// phát sẵn CastRejected kèm lý do ("Còn hồi 12s", "Quá xa soái kỳ",
    /// "Thuyền soái bị đánh chìm"). Không hiện ra thì người chơi bấm phím, thấy
    /// không có gì xảy ra, và kết luận là game hỏng.
    /// </summary>
    public sealed class CommanderBar : MonoBehaviour
    {
        [SerializeField] CommanderAbilities abilities;

        [Header("Khung anh hùng")]
        [SerializeField] Image portrait;
        [SerializeField] Color portraitDown = new(0.35f, 0.35f, 0.35f, 1f);
        [Tooltip("Màu vòng khung chân dung khi Ngô Quyền đang được chọn.")]
        [SerializeField] Color selectedFrame = new(1f, 0.82f, 0.35f, 1f);

        [Header("Máu thuyền soái")]
        [SerializeField] RectTransform healthFill;
        [SerializeField] Image healthImage;
        [SerializeField] TMP_Text healthText;
        [SerializeField] Color healthNormal = new(0.85f, 0.2f, 0.15f);
        [Tooltip("Màu khi máu dưới 30%.")]
        [SerializeField] Color healthLow = new(1f, 0.45f, 0.2f);

        [Header("Báo từ chối")]
        [SerializeField] TMP_Text messageText;
        [SerializeField] float messageSeconds = 2f;

        AbilitySlot[] slots;
        float messageTimer;
        int describedIndex = -1;   // ô đang được rê chuột, dòng báo đang hiện mô tả của nó

        void Start()
        {
            slots = GetComponentsInChildren<AbilitySlot>(true);
            if (abilities == null) abilities = Object.FindFirstObjectByType<CommanderAbilities>();

            if (healthFill != null && healthFill.parent is RectTransform healthTrack)
                healthWidth = healthTrack.rect.width;

            if (abilities != null)
            {
                foreach (var slot in slots)
                {
                    slot.Fill(AbilityAt(slot.Index));
                    int index = slot.Index;   // đừng bắt biến vòng lặp
                    slot.BindClick(() => OnSkillClicked(index));
                    slot.gameObject.AddComponent<HoverRelay>().Changed = on => OnSkillHover(index, on);
                }

                abilities.CastRejected += OnRejected;
            }

            BindPortrait();

            if (messageText != null)
            {
                messageText.enabled = false;
                // Mô tả quân lệnh dài vài dòng: xuống dòng, phần thừa dâng lên trên.
                messageText.textWrappingMode = TextWrappingModes.Normal;
            }
        }

        // ------------------------------------------------------------ bấm chuột

        void OnSkillClicked(int index)
        {
            if (abilities == null) return;
            // Đang cầm công trình thì bỏ cầm — cú bấm kế tiếp là để thả quân lệnh.
            if (BuildRing.Instance != null) BuildRing.Instance.Cancel();
            abilities.BeginAim(index);
        }

        /// <summary>
        /// Chân dung bấm được: y như bấm vào thuyền Ngô Quyền — chọn ông (bấm lại
        /// thì bỏ chọn). Vùng bấm là cả khung tròn, phủ một tấm trong suốt lên
        /// trên vì mọi mảnh trong khung đều tắt raycast để không chặn chuột.
        /// </summary>
        void BindPortrait()
        {
            if (portrait == null) return;
            if (selection == null) selection = Object.FindFirstObjectByType<CommanderSelection>();

            portraitFrame = FindAncestor(portrait.transform, "Khung Anh Hung");
            var host = portraitFrame != null ? (RectTransform)portraitFrame.transform : portrait.rectTransform;

            var rect = UIBuild.Rect("Vung Bam", host);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.SetAsLastSibling();

            var hit = rect.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = portrait;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var c = button.colors;
            c.normalColor = Color.white;
            c.highlightedColor = new Color(1f, 0.95f, 0.8f, 1f);
            c.selectedColor = Color.white;
            c.pressedColor = new Color(0.7f, 0.66f, 0.6f, 1f);
            c.fadeDuration = 0.08f;
            button.colors = c;
            button.onClick.AddListener(() => { if (selection != null) selection.Toggle(); });
        }

        static Image FindAncestor(Transform from, string name)
        {
            for (var t = from; t != null; t = t.parent)
                if (t.name == name) return t.GetComponent<Image>();
            return null;
        }

        CommanderSelection selection;
        Image portraitFrame;

        void OnDestroy()
        {
            if (abilities != null) abilities.CastRejected -= OnRejected;
        }

        void Update()
        {
            if (combat == null && abilities != null) abilities.TryGetComponent(out combat);

            // Thuyền soái bị đánh chìm: mọi quân lệnh khoá tới khi ông ra lại.
            bool isDown = combat != null && combat.IsDown;

            if (abilities != null)
                foreach (var slot in slots)
                {
                    var data = AbilityAt(slot.Index);
                    if (data == null) continue;

                    slot.Refresh(data, abilities.CooldownRemaining(slot.Index), isDown,
                                 abilities.Aiming == slot.Index);
                }

            // Vòng đồng quanh chân dung sáng vàng khi ông đang được chọn.
            if (portraitFrame != null)
                portraitFrame.color = selection != null && selection.IsSelected ? selectedFrame : Color.white;

            UpdateHealth(isDown);
            UpdateMessage();
        }

        CommanderCombat combat;
        float healthWidth;

        // Health không phát sự kiện hồi máu (máu tự hồi), nên đọc mỗi khung.
        void UpdateHealth(bool isDown)
        {
            if (portrait != null) portrait.color = isDown ? portraitDown : Color.white;

            var health = combat != null ? combat.Health : null;
            float ratio = isDown || health == null ? 0f : health.Normalized;

            if (healthFill != null)
                healthFill.sizeDelta = new Vector2(healthWidth * ratio, healthFill.sizeDelta.y);

            if (healthImage != null)
                healthImage.color = ratio < 0.3f ? healthLow : healthNormal;

            if (healthText == null || health == null) return;

            healthText.text = isDown
                ? L.F("CHÌM — RA LẠI {0}s", Mathf.CeilToInt(combat.RespawnRemaining))
                : Mathf.CeilToInt(health.Current) + " / " + Mathf.RoundToInt(health.MaxHealth);
        }

        void UpdateMessage()
        {
            if (messageText == null || messageTimer <= 0f) return;

            messageTimer -= Time.unscaledDeltaTime;
            if (messageTimer > 0f) return;

            messageText.enabled = false;
        }

        /// <summary>
        /// Rê chuột lên ô quân lệnh thì dòng báo đọc mô tả của nó, giữ tới khi
        /// con trỏ rời ô. Lý do từ chối đang hiện thì nhường nó.
        /// </summary>
        void OnSkillHover(int index, bool entered)
        {
            if (messageText == null) return;

            if (entered)
            {
                var data = AbilityAt(index);
                if (messageTimer > 0f || data == null || string.IsNullOrEmpty(data.description)) return;
                describedIndex = index;
                messageText.text = L.T(data.displayName) + ": " + L.T(data.description);
                messageText.enabled = true;
                return;
            }

            if (describedIndex != index) return;
            describedIndex = -1;
            if (messageTimer <= 0f) messageText.enabled = false;
        }

        void OnRejected(int index, string reason)
        {
            if (messageText == null) return;

            var data = AbilityAt(index);
            messageText.text = (data != null ? L.T(data.displayName) + ": " : "") + reason;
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
