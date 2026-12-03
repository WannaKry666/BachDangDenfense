using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Trống thúc quân. Trống trận nổi lên, cả phòng tuyến dốc sức.
    ///
    /// Quân lệnh toàn cục (2026-10-23): bấm là ra, không cần chỉ chỗ.
    ///  · MỌI tháp trên bản đồ được dồn nhịp bắn trong <see cref="duration"/> giây;
    ///    tháp lấy buff cao hơn giữa trống và hào quang, không nhân (Tower.EffectiveFireRate);
    ///  · mọi thuyền ta hồi đầy máu và không bị đánh chìm trong lúc trống còn
    ///    vang. Đây là phần CÂU GIỜ: thuyền đang áp mạn giữ khúc sông lâu hơn hẳn.
    /// Bản vùng 7 ô trước đó bắt người chơi chọn khúc tháp nào được buff — nay
    /// Hỏa công lo chuyện chọn chỗ, trống lo cả trận.
    ///
    /// Hình: sóng trống lan khắp bản đồ (<see cref="WarDrumVfx"/>) và hào quang
    /// trên từng tháp (<see cref="DrumRallyAura"/>).
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Ability/Trong Thuc Quan", fileName = "Ability_TrongThucQuan")]
    public sealed class WarDrumAbility : AbilityData
    {
        [Header("Trống thúc quân")]
        [Range(0f, 2f)] public float fireRateBonus = 0.4f;
        [Min(0.5f)] public float duration = 8f;

        public override void AppendStats(System.Collections.Generic.List<string> lines)
        {
            lines.Add(L.T("Toàn bản đồ — bấm là ra, không cần chọn chỗ"));
            lines.Add(L.F("Mọi tháp: nhịp bắn +{0}% trong {1} giây", (fireRateBonus * 100f).ToString("0"), duration.ToString("0.#")));
            lines.Add(L.F("Mọi thuyền ta: hồi đầy máu, không bị đánh chìm trong {0} giây", duration.ToString("0.#")));
            base.AppendStats(lines);
        }

        public override void Execute(in AbilityContext context)
        {
            if (WarDrumVfx.MapCircle(out var centre, out float reach))
                WarDrumVfx.Pulse(centre, reach);
            GameAudio.Play(Sfx.WaveStart);   // tiếng trống trận
            if (WarDrumProp.Current != null) WarDrumProp.Current.Beat(duration);

            var towers = TowerRegistry.Active;
            for (int i = 0; i < towers.Count; i++)
            {
                var tower = towers[i];
                if (tower == null) continue;
                tower.ApplyRally(fireRateBonus, duration);
                DrumRallyAura.Attach(tower, duration);
            }

            var allies = AllyRegistry.Active;
            for (int i = 0; i < allies.Count; i++)
            {
                var ally = allies[i];
                if (ally != null) ally.Rally(duration);
            }
        }
    }
}
