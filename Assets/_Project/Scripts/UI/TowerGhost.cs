using System.Collections.Generic;
using UnityEngine;

namespace BachDang.UI
{
    /// <summary>
    /// Bản sao 3D của một công trình, bám theo con trỏ lúc kéo từ thanh xây —
    /// đúng kích thước tháp thật, để người chơi thấy trước nó chiếm bao nhiêu chỗ.
    ///
    /// Chỉ chép lưới và vật liệu, không chép script hay collider nào: tháp giả
    /// không được tự đăng ký vào hệ thống bắn, kinh tế hay chặn đường.
    /// </summary>
    public static class TowerGhost
    {
        static readonly int IgnoreRaycast = LayerMask.NameToLayer("Ignore Raycast");

        /// <summary>Dựng bản sao của <paramref name="prefab"/>, hoặc null nếu không có gì để hiện.</summary>
        public static GameObject Create(GameObject prefab)
        {
            if (prefab == null) return null;

            var root = new GameObject("Bong " + prefab.name);
            root.transform.localScale = prefab.transform.localScale;
            Copy(prefab.transform, root.transform, SkippedLods(prefab), true);

            if (root.GetComponentInChildren<Renderer>() == null)
            {
                Object.Destroy(root);
                return null;
            }
            return root;
        }

        static void Copy(Transform source, Transform target, HashSet<Renderer> skip, bool isRoot)
        {
            if (!source.gameObject.activeSelf) return;

            if (!isRoot)
            {
                var go = new GameObject(source.name);
                go.transform.SetParent(target, false);
                go.transform.localPosition = source.localPosition;
                go.transform.localRotation = source.localRotation;
                go.transform.localScale = source.localScale;
                target = go.transform;
            }
            target.gameObject.layer = IgnoreRaycast;

            if (source.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled && !skip.Contains(mr)
                && source.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
            {
                target.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                Dress(target.gameObject.AddComponent<MeshRenderer>(), mr.sharedMaterials);
            }
            else if (source.TryGetComponent<SkinnedMeshRenderer>(out var smr) && smr.enabled
                     && !skip.Contains(smr) && smr.sharedMesh != null)
            {
                // Tư thế gốc là đủ cho một cái bóng.
                target.gameObject.AddComponent<MeshFilter>().sharedMesh = smr.sharedMesh;
                Dress(target.gameObject.AddComponent<MeshRenderer>(), smr.sharedMaterials);
            }

            for (int i = 0; i < source.childCount; i++)
            {
                var child = source.GetChild(i);
                if (isRoot && IsUpgradeDressing(child)) continue;
                Copy(child, target, skip, false);
            }
        }

        /// <summary>
        /// Nhóm "Bac 1", "Bac 2"... chỉ hiện khi tháp đã nâng tới bậc đó
        /// (<see cref="BachDang.Gameplay.TowerTierDressing"/>). Tháp mới dựng ở bậc 0,
        /// nên bản sao cũng bỏ hết — cờ và lò lửa không được hiện trước khi nâng cấp.
        /// </summary>
        static bool IsUpgradeDressing(Transform child) =>
            child.name.StartsWith("Bac ") && int.TryParse(child.name.Substring(4), out int tier) && tier >= 1;

        static void Dress(MeshRenderer renderer, Material[] materials)
        {
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Lưới của các mức LOD xa — hiện cả thì các mức đè lên nhau.</summary>
        static HashSet<Renderer> SkippedLods(GameObject prefab)
        {
            var skip = new HashSet<Renderer>();
            foreach (var group in prefab.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = group.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                    foreach (var r in lods[i].renderers)
                        if (r != null) skip.Add(r);
            }
            return skip;
        }
    }
}
