using System.Collections.Generic;
using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Thanh chọn công trình ở góc dưới phải — chọn loại TRƯỚC, rồi ô đặt hiện ra.
    ///
    /// Bản trước là vòng chọn: bấm vào bệ, các lựa chọn hiện thành vòng quanh nó.
    /// Muốn vậy thì hai mươi bệ phải nằm sẵn trên bản đồ suốt trận, và hai mươi
    /// khối đá ấy biến bờ sông thành bàn cờ. Nay bệ trống vô hình
    /// (<see cref="BuildPad.Holding"/>); chỉ khi người chơi cầm một loại công
    /// trình thì những bệ NHẬN loại ấy mới hiện lên.
    ///
    /// Nỗi bực cũ của lối "chọn loại trước" — rê máy bắn đá khắp bản đồ, gặp
    /// hết bệ đỏ này tới bệ đỏ khác — không quay lại: bệ không nhận thì không
    /// hiện, nên mọi ô người chơi thấy đều đặt được.
    ///
    /// Giữ tên lớp BuildRing để cảnh và PauseMenu khỏi phải nối lại tham chiếu.
    /// Các ô dựng bằng code lúc chạy: công trình thêm vào catalogue tự có nút.
    /// </summary>
    [DefaultExecutionOrder(-30)]
    public sealed class BuildRing : MonoBehaviour
    {
        public static BuildRing Instance { get; private set; }

        /// <summary>
        /// Đang cầm một loại công trình để đặt. Những nơi khác cùng tranh chuột
        /// trái (chọn Ngô Quyền, đặt điểm tập kết, vòng nút công trình) hỏi cái này để nhường.
        /// </summary>
        public static bool IsOpen => Instance != null && Instance.holding != null;

        /// <summary>
        /// Khung hình mà phím Esc đã bị thanh này dùng để huỷ việc cầm. Thanh chạy
        /// trước PauseMenu, nên nếu không có mốc này thì cùng một cú Esc vừa huỷ
        /// vừa mở luôn menu tạm dừng.
        /// </summary>
        public static int EscapeConsumedFrame { get; private set; } = -1;

        [Header("Tham chiếu")]
        [SerializeField] RectTransform canvasRect;
        [SerializeField] Camera worldCamera;
        [SerializeField] TowerPlacer placer;

        [Tooltip("Mọi loại công trình có thể dựng, theo thứ tự trên thanh.")]
        [SerializeField] TowerData[] catalogue;

        [Header("Hình dạng")]
        [Min(48f)] public float slotWidth = 116f;
        [Min(48f)] public float slotHeight = 104f;
        [Min(0f)] public float spacing = 10f;
        [Tooltip("Cách mép phải và mép dưới màn hình, pixel ở 1920×1080.")]
        public Vector2 margin = new(24f, 24f);

        [Header("Màu")]
        [SerializeField] Color affordable = new(0.18f, 0.23f, 0.20f, 0.96f);
        [SerializeField] Color tooExpensive = new(0.20f, 0.13f, 0.13f, 0.96f);
        [SerializeField] Color holdingColor = new(0.50f, 0.14f, 0.10f, 0.98f);
        [SerializeField] Color costNormal = new(0.95f, 0.82f, 0.42f);
        [SerializeField] Color costBroke = new(0.62f, 0.38f, 0.34f);

        [Tooltip("Giây giữ dòng nhắc kiểu \"hết chỗ trống\".")]
        [SerializeField] float messageSeconds = 2.2f;

        [Header("Mô hình khi kéo")]
        [Tooltip("Lớp va chạm của mặt đất, để mô hình kéo đi bám theo địa hình khi chưa trúng ô nào.")]
        [SerializeField] LayerMask groundMask = ~0;

        RectTransform root;
        TMP_Text hint;
        float hintTimer;
        TowerData described;   // thẻ đang được rê chuột, dòng nhắc đang hiện mô tả của nó

        // Bản sao 3D của công trình đang kéo, mỗi loại dựng một lần rồi giữ lại.
        readonly Dictionary<TowerData, GameObject> ghosts = new();
        GameObject ghost;

        TowerData holding;
        BuildPad hovered;
        bool dragging;

        readonly List<TowerData> shown = new();
        readonly List<Button> buttons = new();
        readonly List<Image> backgrounds = new();
        readonly List<TMP_Text> costs = new();
        readonly List<TMP_Text> spaces = new();

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            if (worldCamera == null) worldCamera = Camera.main;
            if (canvasRect == null) canvasRect = GetComponentInParent<Canvas>()?.GetComponent<RectTransform>();

            BuildBar();
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            foreach (var model in ghosts.Values)
                if (model != null) Destroy(model);
            BuildPad.Holding = null;
            PointerArbiter.MenuOpen = false;
        }

        void Start()
        {
            if (placer == null) placer = Object.FindFirstObjectByType<TowerPlacer>();
        }

        // ------------------------------------------------------------ dựng thanh

        void BuildBar()
        {
            root = UIBuild.Rect("Thanh Xay", transform);
            // Góc dưới phải: góc dưới trái nhường cho khối anh hùng (CommanderBar).
            UIBuild.Anchor(root, new Vector2(1f, 0f), new Vector2(1f, 0f),
                           new Vector2(-margin.x, margin.y), Vector2.zero);

            shown.Clear();
            if (catalogue != null)
                foreach (var data in catalogue)
                    if (data != null) shown.Add(data);

            for (int i = 0; i < shown.Count; i++) CreateSlot(i, shown[i]);

            float width = shown.Count * slotWidth + Mathf.Max(0, shown.Count - 1) * spacing;
            root.sizeDelta = new Vector2(width, slotHeight);

            // Dòng nhắc nằm ngay trên thanh: hướng dẫn lúc đang cầm, hoặc lý do
            // bấm mà không được.
            var hintRect = UIBuild.Rect("Nhac", root);
            UIBuild.Anchor(hintRect, new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(-2f, 8f),
                           new Vector2(Mathf.Max(width, 520f), 30f));
            hint = UIBuild.Label(hintRect, "Chu", 20, TextAnchor.LowerRight);
            hint.color = UIBuild.Parchment;
            // Mô tả công trình dài hơn một dòng: xuống dòng, phần thừa dâng lên trên.
            UIBuild.Free(UIBuild.Para(hint));
            hint.enabled = false;
        }

        void CreateSlot(int index, TowerData data)
        {
            var rect = UIBuild.Rect("O " + data.displayName, root);
            UIBuild.Anchor(rect, Vector2.zero, Vector2.zero,
                           new Vector2(index * (slotWidth + spacing), 0f),
                           new Vector2(slotWidth, slotHeight));

            // Gốc nút chỉ để bắt chuột; nền màu lùi vào trong để không tràn
            // ra ngoài viền khung.
            var hitArea = rect.gameObject.AddComponent<Image>();
            hitArea.color = new Color(0f, 0f, 0f, 0f);

            var skin = UISkin.Current;
            bool framed = skin != null && skin.thinFrame != null;

            var backRect = UIBuild.Rect("Nen", rect);
            backRect.anchorMin = Vector2.zero;
            backRect.anchorMax = Vector2.one;
            Vector2 inset = framed ? new Vector2(6f, 6f) : Vector2.zero;
            backRect.offsetMin = inset;
            backRect.offsetMax = -inset;
            var background = backRect.gameObject.AddComponent<Image>();
            background.color = affordable;
            background.raycastTarget = false;

            Graphic tint = background;
            if (framed)
            {
                var frameRect = UIBuild.Rect("Khung", rect);
                frameRect.anchorMin = Vector2.zero;
                frameRect.anchorMax = Vector2.one;
                frameRect.offsetMin = frameRect.offsetMax = Vector2.zero;
                var frame = frameRect.gameObject.AddComponent<Image>();
                UISkin.Dress(frame, skin.thinFrame, skin.buttonBorderScale);
                frame.raycastTarget = false;
                tint = frame;
            }

            // Ba dải chữ nằm gọn trong lòng khung, chừa viền trên/dưới.
            var name = UIBuild.Label(Band(rect, 0.52f, 0.88f), "Ten", 17, TextAnchor.MiddleCenter);
            UIBuild.Para(name);   // "Doanh trại thuỷ quân": 2 dòng, co chữ cho vừa dải
            name.text = L.T(data.displayName);

            var cost = UIBuild.Label(Band(rect, 0.32f, 0.54f), "Gia", 21, TextAnchor.MiddleCenter);
            cost.fontStyle = FontStyles.Bold;
            cost.color = costNormal;
            cost.text = data.cost.ToString();

            var space = UIBuild.Label(Band(rect, 0.15f, 0.32f), "Cho", 14, TextAnchor.MiddleCenter);
            space.color = UIBuild.Parchment;

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = tint;
            var captured = data;   // đừng bắt biến vòng lặp
            button.onClick.AddListener(() => Toggle(captured));
            rect.gameObject.AddComponent<BuildSlotDrag>().Bind(this, captured);
            rect.gameObject.AddComponent<HoverRelay>().Changed = on => OnCardHover(captured, on);

            buttons.Add(button);
            backgrounds.Add(background);
            costs.Add(cost);
            spaces.Add(space);
        }

        static RectTransform Band(RectTransform parent, float bottom, float top)
        {
            var rect = UIBuild.Rect("Dai", parent);
            rect.anchorMin = new Vector2(0f, bottom);
            rect.anchorMax = new Vector2(1f, top);
            rect.offsetMin = new Vector2(6f, 0f);
            rect.offsetMax = new Vector2(-6f, 0f);
            return rect;
        }

        // ------------------------------------------------------------ cầm / bỏ

        void Toggle(TowerData data)
        {
            if (holding == data) { Cancel(); return; }
            Hold(data);
        }

        /// <summary>Cầm một loại công trình. Trả về false nếu hết chỗ dựng nó.</summary>
        bool Hold(TowerData data)
        {
            // Cầm công trình thì thôi ngắm quân lệnh — hai việc cùng giành cú bấm kế.
            CommanderAbilities.Current?.CancelAim();
            int free = FreeFor(data);
            if (free == 0)
            {
                Cancel();
                ShowHint(L.F("Không còn ô trống nào dựng được {0}.", L.T(data.displayName)), messageSeconds);
                return false;
            }

            holding = data;
            hovered = null;
            BuildPad.Holding = data;
            PointerArbiter.MenuOpen = true;
            ShowHint(HoldingHint(), 0f);
            return true;
        }

        string HoldingHint() => (dragging
            ? L.F("Thả vào một ô sáng để dựng {0}  ·  thả chỗ khác để huỷ", L.T(holding.displayName))
            : L.F("Bấm hoặc kéo vào một ô sáng để dựng {0}  ·  chuột phải hoặc Esc để huỷ", L.T(holding.displayName)))
            + (holding.kind == TowerKind.Barracks ? "" :
               "\n" + L.T("Ô xanh lam cạnh lau sậy = PHỤC BINH: bắn như thường, triều rút thì phục kích — bắn mạnh gấp bội"));

        // ------------------------------------------------------------ kéo thả

        /// <summary>Nhấc một ô trên thanh lên — gọi từ <see cref="BuildSlotDrag"/>.</summary>
        public void BeginDrag(TowerData data)
        {
            var economy = EconomySystem.Instance;
            if (data == null || (economy != null && !economy.CanAfford(data.cost))) return;

            dragging = true;
            if (holding != data && !Hold(data)) { dragging = false; return; }
            ShowHint(HoldingHint(), 0f);
            ShowGhost(data);
        }

        void ShowGhost(TowerData data)
        {
            HideGhost();
            if (!ghosts.TryGetValue(data, out ghost) || ghost == null)
            {
                ghost = TowerGhost.Create(data.prefab);
                ghosts[data] = ghost;
            }
            if (ghost == null) return;

            ghost.SetActive(false);   // MoveGhost bật lên khi con trỏ đã ra khỏi thanh
            MoveGhost();
        }

        void HideGhost()
        {
            if (ghost != null) ghost.SetActive(false);
            ghost = null;
        }

        /// <summary>
        /// Trúng ô sáng thì mô hình đứng đúng chỗ và đúng hướng tháp sẽ được dựng;
        /// chưa trúng thì bám mặt đất dưới con trỏ. Con trỏ còn trên thanh xây
        /// thì giấu đi — mô hình chui sau giao diện trông như lỗi.
        /// </summary>
        void MoveGhost()
        {
            var mouse = Mouse.current;
            if (ghost == null || mouse == null || worldCamera == null || PointerArbiter.IsOverUI)
            {
                if (ghost != null) ghost.SetActive(false);
                return;
            }

            if (hovered != null)
            {
                ghost.transform.SetPositionAndRotation(hovered.AnchorPosition, hovered.transform.rotation);
            }
            else
            {
                var ray = worldCamera.ScreenPointToRay(mouse.position.ReadValue());
                Vector3 point;
                if (Physics.Raycast(ray, out var hit, 5000f, groundMask, QueryTriggerInteraction.Ignore))
                    point = hit.point;
                else if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter))
                    point = ray.GetPoint(enter);
                else
                {
                    ghost.SetActive(false);
                    return;
                }
                ghost.transform.SetPositionAndRotation(point, holding.prefab.transform.rotation);
            }

            ghost.SetActive(true);
        }

        void LateUpdate()
        {
            if (ghost == null) return;
            if (!dragging || holding == null) { HideGhost(); return; }
            MoveGhost();
        }

        /// <summary>
        /// Thả xuống: trúng ô sáng thì dựng, không thì thôi cầm. Thả lại lên
        /// chính ô trên thanh thì nút đã nhận cú bấm (huỷ cầm) trước khi tới đây.
        /// </summary>
        public void EndDrag(TowerData data)
        {
            if (!dragging) return;
            dragging = false;
            if (holding != data) return;   // đã bị huỷ giữa chừng (Esc, chuột phải, hết tiền)

            UpdateHover();
            if (hovered != null && placer != null) placer.Build(hovered, holding);
            Cancel();
        }

        /// <summary>Bỏ thứ đang cầm, các ô đặt lặn mất.</summary>
        public void Cancel()
        {
            holding = null;
            hovered = null;
            dragging = false;
            HideGhost();
            BuildPad.Holding = null;
            PointerArbiter.MenuOpen = false;
            if (hint != null && hintTimer <= 0f) hint.enabled = false;
        }

        /// <summary>Giữ cho mã cũ gọi Close() vẫn chạy.</summary>
        public void Close() => Cancel();

        /// <summary>
        /// Rê chuột lên thẻ thì dòng nhắc đọc mô tả công trình. Lý do từ chối
        /// đang hiện (có hẹn giờ) thì nhường nó — người chơi vừa bấm hỏng, cần
        /// biết vì sao hơn là đọc lại mô tả.
        /// </summary>
        void OnCardHover(TowerData data, bool entered)
        {
            if (entered)
            {
                if (hintTimer > 0f || string.IsNullOrEmpty(data.description)) return;
                described = data;
                ShowHint(L.T(data.description), 0f);
                return;
            }

            if (described != data) return;
            described = null;
            if (hint == null || hintTimer > 0f) return;

            if (holding != null) ShowHint(HoldingHint(), 0f);
            else hint.enabled = false;
        }

        void ShowHint(string text, float seconds)
        {
            if (hint == null) return;
            hint.text = text;
            hint.enabled = true;
            hintTimer = seconds;
        }

        static int FreeFor(TowerData data)
        {
            int count = 0;
            var pads = BuildPad.Active;
            for (int i = 0; i < pads.Count; i++)
                if (pads[i] != null && pads[i].AvailableFor(data)) count++;
            return count;
        }

        // ------------------------------------------------------------ mỗi khung hình

        void Update()
        {
            if (worldCamera == null) worldCamera = Camera.main;

            RefreshSlots();
            UpdateHintTimer();

            if (holding == null) return;

            // Tiền tụt hoặc bệ cuối cùng vừa có chủ thì thôi cầm.
            var economy = EconomySystem.Instance;
            if ((economy != null && !economy.CanAfford(holding.cost)) || FreeFor(holding) == 0)
            {
                Cancel();
                return;
            }

            UpdateHover();
            ReadInput();
        }

        void UpdateHover()
        {
            BuildPad hit = null;
            var mouse = Mouse.current;
            if (mouse != null && worldCamera != null && !PointerArbiter.IsOverUI)
            {
                hit = BuildPad.Under(worldCamera.ScreenPointToRay(mouse.position.ReadValue()));
                if (hit != null && !hit.IsFree) hit = null;
            }
            hovered = hit;

            var pads = BuildPad.Active;
            for (int i = 0; i < pads.Count; i++)
            {
                var pad = pads[i];
                if (pad == null || !pad.IsFree || !pad.AvailableFor(holding)) continue;
                pad.SetState(pad == hovered ? PadState.Hover : PadState.Valid);
            }
        }

        void ReadInput()
        {
            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame)
            {
                EscapeConsumedFrame = Time.frameCount;
                Cancel();
                return;
            }

            var mouse = Mouse.current;
            if (mouse == null) return;

            // Chuột phải bấm tại chỗ (không phải kéo xoay camera) thì huỷ.
            if (PointerArbiter.RightClicked) { Cancel(); return; }

            if (!mouse.leftButton.wasPressedThisFrame) return;
            if (PointerArbiter.RightDragging) return;

            // Bấm lên thanh: để nút tự xử lý.
            if (PointerArbiter.IsOverUI) return;

            if (hovered != null)
            {
                PointerArbiter.ConsumeLeftClick();
                if (placer != null && placer.Build(hovered, holding)) Cancel();
                return;
            }

            // Bấm ra chỗ khác thì thôi cầm — nhưng KHÔNG tiêu cú bấm, để nó còn
            // rơi xuống cho vòng nút công trình hoặc cho Ngô Quyền.
            Cancel();
        }

        void RefreshSlots()
        {
            var economy = EconomySystem.Instance;

            for (int i = 0; i < shown.Count; i++)
            {
                var data = shown[i];
                bool canAfford = economy == null || economy.CanAfford(data.cost);
                int free = FreeFor(data);

                backgrounds[i].color = data == holding ? holdingColor
                                     : canAfford && free > 0 ? affordable : tooExpensive;
                costs[i].color = canAfford ? costNormal : costBroke;
                buttons[i].interactable = canAfford;
                spaces[i].text = free > 0 ? L.F("còn {0} chỗ", free) : L.T("hết chỗ");
            }
        }

        void UpdateHintTimer()
        {
            if (hint == null || hintTimer <= 0f) return;

            hintTimer -= Time.unscaledDeltaTime;
            if (hintTimer > 0f) return;

            if (holding != null) ShowHint(HoldingHint(), 0f);
            else hint.enabled = false;
        }
    }
}
