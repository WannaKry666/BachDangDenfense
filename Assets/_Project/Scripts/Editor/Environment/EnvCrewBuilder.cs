using System.Collections.Generic;
using BachDang.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Đưa người lên tháp và thuyền: tháp không người, thuyền không thuỷ thủ
    /// trông như mô hình trưng bày.
    ///
    /// Với mỗi prefab: dò mặt sàn/boong trên chính mesh (bắn tia dọc xuống lưới
    /// cột, lấy mặt nằm ngang có đủ khoảng trống phía trên để người đứng), rải
    /// lính cách nhau, mỗi lính là một LODGroup (mesh thật khi gần, impostor khi
    /// xa). Tháp: lính quỳ cầm cung quay theo Turret (CrewMember). Thuyền Nam
    /// Hán: bộ binh Nam Hán đứng boong. Thuyền quân ta: lính giáo khiên.
    ///
    /// Đồng thời sửa lỗi "cả toà tháp giật khi bắn": mô hình tháp được đưa ra
    /// khỏi node Turret (Tower.AimAt xoay và ngửa Turret mỗi phát bắn), Turret
    /// chỉ còn giữ Muzzle. Script, collider, Muzzle, kích thước giữ nguyên.
    /// </summary>
    public static class EnvCrewBuilder
    {
        const string CrewName = "Linh (Crew)";

        enum Kind { Tower, Ground, Ship }

        sealed class Target
        {
            public string prefab; public Kind kind; public int count; public float height; public string soldier; public bool kneel;
            /// <summary>Không đặt lính trong bán kính <see cref="clearRadius"/> quanh con này (vd. chỗ Ngô Quyền đứng).</summary>
            public string clearOf; public float clearRadius;
        }

        static readonly Target[] Targets =
        {
            new Target { prefab = "Towers/ThapCungThu", kind = Kind.Tower, count = 3, height = 1.05f, soldier = "LinhQuy", kneel = true },
            new Target { prefab = "Towers/ThapHoaTien", kind = Kind.Tower, count = 2, height = 1.0f, soldier = "LinhQuy", kneel = true },
            new Target { prefab = "Towers/NoLienChau", kind = Kind.Tower, count = 2, height = 0.95f, soldier = "LinhQuy", kneel = true },
            new Target { prefab = "Towers/MayBanDa", kind = Kind.Ground, count = 3, height = 1.25f, soldier = "LinhDung" },
            new Target { prefab = "Towers/DoanhTrai", kind = Kind.Ground, count = 2, height = 1.2f, soldier = "LinhDung" },
            new Target { prefab = "Enemies/ThuyenChien", kind = Kind.Ship, count = 6, soldier = "NamHan" },
            new Target { prefab = "Enemies/MongDong", kind = Kind.Ship, count = 3, soldier = "NamHan" },
            new Target { prefab = "Enemies/ThuyenBocDa", kind = Kind.Ship, count = 5, soldier = "NamHan" },
            new Target { prefab = "Enemies/LauThuyen", kind = Kind.Ship, count = 9, soldier = "NamHan" },
            new Target { prefab = "Enemies/KyHamHoangThao", kind = Kind.Ship, count = 12, soldier = "NamHan" },
            new Target { prefab = "ThuyenNhoQuanTa", kind = Kind.Ship, count = 3, soldier = "LinhDung" },
            // Thuyền soái: chừa đài mũi cho Ngô Quyền. Lính cao 1,5 (tự tính ra 1,0 —
            // trông lọt thỏm cạnh ông, cao ~2,2).
            new Target { prefab = "NgoQuyen", kind = Kind.Ship, count = 10, height = 1.5f, soldier = "LinhDung", clearOf = "NgoQuyen_Rigged", clearRadius = 1.6f },
        };

        /// <summary>Chỉ dựng lính cho một prefab (tên như trong danh sách, vd. "NgoQuyen").</summary>
        public static string BuildOne(string prefab)
        {
            foreach (var t in Targets)
            {
                if (t.prefab != prefab) continue;
                if (t.soldier == "NamHan") return "BuildOne không hỗ trợ lính Nam Hán — dùng BuildAll";
                var sd = EnvCrowdBuilder.Prepare(t.soldier);
                if (sd == null) return $"{t.prefab}: thiếu mẫu lính {t.soldier}";
                string r = Process(t, sd);
                AssetDatabase.SaveAssets();
                return r;
            }
            return $"Không có {prefab} trong danh sách";
        }

        static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        public static string BuildAll()
        {
            var soldiers = new Dictionary<string, EnvCrowdBuilder.Soldier>
            {
                ["LinhDung"] = EnvCrowdBuilder.Prepare("LinhDung"),
                ["LinhQuy"] = EnvCrowdBuilder.Prepare("LinhQuy"),
            };
            // Mô hình gốc của bộ binh Nam Hán đứng chữ T (tư thế rig). Lấy một khung
            // trong hoạt ảnh đi bộ có sẵn để có dáng đứng buông tay tự nhiên.
            var nhMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/M_BoBinhNamHan_Meshy.mat");
            var posed = BakePose("Assets/_Project/Art/Models/BoBinhNamHan_Walk.fbx", 0.27f);
            try
            {
                soldiers["NamHan"] = EnvCrowdBuilder.Prepare("NamHan", posed,
                    nhMat != null ? nhMat.GetTexture("_BaseMap") as Texture2D : null,
                    nhMat != null && nhMat.HasProperty("_BumpMap") ? nhMat.GetTexture("_BumpMap") as Texture2D : null);
            }
            finally { if (posed != null) Object.DestroyImmediate(posed); }

            var log = new System.Text.StringBuilder();
            foreach (var t in Targets)
            {
                var sd = soldiers[t.soldier];
                if (sd == null) { log.AppendLine($"{t.prefab}: thiếu mẫu lính {t.soldier}"); continue; }
                log.AppendLine(Process(t, sd));
            }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        /// <summary>Nướng một khung hoạt ảnh (theo tỉ lệ thời lượng) thành mesh tĩnh trên GameObject tạm.</summary>
        static GameObject BakePose(string fbxPath, float phase)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (src == null) return null;
            AnimationClip clip = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
                if (o is AnimationClip c && !c.name.StartsWith("__preview")) { clip = c; break; }
            var inst = (GameObject)Object.Instantiate(src);
            try
            {
                if (clip != null) clip.SampleAnimation(inst, clip.length * phase);
                var smr = inst.GetComponentInChildren<SkinnedMeshRenderer>();
                if (smr == null) return null;
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                var holder = new GameObject("__posed");
                var child = new GameObject("mesh");
                child.transform.SetParent(holder.transform, false);
                child.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                child.AddComponent<MeshFilter>().sharedMesh = baked;
                return holder;
            }
            finally { Object.DestroyImmediate(inst); }
        }

        static string Process(Target t, EnvCrowdBuilder.Soldier sd)
        {
            string path = $"Assets/_Project/Prefabs/{t.prefab}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                // Dọn lính cũ (chạy lại nhiều lần được).
                foreach (var old in root.GetComponentsInChildren<Transform>(true))
                    if (old != null && old.name == CrewName) Object.DestroyImmediate(old.gameObject);

                // Tìm mesh hình chính (bỏ thanh máu, vòng chọn).
                MeshRenderer visual = null;
                foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!mr.enabled) continue;   // hình cũ đã bị thay (EnvAssetUpgrader)
                    var mat = mr.sharedMaterial;
                    if (mat != null && (mat.name.StartsWith("M_Health") || mat.name.StartsWith("M_AllySelected"))) continue;
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    if (visual == null || mf.sharedMesh.triangles.Length > visual.GetComponent<MeshFilter>().sharedMesh.triangles.Length) visual = mr;
                }
                if (visual == null) return $"{t.prefab}: không thấy mesh hình";

                Transform turret = null;
                if (t.kind != Kind.Ship)
                {
                    var tower = root.GetComponent<Tower>();
                    if (tower != null)
                    {
                        var so = new SerializedObject(tower);
                        turret = so.FindProperty("turret").objectReferenceValue as Transform;
                        // Sửa tháp giật: kéo mô hình ra khỏi Turret, giữ nguyên vị trí thế giới.
                        if (turret != null && visual.transform.IsChildOf(turret) && turret != root.transform)
                            visual.transform.SetParent(root.transform, true);
                    }
                }

                var bounds = visual.bounds;
                // Thuyền: tự tính theo cỡ thân, trừ khi mục đó ghi chiều cao riêng.
                float height = t.kind == Kind.Ship && t.height <= 0f
                    ? Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.z) / 9f, 0.42f, 1.4f)
                    : t.height;
                var keepClear = string.IsNullOrEmpty(t.clearOf) ? null : root.transform.Find(t.clearOf);
                int want = t.count + (keepClear != null ? t.count : 0);   // dò dư, bỏ bớt chỗ phải chừa
                var points = t.kind == Kind.Ground ? GroundRing(bounds, t.count, height, root.transform.position.y)
                                                   : FindStandPoints(visual, t.kind, want, height);
                if (keepClear != null)
                {
                    points.RemoveAll(p => { var d = p - keepClear.position; d.y = 0; return d.magnitude < t.clearRadius; });
                    if (points.Count > t.count) points.RemoveRange(t.count, points.Count - t.count);
                }
                if (points.Count < t.count && t.kind == Kind.Tower)
                {
                    // Dự phòng: sàn ngay dưới điểm bắn (Muzzle) — lính đứng chỗ tên bay ra.
                    var tower = root.GetComponent<Tower>();
                    var muzzle = tower != null ? new SerializedObject(tower).FindProperty("muzzle").objectReferenceValue as Transform : null;
                    if (muzzle != null)
                    {
                        // Dò theo tâm tháp (Muzzle thường chìa ra ngoài mép sàn), chỉ nhận sàn
                        // trong 2 đơn vị dưới điểm bắn; không có thì đặt ngay dưới Muzzle.
                        var probe = new Vector3(bounds.center.x, muzzle.position.y, bounds.center.z);
                        float floor = FloorBelow(visual, probe);
                        if (floor < muzzle.position.y - 2f) floor = FloorBelow(visual, muzzle.position);
                        if (floor < muzzle.position.y - 2f) floor = muzzle.position.y - 0.55f;
                        var c = new Vector3(bounds.center.x, floor, bounds.center.z);
                        var toMuzzle = muzzle.position - c; toMuzzle.y = 0;
                        float rr = Mathf.Min(toMuzzle.magnitude, Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.6f);
                        float a0 = Mathf.Atan2(toMuzzle.z, toMuzzle.x);
                        for (int k = points.Count; k < t.count; k++)
                        {
                            float ang = a0 + (k - (t.count - 1) * 0.5f) * 1.1f;
                            points.Add(c + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * rr * 0.8f);
                        }
                    }
                }
                if (points.Count == 0) return $"{t.prefab}: không tìm được chỗ đứng";

                // Lính trên thuyền là con của mesh thân để dập dềnh cùng (ShipBob).
                var parent = t.kind == Kind.Ship ? visual.transform : root.transform;
                var crewRoot = new GameObject(CrewName).transform;
                crewRoot.SetParent(parent, false);
                crewRoot.localPosition = Vector3.zero; crewRoot.localRotation = Quaternion.identity; crewRoot.localScale = Vector3.one;

                var rng = new System.Random(t.prefab.GetHashCode());
                var centre = bounds.center;
                int i = 0;
                foreach (var p in points)
                {
                    var go = MakeSoldier(sd, $"Linh {i++}");
                    go.transform.SetParent(crewRoot, true);
                    go.transform.position = p;
                    Vector3 outward = p - centre; outward.y = 0;
                    float yaw = outward.sqrMagnitude > 1e-4f ? Mathf.Atan2(outward.x, outward.z) * Mathf.Rad2Deg : R(rng, 0, 360);
                    if (t.kind == Kind.Ship && rng.NextDouble() < 0.4) yaw += R(rng, -60, 60);
                    go.transform.rotation = Quaternion.Euler(0, yaw, 0);
                    float s = height * R(rng, 0.94f, 1.05f) * (t.kneel ? 0.62f : 1f);
                    SetWorldScale(go.transform, s);
                    var cm = go.AddComponent<CrewMember>();
                    cm.aim = turret;
                    cm.yawOffset = R(rng, -12, 12);
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return $"{t.prefab}: {points.Count} lính cao {height:F2}{(turret != null ? ", đã tách mô hình khỏi Turret" : "")}";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static void SetWorldScale(Transform t, float s)
        {
            var parentScale = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(s / parentScale.x, s / parentScale.y, s / parentScale.z);
        }

        static GameObject MakeSoldier(EnvCrowdBuilder.Soldier sd, string name)
        {
            var go = new GameObject(name);
            var l0 = new GameObject("LOD0"); l0.transform.SetParent(go.transform, false);
            l0.AddComponent<MeshFilter>().sharedMesh = sd.mesh;
            var r0 = l0.AddComponent<MeshRenderer>(); r0.sharedMaterial = sd.mat; r0.shadowCastingMode = ShadowCastingMode.On;
            var l1 = new GameObject("Impostor"); l1.transform.SetParent(go.transform, false);
            l1.AddComponent<MeshFilter>().sharedMesh = sd.impostor;
            var r1 = l1.AddComponent<MeshRenderer>(); r1.sharedMaterial = sd.impMat; r1.shadowCastingMode = ShadowCastingMode.Off;
            var lg = go.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(0.035f, new Renderer[] { r0 }), new LOD(0.004f, new Renderer[] { r1 }) });
            lg.RecalculateBounds();
            return go;
        }

        // ================================================================ dò chỗ đứng
        /// <summary>Quanh chân công trình trên mặt đất (máy bắn đá, doanh trại).</summary>
        static List<Vector3> GroundRing(Bounds b, int count, float height, float groundY)
        {
            var list = new List<Vector3>();
            float r = Mathf.Max(b.extents.x, b.extents.z) + height * 0.35f;
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f + 0.6f;
                list.Add(new Vector3(b.center.x + Mathf.Cos(a) * r, groundY, b.center.z + Mathf.Sin(a) * r * 0.8f));
            }
            return list;
        }

        /// <summary>Mặt nằm ngang cao nhất nằm dưới điểm p (tia thẳng xuống).</summary>
        static float FloorBelow(MeshRenderer mr, Vector3 p)
        {
            var mesh = mr.GetComponent<MeshFilter>().sharedMesh;
            var m = mr.transform.localToWorldMatrix;
            var v = mesh.vertices; var tris = mesh.triangles;
            float best = mr.bounds.min.y;
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = m.MultiplyPoint3x4(v[tris[t]]), b = m.MultiplyPoint3x4(v[tris[t + 1]]), c = m.MultiplyPoint3x4(v[tris[t + 2]]);
                if (!VerticalHit(a, b, c, p.x, p.z, out float y) || y > p.y) continue;
                var n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f || Mathf.Abs(n.normalized.y) < 0.6f) continue;
                best = Mathf.Max(best, y);
            }
            return best;
        }

        struct Hit { public float y; public bool flat; }

        /// <summary>
        /// Bắn tia dọc qua lưới cột phủ hộp bao mesh. Một điểm đứng được khi mặt
        /// chạm gần nằm ngang, khoảng trống tới mặt kế trên ≥ chiều cao người, và
        /// các cột lân cận cũng có mặt cùng cao độ (sàn thật, không phải mép xà).
        /// Tháp: chọn tầng sàn cao nhất đủ rộng. Thuyền: hai tầng boong rộng nhất.
        /// </summary>
        static List<Vector3> FindStandPoints(MeshRenderer mr, Kind kind, int count, float height)
        {
            // Chòi nhỏ mái thấp (nỏ liên châu): thử chặt trước, không có thì nới khoảng trống đầu.
            var strict = FindStandPoints(mr, kind, count, height, 0.95f, 4);
            return strict.Count > 0 ? strict : FindStandPoints(mr, kind, count, height, 0.6f, 2);
        }

        static List<Vector3> FindStandPoints(MeshRenderer mr, Kind kind, int count, float height, float headroom, int minColumns)
        {
            var mesh = mr.GetComponent<MeshFilter>().sharedMesh;
            var m = mr.transform.localToWorldMatrix;
            var v = mesh.vertices; var tris = mesh.triangles;
            var w = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) w[i] = m.MultiplyPoint3x4(v[i]);
            var b = mr.bounds;

            float step = Mathf.Max(0.06f, height * 0.12f);
            int nx = Mathf.Clamp(Mathf.CeilToInt(b.size.x / step), 4, 220), nz = Mathf.Clamp(Mathf.CeilToInt(b.size.z / step), 4, 220);
            var cells = new List<int>[nx * nz];
            int Cx(float x) => Mathf.Clamp((int)((x - b.min.x) / b.size.x * nx), 0, nx - 1);
            int Cz(float z) => Mathf.Clamp((int)((z - b.min.z) / b.size.z * nz), 0, nz - 1);
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = w[tris[t]], c = w[tris[t + 1]], d = w[tris[t + 2]];
                int x0 = Cx(Mathf.Min(a.x, Mathf.Min(c.x, d.x))), x1 = Cx(Mathf.Max(a.x, Mathf.Max(c.x, d.x)));
                int z0 = Cz(Mathf.Min(a.z, Mathf.Min(c.z, d.z))), z1 = Cz(Mathf.Max(a.z, Mathf.Max(c.z, d.z)));
                for (int zi = z0; zi <= z1; zi++)
                for (int xi = x0; xi <= x1; xi++)
                    (cells[zi * nx + xi] ??= new List<int>()).Add(t);
            }

            // Tất cả mặt chạm theo từng cột, sắp từ thấp lên cao.
            var columns = new List<Hit>[nx * nz];
            for (int zi = 0; zi < nz; zi++)
            for (int xi = 0; xi < nx; xi++)
            {
                var list = cells[zi * nx + xi];
                if (list == null) continue;
                float px = b.min.x + (xi + 0.5f) * b.size.x / nx, pz = b.min.z + (zi + 0.5f) * b.size.z / nz;
                var hits = new List<Hit>();
                foreach (int t in list)
                {
                    Vector3 a = w[tris[t]], c = w[tris[t + 1]], d = w[tris[t + 2]];
                    if (!VerticalHit(a, c, d, px, pz, out float y)) continue;
                    var n = Vector3.Cross(c - a, d - a);
                    hits.Add(new Hit { y = y, flat = n.sqrMagnitude > 1e-12f && Mathf.Abs(n.normalized.y) > 0.86f });
                }
                if (hits.Count == 0) continue;
                hits.Sort((p, q) => p.y.CompareTo(q.y));
                columns[zi * nx + xi] = hits;
            }

            // Ứng viên: mặt phẳng có khoảng trống phía trên.
            var cand = new List<(int xi, int zi, float y)>();
            float floorMin = b.min.y + b.size.y * (kind == Kind.Tower ? 0.25f : 0.04f);
            for (int zi = 0; zi < nz; zi++)
            for (int xi = 0; xi < nx; xi++)
            {
                var hits = columns[zi * nx + xi];
                if (hits == null) continue;
                for (int k = 0; k < hits.Count; k++)
                {
                    if (!hits[k].flat || hits[k].y < floorMin) continue;
                    // Thuyền: không đứng trên nóc mái/cabin (nửa trên chiều cao thuyền).
                    if (kind == Kind.Ship && hits[k].y > b.min.y + b.size.y * 0.6f) continue;
                    // Bề dày sàn: bỏ mặt dưới của một tấm (mặt kế trên sát ngay).
                    float above = k + 1 < hits.Count ? hits[k + 1].y - hits[k].y : 99f;
                    if (above < 0.05f) continue;
                    if (above < height * headroom) continue;
                    cand.Add((xi, zi, hits[k].y));
                }
            }

            // Lọc: cần sàn liền quanh (bán kính ~ vai người).
            int rad = Mathf.Max(1, Mathf.RoundToInt(height * 0.16f / step));
            var set = new Dictionary<long, float>();
            foreach (var c in cand) set[(long)c.zi * 100000 + c.xi] = Mathf.Max(set.TryGetValue((long)c.zi * 100000 + c.xi, out var e) ? e : -1e9f, c.y);
            bool Near(int xi, int zi, float y)
            {
                for (int dz = -rad; dz <= rad; dz++)
                for (int dx = -rad; dx <= rad; dx++)
                {
                    if (!set.TryGetValue((long)(zi + dz) * 100000 + (xi + dx), out float yy)) return false;
                    if (Mathf.Abs(yy - y) > 0.12f) return false;
                }
                return true;
            }
            var good = new List<Vector3>();
            foreach (var c in cand)
                if (Near(c.xi, c.zi, c.y))
                    good.Add(new Vector3(b.min.x + (c.xi + 0.5f) * b.size.x / nx, c.y, b.min.z + (c.zi + 0.5f) * b.size.z / nz));
            if (good.Count == 0) return good;

            // Gom theo tầng.
            var levels = new Dictionary<int, List<Vector3>>();
            foreach (var p in good) { int key = Mathf.RoundToInt(p.y / 0.2f); (levels.TryGetValue(key, out var l) ? l : levels[key] = new List<Vector3>()).Add(p); }
            var keys = new List<int>(levels.Keys);
            var pool = new List<Vector3>();
            if (kind == Kind.Tower)
            {
                keys.Sort((p, q) => q.CompareTo(p));   // cao trước
                foreach (var k in keys) if (levels[k].Count >= minColumns) { pool.AddRange(levels[k]); break; }
            }
            else
            {
                keys.Sort((p, q) => levels[q].Count.CompareTo(levels[p].Count));   // rộng trước
                for (int i = 0; i < Mathf.Min(2, keys.Count); i++) pool.AddRange(levels[keys[i]]);
            }
            if (pool.Count == 0) pool = good;

            // Rải cách nhau (farthest point), bắt đầu từ điểm gần tâm.
            var result = new List<Vector3>();
            float minGap = height * 0.45f;
            var centre = b.center;
            pool.Sort((p, q) => (p - centre).sqrMagnitude.CompareTo((q - centre).sqrMagnitude));
            result.Add(pool[0]);
            while (result.Count < count)
            {
                float bestD = -1; Vector3 best = default;
                foreach (var p in pool)
                {
                    float dmin = float.MaxValue;
                    foreach (var q in result) dmin = Mathf.Min(dmin, (p - q).sqrMagnitude);
                    if (dmin > bestD) { bestD = dmin; best = p; }
                }
                if (bestD < minGap * minGap) break;
                result.Add(best);
            }
            return result;
        }

        static bool VerticalHit(Vector3 a, Vector3 b, Vector3 c, float x, float z, out float y)
        {
            y = 0;
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(d) < 1e-9f) return false;
            float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
            float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
            float l3 = 1 - l1 - l2;
            if (l1 < 0 || l2 < 0 || l3 < 0) return false;
            y = l1 * a.y + l2 * b.y + l3 * c.y;
            return true;
        }
    }
}
