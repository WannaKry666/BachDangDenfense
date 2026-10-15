namespace BachDang.Core
{
    public interface IDamageable
    {
        bool IsAlive { get; }
        void TakeDamage(in DamagePacket packet);
    }
}
