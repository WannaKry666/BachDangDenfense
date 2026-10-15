using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Mặt nước bám theo TideSystem. Chỉ nâng hạ theo trục Y — shader thật
    /// với khúc xạ, bọt và vệt nước ướt sẽ làm ở tuần 5.
    ///
    /// Quy ước: các khối nước con phải dựng với MẶT TRÊN ở local y = 0,
    /// giống quy ước đáy thân thuyền ở local y = 0. Cửa sông có nhiều lạch
    /// nên mặt nước gồm nhiều khối, tất cả nâng hạ chung theo đối tượng này.
    /// </summary>
    [ExecuteAlways]
    public sealed class WaterSurface : MonoBehaviour
    {
        void LateUpdate()
        {
            var tide = TideSystem.Instance;
            if (tide == null) return;

            Vector3 p = transform.position;
            p.y = tide.WaterY;
            transform.position = p;
        }
    }
}
