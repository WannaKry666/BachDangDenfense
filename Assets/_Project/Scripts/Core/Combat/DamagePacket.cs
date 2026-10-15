using UnityEngine;

namespace BachDang.Core
{
    /// <summary>Một lần gây sát thương, kèm nguồn gốc để tính thưởng quân lương.</summary>
    public readonly struct DamagePacket
    {
        public readonly float Amount;
        public readonly DamageType Type;
        public readonly Object Source;

        /// <summary>
        /// Một lát của sát thương LIÊN TỤC (dps × deltaTime) chứ không phải một phát.
        ///
        /// Health xử lý khác hẳn: không ép sàn "tối thiểu 1", không trừ giáp. Cả
        /// hai luật ấy tính cho TỪNG PHÁT; áp vào một lát 0,1 máu mỗi khung hình
        /// thì mọi nguồn liên tục thành ~60 sát thương/giây ở 60 FPS — gấp đôi ở
        /// 144 FPS — bất kể con số thiết kế, và giáp 30 cũng không chặn được gì.
        /// Kháng lửa vẫn áp dụng, vì nó là tỷ lệ chứ không phải lượng cố định.
        /// </summary>
        public readonly bool Continuous;

        public DamagePacket(float amount, DamageType type, Object source = null, bool continuous = false)
        {
            Amount = amount;
            Type = type;
            Source = source;
            Continuous = continuous;
        }
    }
}
