using System.Collections.Generic;
using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Ba bước hướng dẫn, đi theo đúng kế Bạch Đằng (docs/PLAN-Gameplay-BamSu-TD.md, mục 9):
    ///
    ///  (0. Bãi cọc cắm sẵn, phim đóng cọc và triều lên — bảng ẩn, chỉ chờ, 2026-10-27.)
    ///  1. Hồi I: dựng một căn cứ — thao tác tower defense cơ bản.
    ///  2. Hồi II: cài một phục binh cạnh lau sậy.
    ///  3. Hồi III (Nước Rút Lớn): quân ta TỰ tổng phản công; thuyền ta áp mạn bắt
    ///     Hoằng Tháo. Bước này chỉ hiện khi nước rút; trước đó bảng ẩn đi.
    ///  (Khiêu chiến nay là đoạn phim LureCinematic trước đợt 1.)
    ///
    /// Mỗi bước tự kết thúc khi người chơi LÀM ĐƯỢC, không phải khi hết giờ.
    /// </summary>
    public sealed class Tutorial : MonoBehaviour
    {
        [SerializeField] RectTransform panel;
        [SerializeField] TMP_Text stepText;
        [SerializeField] TMP_Text hintText;

        [Tooltip("Giây giữ lại lời khen trước khi sang bước sau.")]
        [SerializeField] float praiseSeconds = 1.6f;

        [Tooltip("Nhịp dò tiến độ. Không cần mỗi khung hình.")]
        [SerializeField] float pollSeconds = 0.25f;

        const int StepCount = 4;

        int step;
        float praiseTimer;
        float pollTimer;
        bool finished;

        // Mốc lúc vào trận: bản đồ có thể có sẵn căn cứ đặt trước.
        int baseTowers;

        void Start()
        {
            if (panel == null || stepText == null) { enabled = false; return; }

            // Đã học xong ở ván trước thì thôi. Xoá kỷ lục trong Cài đặt sẽ bật lại.
            if (Core.ScoreStore.TutorialDone)
            {
                finished = true;
                panel.gameObject.SetActive(false);
                enabled = false;
                return;
            }

            baseTowers = TowerRegistry.Active.Count;
            UIBuild.Shrink(stepText, stepText.fontSize);
            if (hintText != null) UIBuild.Para(UIBuild.Shrink(hintText, hintText.fontSize));
            ShowStep();
        }

        void OnDestroy() => ClearBeckon();

        void Update()
        {
            if (finished) return;

            if (praiseTimer > 0f)
            {
                praiseTimer -= Time.unscaledDeltaTime;
                if (praiseTimer > 0f) return;

                step++;
                if (step >= StepCount) { Finish(); return; }
                ShowStep();
                return;
            }

            pollTimer -= Time.unscaledDeltaTime;
            if (pollTimer > 0f) return;
            pollTimer = pollSeconds;

            // Bước chờ: phim đóng cọc + triều lên, không có gì để người chơi làm — bảng ẩn, xong thì sang bước kế.
            if (step == 0)
            {
                if (!IsStepDone()) return;
                step = 1;
                ShowStep();
                return;
            }

            // Bước cuối chỉ hiện lúc nước rút — trước đó bảng ẩn, không che mặt trận.
            if (step == 3)
            {
                bool ebb = TideSystem.Instance != null && TideSystem.Instance.StakesActive && !TideSystem.Instance.IsHoldingLow;
                if (panel.gameObject.activeSelf != ebb) panel.gameObject.SetActive(ebb);
                if (!ebb) return;
            }

            if (IsStepDone()) Praise();
        }

        bool IsStepDone() => step switch
        {
            // Phim đóng cọc xong và triều đã lên. Không có pha đóng cọc thì cho qua.
            0 => MatchDirector.Instance == null
                 || (MatchDirector.Instance.State != MatchState.Planting
                     && MatchDirector.Instance.State != MatchState.Preparing
                     && MatchDirector.Instance.State != MatchState.Rising),
            1 => TowerRegistry.Active.Count > baseTowers,
            // Cài một phục binh. Sang hồi III thì cho qua.
            2 => AnyAmbush() || CurrentAct() >= 3,
            3 => Counterattack.Instance.Launched
                 || (MatchDirector.Instance != null && MatchDirector.Instance.State == MatchState.Won),
            _ => false
        };

        static bool AnyAmbush()
        {
            var towers = TowerRegistry.Active;
            for (int i = 0; i < towers.Count; i++)
                if (towers[i] != null && towers[i].IsAmbush) return true;
            return false;
        }

        static int CurrentAct()
        {
            var director = MatchDirector.Instance;
            return director != null && director.Waves != null ? director.Waves.CurrentAct : 1;
        }

        [Tooltip("Số bệ trống nhấp nháy mời bấm ở bước dựng căn cứ.")]
        [Min(0)][SerializeField] int beckonPads = 3;

        readonly List<BuildPad> beckoned = new();

        /// <summary>
        /// Chỉ thẳng vào chỗ cần bấm: vài bệ trống gần giữa khung hình nhấp
        /// nháy, và nếu không bệ nào lọt khung thì lia camera tới bệ gần nhất.
        /// </summary>
        void BeckonPads(bool ambushOnly = false)
        {
            ClearBeckon();
            if (beckonPads <= 0) return;

            var cam = Camera.main;
            if (cam == null) return;

            var pads = BuildPad.Active;
            if (pads.Count == 0) return;
            var ground = new Plane(Vector3.up, pads[0].transform.position);
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 center = ground.Raycast(ray, out float enter) ? ray.GetPoint(enter) : cam.transform.position;

            var free = new List<BuildPad>();
            for (int i = 0; i < pads.Count; i++)
                if (pads[i] != null && pads[i].IsFree && (!ambushOnly || pads[i].IsAmbush)) free.Add(pads[i]);
            free.Sort((a, b) => (a.transform.position - center).sqrMagnitude
                                .CompareTo((b.transform.position - center).sqrMagnitude));

            for (int i = 0; i < free.Count && i < beckonPads; i++)
            {
                free[i].Beckon = true;
                beckoned.Add(free[i]);
            }

            var rig = cam.GetComponentInParent<CameraRig>();
            if (rig == null) rig = Object.FindFirstObjectByType<CameraRig>();
            if (rig == null || beckoned.Count == 0) return;

            foreach (var pad in beckoned)
                if (rig.IsOnScreen(pad.transform.position)) return;
            rig.FocusOn(beckoned[0].transform.position);
        }

        void ClearBeckon()
        {
            foreach (var pad in beckoned)
                if (pad != null) pad.Beckon = false;
            beckoned.Clear();
        }

        void ShowStep()
        {
            panel.gameObject.SetActive(step != 0 && (step != 3 || (TideSystem.Instance != null && TideSystem.Instance.StakesActive && !TideSystem.Instance.IsHoldingLow)));

            if (step == 1) BeckonPads();
            else if (step == 2) BeckonPads(ambushOnly: true);
            else ClearBeckon();

            switch (step)
            {
                case 1:
                    stepText.text = L.T("Bước 1 — Dựng một căn cứ");
                    SetHint(L.T("Triều lên đã che kín cọc. Chọn một loại căn cứ ở THANH XÂY góc dưới bên phải, "
                              + "bấm một ô sáng trên bờ để dựng. Hạm đội Nam Hán sắp vào cửa sông."));
                    break;
                case 2:
                    stepText.text = L.T("Bước 2 — Cài phục binh");
                    SetHint(L.T("Dựng tháp ở ô xanh lam cạnh lau sậy (đang nhấp nháy): phục binh bắn ngay như tháp thường, "
                              + "và tới lúc triều rút sẽ phục kích — bắn mạnh gấp bội."));
                    break;
                case 3:
                    stepText.text = L.T("Bước 3 — Triều rút, quân ta phản công");
                    SetHint(L.T("Nước rút, cọc trồi lên, giặc mắc cạn. Hết giờ đếm ngược thì thủy quân sau tuyến cờ "
                              + "ùa ra đánh chìm kỳ hạm — giữ cho phòng tuyến đứng vững tới lúc đó."));
                    break;
            }
        }

        void Praise()
        {
            praiseTimer = praiseSeconds;

            switch (step)
            {
                case 1: SetHint(L.T("Xong. Căn cứ sẽ tự bắn mọi thứ đi ngang qua.")); break;
                case 2: SetHint(L.T("Phục binh đã cài. Đó chính là kế của Ngô Quyền: nhử chúng vào sâu, "
                                  + "cầm chân chúng, rồi để nước rút kết liễu.")); break;
                case 3: SetHint(L.T("Quân ta liều chết xông lên — đừng để Hoằng Tháo tới đài chỉ huy!")); break;
            }
        }

        void Finish()
        {
            finished = true;
            ClearBeckon();
            panel.gameObject.SetActive(false);
            Core.ScoreStore.MarkTutorialDone();
        }

        void SetHint(string text)
        {
            if (hintText == null) return;
            hintText.text = text;
            // Gợi ý dài (bước đầu, nhất là bản tiếng Anh) cần 4 dòng: ô gợi ý và cả bảng
            // cao ra theo chữ. Phần trên (viền + dòng bước) lấy theo chỗ đặt ô gợi ý, 16 = lề dưới trong viền.
            float top = -hintText.rectTransform.anchoredPosition.y;
            float height = UIBuild.FitHeight(hintText, hintText.rectTransform, 4f, HintHeight, 170f);
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, top + height + 16f);
        }

        const float HintHeight = 84f;
    }
}
