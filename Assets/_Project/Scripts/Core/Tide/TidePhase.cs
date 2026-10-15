namespace BachDang.Core
{
    /// <summary>Bốn pha của chu kỳ thuỷ triều.</summary>
    public enum TidePhase
    {
        High,    // Triều cao — cọc chìm sâu, vô hại
        Falling, // Triều rút — chưa tới ngưỡng, sắp nguy hiểm
        Low,     // Nước kiệt — cọc lộ, gây sát thương
        Rising   // Triều lên — cọc vừa chìm lại
    }
}
