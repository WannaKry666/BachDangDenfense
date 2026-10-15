using UnityEngine;

namespace BachDang.Gameplay.Environment
{
    /// <summary>
    /// Asset vỏ chứa nhiều mesh con (các chunk backdrop, các mẫu đá) cho gọn
    /// thư mục. Nằm ở assembly chạy thật chứ không phải Editor: asset có kiểu
    /// chỉ-Editor sẽ thành "script bị mất" trong bản build.
    /// </summary>
    public sealed class EnvMeshBundle : ScriptableObject { }
}
