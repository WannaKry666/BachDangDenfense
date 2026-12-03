using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Thanh quân lệnh: hai ô Hỏa công / Trống thúc quân.
    ///
    /// Hệ thống kỹ năng bấm phím số là chạy, nhưng không có gì trên màn hình
    /// nói rằng các phím đó tồn tại — nên phải có thanh này. Ô nào không có
    /// quân lệnh thì ẩn đi. Quân lệnh chỉ bị giới hạn bởi hồi chiêu.
    ///
    /// Ngô Quyền và thuyền soái đã bỏ khỏi trận (2026-10-23): quân lệnh nay là
    /// quân lệnh toàn trận, thanh không còn chân dung hay máu thuyền soái.
    ///
    /// Phần quan trọng nhất ở đây là DÒNG BÁO TỪ CHỐI. CommanderAbilities đã
    /// phát sẵn CastRejected kèm lý do ("Còn hồi 12s"). Không hiện ra thì người
    /// chơi bấm phím, thấy không có gì xảy ra, và kết luận là game hỏng.
    /// </summary>
    public sealed class CommanderBar : MonoBehaviour
    {
        [SerializeField] CommanderAbilities abilities;

        [Header("Báo từ chối")]
        [SerializeField] TMP_Text messageText;
        [SerializeField] float messageSeconds = 2f;

        AbilitySlot[] slots;
        float messageTimer;
        int describedIndex = -1;   // ô đang được rê chuột, bảng mô tả đang hiện của nó

        // Bảng mô tả khi rê chuột: tên, cách hoạt động, chỉ số. Dựng bằng code lúc chạy,
        // nổi ngay trên thanh, canh trái theo góc màn hình.
        const float TipWidth = 470f, TipMargin = 34f, TipTitle = 36f, TipGap = 8f;
        RectTransform tip;
        TMP_Text tipTitle, tipBody;
        readonly System.Collections.Generic.List<string> statLines = new();

        void Start()
        {
            slots = GetComponentsInChildren<AbilitySlot>(true);
            if (abilities == null) abilities = Object.FindFirstObjectByType<CommanderAbilities>();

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

            if (messageText != null)
            {
                messageText.enabled = false;
                messageText.textWrappingMode = TextWrappingModes.Normal;
            }

            BuildTooltip();
        }

        void BuildTooltip()
        {
            tip = UIBuild.Rect("Bang Mo Ta Quan Lenh", transform);
            UIBuild.Anchor(tip, new Vector2(0f, 1f), Vector2.zero, new Vector2(0f, 4f), new Vector2(TipWidth, 200f));
            var bg = tip.gameObject.AddComponent<Image>();
            bg.color = UIBuild.Ink;
            bg.raycastTarget = false;   // bảng đè lên ô thì con trỏ vẫn "ở trong ô", không nhấp nháy
            var skin = UISkin.Current;
            if (skin != null && skin.panel != null)
            {
                bg.color = Color.white;
                UISkin.Dress(bg, skin.panel, skin.panelBorderScale);
            }

            tipTitle = UIBuild.Free(UIBuild.Label(tip, "Ten", 26f, TextAnchor.UpperLeft));
            tipTitle.color = UIBuild.Gold;
            tipTitle.fontStyle = FontStyles.Bold;
            var t = tipTitle.rectTransform;
            t.anchorMin = new Vector2(0f, 1f); t.anchorMax = Vector2.one; t.pivot = new Vector2(0.5f, 1f);
            t.offsetMin = new Vector2(TipMargin, -TipMargin - TipTitle);
            t.offsetMax = new Vector2(-TipMargin, -TipMargin);

            tipBody = UIBuild.Free(UIBuild.Para(UIBuild.Label(tip, "Noi Dung", 18f, TextAnchor.UpperLeft)));
            tipBody.lineSpacing = 4f;
            var b = tipBody.rectTransform;
            b.offsetMin = new Vector2(TipMargin, TipMargin);
            b.offsetMax = new Vector2(-TipMargin, -TipMargin - TipTitle - TipGap);

            tip.gameObject.SetActive(false);
        }

        void ShowTooltip(AbilityData data)
        {
            statLines.Clear();
            data.AppendStats(statLines);
            var sb = new System.Text.StringBuilder();
            if (!string.IsNullOrEmpty(data.description)) sb.Append(L.T(data.description)).Append("\n\n");
            sb.Append("<size=92%><color=#E9D8A6>");
            for (int i = 0; i < statLines.Count; i++)
                sb.Append(i > 0 ? "\n" : "").Append("• ").Append(statLines[i]);
            sb.Append("</color></size>");

            tipTitle.text = L.T(data.displayName);
            tipBody.text = sb.ToString();
            float bodyWidth = TipWidth - TipMargin * 2f;
            float bodyHeight = tipBody.GetPreferredValues(tipBody.text, bodyWidth, 0f).y;
            tip.sizeDelta = new Vector2(TipWidth, Mathf.Ceil(TipMargin * 2f + TipTitle + TipGap + bodyHeight));
            tip.SetAsLastSibling();
            tip.gameObject.SetActive(true);
        }

        // ------------------------------------------------------------ bấm chuột

        void OnSkillClicked(int index)
        {
            if (abilities == null) return;
            // Đang cầm công trình thì bỏ cầm — cú bấm kế tiếp là để thả quân lệnh.
            if (BuildRing.Instance != null) BuildRing.Instance.Cancel();
            abilities.BeginAim(index);
        }

        void OnDestroy()
        {
            if (abilities != null) abilities.CastRejected -= OnRejected;
        }

        void Update()
        {
            if (abilities != null)
                foreach (var slot in slots)
                {
                    var data = AbilityAt(slot.Index);
                    if (data == null) continue;

                    slot.Refresh(data, abilities.CooldownRemaining(slot.Index), false,
                                 abilities.Aiming == slot.Index);
                }

            UpdateMessage();
        }

        void UpdateMessage()
        {
            if (messageText == null || messageTimer <= 0f) return;

            messageTimer -= Time.unscaledDeltaTime;
            if (messageTimer > 0f) return;

            messageText.enabled = false;
        }

        /// <summary>
        /// Rê chuột lên ô quân lệnh thì hiện bảng mô tả: cách hoạt động và chỉ số,
        /// giữ tới khi con trỏ rời ô. Dòng báo từ chối vẫn hiện riêng của nó.
        /// </summary>
        void OnSkillHover(int index, bool entered)
        {
            if (tip == null) return;

            if (entered)
            {
                var data = AbilityAt(index);
                if (data == null) return;
                describedIndex = index;
                ShowTooltip(data);
                return;
            }

            if (describedIndex != index) return;
            describedIndex = -1;
            tip.gameObject.SetActive(false);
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
