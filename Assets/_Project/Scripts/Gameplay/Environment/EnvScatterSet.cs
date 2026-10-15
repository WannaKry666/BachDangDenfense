using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.Gameplay.Environment
{
    /// <summary>Một mức chi tiết của một loại cây/cỏ/đá.</summary>
    [Serializable]
    public sealed class EnvScatterLod
    {
        public Mesh mesh;
        [Tooltip("Mỗi submesh một vật liệu (thân, lá...).")]
        public Material[] materials;
        [Tooltip("Dùng mức này khi khoảng cách tới camera không quá bấy nhiêu đơn vị.")]
        public float maxDistance = 60f;
        public ShadowCastingMode shadows = ShadowCastingMode.On;
    }

    /// <summary>
    /// Một lớp rải: một loại vật thể với danh sách vị trí đã nướng sẵn.
    /// Vị trí lưu thành ma trận thế giới để lúc chạy không phải tính lại.
    /// </summary>
    [Serializable]
    public sealed class EnvScatterLayer
    {
        public string name;
        public EnvScatterLod[] lods;
        [Tooltip("Xa hơn khoảng này thì không vẽ nữa (sau mức chi tiết cuối).")]
        public float cullDistance = 400f;
        [Tooltip("Mức chất lượng Thấp bỏ bớt bấy nhiêu phần instance (0 = giữ hết).")]
        [Range(0f, 1f)] public float lowQualityThinning = 0f;
        public Matrix4x4[] instances = Array.Empty<Matrix4x4>();
    }

    /// <summary>
    /// Kết quả nướng của EnvScatterBaker: mọi cây cỏ đá rải trên map.
    ///
    /// Vì sao là ScriptableObject chứ không phải GameObject cho mỗi cây: vài
    /// nghìn GameObject làm file cảnh phình to, chậm mở cảnh và chậm tìm kiếm
    /// trong Hierarchy; còn EnvScatterRenderer vẽ thẳng bằng instancing từ mảng
    /// ma trận, giống cách StakeField vẽ bãi cọc.
    /// </summary>
    [CreateAssetMenu(menuName = "Bach Dang/Environment Scatter Set")]
    public sealed class EnvScatterSet : ScriptableObject
    {
        public List<EnvScatterLayer> layers = new();

        public int InstanceCount
        {
            get
            {
                int n = 0;
                foreach (var l in layers) n += l.instances?.Length ?? 0;
                return n;
            }
        }
    }
}
