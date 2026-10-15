using System.Collections.Generic;
using BachDang.Core;
using BachDang.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BachDang.EditorTools
{
    /// <summary>
    /// Sinh các ô xây vuông ẩn quanh bản đồ, thay cho hai mươi bệ đá cũ.
    ///
    /// Ô rộng 4×4 đơn vị (2×2 ô lưới), xếp khít thành một lưới trên mọi chỗ đất
    /// bằng của bờ và cồn. Ô chỉ hiện khi người chơi cầm công trình
    /// (xem BuildPad), nên phủ dày cũng không làm bẩn cảnh.
    ///
    /// Luật chọn ô:
    ///  · Cả ô nằm trên ô lưới Bờ hoặc Gò cao — không lau sậy, không lòng sông.
    ///  · Cao hơn mực triều cao (0) một chút, và đủ bằng: chân tháp không được
    ///    treo lơ lửng hay chìm nửa thân.
    ///  · Không đè lên chỗ đứng đầu trận của Ngô Quyền và soái kỳ.
    ///  · Ô RỘNG (quanh nó còn đủ đất cho máy bắn đá, doanh trại ~7 đơn vị) thì
    ///    nhận mọi loại; ô chật sát mép nước chỉ nhận chòi bắn.
    ///  · Hai mươi chỗ bệ cũ là chỗ người thiết kế đã chọn tay (nhiều chỗ trên
    ///    cồn đá giữa sông) — luôn giữ, kể cả khi không qua được luật độ bằng.
    ///
    /// Mặt đất đo bằng tia chiếu xuống địa hình VÀ các khối đá cồn (lấy chỗ
    /// cao hơn), qua MeshCollider tạm, xoá ngay sau khi đo.
    ///
    /// Chạy: menu Bach Dang/Sinh lai o xay, hoặc BuildSlotBaker.Bake() qua CLI.
    /// Chạy lại bao nhiêu lần cũng được — xoá sạch ô cũ trước khi sinh.
    /// </summary>
    public static class BuildSlotBaker
    {
        const string RootName = "O Xay";
        const string OldRootName = "Be Xay";
        const string RocksPath = "Moi Truong/Da";
        const string PinnedPrefix = "Ghim ";

        const float Size = 4f;            // cạnh ô
        const float HighWater = 0f;       // mực nước triều cao (TideProfile.waterYAtHigh)
        const float MinAboveWater = 0.2f;
        const float MaxInnerSpread = 0.55f;
        const float MaxOuterSpread = 0.9f;
        const float WideRadius = 3.3f;    // chân máy bắn đá / doanh trại
        const float WideSpread = 1.4f;
        const float SquareScale = 3.6f;   // ô vuông sáng hơi nhỏ hơn ô để có khe giữa các ô

        const string MaterialPath = "Assets/_Project/Art/Materials/M_BuildSlot.mat";
        const string TexturePath = "Assets/_Project/Art/Textures/T_BuildSlot.png";
        const string SourceMaterial = "Assets/_Project/Art/Materials/M_BuildPad.mat";

        [MenuItem("Bach Dang/Sinh lai o xay")]
        static void Menu() => Debug.Log(Bake());

        struct Old
        {
            public Vector3 position;
            public TowerKind[] accepts;
        }

        sealed class Slot
        {
            public Vector3 centre;
            public float groundY, topY;
            public bool wide;
            public TowerKind[] accepts;   // chỉ ô cũ dùng
            public string name;
        }

        public static string Bake()
        {
            var grid = Object.FindFirstObjectByType<GridManager>();
            if (grid == null) return "Không thấy GridManager";

            var temps = new List<GameObject>();
            var colliders = new List<Collider>();
            try
            {
                CollectSurfaces(temps, colliders);
                if (colliders.Count == 0) return "Không thấy địa hình 'Dia Hinh'";

                var boxes = new List<Bounds>();
                foreach (var c in colliders) boxes.Add(c.bounds);

                float Height(float x, float z, out bool hit)
                {
                    var ray = new Ray(new Vector3(x, 100f, z), Vector3.down);
                    float best = float.NegativeInfinity;
                    hit = false;
                    for (int i = 0; i < colliders.Count; i++)
                    {
                        // Hai trăm khối đá: lọc theo hộp trước, tia chỉ bắn vào cái nằm ngay dưới.
                        var b = boxes[i];
                        if (x < b.min.x || x > b.max.x || z < b.min.z || z > b.max.z) continue;
                        if (colliders[i].Raycast(ray, out var h, 300f) && h.point.y > best) { best = h.point.y; hit = true; }
                    }
                    return best;
                }

                TileType Tile(float x, float z) => grid.GetTile(grid.WorldToCell(new Vector3(x, 0f, z)));
                static bool Land(TileType t) => t == TileType.Bank || t == TileType.HighGround;

                var avoid = new List<Vector3>();
                foreach (var n in new[] { "NgoQuyen", "SoaiKy" })
                {
                    var go = GameObject.Find(n);
                    if (go != null) avoid.Add(go.transform.position);
                }

                // ---- đo một ô
                Slot Measure(Vector3 c, bool relaxed)
                {
                    float min = float.MaxValue, max = float.MinValue;
                    float innerMin = float.MaxValue, innerMax = float.MinValue;
                    var inner = new List<float>();

                    for (int iz = -2; iz <= 2; iz++)
                    for (int ix = -2; ix <= 2; ix++)
                    {
                        float x = c.x + ix * 0.9f, z = c.z + iz * 0.9f;
                        if (!relaxed && !Land(Tile(x, z))) return null;
                        float h = Height(x, z, out bool ok);
                        if (!ok) { if (relaxed) continue; return null; }
                        min = Mathf.Min(min, h); max = Mathf.Max(max, h);
                        if (Mathf.Abs(ix) <= 1 && Mathf.Abs(iz) <= 1)
                        {
                            innerMin = Mathf.Min(innerMin, h); innerMax = Mathf.Max(innerMax, h);
                            inner.Add(h);
                        }
                    }
                    if (inner.Count == 0) return null;

                    if (!relaxed)
                    {
                        if (min < HighWater + MinAboveWater) return null;
                        if (innerMax - innerMin > MaxInnerSpread) return null;
                        if (max - min > MaxOuterSpread) return null;
                        foreach (var a in avoid)
                            if (Mathf.Abs(a.x - c.x) < Size * 0.5f + 0.8f && Mathf.Abs(a.z - c.z) < Size * 0.5f + 0.8f)
                                return null;
                    }

                    // Đặt chân hơi lệch về phía thấp: lún một chút ở phía cao trông
                    // như móng chôn xuống đất, còn hở chân thì trông như lơ lửng.
                    // Chỗ bệ cũ trên cồn đá thì đứng lên đỉnh đá giữa ô.
                    float ground = relaxed ? innerMax : Mathf.Lerp(innerMin, innerMax, 0.4f);

                    return new Slot
                    {
                        centre = new Vector3(c.x, ground, c.z),
                        groundY = ground,
                        topY = max,
                        wide = !relaxed && IsWide(c),
                    };
                }

                bool IsWide(Vector3 c)
                {
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int iz = -3; iz <= 3; iz++)
                    for (int ix = -3; ix <= 3; ix++)
                    {
                        float x = c.x + ix * WideRadius / 3f, z = c.z + iz * WideRadius / 3f;
                        var t = Tile(x, z);
                        if (!Land(t) && t != TileType.Reed) return false;
                        float h = Height(x, z, out bool ok);
                        if (!ok || h < HighWater - 0.2f) return false;
                        lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
                    }
                    return hi - lo <= WideSpread;
                }

                var best = new List<Slot>();

                bool Overlaps(Vector3 c)
                {
                    foreach (var b in best)
                        if (Mathf.Abs(b.centre.x - c.x) < Size - 0.01f && Mathf.Abs(b.centre.z - c.z) < Size - 0.01f)
                            return true;
                    return false;
                }

                // ---- giữ chỗ các bệ cũ trước, các ô mới xếp quanh chúng
                var olds = ReadOldPads();
                int kept = 0;
                foreach (var o in olds)
                {
                    var s = Measure(o.position, true);
                    if (s == null || Overlaps(s.centre)) continue;
                    s.accepts = o.accepts;
                    s.wide = o.accepts == null || o.accepts.Length == 0;
                    best.Add(s);
                    kept++;
                }

                // ---- xếp tham lam, bước 1 đơn vị, quét từng hàng: ô nào đạt luật
                // và không chồng ô đã có thì lấy. Lưới cứng 4 đơn vị bỏ sót các dải
                // bờ hẹp lệch hàng; quét mịn thì mỗi dải tự khớp lấy hàng của nó.
                float x0 = grid.Origin.x, z0 = grid.Origin.z;
                float x1 = x0 + grid.Width * grid.CellSize, z1 = z0 + grid.Height * grid.CellSize;
                for (float z = z0 + Size * 0.5f; z <= z1 - Size * 0.5f; z += 1f)
                for (float x = x0 + Size * 0.5f; x <= x1 - Size * 0.5f; x += 1f)
                {
                    var c = new Vector3(x, 0f, z);
                    if (Overlaps(c)) continue;
                    var s = Measure(c, false);
                    if (s != null) best.Add(s);
                }

                // ---- dựng vào cảnh
                var oldRoot = GameObject.Find(OldRootName);
                if (oldRoot != null) Object.DestroyImmediate(oldRoot);

                var root = GameObject.Find(RootName);
                if (root != null) Object.DestroyImmediate(root);
                root = new GameObject(RootName);

                var mat = EnsureMaterial();
                var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

                int wide = 0;
                foreach (var s in best)
                {
                    var cell = grid.WorldToCell(s.centre);
                    // Chỗ chọn tay (bệ cũ) mang tiền tố Ghim để lần sinh sau còn nhận ra.
                    var go = new GameObject($"{(s.accepts != null ? PinnedPrefix : "O ")}{cell.x}_{cell.y}");
                    go.transform.SetParent(root.transform, false);
                    go.transform.position = s.centre;

                    var sq = new GameObject("O Vuong");
                    sq.transform.SetParent(go.transform, false);
                    // Nằm ngang, nổi trên chỗ cao nhất của ô để không bị đất nuốt.
                    sq.transform.localPosition = new Vector3(0f, s.topY - s.groundY + 0.08f, 0f);
                    sq.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    sq.transform.localScale = new Vector3(SquareScale, SquareScale, 1f);
                    sq.AddComponent<MeshFilter>().sharedMesh = quad;
                    var mr = sq.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mr.enabled = false;   // ẩn sẵn; BuildPad bật khi người chơi cầm công trình
                    sq.layer = 2;

                    var pad = go.AddComponent<BuildPad>();
                    var so = new SerializedObject(pad);
                    so.FindProperty("highlight").objectReferenceValue = mr;
                    so.FindProperty("pickRadius").floatValue = Size * 0.5f;
                    var acc = so.FindProperty("accepts");
                    var kinds = s.accepts ?? (s.wide ? new TowerKind[0] : new[] { TowerKind.Turret });
                    acc.arraySize = kinds.Length;
                    for (int i = 0; i < kinds.Length; i++) acc.GetArrayElementAtIndex(i).enumValueIndex = (int)kinds[i];
                    so.ApplyModifiedPropertiesWithoutUndo();

                    if (s.wide) wide++;
                }

                EditorSceneManager.MarkSceneDirty(root.scene);
                return $"Sinh {best.Count} ô xây ({wide} ô rộng nhận mọi loại, {best.Count - wide} ô chật chỉ nhận chòi bắn), "
                     + $"giữ {kept}/{olds.Count} chỗ bệ cũ";
            }
            finally
            {
                foreach (var t in temps) if (t != null) Object.DestroyImmediate(t);
            }
        }

        static void CollectSurfaces(List<GameObject> temps, List<Collider> colliders)
        {
            void Add(MeshFilter mf)
            {
                if (mf == null || mf.sharedMesh == null) return;
                var go = new GameObject("__slotProbe") { hideFlags = HideFlags.HideAndDontSave };
                go.transform.SetParent(mf.transform, false);
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                temps.Add(go);
                colliders.Add(mc);
            }

            var dh = GameObject.Find("Dia Hinh");
            if (dh != null) Add(dh.GetComponent<MeshFilter>());

            var rocks = GameObject.Find(RocksPath);
            if (rocks != null)
                foreach (var mf in rocks.GetComponentsInChildren<MeshFilter>())
                    if (mf.TryGetComponent<MeshRenderer>(out var r) && r.enabled) Add(mf);
        }

        /// <summary>
        /// Các chỗ chọn tay: bệ đá cũ (lần sinh đầu), hoặc các ô Ghim của lần
        /// sinh trước — để chạy lại công cụ không làm mất chỗ trên cồn đá.
        /// </summary>
        static List<Old> ReadOldPads()
        {
            var list = new List<Old>();
            var pads = new List<BuildPad>();

            var oldRoot = GameObject.Find(OldRootName);
            if (oldRoot != null) pads.AddRange(oldRoot.GetComponentsInChildren<BuildPad>(true));

            var slotRoot = GameObject.Find(RootName);
            if (slotRoot != null)
                foreach (var pad in slotRoot.GetComponentsInChildren<BuildPad>(true))
                    if (pad.name.StartsWith(PinnedPrefix)) pads.Add(pad);

            foreach (var pad in pads)
            {
                var so = new SerializedObject(pad);
                var acc = so.FindProperty("accepts");
                var kinds = new TowerKind[acc.arraySize];
                for (int i = 0; i < kinds.Length; i++) kinds[i] = (TowerKind)acc.GetArrayElementAtIndex(i).enumValueIndex;
                list.Add(new Old { position = pad.transform.position, accepts = kinds });
            }
            return list;
        }

        /// <summary>
        /// Vật liệu ô vuông: viền sáng, ruột mờ, góc bo — để nhiều ô liền nhau
        /// vẫn đọc ra từng ô một. Màu thật do BuildPad nhuộm qua _BaseColor.
        /// </summary>
        static Material EnsureMaterial()
        {
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath) == null)
            {
                const int N = 128;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                var px = new Color[N * N];
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    // Khoảng cách tới mép hình vuông bo góc, đơn vị pixel.
                    float u = Mathf.Abs(x + 0.5f - N * 0.5f), v = Mathf.Abs(y + 0.5f - N * 0.5f);
                    const float half = N * 0.5f - 2f, corner = 14f;
                    float qx = Mathf.Max(u - (half - corner), 0f), qy = Mathf.Max(v - (half - corner), 0f);
                    float outside = Mathf.Sqrt(qx * qx + qy * qy) + Mathf.Min(Mathf.Max(u - (half - corner), v - (half - corner)), 0f) - corner;
                    float edge = -outside;   // >0 bên trong
                    float a;
                    if (edge < 0f) a = 0f;
                    else if (edge < 1.5f) a = edge / 1.5f;
                    else if (edge < 9f) a = 1f;
                    else if (edge < 12f) a = Mathf.Lerp(1f, 0.28f, (edge - 9f) / 3f);
                    else a = 0.28f;
                    px[y * N + x] = new Color(1f, 1f, 1f, a);
                }
                tex.SetPixels(px);
                tex.Apply();
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(TexturePath));
                System.IO.File.WriteAllBytes(TexturePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceSynchronousImport);
                var imp = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
                imp.alphaIsTransparency = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.mipmapEnabled = true;
                imp.SaveAndReimport();
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                AssetDatabase.CopyAsset(SourceMaterial, MaterialPath);
                mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath));
            mat.SetColor("_BaseColor", new Color(0.45f, 0.85f, 0.55f, 0.55f));
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }
    }
}
