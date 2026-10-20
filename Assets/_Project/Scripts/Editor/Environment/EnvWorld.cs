using System.Collections.Generic;
using BachDang.Core;
using UnityEditor;
using UnityEngine;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Mô hình thế giới dùng chung cho backdrop, control map và scatter.
    ///
    /// Lưới cao độ 1 đơn vị phủ 512×512 quanh vùng chơi. Trong vùng chơi (96×76, z −10..66)
    /// cao độ LẤY TỪ mesh Dia Hinh (không đụng tới mesh đó); ngoài vùng chơi là
    /// địa hình thiết kế theo concept:
    ///   Tây (x &lt; 0): sông ngược lên thượng nguồn, bãi bồi 0,7 hai bên như mép
    ///                 Tây của map, rồi đồi và núi đá vôi Đại Việt.
    ///   Đông (x &gt; 96): cửa sông loe ra Vịnh Bắc Bộ, bờ cát, đảo đá vôi ngoài khơi.
    ///   Bắc (z &gt; 66): đồi Quảng Yên.  Nam (z &lt; −10): rừng Thủy Nguyên.
    ///   Giữa dòng: gò nêm chữ V (GoHeight) mũi nhọn giữa map, loe ra tận cửa biển, chia hai luồng.
    /// Sát mép vùng chơi, cao độ thiết kế được trộn về đúng cao độ mép mesh để
    /// mặt đất liền một mảnh.
    /// </summary>
    public sealed class EnvWorld
    {
        public const float OriginX = -208f, OriginZ = -228f, Size = 512f;
        public const int Res = 513;                 // đỉnh mỗi cạnh, 1 đơn vị một đỉnh
        public static readonly Rect Play = new Rect(0, -10, 96, 76);
        public const float LandY = 2.4f;
        public const float TerraceY = 0.7f;
        public const float RiverBedY = -2.6f;

        public float[] H;          // cao độ
        public float[] DWater;     // khoảng cách tới nước (đơn vị), 0 trên mặt nước
        public float[] Forest;     // mặt nạ rừng 0..1
        public bool[] InPlay;
        GridManager grid;
        MeshCollider playCollider;

        public int Idx(int x, int z) => z * Res + x;
        public static Vector2 ToWorld(int x, int z) => new Vector2(OriginX + x, OriginZ + z);

        public static EnvWorld Build()
        {
            var w = new EnvWorld();
            w.Compute();
            return w;
        }

        // ------------------------------------------------------------ tiện ích
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        static float Fbm(float x, float z, int oct = 4)
        {
            float v = 0, a = 0.5f, f = 1;
            for (int i = 0; i < oct; i++) { v += a * Mathf.PerlinNoise(x * f + 31.7f * i, z * f - 17.3f * i); f *= 2.03f; a *= 0.5f; }
            return v / (1 - Mathf.Pow(0.5f, oct));
        }

        static float Hash(int x, int z, int s)
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + s * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
        }

        public static float DistToPlay(float x, float z)
        {
            float dx = Mathf.Max(Play.xMin - x, 0, x - Play.xMax);
            float dz = Mathf.Max(Play.yMin - z, 0, z - Play.yMax);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // ---------------------------------------------------- địa hình thiết kế
        public static float RiverCenterZ(float x) =>
            28f + 9f * Mathf.Sin(x * 0.02f) * Smooth(0, 30, -x) + 5f * Mathf.Sin(x * 0.047f + 1.3f) * Smooth(0, 60, -x);

        static float RiverProfile(float x, float z)
        {
            float hw = Mathf.Lerp(6.5f, 4.2f, Mathf.Clamp01(-x / 220f)) + (Fbm(x * 0.05f, 3.3f) - 0.5f) * 1.5f;
            float fp = hw + Mathf.Lerp(14.5f, 8f, Mathf.Clamp01(-x / 200f)) + (Fbm(x * 0.04f, z * 0.02f) - 0.5f) * 6f;
            float d = Mathf.Abs(z - RiverCenterZ(x));
            if (d < hw - 2f) return RiverBedY;
            if (d < hw + 1.5f) return Mathf.Lerp(RiverBedY, TerraceY - 0.15f, Smooth(hw - 2f, hw + 1.5f, d));
            if (d < fp) return TerraceY + (Fbm(x * 0.12f, z * 0.12f) - 0.5f) * 0.35f;
            return Mathf.Lerp(TerraceY, LandY, Smooth(fp, fp + 7f, d));
        }

        public static float CoastN(float x) => 56f + (x - 96f) * 0.85f + ((Fbm(x * 0.022f, 7.1f) - 0.5f) * 30f + Mathf.Sin(x * 0.041f) * 9f) * Smooth(96, 140, x);
        public static float CoastS(float x) => -1f - (x - 96f) * 0.65f + ((Fbm(x * 0.022f, 1.9f) - 0.5f) * 30f + Mathf.Sin(x * 0.037f + 2f) * 9f) * Smooth(96, 140, x);

        /// <summary>Khoảng cách có dấu vào biển (dương = trong nước).</summary>
        public static float SeaDepthDist(float x, float z) => Mathf.Min(z - CoastS(x), CoastN(x) - z);

        static float SeaProfile(float x, float z)
        {
            float ds = SeaDepthDist(x, z);
            if (ds < 0)
            {
                float dl = -ds;
                if (dl < 3f) return Mathf.Lerp(0.15f, 1.0f, dl / 3f);          // bãi cát
                return Mathf.Lerp(1.0f, LandY, Smooth(3f, 11f, dl));
            }
            if (ds < 4f) return Mathf.Lerp(0.15f, -1.6f, ds / 4f);
            return Mathf.Lerp(-1.6f, -6.5f, Smooth(4f, 70f, ds));
        }

        // ------------------------------------------------------------------ gò
        // Gò nêm chữ V: mũi nhọn ở x 36, loe tới ~12 ở cửa sông (x 96), giữ tới x 110
        // rồi bo tròn về mũi x 122. Hai cạnh Bắc/Nam có nhiễu riêng (mũi đất, vũng
        // lõm không đối diện nhau), trục hơi cong lên Bắc ở đầu Tây, dải bờ chỗ dốc
        // chỗ thoải — để gò trông như bãi bồi tự nhiên chứ không như vẽ bằng thước.

        static float GoBaseHalf(float x)
        {
            if (x <= 36f || x >= 122f) return 0f;
            if (x <= 96f) return 12f * Mathf.Pow((x - 36f) / 60f, 0.75f);
            if (x <= 110f) return 12f;
            float t = (x - 110f) / 12f;
            return 12f * Mathf.Sqrt(1f - t * t);
        }

        static float Wobble(float x, float seed) =>
            (Mathf.PerlinNoise(x * 0.07f + seed, 0.37f * seed) - 0.5f) * 5f          // mũi đất / vũng, bước sóng ~14
          + (Mathf.PerlinNoise(x * 0.23f + seed * 2.3f, 1.7f) - 0.5f) * 1.6f;       // mép răng cưa nhẹ

        /// <summary>Trục gò: hơi cong lên Bắc ở đầu Tây.</summary>
        public static float GoCentre(float x) => 27f + 1.5f * (1f - Smooth(36f, 66f, x));

        /// <summary>Khoảng cách từ trục tới mép nước phía Bắc / Nam.</summary>
        public static float GoEdgeN(float x) { float w = GoBaseHalf(x); return w <= 0f ? 0f : Mathf.Max(0f, w + Smooth(36f, 52f, x) * Wobble(x, 3.1f)); }
        public static float GoEdgeS(float x) { float w = GoBaseHalf(x); return w <= 0f ? 0f : Mathf.Max(0f, w + Smooth(36f, 52f, x) * Wobble(x, 8.7f)); }

        /// <summary>Nửa bề rộng lớn nhất của gò (để chừa luồng tàu).</summary>
        public static float GoHalfWidth(float x) => Mathf.Max(GoEdgeN(x), GoEdgeS(x));

        /// <summary>
        /// Cao độ gò; −∞ khi ngoài chân gò. Từ mép nước ra: dốc ngầm 1,5–4 đơn vị,
        /// vào trong: bãi lau 0,5–3, bờ dốc 1,5 rồi tới đỉnh 1,6 — độ rộng mỗi dải
        /// đổi theo vị trí và theo bên.
        /// </summary>
        public static float GoHeight(float x, float z)
        {
            if (GoBaseHalf(x) <= 0f) return float.NegativeInfinity;
            float c = GoCentre(x);
            float side = Smooth(-1f, 1f, z - c);                 // 0 = bên Nam, 1 = bên Bắc, trộn mềm qua trục
            float edge = Mathf.Lerp(GoEdgeS(x), GoEdgeN(x), side);
            float sd = side > 0.5f ? 5.3f : 1.9f;
            float slope = Mathf.Lerp(1.5f, 4f, Mathf.PerlinNoise(x * 0.11f + sd, 4.1f));
            float reed = Mathf.Lerp(0.5f, 3f, Mathf.PerlinNoise(x * 0.09f - sd, 7.7f));
            float e = edge - Mathf.Abs(z - c);                     // khoảng cách vào trong từ mép nước
            if (e < -slope) return float.NegativeInfinity;
            if (e < 0f) return Mathf.Lerp(RiverBedY, 0.35f, Smooth(-slope, 0f, e));
            if (e < reed) return Mathf.Lerp(0.35f, 0.75f, e / reed);
            if (e < reed + 1.5f) return Mathf.Lerp(0.75f, 1.6f, Smooth(reed, reed + 1.5f, e));
            float noise = (Mathf.PerlinNoise(x * 0.18f + 11.3f, z * 0.18f - 4.7f) - 0.5f) * 0.24f;
            return 1.6f + noise * Smooth(reed + 1.5f, reed + 3f, e);
        }

        float BaseHeight(float x, float z)
        {
            float h = LandY;
            if (x < 20f) h = Mathf.Min(h, Mathf.Lerp(LandY, RiverProfile(x, z), Smooth(20f, 0f, x)));
            if (x > 80f) h = Mathf.Min(h, Mathf.Lerp(LandY, SeaProfile(Mathf.Max(x, 96f), z), Smooth(80f, 96f, x)));
            if (x > 80f) h = Mathf.Max(h, GoHeight(x, z));   // đầu gò nhô ra cửa biển
            return h;
        }

        /// <summary>Núi đá vôi dạng chóp (fenglin): cực đại của các chóp trong lưới ô Worley.</summary>
        static float Karst(float x, float z, float cell, float density, float hMin, float hMax, float rMin, float rMax, int seed)
        {
            int cx = Mathf.FloorToInt(x / cell), cz = Mathf.FloorToInt(z / cell);
            float best = 0;
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int gx = cx + i, gz = cz + j;
                if (Hash(gx, gz, seed) > density) continue;
                float px = (gx + 0.2f + 0.6f * Hash(gx, gz, seed + 1)) * cell;
                float pz = (gz + 0.2f + 0.6f * Hash(gx, gz, seed + 2)) * cell;
                float r = Mathf.Lerp(rMin, rMax, Hash(gx, gz, seed + 3));
                float hh = Mathf.Lerp(hMin, hMax, Hash(gx, gz, seed + 4));
                float d = Mathf.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz)) / r;
                // Méo đường viền chân núi cho khỏi tròn xoe.
                d *= 1f + (Mathf.PerlinNoise(x * 0.08f + seed, z * 0.08f) - 0.5f) * 0.5f;
                if (d >= 1) continue;
                // Vách dựng đứng ở 45% ngoài cùng bán kính, đỉnh vòm tròn và
                // gồ ghề: dáng đá vôi Hạ Long, không phải chóp nhọn.
                float wall = Mathf.Pow(Mathf.Clamp01((1 - d) / 0.45f), 0.5f);
                float dome = 0.86f + 0.14f * Mathf.Sqrt(Mathf.Clamp01(1 - d * d));
                float rough = 0.88f + 0.24f * Mathf.PerlinNoise(x * 0.21f + seed * 3.1f, z * 0.21f);
                float cone = hh * wall * dome * rough;
                best = Mathf.Max(best, cone);
            }
            return best;
        }

        // ---------------------------------------------------------- tính toán
        void Compute()
        {
            grid = Object.FindFirstObjectByType<GridManager>();
            var terrain = GameObject.Find("Dia Hinh");
            H = new float[Res * Res]; DWater = new float[Res * Res]; Forest = new float[Res * Res]; InPlay = new bool[Res * Res];

            var go = new GameObject("__EnvWorldCollider") { hideFlags = HideFlags.HideAndDontSave };
            playCollider = go.AddComponent<MeshCollider>();
            playCollider.sharedMesh = terrain.GetComponent<MeshFilter>().sharedMesh;
            go.transform.SetPositionAndRotation(terrain.transform.position, terrain.transform.rotation);
            go.transform.localScale = terrain.transform.lossyScale;
            try
            {
                // 1) cao độ nền + vùng chơi
                for (int z = 0; z < Res; z++)
                for (int x = 0; x < Res; x++)
                {
                    var p = ToWorld(x, z);
                    int i = Idx(x, z);
                    bool inside = p.x >= Play.xMin && p.x <= Play.xMax && p.y >= Play.yMin && p.y <= Play.yMax;
                    InPlay[i] = inside;
                    H[i] = inside ? PlayHeight(p.x, p.y) : BaseHeight(p.x, p.y);
                }

                // 2) khoảng cách tới nước (chamfer 2 lượt)
                for (int i = 0; i < H.Length; i++) DWater[i] = H[i] < 0.2f ? 0 : 1e6f;
                Chamfer(DWater);

                // 3) đồi, núi đá vôi, đảo ngoài khơi; trộn về mép vùng chơi
                for (int z = 0; z < Res; z++)
                for (int x = 0; x < Res; x++)
                {
                    int i = Idx(x, z);
                    if (InPlay[i]) continue;
                    var p = ToWorld(x, z);
                    float dP = DistToPlay(p.x, p.y);
                    float h = H[i];
                    bool water = h < 0.2f;
                    if (!water)
                    {
                        float amp = Smooth(8f, 70f, DWater[i]) * 9f * Smooth(3f, 26f, dP);
                        h += amp * Mathf.Pow(Fbm(p.x * 0.017f, p.y * 0.017f), 1.6f) * 1.6f;
                        float kMask = Smooth(55f, 150f, dP) * Smooth(12f, 40f, DWater[i]);
                        h = Mathf.Max(h, kMask * Karst(p.x, p.y, 26f, 0.55f, 16f, 46f, 9f, 15f, 11));
                        h = Mathf.Max(h, 0.4f);
                    }
                    else if (p.x > 150f && SeaDepthDist(p.x, p.y) > 22f && Mathf.Abs(p.y - 28f) > (p.x - 110f) * 0.65f)
                    {
                        float isl = Karst(p.x, p.y, 34f, 0.22f, 6f, 13f, 8f, 13f, 29);
                        if (isl > 0) h = Mathf.Max(h, h + isl + 6f);
                    }
                    // Trộn về đúng cao độ mép mesh chơi trong 10 đơn vị đầu.
                    if (dP < 10f)
                    {
                        float ex = Mathf.Clamp(p.x, Play.xMin + 0.05f, Play.xMax - 0.05f);
                        float ez = Mathf.Clamp(p.y, Play.yMin + 0.05f, Play.yMax - 0.05f);
                        h = Mathf.Lerp(PlayHeight(ex, ez), h, Smooth(0f, 10f, dP));
                    }
                    H[i] = h;
                }

                // 4) mặt nạ rừng
                for (int z = 0; z < Res; z++)
                for (int x = 0; x < Res; x++)
                {
                    int i = Idx(x, z);
                    var p = ToWorld(x, z);
                    float f = Smooth(0.36f, 0.52f, Fbm(p.x * 0.028f + 5, p.y * 0.028f - 3));
                    f = Mathf.Max(f, Smooth(18f, 45f, DWater[i]) * 0.85f);        // xa nước là rừng
                    f *= Smooth(1.1f, 1.8f, H[i]) * Smooth(3f, 8f, DWater[i]);
                    if (H[i] > 14f) f *= Smooth(34f, 18f, H[i]);                  // vách đá vôi cao ít cây
                    if (InPlay[i]) f *= PlayForestFactor(p.x, p.y);
                    Forest[i] = f;
                }
            }
            finally { Object.DestroyImmediate(go); playCollider = null; }
        }

        public float PlayHeight(float x, float z)
        {
            if (playCollider.Raycast(new Ray(new Vector3(x, 60, z), Vector3.down), out var hit, 200)) return hit.point.y;
            return LandY;
        }

        /// <summary>Trong vùng chơi chỉ ô Blocked mới có rừng: cây không được mọc trên đường đi.</summary>
        float PlayForestFactor(float x, float z)
        {
            if (grid == null) return 0;
            var c = grid.WorldToCell(new Vector3(x, 0, z));
            return grid.GetTile(c) == TileType.Blocked ? 1f : 0f;
        }

        static void Chamfer(float[] d)
        {
            const float a = 1f, b = 1.4142f;
            for (int z = 0; z < Res; z++)
            for (int x = 0; x < Res; x++)
            {
                int i = z * Res + x; float v = d[i];
                if (x > 0) v = Mathf.Min(v, d[i - 1] + a);
                if (z > 0) v = Mathf.Min(v, d[i - Res] + a);
                if (x > 0 && z > 0) v = Mathf.Min(v, d[i - Res - 1] + b);
                if (x < Res - 1 && z > 0) v = Mathf.Min(v, d[i - Res + 1] + b);
                d[i] = v;
            }
            for (int z = Res - 1; z >= 0; z--)
            for (int x = Res - 1; x >= 0; x--)
            {
                int i = z * Res + x; float v = d[i];
                if (x < Res - 1) v = Mathf.Min(v, d[i + 1] + a);
                if (z < Res - 1) v = Mathf.Min(v, d[i + Res] + a);
                if (x < Res - 1 && z < Res - 1) v = Mathf.Min(v, d[i + Res + 1] + b);
                if (x > 0 && z < Res - 1) v = Mathf.Min(v, d[i + Res - 1] + b);
                d[i] = v;
            }
        }

        // ------------------------------------------------------ tra cứu liên tục
        public float Sample(float[] field, float wx, float wz)
        {
            float fx = Mathf.Clamp(wx - OriginX, 0, Res - 1.001f), fz = Mathf.Clamp(wz - OriginZ, 0, Res - 1.001f);
            int x0 = (int)fx, z0 = (int)fz; float tx = fx - x0, tz = fz - z0;
            float a = field[Idx(x0, z0)], b = field[Idx(x0 + 1, z0)], c = field[Idx(x0, z0 + 1)], d = field[Idx(x0 + 1, z0 + 1)];
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), tz);
        }

        /// <summary>Cao độ chính xác: trong vùng chơi raycast mesh thật, ngoài thì nội suy lưới.</summary>
        public float HeightAt(float wx, float wz) =>
            Play.Contains(new Vector2(wx, wz)) && playCollider != null ? PlayHeight(wx, wz) : Sample(H, wx, wz);

        public Vector3 NormalAt(float wx, float wz)
        {
            float e = 1f;
            float hx = Sample(H, wx + e, wz) - Sample(H, wx - e, wz);
            float hz = Sample(H, wx, wz + e) - Sample(H, wx, wz - e);
            return new Vector3(-hx, 2 * e, -hz).normalized;
        }

        /// <summary>Giữ collider vùng chơi sống cho các lần tra HeightAt tiếp theo (scatter).</summary>
        public void OpenPlayCollider()
        {
            var terrain = GameObject.Find("Dia Hinh");
            var go = new GameObject("__EnvWorldCollider") { hideFlags = HideFlags.HideAndDontSave };
            playCollider = go.AddComponent<MeshCollider>();
            playCollider.sharedMesh = terrain.GetComponent<MeshFilter>().sharedMesh;
            go.transform.SetPositionAndRotation(terrain.transform.position, terrain.transform.rotation);
            go.transform.localScale = terrain.transform.lossyScale;
        }

        public void ClosePlayCollider()
        {
            if (playCollider != null) Object.DestroyImmediate(playCollider.gameObject);
            playCollider = null;
        }

        // ============================================================ control map
        /// <summary>
        /// Hai control map 1024² (0,5 đơn vị/texel) phủ toàn bộ 512×512.
        /// c0 = (cỏ, đất rừng, cát, bùn), c1 = (đất sẫm, đá, -, -).
        /// </summary>
        public void BakeControl(out Texture2D c0, out Texture2D c1)
        {
            const int N = 1024;
            c0 = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "T_Env_Control0", wrapMode = TextureWrapMode.Clamp };
            c1 = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "T_Env_Control1", wrapMode = TextureWrapMode.Clamp };
            var p0 = new Color[N * N]; var p1 = new Color[N * N];

            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float wx = OriginX + (x + 0.5f) * Size / N, wz = OriginZ + (y + 0.5f) * Size / N;
                float h = Sample(H, wx, wz);
                float dw = Sample(DWater, wx, wz);
                float forest = Sample(Forest, wx, wz);
                float n1 = Fbm(wx * 0.06f, wz * 0.06f), n2 = Fbm(wx * 0.15f + 40, wz * 0.15f);
                float sea = Smooth(88f, 112f, wx) * Smooth(-10f, 0f, -SeaDepthDist(Mathf.Max(wx, 96), wz) - 12f);
                sea = Mathf.Max(sea, Smooth(96f, 120f, wx));

                float grass = 0, forestF = 0, sand = 0, mud = 0, soil = 0, rock = 0;
                if (h < 0.35f)
                {
                    // Bãi triều: phía biển là cát, trong sông là bùn.
                    sand = Mathf.Lerp(0.15f, 1f, sea); mud = 1 - sand;
                    if (n2 > 0.62f) sand += 0.3f;
                }
                else if (h < 1.2f)
                {
                    float t = Smooth(0.3f, 0.75f, h);
                    // Bãi bồi trên mực triều: cỏ bãi là chính, bùn khô chỉ còn ở
                    // mép nước và loang lổ theo nhiễu; ven biển là cát.
                    sand = sea * (1 - t * 0.5f);
                    mud = (1 - sea) * (1 - t) * 0.8f + (1 - sea) * Smooth(0.6f, 0.75f, n2) * 0.35f;
                    grass = t * (0.75f + n1 * 0.35f);
                    soil = (1 - t) * 0.2f + Smooth(0.58f, 0.7f, n1) * 0.25f;
                }
                else
                {
                    grass = 1f - forest * 0.85f;
                    forestF = forest;
                    soil = Smooth(0.62f, 0.78f, n1) * 0.8f;
                    sand = sea * Smooth(2.2f, 1.2f, h);
                    if (h > 14f) rock = Smooth(14f, 26f, h) * 0.7f;
                }

                // Không còn vệt đất nện quanh chỗ xây: ô xây nay vô hình và phủ
                // khắp bờ, đánh dấu chúng trên mặt đất là lộ lại cái bàn cờ.

                float sum = grass + forestF + sand + mud + soil + rock;
                if (sum < 1e-4f) { grass = 1; sum = 1; }
                int i = y * N + x;
                p0[i] = new Color(grass / sum, forestF / sum, sand / sum, mud / sum);
                p1[i] = new Color(soil / sum, rock / sum, 0, 0);
            }
            c0.SetPixels(p0); c1.SetPixels(p1);
            c0.Apply(true); c1.Apply(true);
        }

        // ============================================================ backdrop mesh
        /// <summary>Chia backdrop thành các ô 32×32 (một MeshRenderer mỗi ô để culling), khoét lỗ vùng chơi, thêm váy dọc mép lỗ.</summary>
        public List<Mesh> BuildBackdropChunks(int chunk = 32)
        {
            var list = new List<Mesh>();
            int cells = Res - 1;
            for (int cz = 0; cz < cells; cz += chunk)
            for (int cx = 0; cx < cells; cx += chunk)
            {
                var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tris = new List<int>();
                var map = new Dictionary<int, int>();
                int V(int x, int z)
                {
                    int key = Idx(x, z);
                    if (map.TryGetValue(key, out int vi)) return vi;
                    var p = ToWorld(x, z);
                    verts.Add(new Vector3(p.x, H[key], p.y));
                    norms.Add(GridNormal(x, z));
                    map[key] = verts.Count - 1;
                    return verts.Count - 1;
                }
                for (int z = cz; z < Mathf.Min(cz + chunk, cells); z++)
                for (int x = cx; x < Mathf.Min(cx + chunk, cells); x++)
                {
                    var p = ToWorld(x, z);
                    // Ô nằm trong vùng chơi: mesh Dia Hinh đã phủ.
                    if (p.x >= Play.xMin && p.x + 1 <= Play.xMax && p.y >= Play.yMin && p.y + 1 <= Play.yMax) continue;
                    int a = V(x, z), b = V(x + 1, z), c = V(x + 1, z + 1), d = V(x, z + 1);
                    tris.Add(a); tris.Add(d); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(b);
                }
                if (tris.Count == 0) continue;
                AddSkirt(cx, cz, chunk, verts, norms, tris);
                var m = new Mesh { name = $"Backdrop_{cx / chunk}_{cz / chunk}" };
                m.SetVertices(verts); m.SetNormals(norms); m.SetTriangles(tris, 0);
                m.RecalculateBounds();
                list.Add(m);
            }
            return list;
        }

        /// <summary>
        /// Váy thẳng đứng dọc mép lỗ vùng chơi, cắm xuống 3 đơn vị. Mesh chơi có
        /// đỉnh 0,5 đơn vị còn backdrop 1 đơn vị, nên giữa hai đỉnh backdrop mép
        /// hai mesh có thể lệch nhau vài phân — váy lấp khe đó.
        /// </summary>
        void AddSkirt(int cx, int cz, int chunk, List<Vector3> verts, List<Vector3> norms, List<int> tris)
        {
            int x0 = Mathf.RoundToInt(Play.xMin - OriginX), x1 = Mathf.RoundToInt(Play.xMax - OriginX);
            int z0 = Mathf.RoundToInt(Play.yMin - OriginZ), z1 = Mathf.RoundToInt(Play.yMax - OriginZ);
            void Seg(int ax, int az, int bx, int bz, Vector3 outward)
            {
                var pa = ToWorld(ax, az); var pb = ToWorld(bx, bz);
                var A = new Vector3(pa.x, H[Idx(ax, az)], pa.y); var B = new Vector3(pb.x, H[Idx(bx, bz)], pb.y);
                int s = verts.Count;
                verts.Add(A); verts.Add(B); verts.Add(A - Vector3.up * 3); verts.Add(B - Vector3.up * 3);
                for (int k = 0; k < 4; k++) norms.Add(outward);
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 3); tris.Add(s); tris.Add(s + 3); tris.Add(s + 2);
                tris.Add(s); tris.Add(s + 3); tris.Add(s + 1); tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
            }
            for (int x = Mathf.Max(cx, x0); x < Mathf.Min(cx + chunk, x1); x++)
            {
                if (z0 >= cz && z0 <= cz + chunk) Seg(x, z0, x + 1, z0, Vector3.back);
                if (z1 >= cz && z1 <= cz + chunk) Seg(x, z1, x + 1, z1, Vector3.forward);
            }
            for (int z = Mathf.Max(cz, z0); z < Mathf.Min(cz + chunk, z1); z++)
            {
                if (x0 >= cx && x0 <= cx + chunk) Seg(x0, z, x0, z + 1, Vector3.left);
                if (x1 >= cx && x1 <= cx + chunk) Seg(x1, z, x1, z + 1, Vector3.right);
            }
        }

        Vector3 GridNormal(int x, int z)
        {
            float l = H[Idx(Mathf.Max(x - 1, 0), z)], r = H[Idx(Mathf.Min(x + 1, Res - 1), z)];
            float d = H[Idx(x, Mathf.Max(z - 1, 0))], u = H[Idx(x, Mathf.Min(z + 1, Res - 1))];
            return new Vector3(l - r, 2f, d - u).normalized;
        }

        /// <summary>
        /// Mặt nước mở rộng: hình vuông lớn khoét lỗ đúng vùng mặt nước sẵn có (Play).
        /// Mép lỗ phải có ĐÚNG các đỉnh mép của lưới nước trong (<paramref name="inner"/>):
        /// lỗ chỉ có 4 góc thì mỗi đỉnh mép lưới trong là một T-junction, rasterizer
        /// rò pixel dọc đường nối → vệt đen lấm tấm đúng chỗ sông cắt qua x=0 và x=96.
        ///
        /// Lưới ô chứ không phải vài tam giác khổng lồ: tam giác dài hàng trăm đơn
        /// vị làm GPU nội suy vị trí/độ sâu sai vài phân, mà bọt bờ chỉ rộng 0,55 →
        /// viền bọt quanh mũi cồn ngoài x=96 răng cưa và nhấp nháy khi camera đổi.
        /// Ô sát vùng chơi bằng ô lưới trong, giãn dần ×1,25 ra tới mép xa.
        /// </summary>
        public static Mesh BuildWaterRing(Mesh inner = null, float half = 1500f)
        {
            // Tọa độ mép theo từng trục, lấy từ lưới trong (bit-y hệt) nếu có.
            var xs = new SortedSet<float> { Play.xMin, Play.xMax };
            var zs = new SortedSet<float> { Play.yMin, Play.yMax };
            if (inner != null)
                foreach (var p in inner.vertices)
                {
                    if (p.z == Play.yMin || p.z == Play.yMax) xs.Add(p.x);
                    if (p.x == Play.xMin || p.x == Play.xMax) zs.Add(p.z);
                }

            var c = new Vector3(48, 0, 28);
            var gx = Spread(xs, c.x - half, c.x + half);
            var gz = Spread(zs, c.z - half, c.z + half);

            var v = new List<Vector3>(gx.Count * gz.Count);
            foreach (var z in gz) foreach (var x in gx) v.Add(new Vector3(x, 0, z));
            var t = new List<int>();
            int W = gx.Count;
            for (int j = 0; j < gz.Count - 1; j++)
                for (int i = 0; i < W - 1; i++)
                {
                    // Bỏ ô nằm trong vùng chơi — lưới nước trong phủ chỗ đó.
                    float mx = (gx[i] + gx[i + 1]) * 0.5f, mz = (gz[j] + gz[j + 1]) * 0.5f;
                    if (Play.Contains(new Vector2(mx, mz))) continue;
                    int a = j * W + i, b = a + W;
                    t.Add(a); t.Add(b); t.Add(b + 1);
                    t.Add(a); t.Add(b + 1); t.Add(a + 1);
                }
            var m = new Mesh { name = "Water_Ring" };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetTriangles(t, 0);
            var n = new Vector3[v.Count]; for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
            m.normals = n;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Giữ nguyên các mốc trong vùng chơi, kéo ra hai phía tới lo/hi với bước giãn dần.</summary>
        static List<float> Spread(SortedSet<float> core, float lo, float hi)
        {
            var list = new List<float>(core);
            float stepL = list.Count > 1 ? list[1] - list[0] : 2f;
            float stepR = list.Count > 1 ? list[^1] - list[^2] : 2f;
            var left = new List<float>();
            for (float p = list[0] - stepL; p > lo + stepL * 0.5f; stepL *= 1.25f, p -= stepL) left.Add(p);
            left.Add(lo); left.Reverse();
            for (float p = list[^1] + stepR; p < hi - stepR * 0.5f; stepR *= 1.25f, p += stepR) list.Add(p);
            list.Add(hi);
            left.AddRange(list);
            return left;
        }
    }
}
