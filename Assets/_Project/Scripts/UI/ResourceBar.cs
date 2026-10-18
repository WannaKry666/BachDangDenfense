using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Dải thông tin trên cùng: quân lương, lá cờ, wave, và đếm ngược lúc xây.
    ///
    /// Lá cờ đổi sang đỏ khi còn ít. Con số trần trụi không nói lên mức độ nguy
    /// cấp — người chơi phải nhớ mình khởi đầu với bao nhiêu mới biết 6 là sắp
    /// thua hay vẫn thong thả.
    ///
    /// Đọc theo sự kiện chứ không quét mỗi khung hình: EconomySystem đã phát
    /// sẵn SuppliesChanged và FlagsChanged. Riêng đếm ngược thì phải cập nhật
    /// liên tục nên vẫn nằm trong Update.
    /// </summary>
    public sealed class ResourceBar : MonoBehaviour
    {
        [SerializeField] TMP_Text suppliesText;
        [SerializeField] TMP_Text flagsText;
        [SerializeField] TMP_Text waveText;
        [SerializeField] TMP_Text buildText;

        [Tooltip("Ô tài nguyên đã có biểu tượng (bộ da Dynasty Warriors) thì chỉ hiện con số.")]
        [SerializeField] bool numbersOnly;

        [Header("Cảnh báo lá cờ")]
        [Tooltip("Dưới tỷ lệ này so với ban đầu thì chuyển đỏ.")]
        [Range(0f, 1f)][SerializeField] float dangerRatio = 0.4f;
        [SerializeField] Color normalColor = new(0.92f, 0.89f, 0.80f);
        [SerializeField] Color dangerColor = new(0.85f, 0.32f, 0.26f);

        EconomySystem economy;
        WaveRunner waves;
        int startingFlags;
        int shownWave = -1, shownWaveCount = -1, shownBuild = -1;   // dựng chuỗi chỉ khi số đổi

        void Start()
        {
            economy = EconomySystem.Instance;
            waves = Object.FindFirstObjectByType<WaveRunner>();

            if (economy != null)
            {
                startingFlags = Mathf.Max(economy.Flags, 1);
                economy.SuppliesChanged += OnSupplies;
                economy.FlagsChanged += OnFlags;
                OnSupplies(economy.Supplies);
                OnFlags(economy.Flags);
            }
        }

        void OnDestroy()
        {
            if (economy == null) return;
            economy.SuppliesChanged -= OnSupplies;
            economy.FlagsChanged -= OnFlags;
        }

        void Update()
        {
            if (waves == null) return;

            if (waveText != null)
            {
                int shown = Mathf.Max(waves.CurrentWaveIndex + 1, 0);
                if (shown != shownWave || waves.WaveCount != shownWaveCount)
                {
                    shownWave = shown;
                    shownWaveCount = waves.WaveCount;
                    waveText.text = numbersOnly ? shown + "/" + waves.WaveCount : L.F("ĐỢT {0}/{1}", shown, waves.WaveCount);
                }
            }

            if (buildText == null) return;

            if (waves.WaitingForPlayer)
            {
                // Đồng hồ đứng yên — nói rõ là game đang CHỜ, không phải bị treo.
                // Có đồng hồ nước rút (bộ da mới) thì nó đã ghi "CHỜ LỆNH RA QUÂN".
                buildText.enabled = !numbersOnly;
                buildText.text = L.T("XÂY: chờ lệnh ra quân");
                shownBuild = -1;
                return;
            }

            float remaining = waves.BuildTimeRemaining;
            bool building = remaining > 0.05f;
            buildText.enabled = building;
            int secs = Mathf.CeilToInt(remaining);
            if (building && secs != shownBuild)
            {
                shownBuild = secs;
                buildText.text = L.F("XÂY: {0}s", secs);
            }
        }

        void OnSupplies(int value)
        {
            if (suppliesText != null) suppliesText.text = numbersOnly ? value.ToString() : L.F("QUÂN LƯƠNG  {0}", value);
        }

        void OnFlags(int value)
        {
            if (flagsText == null) return;

            flagsText.text = numbersOnly ? value.ToString() : L.F("LÁ CỜ  {0}", value);
            flagsText.color = value <= startingFlags * dangerRatio ? dangerColor : normalColor;
        }
    }
}
