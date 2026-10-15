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

        [Header("Màu nền")]
        [SerializeField] Color ready = new(0.18f, 0.24f, 0.20f, 0.95f);
        [SerializeField] Color waiting = new(0.15f, 0.16f, 0.18f, 0.95f);
        [SerializeField] Color suppressed = new(0.24f, 0.13f, 0.13f, 0.95f);

        float veilHeight;

        public int Index => index;

        void Awake()
        {
            if (cooldownVeil != null && cooldownVeil.parent is RectTransform parent)
                veilHeight = parent.rect.height;
        }

        public void Fill(AbilityData data)
        {
            if (keyText != null) keyText.text = (index + 1).ToString();

            // Ô không có quân lệnh thì ẩn hẳn, đừng để lại một ô mang tên cũ.
            gameObject.SetActive(data != null);
            if (data == null) return;

            if (nameText != null) nameText.text = data.displayName;
            if (costText != null) costText.text = data.prestigeCost + " uy tín";
        }

        /// <param name="locked">Thuyền soái đang chìm — mọi quân lệnh khoá.</param>
        public void Refresh(AbilityData data, float cooldownLeft, bool canAfford, bool locked)
        {
            if (data == null) return;

            float total = Mathf.Max(data.cooldown, 0.01f);
            float ratio = Mathf.Clamp01(cooldownLeft / total);

            if (cooldownVeil != null)
                cooldownVeil.sizeDelta = new Vector2(cooldownVeil.sizeDelta.x, veilHeight * ratio);

            if (timerText != null)
            {
                bool show = cooldownLeft > 0.05f;
                timerText.enabled = show;
                if (show) timerText.text = Mathf.CeilToInt(cooldownLeft) + "s";
            }

            if (background == null) return;

            if (locked) background.color = suppressed;
            else if (cooldownLeft > 0.05f || !canAfford) background.color = waiting;
            else background.color = ready;
        }
    }
}
