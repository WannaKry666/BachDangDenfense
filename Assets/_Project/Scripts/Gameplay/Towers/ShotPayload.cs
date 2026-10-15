using BachDang.Core;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Những gì một phát bắn mang theo. Gộp lại thành một struct để chữ ký
    /// của Launch không phình ra mỗi lần thêm hiệu ứng mới.
    /// </summary>
    public readonly struct ShotPayload
    {
        public readonly DamagePacket Packet;
        public readonly float BurnDamagePerSecond;
        public readonly float BurnDuration;

        public ShotPayload(in DamagePacket packet, float burnDps = 0f, float burnDuration = 0f)
        {
            Packet = packet;
            BurnDamagePerSecond = burnDps;
            BurnDuration = burnDuration;
        }

        public bool CausesBurn => BurnDamagePerSecond > 0f && BurnDuration > 0f;
    }
}
