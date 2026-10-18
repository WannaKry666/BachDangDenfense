namespace BachDang.Core
{
    /// <summary>
    /// Kiểu sát thương. Đây là thứ làm nên hệ thống khắc chế:
    /// mỗi tháp mạnh trước một loại địch và bó tay trước loại khác.
    /// </summary>
    public enum DamageType
    {
        Arrow,   // Cung thủ — giáp trừ thẳng
        Fire,    // Hoả tiễn — thuyền bọc da miễn phần lớn
        Pierce,  // Nỏ liên châu — bỏ qua giáp hoàn toàn
        Impact,  // Cọc Bạch Đằng — va chạm, bỏ qua giáp
        Melee    // Giáp lá cà — lính trên boong đánh thuyền đang áp mạn
    }
}
