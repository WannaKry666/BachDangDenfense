namespace BachDang.Gameplay
{
    /// <summary>Quân lệnh cần người chơi chỉ vào đâu.</summary>
    public enum AbilityTargeting
    {
        Global,  // tác dụng toàn bản đồ, bấm là xong
        Area,    // chọn một vùng tròn
        Cell     // chọn một ô lưới
    }
}
