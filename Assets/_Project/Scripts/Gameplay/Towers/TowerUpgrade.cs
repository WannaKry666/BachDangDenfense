using System;
using BachDang.Core;
using UnityEngine;

namespace BachDang.Gameplay
{
    /// <summary>
    /// Một bậc nâng cấp. Cộng thêm, không nhân dồn.
    ///
    /// Bậc nào điền phần "Hoá thành" thì tháp ĐỔI HẲN loại từ bậc ấy: tên mới,
    /// kiểu sát thương mới, hình mới. Cung thủ → Nỏ liên châu dùng đúng đường này
    /// — nỏ không còn là một công trình riêng trong vòng chọn nữa, mà là đích
    /// đến của cung thủ. Cộng số bình thường vẫn áp dụng, nên muốn nỏ bắn
    /// chậm hơn cung thì để <see cref="fireRateBonus"/> âm.
    /// </summary>
    [Serializable]
    public sealed class TowerUpgrade
    {
        public string label = "Bậc 1";
        public int cost = 50;
        public float damageBonus;
        public float fireRateBonus;
        public float rangeBonus;

        [Header("Hoá thành (tuỳ chọn)")]
        [Tooltip("Tên tháp từ bậc này trở đi. Để trống thì giữ tên cũ.")]
        public string becomes;

        [Tooltip("Đổi kiểu sát thương từ bậc này trở đi.")]
        public bool changeDamageType;
        public DamageType damageType = DamageType.Pierce;

        [Tooltip("Hình mới — prefab có sẵn component Tower của nó (nòng, điểm bắn). " +
                 "Để trống thì giữ hình cũ.")]
        public GameObject model;

        [Header("Doanh trại")]
        [Tooltip("Thêm bấy nhiêu thuyền vào đội. Thả ra ngay lúc nâng cấp.")]
        [Min(0)] public int extraUnits;

        [Tooltip("Cộng thêm bấy nhiêu máu cho MỖI thuyền, kể cả những chiếc đang ở ngoài sông.")]
        [Min(0f)] public float unitHealthBonus;

        public bool Transforms => !string.IsNullOrEmpty(becomes) || changeDamageType || model != null;
    }
}
