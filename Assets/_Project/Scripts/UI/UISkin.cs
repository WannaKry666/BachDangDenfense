using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Bộ da giao diện kiểu Dynasty Warriors (PLAN-UXUI mục 0.5) — một asset
    /// trong Resources, như GameAudioBank.
    ///
    /// Giữ sprite ở một chỗ để cả mảnh HUD dựng sẵn trong cảnh (do
    /// HudSkinBuilder gắn) lẫn mảnh tự sinh lúc chạy (nút tốc độ, nút ra quân)
    /// mặc cùng một bộ. Thay art là thay asset, không sửa code.
    /// Không có asset thì mọi thứ rơi về kiểu khối màu phẳng cũ.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/UI Skin", fileName = "UISkin")]
    public sealed class UISkin : ScriptableObject
    {
        [Header("Khung")]
        public Sprite panel;          // khung_bang — bảng lớn, ruột đen
        public Sprite thinFrame;      // khung_mong — khung rỗng
        public Sprite button;         // nut_chunhat
        public Sprite roundButton;    // nut_tron
        public Sprite resourcePlate;  // o_tainguyen

        [Header("HUD")]
        public Sprite inkStroke;      // vet_muc
        public Sprite barFrame;       // thanh_khung
        public Sprite barFlame;       // thanh_lua
        public Sprite clock;          // dong_ho
        public Sprite shield;         // khien

        [Header("Biểu tượng")]
        public Sprite iconSupplies;
        public Sprite iconFlags;
        public Sprite iconWave;

        [Header("Độ dày viền 9-slice")]
        [Tooltip("Ảnh gốc ~1000 px nên viền rất dày; chia bấy nhiêu lần cho vừa HUD 1080p.")]
        [Min(0.1f)] public float panelBorderScale = 5f;
        [Min(0.1f)] public float buttonBorderScale = 4f;

        static UISkin cached;
        static bool looked;

        public static UISkin Current
        {
            get
            {
                if (!looked) { cached = Resources.Load<UISkin>("UISkin"); looked = true; }
                return cached;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cached = null; looked = false; }

        /// <summary>Gắn sprite vào Image: có viền 9-slice thì kéo giãn theo viền, không thì giữ tỉ lệ.</summary>
        public static void Dress(Image image, Sprite sprite, float borderScale = 1f)
        {
            if (image == null || sprite == null) return;
            image.sprite = sprite;
            if (sprite.border.sqrMagnitude > 0f)
            {
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = borderScale;
                image.fillCenter = true;
                image.preserveAspect = false;
            }
            else
            {
                image.type = Image.Type.Simple;
                image.preserveAspect = true;
            }
        }
    }
}
