namespace BachDang.Gameplay
{
    public enum TowerKind
    {
        Turret,   // Nhắm và bắn: chòi cung thủ, hoả tiễn, nỏ liên châu
        Stake,    // BỎ DÙNG — cọc nay là địa hình, xem StakeField. Giữ giá trị
                  // để các asset cũ không bị dịch số enum khi đọc lại.
        Support,  // BỎ DÙNG — Trống đồng đã gỡ khỏi game. Giữ giá trị để
                  // Barracks (4) và các asset cũ không bị dịch số enum.
        Artillery,// Máy bắn đá: nổ diện rộng, đạn không bám mục tiêu
        Barracks  // Doanh trại: thả quân ta ra chặn đường, không giết
    }
}
