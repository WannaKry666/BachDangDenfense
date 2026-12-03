using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Nút "Ra quân" lúc đầu trận, rồi "Gọi đợt sớm +N" giữa các đợt. Phím G.
    ///
    /// Trước đây đợt 1 tự chạy sau 18 giây: người mới còn đang đọc hướng dẫn
    /// thì thuyền đã qua phòng tuyến (đo: cờ 20 → 6 ở đợt 2 mà chưa dựng gì).
    /// Nay đồng hồ đứng yên tới khi người chơi bấm, hoặc dựng xong hai căn cứ
    /// (WaveRunner tự nhả).
    ///
    /// Gọi đợt sớm là luật quen của thể loại thủ thành: người đã sẵn sàng thì
    /// không phải ngồi chờ, và được thưởng quân lương cho số giây bỏ qua.
    /// Tạm đặt góc trên phải; bản art Dynasty Warriors sẽ dời nó ra cửa sông
    /// (PLAN-UXUI mục C7).
    /// </summary>
    public sealed class WaveCallButton : MonoBehaviour
    {
        WaveRunner waves;
        RectTransform root;
        Button button;
        Image fill;
        TMP_Text label;
        TMP_Text hint;
        bool shielded;
        int shownReward = int.MinValue;   // nhãn có số thưởng: chỉ dựng lại khi số đổi

        void Start()
        {
            waves = Object.FindFirstObjectByType<WaveRunner>();
            if (waves == null) { enabled = false; return; }

            var skin = UISkin.Current;
            shielded = skin != null && skin.shield != null;

            root = UIBuild.Rect("Goi Dot", transform);
            UIBuild.Anchor(root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -132f), new Vector2(300f, 160f));

            if (shielded)
            {
                // Khiên đỏ đứng, chữ in lên mặt khiên; lời gợi ý nằm bên trái khiên.
                button = UIBuild.Button(root, "Nut", "", 24, out fill, out label, skin.shield);
                UIBuild.Anchor((RectTransform)button.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                               new Vector2(-10f, 0f), new Vector2(124f, 150f));
                label.rectTransform.offsetMin = new Vector2(10f, 30f);
                label.rectTransform.offsetMax = new Vector2(-10f, -24f);
                label.lineSpacing = -12f;
            }
            else
            {
                button = UIBuild.Button(root, "Nut", "", 24, out fill, out label);
                UIBuild.Anchor((RectTransform)button.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                               Vector2.zero, new Vector2(300f, 58f));
            }
            button.onClick.AddListener(Call);

            var hintRect = UIBuild.Rect("Goi Y", root);
            if (shielded)
                UIBuild.Anchor(hintRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-150f, -52f), new Vector2(380f, 50f));
            else
                UIBuild.Anchor(hintRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -62f), new Vector2(420f, 30f));
            hint = UIBuild.Label(hintRect, "Chu", 17, TextAnchor.UpperRight);
            // Chữ trơn không khung: gợi ý dài (bản tiếng Anh 3 dòng) cứ xuống dòng chảy xuống dưới,
            // không co chữ nhỏ đi.
            UIBuild.Free(UIBuild.Para(hint));
            hint.color = UIBuild.Parchment;

            Refresh();
        }

        void Call()
        {
            // Menu tạm dừng / màn kết thúc đang đè lên thì không nhận.
            if (Core.GameSpeed.Held) return;
            waves.CallNextWave();
            Refresh();
        }

        void Update()
        {
            var keys = Keyboard.current;
            if (keys != null && keys.gKey.wasPressedThisFrame && waves.CanCallEarly) Call();
            Refresh();
        }

        void Refresh()
        {
            bool waiting = waves.WaitingForPlayer;
            bool show = waves.CanCallEarly;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;

            if (waiting)
            {
                label.text = shielded ? L.T("RA\nQUÂN\n[G]") : L.T("RA QUÂN  [G]");
                shownReward = int.MinValue;
                fill.color = shielded ? Color.white : UIBuild.Cinnabar;
                // Nhịp nhẹ để mắt bắt được — đây là thứ duy nhất đang chờ người chơi.
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
                label.color = Color.Lerp(UIBuild.Parchment, UIBuild.Gold, pulse);
                hint.text = L.T("Hạm đội chờ lệnh. Dựng căn cứ trước, sẵn sàng thì ra quân.");
                hint.color = UIBuild.Parchment;
            }
            else
            {
                int reward = waves.EarlyCallReward;
                if (reward != shownReward)
                {
                    shownReward = reward;
                    if (shielded)
                        label.text = reward > 0 ? L.F("GỌI\nSỚM\n+{0}", reward) : L.T("GỌI\nSỚM\n[G]");
                    else
                        label.text = reward > 0 ? L.F("GỌI ĐỢT SỚM  +{0}  [G]", reward) : L.T("GỌI ĐỢT SỚM  [G]");
                }
                fill.color = shielded ? new Color(0.85f, 0.8f, 0.75f, 1f) : UIBuild.Ink;
                label.color = UIBuild.Gold;
                hint.text = L.T("Bỏ qua thời gian xây, nhận thêm quân lương.");
                hint.color = UIBuild.Parchment;
            }
        }
    }
}
