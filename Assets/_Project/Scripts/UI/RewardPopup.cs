using System.Collections.Generic;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Con số quân lương bay lên chỗ thuyền vừa chìm, kèm hệ số nhân.
    ///
    /// Đây không phải hiệu ứng trang trí mà là cách duy nhất dạy người chơi hệ
    /// số thưởng. EconomySystem nhân ×3 khi cọc giết và ×1,5 khi giết ở thượng
    /// lưu — hai con số nói thẳng rằng "để chúng vào sâu rồi cho cọc xử" là
    /// lối chơi đúng. Không hiện ra thì người chơi chỉ thấy quân lương nhảy
    /// lung tung và không bao giờ nối được nhân quả.
    ///
    /// Dùng lại các nhãn đã tạo thay vì sinh mới: thuyền chết theo cụm, mà tạo
    /// rồi huỷ object UI liên tục thì dọn rác nấc lên đúng lúc đông nhất.
    /// </summary>
    public sealed class RewardPopup : MonoBehaviour
    {
        [SerializeField] TMP_Text template;
        [SerializeField] int poolSize = 12;

        [Header("Chuyển động")]
        [SerializeField] float lifetime = 1.4f;
        [SerializeField] float riseSpeed = 70f;

        [Header("Màu")]
        [SerializeField] Color plain = new(0.92f, 0.89f, 0.80f);
        [SerializeField] Color bonus = new(0.96f, 0.78f, 0.34f);

        struct Live
        {
            public TMP_Text Label;
            public Vector3 World;
            public float Age;
        }

        readonly List<TMP_Text> pool = new();
        readonly List<Live> live = new();
        EconomySystem economy;
        Camera view;

        void Start()
        {
            if (template == null) { enabled = false; return; }
            template.gameObject.SetActive(false);

            for (int i = 0; i < poolSize; i++)
            {
                var copy = Instantiate(template, template.transform.parent);
                copy.gameObject.SetActive(false);
                pool.Add(copy);
            }

            economy = EconomySystem.Instance;
            if (economy != null) economy.RewardGranted += OnReward;
        }

        void OnDestroy()
        {
            if (economy != null) economy.RewardGranted -= OnReward;
        }

        void LateUpdate()
        {
            if (view == null) view = Camera.main;
            if (view == null) return;

            for (int i = live.Count - 1; i >= 0; i--)
            {
                var item = live[i];
                // Giờ thật (×2/×4 không làm chữ vụt mất), nhưng đứng yên khi tạm dừng.
                item.Age += Time.timeScale > 0f ? Time.unscaledDeltaTime : 0f;

                if (item.Age >= lifetime)
                {
                    item.Label.gameObject.SetActive(false);
                    pool.Add(item.Label);
                    live.RemoveAt(i);
                    continue;
                }

                Vector3 screen = view.WorldToScreenPoint(item.World);

                // Sau lưng camera thì WorldToScreenPoint vẫn trả về toạ độ hợp
                // lệ nhưng lật ngược; không chặn thì con số hiện ở nửa màn đối diện.
                if (screen.z <= 0f)
                {
                    item.Label.enabled = false;
                }
                else
                {
                    item.Label.enabled = true;
                    var rect = (RectTransform)item.Label.transform;
                    rect.position = screen + Vector3.up * (riseSpeed * item.Age);
                }

                float fade = 1f - Mathf.Clamp01(item.Age / lifetime);
                var color = item.Label.color;
                color.a = fade * fade;      // giữ rõ lâu rồi tắt nhanh ở cuối
                item.Label.color = color;

                live[i] = item;
            }
        }

        void OnReward(Vector3 world, int amount, string note)
        {
            if (pool.Count == 0) return;

            var label = pool[^1];
            pool.RemoveAt(pool.Count - 1);

            bool multiplied = !string.IsNullOrEmpty(note);
            label.text = multiplied ? "+" + amount + "\n" + note : "+" + amount;
            label.color = multiplied ? bonus : plain;
            label.gameObject.SetActive(true);

            live.Add(new Live { Label = label, World = world, Age = 0f });
        }
    }
}
