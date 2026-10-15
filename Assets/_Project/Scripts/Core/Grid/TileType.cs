namespace BachDang.Core
{
    /// <summary>
    /// Loại ô trên lưới. Quyết định thuyền đi đâu, cọc cắm đâu, người đi bộ
    /// đi đâu. KHÔNG còn quyết định công trình nào đặt được — công trình chỉ
    /// mọc trên bệ xây, và luật "bệ nhận loại nào" nằm ở BuildPad.
    /// </summary>
    public enum TileType
    {
        Blocked = 0,    // Không ai đi qua
        River = 1,      // Lòng sông — thuyền đi, bãi cọc nằm dưới
        Bank = 2,       // Bờ — người đi bộ được, có bệ xây
        Reed = 3,       // Lau sậy — người đi bộ được, lội qua lau
        HighGround = 4  // Gò cao — người đi bộ được, có bệ xây, phần lớn là cồn đá
    }
}
