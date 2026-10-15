using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Thứ áp mạn được vào thuyền địch và bị lính trên boong chém lại.
    ///
    /// Trước đây EnemyShip chỉ biết AlliedUnit — thuyền doanh trại. Nay thuyền
    /// soái của Ngô Quyền cũng áp mạn, nên chỗ đậu, thứ tự bị chém và loạt tên
    /// đều đi qua giao diện này thay vì một lớp cụ thể.
    /// </summary>
    public interface IShipBlocker
    {
        Transform transform { get; }
        Health Health { get; }
        bool IsAlive { get; }
    }

    public static class ShipBlocker
    {
        /// <summary>
        /// Đã mất: null thật, hoặc component Unity đã bị huỷ. So interface với
        /// null bằng == là so tham chiếu C#, không thấy "null giả" của Unity.
        /// </summary>
        public static bool Gone(IShipBlocker blocker) =>
            blocker == null || (blocker is Object o && o == null);
    }
}
