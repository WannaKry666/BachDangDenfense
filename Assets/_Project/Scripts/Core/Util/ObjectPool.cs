using System.Collections.Generic;
using UnityEngine;

namespace BachDang.Core
{
    /// <summary>
    /// Pool đơn giản cho đạn và địch. Dựng ngay từ tuần 1 —
    /// nhét vào sau sẽ phải sửa khắp nơi.
    /// </summary>
    public sealed class ObjectPool<T> where T : Component
    {
        readonly T prefab;
        readonly Transform parent;
        readonly Stack<T> idle = new();

        public ObjectPool(T prefab, Transform parent = null, int prewarm = 0)
        {
            this.prefab = prefab;
            this.parent = parent;

            for (int i = 0; i < prewarm; i++)
            {
                var item = Object.Instantiate(prefab, parent);
                item.gameObject.SetActive(false);
                idle.Push(item);
            }
        }

        public T Get(Vector3 position, Quaternion rotation)
        {
            T item = idle.Count > 0 ? idle.Pop() : Object.Instantiate(prefab, parent);
            var t = item.transform;
            t.SetPositionAndRotation(position, rotation);
            item.gameObject.SetActive(true);
            return item;
        }

        public void Release(T item)
        {
            if (item == null) return;
            item.gameObject.SetActive(false);
            if (parent != null) item.transform.SetParent(parent, false);
            idle.Push(item);
        }
    }
}
