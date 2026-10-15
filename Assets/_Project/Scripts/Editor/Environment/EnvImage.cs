using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Ảnh CPU tối giản cho công cụ ghép texture: đọc JPG/PNG, lấy mẫu song
    /// tuyến, thu nhỏ, ghi PNG. Không dùng Texture2D.GetPixelBilinear trong vòng
    /// lặp vì mỗi lần gọi qua native nên chậm gấp chục lần mảng thuần.
    /// </summary>
    public sealed class EnvImage
    {
        public readonly int Width;
        public readonly int Height;
        public readonly Color[] Px;

        public EnvImage(int w, int h, Color fill = default)
        {
            Width = w; Height = h;
            Px = new Color[w * h];
            if (fill != default) for (int i = 0; i < Px.Length; i++) Px[i] = fill;
        }

        EnvImage(int w, int h, Color[] px) { Width = w; Height = h; Px = px; }

        /// <summary>Đọc ảnh. Texture tạm luôn ở không gian tuyến tính: giữ nguyên số liệu gốc.</summary>
        public static EnvImage Load(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                throw new FileNotFoundException("Không thấy texture nguồn", path);
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            t.LoadImage(File.ReadAllBytes(path));
            var img = new EnvImage(t.width, t.height, t.GetPixels());
            UnityEngine.Object.DestroyImmediate(t);
            return img;
        }

        public static EnvImage LoadOr(string path, Color fallback, int w, int h) =>
            path != null && File.Exists(path) ? Load(path) : new EnvImage(w, h, fallback);

        public Color this[int x, int y]
        {
            get => Px[y * Width + x];
            set => Px[y * Width + x] = value;
        }

        /// <summary>Lấy mẫu song tuyến theo toạ độ điểm ảnh (kẹp mép).</summary>
        public Color Sample(float x, float y)
        {
            x = Mathf.Clamp(x - 0.5f, 0, Width - 1.001f);
            y = Mathf.Clamp(y - 0.5f, 0, Height - 1.001f);
            int x0 = (int)x, y0 = (int)y;
            float fx = x - x0, fy = y - y0;
            int i = y0 * Width + x0;
            Color a = Px[i], b = Px[i + 1], c = Px[i + Width], d = Px[i + Width + 1];
            return Color.LerpUnclamped(Color.LerpUnclamped(a, b, fx), Color.LerpUnclamped(c, d, fx), fy);
        }

        public Color SampleUV(float u, float v) => Sample(u * Width, v * Height);

        public EnvImage Resize(int w, int h)
        {
            if (w == Width && h == Height) return this;
            var o = new EnvImage(w, h);
            // Thu nhỏ nhiều lần thì lấy trung bình ô để khỏi răng cưa.
            int sx = Mathf.Max(1, Width / w), sy = Mathf.Max(1, Height / h);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color acc = default;
                for (int j = 0; j < sy; j++)
                for (int i = 0; i < sx; i++)
                    acc += Sample((x + (i + 0.5f) / sx) * Width / (float)w, (y + (j + 0.5f) / sy) * Height / (float)h);
                o[x, y] = acc / (sx * sy);
            }
            return o;
        }

        public void Blit(EnvImage src, int dx, int dy)
        {
            for (int y = 0; y < src.Height; y++)
                Array.Copy(src.Px, y * src.Width, Px, (dy + y) * Width + dx, src.Width);
        }

        /// <summary>Ghi PNG. <paramref name="srgb"/>: dữ liệu là màu (mã hoá gamma khi lưu đã có sẵn trong JPG gốc).</summary>
        public void SavePng(string assetPath)
        {
            var t = new Texture2D(Width, Height, TextureFormat.RGBA32, false, true);
            t.SetPixels(Px);
            t.Apply(false);
            File.WriteAllBytes(EnvPaths.ToFull(assetPath), t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
        }

        // ------------------------------------------------------------ tách lá
        /// <summary>Một chiếc lá (hay ngọn cỏ) tách ra từ atlas.</summary>
        public struct Piece
        {
            public Rect rect;          // theo điểm ảnh ảnh gốc
            public Vector2 baseUV;     // chân lá (cuống), theo điểm ảnh
            public Vector2 tipUV;      // đầu lá
            public float width;        // bề ngang lớn nhất, điểm ảnh
        }

        /// <summary>
        /// Tách các mảnh rời trên kênh opacity bằng gán nhãn thành phần liên
        /// thông ở độ phân giải thấp. Hướng lá lấy theo trục chính (moment
        /// bậc hai). Đầu nào xa tâm hơn coi là cuống: cuống lá là phần thò dài.
        /// </summary>
        public static List<Piece> ExtractPieces(EnvImage opacity, int grid = 256, float minAreaFrac = 0.002f)
        {
            var result = new List<Piece>();
            int gw = grid, gh = Mathf.Max(8, grid * opacity.Height / opacity.Width);
            var occ = new bool[gw * gh];
            for (int y = 0; y < gh; y++)
            for (int x = 0; x < gw; x++)
                occ[y * gw + x] = opacity.SampleUV((x + 0.5f) / gw, (y + 0.5f) / gh).r > 0.35f;

            var label = new int[gw * gh];
            var stack = new Stack<int>();
            int next = 0;
            float sx = opacity.Width / (float)gw, sy = opacity.Height / (float)gh;
            for (int s = 0; s < occ.Length; s++)
            {
                if (!occ[s] || label[s] != 0) continue;
                next++;
                var cells = new List<int>();
                stack.Push(s); label[s] = next;
                while (stack.Count > 0)
                {
                    int c = stack.Pop(); cells.Add(c);
                    int cx = c % gw, cy = c / gw;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if (nx < 0 || ny < 0 || nx >= gw || ny >= gh) continue;
                        int n = ny * gw + nx;
                        if (occ[n] && label[n] == 0) { label[n] = next; stack.Push(n); }
                    }
                }
                if (cells.Count < minAreaFrac * gw * gh) continue;

                // Tâm và trục chính.
                double mx = 0, my = 0;
                foreach (int c in cells) { mx += c % gw; my += c / gw; }
                mx /= cells.Count; my /= cells.Count;
                double sxx = 0, syy = 0, sxy = 0;
                foreach (int c in cells)
                {
                    double dx = c % gw - mx, dy = c / gw - my;
                    sxx += dx * dx; syy += dy * dy; sxy += dx * dy;
                }
                double ang = 0.5 * Math.Atan2(2 * sxy, sxx - syy);
                var axis = new Vector2((float)Math.Cos(ang), (float)Math.Sin(ang));
                var perp = new Vector2(-axis.y, axis.x);
                float pmin = 1e9f, pmax = -1e9f, wmax = 0;
                int xmin = gw, xmax = 0, ymin = gh, ymax = 0;
                foreach (int c in cells)
                {
                    int cx = c % gw, cy = c / gw;
                    var d = new Vector2((float)(cx - mx), (float)(cy - my));
                    float p = Vector2.Dot(d, axis);
                    pmin = Mathf.Min(pmin, p); pmax = Mathf.Max(pmax, p);
                    wmax = Mathf.Max(wmax, Mathf.Abs(Vector2.Dot(d, perp)));
                    xmin = Mathf.Min(xmin, cx); xmax = Mathf.Max(xmax, cx);
                    ymin = Mathf.Min(ymin, cy); ymax = Mathf.Max(ymax, cy);
                }
                var centre = new Vector2((float)mx, (float)my);
                var endA = centre + axis * pmax;
                var endB = centre + axis * pmin;
                bool aIsBase = pmax > -pmin;
                var bse = aIsBase ? endA : endB;
                var tip = aIsBase ? endB : endA;

                result.Add(new Piece
                {
                    rect = new Rect((xmin - 1) * sx, (ymin - 1) * sy, (xmax - xmin + 3) * sx, (ymax - ymin + 3) * sy),
                    baseUV = new Vector2((bse.x + 0.5f) * sx, (bse.y + 0.5f) * sy),
                    tipUV = new Vector2((tip.x + 0.5f) * sx, (tip.y + 0.5f) * sy),
                    width = wmax * 2 * sx,
                });
            }
            return result;
        }
    }
}
