using System.Collections.Generic;
using BachDang.Gameplay.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Hành lang sông thượng nguồn (x &lt; vùng giữ của EnvSkyboxBaker, tới chỗ núi khép lại ở x ≈ −185).
    ///
    /// Lúc nướng skybox, mọi chunk địa hình ngoài vùng giữ bị xoá và mặt nước mở rộng thu về
    /// vừa vùng giữ, nên nhìn ngược dòng chỉ còn viền xa (EnvFarRing: lưới 8 đơn vị, quá thô
    /// để có lòng sông) — một dải đồi cát màu be phủ kín lòng sông, xóm thượng nguồn đứng
    /// trên cát. Công cụ này dựng lại địa hình thật cho riêng hành lang ấy:
    ///   - chunk địa hình từ EnvWorld (cùng lưới, cùng vật liệu M_Env_Ground và control map),
    ///     bỏ tam giác nằm dưới núi; cao độ kẹp ≤ <see cref="MaxHeight"/> vì chóp đá vôi
    ///     EnvWorld ở đây đã được núi EnvMountains thay;
    ///   - mặt nước mở rộng nới về phía Tây cho phủ lòng sông;
    ///   - bỏ tam giác viền xa trong hành lang (nó nằm trên mặt đất mới).
    ///
    /// Chạy: <c>EnvUpstream.Build()</c>. EnvMountains.Build gọi lại (nó cắt viền xa từ bản gốc).
    /// </summary>
    public static class EnvUpstream
    {
        const string MeshAsset = EnvPaths.Meshes + "/Upstream_BachDang.asset";
        public const string HolderName = "Dia Hinh Thuong Nguon";
        const float MaxHeight = 10f;

        /// <summary>Hành lang: từ mép Tây thế giới tới mép Tây vùng giữ, bề ngang đủ chứa thung lũng.</summary>
        public static Rect Corridor => Rect.MinMaxRect(EnvWorld.OriginX, -80f, EnvSkyboxBaker.Keep.xMin, 140f);

        public static string Build()
        {
            var world = EnvWorld.Build();
            return Build(world, EnvMountains.CoverProbe(world));
        }

        public static string Build(EnvWorld world, System.Func<float, float, float, float> cover)
        {
            var root = GameObject.Find("Moi Truong").transform;
            var corridor = Corridor;

            // Kẹp chóp đá vôi trước khi dựng lưới (lưới đọc thẳng world.H).
            for (int z = 0; z < EnvWorld.Res; z++)
            for (int x = 0; x < EnvWorld.Res; x++)
            {
                var p = EnvWorld.ToWorld(x, z);
                if (corridor.Contains(p)) { int i = world.Idx(x, z); world.H[i] = Mathf.Min(world.H[i], MaxHeight); }
            }

            var holder = root.Find(HolderName);
            if (holder != null) Object.DestroyImmediate(holder.gameObject);
            holder = new GameObject(HolderName).transform;
            holder.SetParent(root, false);

            if (AssetDatabase.LoadMainAssetAtPath(MeshAsset) != null) AssetDatabase.DeleteAsset(MeshAsset);
            var bundle = ScriptableObject.CreateInstance<EnvMeshBundle>();
            AssetDatabase.CreateAsset(bundle, MeshAsset);

            var ground = AssetDatabase.LoadAssetAtPath<Material>(EnvPaths.Materials + "/M_Env_Ground.mat");
            int chunks = 0, tris = 0, cut = 0;
            foreach (var m in world.BuildBackdropChunks())
            {
                var b = m.bounds;
                bool inCorridor = b.center.x < corridor.xMax && b.max.z > corridor.yMin && b.min.z < corridor.yMax;
                if (!inCorridor) { Object.DestroyImmediate(m); continue; }
                cut += TrimCovered(m, cover);
                if (m.triangles.Length == 0) { Object.DestroyImmediate(m); continue; }
                m.name = m.name.Replace("Backdrop_", "Upstream_");
                AssetDatabase.AddObjectToAsset(m, bundle);

                var go = new GameObject(m.name);
                go.transform.SetParent(holder, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ground;
                mr.shadowCastingMode = ShadowCastingMode.On;
                go.layer = 2;   // Ignore Raycast như mọi vật môi trường
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                chunks++; tris += m.triangles.Length / 3;
            }

            string water = ExtendWater(bundle);
            int ring = TrimFarRing(corridor);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            return $"Thượng nguồn: {chunks} chunk, {tris} tam giác (bỏ {cut} dưới núi); {water}; viền xa bỏ {ring} tam giác";
        }

        /// <summary>Bỏ tam giác nằm hẳn dưới mặt núi (như EnvMountains.Trim).</summary>
        static int TrimCovered(Mesh m, System.Func<float, float, float, float> cover)
        {
            var v = m.vertices; var t = m.triangles;
            var keep = new List<int>(t.Length);
            for (int k = 0; k < t.Length; k += 3)
            {
                bool hidden = true;
                for (int e = 0; e < 3 && hidden; e++)
                {
                    var p = v[t[k + e]];
                    if (cover(p.x, p.z, p.y) < 0.8f) hidden = false;
                }
                if (!hidden) { keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]); }
            }
            m.SetTriangles(keep, 0);
            return (t.Length - keep.Count) / 3;
        }

        /// <summary>Mặt nước mở rộng: vành quanh vùng chơi như EnvSkyboxBaker, mép Tây nới tới hết hành lang.</summary>
        static string ExtendWater(EnvMeshBundle bundle)
        {
            var ringT = GameObject.Find("Mat Nuoc")?.transform.Find("Nuoc Mo Rong");
            if (ringT == null) return "không thấy Mat Nuoc/Nuoc Mo Rong";
            var keep = EnvSkyboxBaker.Keep;
            const float pad = 8f;
            var outer = new[]
            {
                new Vector3(Corridor.xMin, 0, keep.yMin - pad), new Vector3(keep.xMax + pad, 0, keep.yMin - pad),
                new Vector3(keep.xMax + pad, 0, keep.yMax + pad), new Vector3(Corridor.xMin, 0, keep.yMax + pad),
            };
            var play = EnvWorld.Play;
            var inner = new[]
            {
                new Vector3(play.xMin, 0, play.yMin), new Vector3(play.xMax, 0, play.yMin),
                new Vector3(play.xMax, 0, play.yMax), new Vector3(play.xMin, 0, play.yMax),
            };
            var v = new List<Vector3>(outer); v.AddRange(inner);
            var t = new List<int>();
            for (int k = 0; k < 4; k++)
            {
                int o0 = k, o1 = (k + 1) % 4, i0 = 4 + k, i1 = 4 + (k + 1) % 4;
                t.Add(o0); t.Add(i0); t.Add(i1);
                t.Add(o0); t.Add(i1); t.Add(o1);
            }
            var m = new Mesh { name = "Water_Ring_Upstream" };
            m.SetVertices(v); m.SetTriangles(t, 0);
            var n = new Vector3[8]; for (int i = 0; i < 8; i++) n[i] = Vector3.up;
            m.normals = n; m.RecalculateBounds();
            AssetDatabase.AddObjectToAsset(m, bundle);
            ringT.GetComponent<MeshFilter>().sharedMesh = m;
            return $"nước mở rộng tới x {Corridor.xMin:0}";
        }

        /// <summary>Viền xa nằm đè lên đất mới trong hành lang: bỏ tam giác có cả ba đỉnh trong đó.</summary>
        static int TrimFarRing(Rect corridor)
        {
            var ring = GameObject.Find("Moi Truong")?.transform.Find("Vien Xa");
            var mf = ring != null ? ring.GetComponent<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null) return 0;
            var m = mf.sharedMesh;
            var v = m.vertices; var t = m.triangles;
            var keep = new List<int>(t.Length);
            for (int k = 0; k < t.Length; k += 3)
            {
                bool inside = true;
                for (int e = 0; e < 3 && inside; e++)
                {
                    var p = v[t[k + e]];
                    // Đỉnh nằm trên mép hành lang cũng tính là trong, kẻo dải tam giác giáp mép còn sót.
                    if (p.x > corridor.xMax + 0.5f || p.z < corridor.yMin - 0.5f || p.z > corridor.yMax + 0.5f) inside = false;
                }
                if (!inside) { keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]); }
            }
            m.SetTriangles(keep, 0);
            EditorUtility.SetDirty(m);
            return (t.Length - keep.Count) / 3;
        }
    }
}
