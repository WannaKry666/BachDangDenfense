using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Một ô quân lệnh.
    ///
    /// Hồi chiêu vẽ bằng một tấm che DÂNG TỪ DƯỚI LÊN chứ không phải con số
    /// đếm ngược đơn thuần. Người chơi đang nhìn mặt sông, họ cần đọc được
    /// "sắp xong chưa" bằng khoé mắt; con số bắt phải đọc và trừ nhẩm.
    ///
    /// Vẫn có số giây bên cạnh, vì lúc cân nhắc dùng chiêu cuối thì 3 giây và
    /// 30 giây là hai quyết định khác hẳn nhau.
    /// </summary>
    public sealed class AbilitySlot : MonoBehaviour
    {
        [SerializeField] int index;
        [SerializeField] Image background;
        [SerializeField] RectTransform cooldownVeil;
        [SerializeField] TMP_Text keyText;
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text costText;
        [SerializeField] TMP_Text timerText;
        [Tooltip("Hình quân lệnh trong lòng ô tròn (AbilityData.icon).")]
        [SerializeField] Image iconImage;

        [Header("Màu nền")]
        [SerializeField] Color ready = new(0.18f, 0.24f, 0.20f, 0.95f);
        [SerializeField] Color waiting = new(0.15f, 0.16f, 0.18f, 0.95f);
        [SerializeField] Color suppressed = new(0.24f, 0.13f, 0.13f, 0.95f);
        [Tooltip("Màu khi đang ngắm chỗ thả quân lệnh này.")]
        [SerializeField] Color aimingTint = new(1f, 0.85f, 0.4f, 1f);

        float veilHeight;
        Image radialVeil;
        bool hasIcon;
        int shownCooldown = -1;   // số giây hồi đang hiện — dựng chuỗi chỉ khi đổi

        public int Index => index;

        void Awake()
        {
            if (cooldownVeil != null && cooldownVeil.parent is RectTransform parent)
                veilHeight = parent.rect.height;

            // Ô tròn: tấm che là Image Filled quét vòng như kim đồng hồ thay vì dâng lên.
            if (cooldownVeil != null && cooldownVeil.TryGetComponent(out Image veil)
                && veil.type == Image.Type.Filled)
                radialVeil = veil;
        }

        /// <summary>
        /// Cho ô bấm được bằng chuột — làm đúng việc phím số làm. Ô đã có Image
        /// vòng đồng thì dùng nó làm vùng bấm; không có thì thêm một tấm trong suốt.
        /// </summary>
        public void BindClick(UnityEngine.Events.UnityAction onClick)
        {
            if (!TryGetComponent(out Button button))
            {
                if (!TryGetComponent(out Image hit))
                {
                    hit = gameObject.AddComponent<Image>();
                    hit.color = new Color(0f, 0f, 0f, 0f);
                }
                hit.raycastTarget = true;

                button = gameObject.AddComponent<Button>();
                button.targetGraphic = hasIcon ? iconImage : hit;
                var c = button.colors;
                c.normalColor = Color.white;
                c.highlightedColor = new Color(1f, 0.95f, 0.8f, 1f);
                c.selectedColor = Color.white;
                c.pressedColor = new Color(0.7f, 0.66f, 0.6f, 1f);
                c.fadeDuration = 0.08f;
                button.colors = c;
                // Không để nút giữ tiêu điểm — nếu không phím Space/Enter sau đó bấm lại nó.
                button.navigation = new Navigation { mode = Navigation.Mode.None };
            }
            button.onClick.AddListener(onClick);
        }

        public void Fill(AbilityData data)
        {
            if (keyText != null) keyText.text = (index + 1).ToString();

            // Ô không có quân lệnh thì ẩn hẳn, đừng để lại một ô mang tên cũ.
            gameObject.SetActive(data != null);
            if (data == null) return;

            if (nameText != null) nameText.text = L.T(data.displayName);

            hasIcon = iconImage != null && data.icon != null;
            if (iconImage != null)
            {
                iconImage.sprite = data.icon;
                iconImage.enabled = hasIcon;
            }

            // Quân lệnh không còn tốn uy tín — chỉ có hồi chiêu.
            if (costText != null) costText.enabled = false;
        }

        /// <param name="locked">Thuyền soái đang chìm — mọi quân lệnh khoá.</param>
        /// <param name="aiming">Đang chờ người chơi chỉ chỗ thả quân lệnh này.</param>
        public void Refresh(AbilityData data, float cooldownLeft, bool locked, bool aiming = false)
        {
            if (data == null) return;

            float total = Mathf.Max(data.cooldown, 0.01f);
            float ratio = Mathf.Clamp01(cooldownLeft / total);

            if (radialVeil != null)
                radialVeil.fillAmount = ratio;
            else if (cooldownVeil != null)
                cooldownVeil.sizeDelta = new Vector2(cooldownVeil.sizeDelta.x, veilHeight * ratio);

            bool cooling = cooldownLeft > 0.05f;
            if (timerText != null)
            {
                timerText.enabled = cooling;
                int secs = Mathf.CeilToInt(cooldownLeft);
                if (cooling && secs != shownCooldown)
                {
                    shownCooldown = secs;
                    // Quân lệnh dùng một lần (Tổng phản công, hồi chiêu ~999 s): ghi "đã dùng" thay vì đếm giây.
                    timerText.text = data.cooldown >= 600f ? L.T("đã dùng") : secs + "s";
                }
            }

            // Không có hình thì số phím nằm giữa ô, chung chỗ với số giây — đang hồi
            // thì nhường. Có hình thì số phím là huy hiệu nhỏ ở góc, luôn hiện.
            if (keyText != null && radialVeil != null) keyText.enabled = hasIcon || !cooling;

            Color tint = locked ? suppressed : cooling ? waiting : aiming ? aimingTint : ready;
            if (background != null) background.color = tint;
            // Hình nhuộm cùng màu với vòng đồng: xám khi đang hồi, đỏ khi bị khoá.
            if (hasIcon) iconImage.color = tint;
        }
    }
}
