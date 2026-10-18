using System.Collections.Generic;
using BachDang.Core;
using BachDang.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BachDang.UI
{
    /// <summary>
    /// Ba bước hướng dẫn ở đợt đầu.
    ///
    /// Nghiệm thu tuần 6: người chưa nghe ai giải thích phải tự hiểu cơ chế
    /// thuỷ triều trong hai phút. Ba bước này là con đường ngắn nhất tới đó,
    /// và thứ tự đã chọn có chủ ý:
    ///
    ///  1. Dựng căn cứ trên bệ — dạy thao tác cơ bản, thứ người chơi tower
    ///     defense nào cũng đã biết. Bước dễ để họ bắt được nhịp.
    ///  2. Dựng căn cứ thứ hai — dạy rằng một căn cứ không bao giờ đủ, và
    ///     rằng chỗ đặt là một lựa chọn chứ không phải chỗ nào cũng như nhau.
    ///  3. Nhìn thấy bãi cọc dưới nước — dạy điều quan trọng nhất: cái bẫy đã
    ///     nằm sẵn đó, nhưng nó ngủ. Việc của người chơi là SỐNG tới lúc nó thức.
    ///
    /// Bước 2 cũ là "cắm cọc xuống sông" và bước 3 cũ là "chờ nước rút trong
    /// chu kỳ". Cả hai đã chết theo thiết kế mới: người chơi không còn mua cọc,
    /// và triều không còn rút giữa trận — nó chỉ rút đúng một lần, ở cuối.
    ///
    /// Mỗi bước tự kết thúc khi người chơi LÀM ĐƯỢC, không phải khi hết giờ.
    /// Hết giờ thì người chậm tay bị bỏ lại, mà họ mới là người cần hướng dẫn.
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

        int step;
        float praiseTimer;
        float pollTimer;
        bool finished;

        // Mốc lúc vào trận. Bản đồ có thể đã có sẵn căn cứ đặt trước, nên nếu
        // chỉ hỏi "có căn cứ nào không" thì cả ba bước thoả ngay ở giây 0 và
        // người chơi không kịp đọc chữ nào.
        int baseTowers;

        void Start()
        {
            if (panel == null || stepText == null) { enabled = false; return; }

            // Đã học xong ở ván trước thì thôi — người chơi quay lại để đánh,
            // không phải để đọc lại ba bước. Xoá kỷ lục trong Cài đặt sẽ bật lại.
            if (Core.ScoreStore.TutorialDone)
            {
                finished = true;
                panel.gameObject.SetActive(false);
                enabled = false;
                return;
            }

            baseTowers = TowerRegistry.Active.Count;
            ShowStep();
        }

        void Update()
        {
            if (finished) return;

            if (praiseTimer > 0f)
            {
                praiseTimer -= Time.unscaledDeltaTime;
                if (praiseTimer > 0f) return;

                step++;
                if (step > 2) { Finish(); return; }
                ShowStep();
                return;
            }

            pollTimer -= Time.unscaledDeltaTime;
            if (pollTimer > 0f) return;
            pollTimer = pollSeconds;

            if (IsStepDone()) Praise();
        }

        bool IsStepDone() => step switch
        {
            0 => TowerRegistry.Active.Count > baseTowers,
            1 => TowerRegistry.Active.Count > baseTowers + 1,
            // Bước 3 chờ lần DIỄN TẬP của đợt 1 chạy xong. Bài học ở đây không
            // phải là làm gì, mà là NHÌN THẤY: cái bẫy nằm sẵn dưới chân hạm
            // đội, và nước rút một lần là đủ để nó xé thuyền. Trước đây bước này
            // tự xong ngay giây đầu, vì bãi cọc tồn tại từ đầu trận.
            //
            // Tắt diễn tập, hoặc đợt 1 đã qua mà vẫn chưa rút thì cũng cho qua,
            // để hướng dẫn không kẹt mãi.
            2 => RehearsalSeen(),
            _ => false
        };

        static bool Rehearsing() =>
            MatchDirector.Instance != null && MatchDirector.Instance.RehearsalEnabled;

        static bool RehearsalSeen()
        {
            // Không diễn tập thì bài học là NHÌN THẤY bãi cọc đang ngủ — có ngay.
            var match = MatchDirector.Instance;
            if (match != null && !match.RehearsalEnabled)
                return StakeField.Existing != null && StakeField.Existing.Count > 0;

            var tide = TideSystem.Instance;
            if (tide != null && tide.RehearsalDone && !tide.IsRehearsal) return true;

            var director = MatchDirector.Instance;
            var waves = director != null ? director.Waves : null;
            return waves != null && waves.CurrentWaveIndex >= 1;
        }

        [Tooltip("Số bệ trống nhấp nháy mời bấm ở hai bước dựng căn cứ.")]
        [Min(0)][SerializeField] int beckonPads = 3;

        readonly List<BuildPad> beckoned = new();

        /// <summary>
        /// Chỉ thẳng vào chỗ cần bấm: vài bệ trống gần giữa khung hình nhấp
        /// nháy, và nếu không bệ nào lọt khung thì lia camera tới bệ gần nhất.
        /// Lời "bấm vào một bệ xây" không đủ khi người chơi chưa biết bệ trông ra sao.
        /// </summary>
        void BeckonPads()
        {
            ClearBeckon();
            if (beckonPads <= 0) return;

            var cam = Camera.main;
            if (cam == null) return;

            // Điểm mặt đất giữa khung hình — lấy mặt phẳng ngang qua bệ đầu tiên.
            var pads = BuildPad.Active;
            if (pads.Count == 0) return;
            var ground = new Plane(Vector3.up, pads[0].transform.position);
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 center = ground.Raycast(ray, out float enter) ? ray.GetPoint(enter) : cam.transform.position;

            var free = new List<BuildPad>();
            for (int i = 0; i < pads.Count; i++)
                if (pads[i] != null && pads[i].IsFree) free.Add(pads[i]);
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

        void OnDestroy() => ClearBeckon();

        void ShowStep()
        {
            panel.gameObject.SetActive(true);

            if (step <= 1) BeckonPads();
            else ClearBeckon();

            switch (step)
            {
                case 0:
                    stepText.text = L.T("Bước 1 — Dựng một căn cứ");
                    SetHint(L.T("Chọn một loại căn cứ ở THANH XÂY góc dưới bên phải. "
                              + "Những ô đặt được sẽ sáng lên trên bờ và trên cồn; bấm một ô để dựng."));
                    break;
                case 1:
                    stepText.text = L.T("Bước 2 — Dựng thêm một căn cứ nữa");
                    SetHint(L.T("Một căn cứ không giữ nổi cả dòng sông. Ô nào khoá được "
                              + "nhiều luồng nhất thì đáng tiền nhất. Dựng xong là hạm đội "
                              + "kéo tới — hoặc bấm RA QUÂN khi đã sẵn sàng."));
                    break;
                case 2:
                    stepText.text = L.T("Bước 3 — Nhìn xuống lòng sông");
                    SetHint(Rehearsing()
                        ? L.T("Bãi cọc đã cắm sẵn dưới đáy, và nó đang ngủ. "
                            + "Đợi thuyền giặc đầu tiên vào bãi — nước sắp rút thử một lần.")
                        : L.T("Bãi cọc đã cắm sẵn dưới đáy, và nó đang ngủ. "
                            + "Việc của bạn không phải là giết sạch — mà là SỐNG tới lúc "
                            + "nước rút, khi bãi cọc thức dậy."));
                    break;
            }
        }

        void Praise()
        {
            praiseTimer = praiseSeconds;

            switch (step)
            {
                case 0: SetHint(L.T("Xong. Căn cứ sẽ tự bắn mọi thứ đi ngang qua.")); break;
                case 1: SetHint(L.T("Xong. Giữ cho chúng đừng vượt qua phòng tuyến.")); break;
                case 2: SetHint(Rehearsing()
                            ? L.T("Nước rút — cọc trồi lên xé thuyền! Tới NƯỚC RÚT LỚN, cả bãi cọc "
                                + "sẽ như vậy. Việc của bạn là SỐNG tới lúc đó.")
                            : L.T("Đó chính là kế của Ngô Quyền: nhử chúng vào, "
                                + "cầm chân chúng, rồi để nước rút kết liễu.")); break;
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
            if (hintText != null) hintText.text = text;
        }

    }
}
