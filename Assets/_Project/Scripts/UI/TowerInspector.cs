using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Bấm vào một công trình đã đặt: vòng nút bật ra quanh nó, kiểu Kingdom Rush —
    /// nâng cấp ở trên đầu, bán ở dưới chân.
    ///
    /// Bản trước là một bảng cố định ở góc màn hình (tên, chỉ số, hai nút). Mắt
    /// người chơi phải rời trận để đọc bảng rồi quay lại; vòng nút nằm ngay trên
    /// cái tháp vừa bấm nên không có chuyến đi ấy. Chỉ số thì vòng tầm bắn trên
    /// mặt đất đã nói thay, và rê chuột lên nút nâng cấp thì vòng xem trước tầm
    /// bậc kế.
    ///
    /// Bán phải bấm hai lần (lần đầu nút hoá dấu ✓) — bán nhầm một tháp đã nâng
    /// hai bậc giữa đợt địch là mất trắng nửa số tiền.
    ///
    /// Bấm trái chỉ thuộc về vòng này khi người chơi KHÔNG đang cầm tháp để
    /// đặt — nếu không thì hai chức năng giành nhau cùng một cú bấm.
    /// Vòng dựng bằng code lúc chạy, như thanh xây (BuildRing).
    /// </summary>
    public sealed class TowerInspector : MonoBehaviour
    {
        [SerializeField] TowerPlacer placer;
        [SerializeField] Camera worldCamera;

        [Header("Vòng nút (pixel ở 1920×1080)")]
        [Min(40f)][SerializeField] float ringRadius = 96f;
        [Min(32f)][SerializeField] float buttonSize = 74f;
        [Tooltip("Giây để vòng nảy ra khi mở.")]
        [Min(0.01f)][SerializeField] float popSeconds = 0.16f;

        [Header("Màu")]
        [SerializeField] Color ringTint = new(0.95f, 0.82f, 0.45f, 0.55f);
        [SerializeField] Color costNormal = new(0.95f, 0.82f, 0.42f);
        [SerializeField] Color costBroke = new(0.90f, 0.36f, 0.30f);
        [SerializeField] Color sellTint = new(1f, 0.62f, 0.55f);

        [Header("Vòng tầm")]
        [Tooltip("Màu vòng tầm bắn hiện khi chọn một tháp.")]
        [SerializeField] Color rangeColor = new(0.96f, 0.80f, 0.38f, 0.6f);
        [Tooltip("Màu vòng xem trước tầm bậc kế khi rê chuột lên nút nâng cấp.")]
        [SerializeField] Color previewColor = new(0.55f, 0.95f, 0.55f, 0.55f);
        [Tooltip("Màu vòng 'xông ra' quanh điểm tập kết khi chọn doanh trại.")]
        [SerializeField] Color engageColor = new(0.45f, 0.78f, 0.95f, 0.6f);
        [Min(0.02f)][SerializeField] float rangeRingWidth = 0.22f;

        BuildPad pad;
        IUpgradeable building;   // tháp bắn hoặc doanh trại
        TowerData data;
        GroundRing rangeRing;
        GroundRing previewRing;

        // Vòng nút
        RectTransform root;
        Button upgradeButton, sellButton;
        Image upgradeFace, upgradeIcon, sellFace, sellIcon;
        TMP_Text upgradeCost, upgradeMax, upgradeName, sellCost;
        GameObject upgradeTag;
        Sprite coinSprite, arrowSprite, checkSprite;

        Vector3 anchorWorld;     // tâm công trình, nơi vòng bám theo
        float popTimer;
        bool hoverUpgrade;
        bool confirmSell;
        int escapeFrame = -1;

        /// <summary>Vòng đang mở (hoặc vừa bị Esc đóng khung này). Menu tạm dừng hỏi để nhường phím Esc.</summary>
        public bool IsBusy => (root != null && root.gameObject.activeSelf) || escapeFrame == Time.frameCount;

        void Awake()
        {
            BuildRingUI();
        }

        void Start()
        {
            if (placer == null) placer = Object.FindFirstObjectByType<TowerPlacer>();
            if (worldCamera == null) worldCamera = Camera.main;

            rangeRing = GroundRing.Create("Vong Tam Ban", null);
            rangeRing.SetDrape(true);
            previewRing = GroundRing.Create("Vong Tam Xem Truoc", null);
            previewRing.SetDrape(true);

            Close();
        }

        void OnDestroy()
        {
            if (rangeRing != null) Destroy(rangeRing.gameObject);
            if (previewRing != null) Destroy(previewRing.gameObject);
        }

        // ------------------------------------------------------------ dựng vòng

        void BuildRingUI()
        {
            var skin = UISkin.Current;
            arrowSprite = Glyphs.Chevron();
            checkSprite = Glyphs.Check();
            coinSprite = skin != null && skin.iconSupplies != null ? skin.iconSupplies : null;

            root = UIBuild.Rect("Vong Nut", transform);
            UIBuild.Anchor(root, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero,
                           Vector2.one * (ringRadius * 2f + buttonSize));

            // Vòng mảnh nối hai nút — cho người chơi thấy hai nút cùng thuộc một tháp.
            var ringRect = UIBuild.Rect("Vong", root);
            UIBuild.Anchor(ringRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                           Vector2.zero, Vector2.one * (ringRadius * 2f));
            var ring = ringRect.gameObject.AddComponent<Image>();
            ring.sprite = Glyphs.Ring();
            ring.color = ringTint;
            ring.raycastTarget = false;

            upgradeButton = RoundButton("Nang Cap", new Vector2(0f, ringRadius), Color.white,
                                        out upgradeFace, out upgradeIcon);
            upgradeIcon.sprite = arrowSprite;
            upgradeTag = CostTag(upgradeButton.transform, out upgradeCost);
            upgradeButton.onClick.AddListener(Upgrade);

            upgradeMax = UIBuild.Label((RectTransform)upgradeButton.transform, "Toi Da", 17, TextAnchor.MiddleCenter);
            upgradeMax.text = L.T("Tối đa");
            upgradeMax.fontStyle = FontStyles.Bold;
            upgradeMax.color = UIBuild.Dim;

            // Tên bậc kế, chỉ hiện khi rê chuột lên nút nâng cấp.
            var nameRect = UIBuild.Rect("Ten Bac", upgradeButton.transform);
            UIBuild.Anchor(nameRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 0f),
                           new Vector2(0f, 6f), new Vector2(320f, 28f));
            upgradeName = UIBuild.Label(nameRect, "Chu", 19, TextAnchor.LowerCenter);
            upgradeName.color = UIBuild.Parchment;
            upgradeName.fontStyle = FontStyles.Bold;

            var hover = upgradeButton.gameObject.AddComponent<HoverRelay>();
            hover.Changed = on => { hoverUpgrade = on; RefreshRange(); };

            sellButton = RoundButton("Ban", new Vector2(0f, -ringRadius), sellTint,
                                     out sellFace, out sellIcon);
            CostTag(sellButton.transform, out sellCost);
            sellButton.onClick.AddListener(Sell);
            var sellHover = sellButton.gameObject.AddComponent<HoverRelay>();
            sellHover.Changed = on => { if (!on) SetSellConfirm(false); };

            UIBuild.ClickSound(upgradeButton);
            UIBuild.ClickSound(sellButton);
        }

        Button RoundButton(string name, Vector2 position, Color tint, out Image face, out Image icon)
        {
            var skin = UISkin.Current;
            var rect = UIBuild.Rect(name, root);
            UIBuild.Anchor(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                           position, Vector2.one * buttonSize);

            face = rect.gameObject.AddComponent<Image>();
            if (skin != null && skin.roundButton != null)
            {
                face.sprite = skin.roundButton;
                face.preserveAspect = true;
                face.color = tint;
            }
            else
            {
                face.sprite = Glyphs.Disc();
                face.color = UIBuild.Ink;
            }

            var iconRect = UIBuild.Rect("Bieu Tuong", rect);
            iconRect.anchorMin = new Vector2(0.24f, 0.24f);
            iconRect.anchorMax = new Vector2(0.76f, 0.76f);
            iconRect.offsetMin = iconRect.offsetMax = Vector2.zero;
            icon = iconRect.gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.color = UIBuild.Parchment;

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            var c = button.colors;
            c.normalColor = Color.white;
            c.highlightedColor = new Color(1f, 0.95f, 0.85f, 1f);
            c.selectedColor = Color.white;
            c.pressedColor = new Color(0.7f, 0.66f, 0.6f, 1f);
            c.disabledColor = new Color(0.45f, 0.45f, 0.45f, 1f);
            c.fadeDuration = 0.08f;
            button.colors = c;
            return button;
        }

        /// <summary>Thẻ giá đè lên mép dưới nút, như thẻ giá của Kingdom Rush.</summary>
        GameObject CostTag(Transform button, out TMP_Text label)
        {
            var skin = UISkin.Current;
            var rect = UIBuild.Rect("The Gia", button);
            UIBuild.Anchor(rect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f),
                           new Vector2(0f, 2f), new Vector2(buttonSize * 1.05f, 26f));

            var plate = rect.gameObject.AddComponent<Image>();
            plate.raycastTarget = false;
            if (skin != null && skin.resourcePlate != null)
                UISkin.Dress(plate, skin.resourcePlate, skin.buttonBorderScale);
            else plate.color = UIBuild.Ink;
            if (plate.sprite != null) plate.preserveAspect = false;

            label = UIBuild.Label(rect, "Chu", 17, TextAnchor.MiddleCenter);
            label.fontStyle = FontStyles.Bold;
            label.color = costNormal;
            return rect.gameObject;
        }

        // ------------------------------------------------------------ mỗi khung hình

        void Update()
        {
            if (worldCamera == null) worldCamera = Camera.main;

            var mouse = Mouse.current;
            var keys = Keyboard.current;

            if (keys != null && keys.escapeKey.wasPressedThisFrame && IsBusy)
            {
                escapeFrame = Time.frameCount;
                Close();
            }

            // Mục tiêu bị phá giữa chừng, hoặc người chơi cầm công trình mới để
            // đặt, thì đóng vòng.
            if (IsOpen && (pad == null || pad.IsFree || BuildRing.IsOpen || OtherSelected)) Close();

            if (IsOpen) Refresh();

            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            // Thanh xây đang cầm công trình thì cú bấm thuộc về nó.
            if (PointerArbiter.MenuOpen) return;

            // Cú bấm đã có người nhận — chọn Ngô Quyền hoặc ra lệnh cho ông đi.
            // CommanderSelection chạy trước nhờ DefaultExecutionOrder âm.
            if (PointerArbiter.LeftClickConsumed) return;

            // Bấm vào chính nút của vòng thì để nút tự xử lý.
            if (EventSystem.current != null
                && EventSystem.current.IsPointerOverGameObject()) return;

            Pick(mouse.position.ReadValue());
        }

        bool IsOpen => root != null && root.gameObject.activeSelf;

        void LateUpdate()
        {
            if (!IsOpen) return;

            if (worldCamera == null) { root.localScale = Vector3.zero; return; }

            // Sau lưng camera thì WorldToScreenPoint vẫn trả toạ độ hợp lệ nhưng
            // lật ngược — giấu đi thay vì để vòng hiện ở nửa màn đối diện.
            Vector3 screen = worldCamera.WorldToScreenPoint(anchorWorld);
            if (screen.z <= 0f) { root.localScale = Vector3.zero; return; }
            root.position = new Vector3(screen.x, screen.y, 0f);

            popTimer += Time.unscaledDeltaTime;
            root.localScale = Vector3.one * Pop(Mathf.Clamp01(popTimer / popSeconds));
        }

        /// <summary>0 → hơi quá 1 → 1: cái nảy nhẹ khi vòng bung ra.</summary>
        static float Pop(float t)
        {
            const float s = 1.9f;
            t -= 1f;
            return 1f + (s + 1f) * t * t * t + s * t * t;
        }

        // ------------------------------------------------------------ chọn / đóng

        void Pick(Vector2 screen)
        {
            if (worldCamera == null) { Close(); return; }

            // Tra theo BỆ XÂY chứ không theo ô lưới: công trình nay chỉ mọc trên
            // bệ, và bệ biết chính xác cái gì đang đứng trên nó cùng bậc nâng cấp.
            var found = BuildPad.Under(worldCamera.ScreenPointToRay(screen));
            if (found == null || found.IsFree) { Close(); return; }

            // Bấm lại đúng tháp đang mở thì đóng, như Kingdom Rush.
            if (found == pad && IsOpen) { Close(); return; }

            pad = found;
            building = pad.Occupant != null ? pad.Occupant.GetComponent<IUpgradeable>() : null;
            data = pad.OccupantData;

            if (data == null) { Close(); return; }

            Open();
        }

        void Open()
        {
            // Chỉ một thứ được chọn một lúc.
            if (allies == null) allies = Object.FindFirstObjectByType<AllySelection>();
            if (allies != null) allies.Deselect();

            anchorWorld = Center(pad);
            popTimer = 0f;
            hoverUpgrade = false;
            SetSellConfirm(false);
            root.localScale = Vector3.zero;
            root.gameObject.SetActive(true);
            Refresh();
        }

        AllySelection allies;

        /// <summary>
        /// Một nhóm thuỷ quân vừa được chọn sau khi vòng mở. Open() đã bỏ chọn,
        /// nên còn thấy chọn tức là người chơi vừa chọn lại.
        /// Hỏi từ phía này vì Gameplay không tham chiếu được UI.
        /// </summary>
        bool OtherSelected => allies != null && allies.Selected != null;

        void Close()
        {
            pad = null;
            building = null;
            data = null;
            hoverUpgrade = false;
            if (root != null) root.gameObject.SetActive(false);
            if (rangeRing != null) rangeRing.Hide();
            if (previewRing != null) previewRing.Hide();
        }

        /// <summary>Giữa khối hình công trình — vòng nút ôm lấy cả cái tháp chứ không chỉ chân bệ.</summary>
        static Vector3 Center(BuildPad pad)
        {
            var fallback = pad.AnchorPosition + Vector3.up * 1.5f;
            if (pad.Occupant == null) return fallback;

            var renderers = pad.Occupant.GetComponentsInChildren<Renderer>();
            bool any = false;
            var bounds = new Bounds();
            foreach (var r in renderers)
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer || r is LineRenderer) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any ? bounds.center : fallback;
        }

        // ------------------------------------------------------------ làm mới

        void Refresh()
        {
            if (data == null) return;

            // Nâng cấp kiểu đổi hình (cung → nỏ liên châu) huỷ công trình cũ: `is`
            // không bắt được đối tượng Unity đã huỷ, phải so == null.
            if (building is Object gone && gone == null) return;

            int level = building != null ? building.UpgradeLevel : 0;
            RefreshUpgrade();
            RefreshSell(level);
            RefreshRange();
        }

        void RefreshUpgrade()
        {
            // Hết bậc thì nút hoá "Tối đa", không bấm được — nút xám có giá khiến
            // người chơi đi tìm điều kiện mở khoá không tồn tại.
            var next = building?.NextUpgrade;
            bool can = next != null;

            upgradeIcon.enabled = can;
            upgradeTag.SetActive(can);
            upgradeMax.enabled = !can;
            upgradeName.enabled = can && hoverUpgrade;

            if (!can) { upgradeButton.interactable = false; return; }

            var economy = EconomySystem.Instance;
            int price = data != null ? data.Price(next.cost, IsAmbush) : next.cost;
            bool afford = economy == null || economy.CanAfford(price);

            upgradeButton.interactable = afford;
            upgradeIcon.color = afford ? UIBuild.Parchment : UIBuild.Dim;
            upgradeCost.text = price.ToString();
            upgradeCost.color = afford ? costNormal : costBroke;
            upgradeName.text = L.T(next.label);
        }

        void RefreshSell(int level)
        {
            // Cùng cách tính với TowerPlacer.Sell: công trình được tặng không hoàn giá gốc.
            float spent = pad != null && pad.FreeBuilt ? 0f : data.Price(data.cost, IsAmbush);
            if (data.upgrades != null)
                for (int i = 0; i < level && i < data.upgrades.Length; i++)
                    spent += data.Price(data.upgrades[i].cost, IsAmbush);

            sellCost.text = "+" + Mathf.RoundToInt(spent * data.sellRefund);
        }

        /// <summary>Công trình đang xem là phục binh lau sậy (giá giảm).</summary>
        bool IsAmbush => building is Tower t && t != null && t.IsAmbush;

        void SetSellConfirm(bool on)
        {
            confirmSell = on;
            if (sellIcon == null) return;
            sellIcon.sprite = on || coinSprite == null ? checkSprite : coinSprite;
            sellIcon.color = on ? new Color(0.55f, 0.95f, 0.55f) : (coinSprite != null ? Color.white : UIBuild.Parchment);
            // Chưa có biểu tượng tiền thì dấu ✓ chỉ hiện khi đang chờ xác nhận.
            sellIcon.enabled = on || coinSprite != null;
        }

        /// <summary>
        /// Vòng tầm trên mặt đất. Luật người chơi không nhìn thấy là luật họ phải
        /// đoán — nhất là tầm bắn, thứ quyết định đặt tháp ở bệ nào.
        /// Tháp bắn: tầm bắn quanh tháp; rê lên nút nâng cấp thì thêm vòng tầm bậc kế.
        /// Doanh trại: vùng "xông ra" quanh điểm tập kết — địch vào vòng này thì
        /// thuyền ta lao ra chặn.
        /// </summary>
        void RefreshRange()
        {
            if (rangeRing == null) return;
            if (building is Object gone && gone == null) return;

            previewRing.Hide();

            if (building is Tower tower)
            {
                rangeRing.SetFollow(tower.transform);
                rangeRing.Show(tower.RangeWorld, rangeRingWidth, rangeColor);

                var next = tower.NextUpgrade;
                if (hoverUpgrade && next != null && next.rangeBonus > 0f)
                {
                    float cell = GridManager.Instance != null ? GridManager.Instance.CellSize : 1f;
                    previewRing.SetFollow(tower.transform);
                    previewRing.Show(tower.RangeWorld + next.rangeBonus * cell, rangeRingWidth, previewColor);
                }
            }
            else if (building is Barracks barracks)
            {
                rangeRing.SetFollow(null);
                rangeRing.transform.position = barracks.RallyPoint;
                rangeRing.Show(barracks.EngageRadiusWorld, rangeRingWidth, engageColor);
            }
            else rangeRing.Hide();
        }

        // ------------------------------------------------------------ hành động

        void Upgrade()
        {
            if (building == null || placer == null || pad == null) return;

            // TowerPlacer lo tiền, ghi bậc lên bệ (bệ tính tiền hoàn khi bán), và
            // dựng lại tháp nếu bậc này đổi hình — nên phải cầm lại thứ nó trả về.
            var upgraded = placer.Upgrade(pad);
            if (upgraded == null) return;

            building = upgraded;
            anchorWorld = Center(pad);
            SetSellConfirm(false);
            Refresh();
        }

        void Sell()
        {
            if (placer == null || pad == null) return;

            if (!confirmSell) { SetSellConfirm(true); return; }

            placer.Sell(pad);
            Close();
        }

        // ------------------------------------------------------------ phụ trợ

        /// <summary>
        /// Vài hình đơn giản vẽ bằng code (vòng, mũi tên, dấu ✓, đĩa tròn) — bộ
        /// da chưa có, và font không chắc có đủ ký tự ▲ ✓.
        /// </summary>
        static class Glyphs
        {
            const int Size = 128;
            static Sprite ring, chevron, check, disc;

            public static Sprite Ring() => ring ??= Draw((x, y) =>
                Mathf.Abs(Vector2.Distance(new Vector2(x, y), Vector2.one * 0.5f) - 0.47f) - 0.012f);

            public static Sprite Disc() => disc ??= Draw((x, y) =>
                Vector2.Distance(new Vector2(x, y), Vector2.one * 0.5f) - 0.48f);

            public static Sprite Chevron() => chevron ??= Draw((x, y) =>
            {
                var p = new Vector2(x, y);
                float a = Segment(p, new Vector2(0.15f, 0.40f), new Vector2(0.5f, 0.78f));
                float b = Segment(p, new Vector2(0.5f, 0.78f), new Vector2(0.85f, 0.40f));
                float c = Segment(p, new Vector2(0.5f, 0.70f), new Vector2(0.5f, 0.18f));
                return Mathf.Min(a, Mathf.Min(b, c)) - 0.075f;
            });

            public static Sprite Check() => check ??= Draw((x, y) =>
            {
                var p = new Vector2(x, y);
                float a = Segment(p, new Vector2(0.15f, 0.50f), new Vector2(0.40f, 0.24f));
                float b = Segment(p, new Vector2(0.40f, 0.24f), new Vector2(0.86f, 0.76f));
                return Mathf.Min(a, b) - 0.08f;
            });

            static float Segment(Vector2 p, Vector2 a, Vector2 b)
            {
                Vector2 ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                return Vector2.Distance(p, a + ab * t);
            }

            /// <summary>Tô trắng theo hàm khoảng cách (âm = bên trong), mép khử răng cưa.</summary>
            static Sprite Draw(System.Func<float, float, float> distance)
            {
                var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.DontSave
                };
                var pixels = new Color32[Size * Size];
                float px = 1f / Size;
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        float d = distance((x + 0.5f) * px, (y + 0.5f) * px);
                        byte a = (byte)(Mathf.Clamp01(0.5f - d / px) * 255f);
                        pixels[y * Size + x] = new Color32(255, 255, 255, a);
                    }
                tex.SetPixels32(pixels);
                tex.Apply();
                var sprite = Sprite.Create(tex, new Rect(0, 0, Size, Size), Vector2.one * 0.5f, 100f);
                sprite.hideFlags = HideFlags.DontSave;
                return sprite;
            }
        }
    }
}
