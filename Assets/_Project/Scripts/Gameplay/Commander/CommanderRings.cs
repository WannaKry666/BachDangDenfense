using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Vòng TẦM RA LỆNH (vàng) quanh Ngô Quyền — hiện khi đang chọn ông. Quân
    /// lệnh thả ngoài vòng này bị từ chối với câu "Quá xa soái kỳ"; không vẽ ra
    /// thì người chơi chỉ biết luật ấy sau khi đã bị từ chối.
    ///
    /// Trước đây còn một vòng đỏ cho vùng TRẤN ÁP. Luật trấn áp đã bỏ khi ông
    /// lên thuyền (xem CommanderController), nên vòng ấy cũng bỏ theo.
    ///
    /// CommanderController tự gắn lớp này, nên prefab không cần sửa.
    /// </summary>
    public sealed class CommanderRings : MonoBehaviour
    {
        [SerializeField] Color commandColor = new(0.95f, 0.80f, 0.35f, 0.55f);

        [Min(0.05f)][SerializeField] float ringWidth = 0.35f;

        CommanderAbilities abilities;
        CommanderSelection selection;

        GroundRing commandRing;

        void Start()
        {
            abilities = GetComponent<CommanderAbilities>();
            selection = GetComponent<CommanderSelection>();

            commandRing = GroundRing.Create("Vong Tam Lenh", transform);
        }

        void OnDestroy()
        {
            if (commandRing != null) Destroy(commandRing.gameObject);
        }

        void Update()
        {
            if (commandRing == null) return;

            if (abilities != null && selection != null && selection.IsSelected)
                commandRing.Show(abilities.CommandRadiusWorld, ringWidth, commandColor);
            else
                commandRing.Hide();
        }
    }
}
