using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class FireTex2
{
    static double Hash(int x, int y, int seed)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + seed * 982451653;
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x7fffffff) / (double)0x7fffffff;
        }
    }

    static double Smooth(double t) { return t * t * (3 - 2 * t); }

    static double Noise(double x, double y, int seed)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double xf = Smooth(x - xi), yf = Smooth(y - yi);
        double a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed);
        double c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
        return a + (b - a) * xf + (c - a) * yf + (a - b - c + d) * xf * yf;
    }

    static double Fbm(double x, double y, int seed)
    {
        double sum = 0, amp = 0.5, norm = 0;
        for (int o = 0; o < 5; o++)
        {
            sum += Noise(x, y, seed + o * 17) * amp;
            norm += amp;
            x *= 2.03; y *= 2.03; amp *= 0.5;
        }
        return sum / norm;
    }

    // Nhiễu cuộn lên và lặp khép kín theo t (0..1): t=1 trùng t=0.
    static double LoopFbm(double u, double v, double t, double sx, double sy, double scroll, int seed)
    {
        double a = Fbm(u * sx, v * sy - t * scroll, seed);
        double b = Fbm(u * sx, v * sy - (t - 1) * scroll, seed);
        return a * (1 - t) + b * t;
    }

    static double Sat(double x) { return x < 0 ? 0 : x > 1 ? 1 : x; }
    static double SmoothStep(double e0, double e1, double x) { double t = Sat((x - e0) / (e1 - e0)); return t * t * (3 - 2 * t); }

    static void Ramp(double heat, out double r, out double g, out double b)
    {
        double[] k = { 0, 0.12, 0.38, 0.62, 0.85, 1.0 };
        double[,] c = {
            { 0.10, 0.02, 0.00 },
            { 0.70, 0.12, 0.02 },
            { 1.00, 0.42, 0.06 },
            { 1.00, 0.72, 0.22 },
            { 1.00, 0.93, 0.62 },
            { 1.00, 0.99, 0.90 } };
        for (int i = 0; i < k.Length - 1; i++)
        {
            if (heat <= k[i + 1])
            {
                double t = (heat - k[i]) / (k[i + 1] - k[i]);
                r = c[i, 0] + (c[i + 1, 0] - c[i, 0]) * t;
                g = c[i, 1] + (c[i + 1, 1] - c[i, 1]) * t;
                b = c[i, 2] + (c[i + 1, 2] - c[i, 2]) * t;
                return;
            }
        }
        r = c[5, 0]; g = c[5, 1]; b = c[5, 2];
    }

    static void Save(byte[] px, int w, int h, string path)
    {
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(px, 0, data.Scan0, px.Length);
            bmp.UnlockBits(data);
            bmp.Save(path, ImageFormat.Png);
        }
    }

    static void Put(byte[] px, int w, int x, int y, double r, double g, double b, double a)
    {
        int i = (y * w + x) * 4;
        px[i + 0] = (byte)(Sat(b) * 255);
        px[i + 1] = (byte)(Sat(g) * 255);
        px[i + 2] = (byte)(Sat(r) * 255);
        px[i + 3] = (byte)(Sat(a) * 255);
    }

    /// Flipbook ngọn lửa: cols x cols khung, mỗi khung 'cell' px, lặp khép kín.
    public static void Flames(string path, int cols, int cell)
    {
        int size = cols * cell;
        var px = new byte[size * size * 4];
        int frames = cols * cols;
        const double pad = 0.04;

        for (int f = 0; f < frames; f++)
        {
            double t = f / (double)frames;
            int fx = (f % cols) * cell;
            int fy = (f / cols) * cell;   // khung đầu ở góc trên-trái, như Unity đọc sheet

            for (int py = 0; py < cell; py++)
            for (int pxl = 0; pxl < cell; pxl++)
            {
                double u = (pxl + 0.5) / cell;
                double v = 1 - (py + 0.5) / cell;               // 0 ở đáy khung
                u = (u - pad) / (1 - 2 * pad);
                v = (v - pad) / (1 - 2 * pad);

                double r = 0, g = 0, b = 0, a = 0;
                if (u >= 0 && u <= 1 && v >= 0 && v <= 1)
                {
                    double n = LoopFbm(u, v, t, 4.5, 2.6, 3.6, 11);
                    double n2 = LoopFbm(u, v, t, 2.4, 1.6, 2.4, 47);

                    // Lưỡi lửa lắc ngang, càng lên cao lắc càng mạnh.
                    double du = (n2 - 0.5) * 0.8 * Math.Pow(v, 1.1);

                    double width = 0.38 * Math.Pow(1 - v, 0.65) * Math.Sqrt(Sat(v / 0.14 + 0.15));
                    double d = Math.Abs(u + du - 0.5) / Math.Max(width, 1e-3);

                    double body = Sat(1 - d);
                    double density = Math.Pow(body, 0.8) * 1.35 - (1 - n) * (0.55 + 1.35 * v) - v * 0.1;
                    density = Sat(density);
                    density *= SmoothStep(0, 0.26, v) * (1 - SmoothStep(0.85, 1.0, v));

                    double heat = Sat(density * (0.95 - 0.4 * v) + 0.05);
                    Ramp(heat, out r, out g, out b);
                    a = SmoothStep(0.0, 0.3, density); if (a <= 0) { r = g = b = 0; }
                }

                Put(px, size, fx + pxl, fy + py, r, g, b, a);
            }
        }

        Save(px, size, size, path);
    }

    /// Bốn cụm khói (2x2), trắng xám, mép mềm loang lổ.
    public static void Smoke(string path, int cell)
    {
        int size = cell * 2;
        var px = new byte[size * size * 4];

        for (int k = 0; k < 4; k++)
        {
            int ox = (k % 2) * cell, oy = (k / 2) * cell;
            for (int y = 0; y < cell; y++)
            for (int x = 0; x < cell; x++)
            {
                double u = (x + 0.5) / cell, v = (y + 0.5) / cell;
                double n = Fbm(u * 4 + k * 13.1, v * 4 + k * 7.7, 101 + k);
                double n2 = Fbm(u * 9 + k * 3.3, v * 9, 203 + k);
                double dx = u - 0.5, dy = v - 0.5;
                double rr = Math.Sqrt(dx * dx + dy * dy) / 0.47 + (n - 0.5) * 0.55;
                double body = Math.Pow(Sat(1 - rr), 1.3);
                double a = Sat(body * (0.55 + 0.9 * n2) - 0.04);
                double shade = 0.7 + 0.3 * n2;
                Put(px, size, ox + x, oy + y, shade, shade, shade, a);
            }
        }

        Save(px, size, size, path);
    }

    /// Mảng sáng loang lổ trên mặt nước: tròn mềm, nhiều đốm và vệt.
    public static void Glow(string path, int size)
    {
        var px = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double u = (x + 0.5) / size, v = (y + 0.5) / size;
            double dx = u - 0.5, dy = v - 0.5;
            double n = Fbm(u * 5, v * 5, 307);
            double n2 = Fbm(u * 14, v * 14, 401);
            double rr = Math.Sqrt(dx * dx + dy * dy) / 0.5 + (n - 0.5) * 0.35;
            double falloff = Math.Pow(Sat(1 - rr), 1.1);
            double patches = 0.45 + 0.75 * SmoothStep(0.35, 0.75, n2) + 0.3 * n;
            double a = Sat(falloff * patches);
            double heat = Sat(a * 1.2);
            double r, g, b;
            Ramp(0.3 + 0.6 * heat, out r, out g, out b);
            Put(px, size, x, y, r, g, b, a);
        }
        Save(px, size, size, path);
    }

    /// Vệt tên lửa nằm ngang: đầu ở u=1 sáng trắng vàng, đuôi lửa cam mờ dần về u=0.
    /// Dùng cho hạt Stretched Billboard (Unity kéo hạt theo trục ngang của texture).
    public static void Streak(string path, int w, int h)
    {
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double u = (x + 0.5) / w, v = (y + 0.5) / h;
            double n = Fbm(u * 6, v * 3, 509);
            // Đuôi loe dần ra sau, rung theo nhiễu.
            double half = 0.1 + 0.32 * Math.Pow(1 - u, 0.7) * (0.75 + 0.5 * n);
            double d = Math.Abs(v - 0.5) / half;
            double across = Math.Exp(-d * d * 2.2);
            double along = SmoothStep(0.0, 0.75, u) * (1 - SmoothStep(0.93, 1.0, u));
            double head = Math.Exp(-Math.Pow((u - 0.9) / 0.06, 2)) * Math.Exp(-Math.Pow((v - 0.5) / 0.14, 2));
            double a = Sat(across * along * (0.55 + 0.6 * n) + head);
            double r, g, b;
            Ramp(Sat(0.35 + 0.5 * u * across + head), out r, out g, out b);
            Put(px, w, x, y, r, g, b, a);
        }
        Save(px, w, h, path);
    }

    /// Vòng sóng trống: mép ngoài sáng gọn, trong loang mờ dần, lấm tấm bụi.
    /// Màu trắng ngà để material tô vàng tuỳ ý.
    public static void Shockwave(string path, int size)
    {
        var px = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double u = (x + 0.5) / size, v = (y + 0.5) / size;
            double dx = u - 0.5, dy = v - 0.5;
            double rr = Math.Sqrt(dx * dx + dy * dy) / 0.5;
            double ang = Math.Atan2(dy, dx);
            double n = Fbm(Math.Cos(ang) * 3 + 5, Math.Sin(ang) * 3 + 5, 613);
            double edge = 0.9 + (n - 0.5) * 0.04;
            double rim = Math.Exp(-Math.Pow((rr - edge) / 0.035, 2));
            double inner = Math.Pow(Sat(rr / edge), 3) * (rr < edge ? 0.45 : 0) * (0.6 + 0.8 * Fbm(u * 12, v * 12, 701));
            double a = Sat(rim + inner) * (1 - SmoothStep(0.97, 1.0, rr));
            double shade = 0.9 + 0.1 * rim;
            Put(px, size, x, y, shade, shade * 0.97, shade * 0.88, a);
        }
        Save(px, size, size, path);
    }

    /// Quầng hào quang: lõi tròn mềm cộng 12 tia toả, trắng ngà để tô màu sau.
    public static void Aura(string path, int size)
    {
        var px = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double u = (x + 0.5) / size, v = (y + 0.5) / size;
            double dx = u - 0.5, dy = v - 0.5;
            double rr = Math.Sqrt(dx * dx + dy * dy) / 0.5;
            double ang = Math.Atan2(dy, dx);
            double core = Math.Exp(-rr * rr * 9);
            double halo = Math.Pow(Sat(1 - rr), 2.2) * 0.45;
            double rays = Math.Pow(Math.Abs(Math.Cos(ang * 6)), 24) * Math.Pow(Sat(1 - rr), 1.4) * 0.7;
            double rays2 = Math.Pow(Math.Abs(Math.Cos(ang * 6 + Math.PI / 2)), 40) * Math.Pow(Sat(1 - rr * 1.5), 1.6) * 0.4;
            double a = Sat(core + halo + rays + rays2);
            double shade = 0.85 + 0.15 * core;
            Put(px, size, x, y, shade, shade * 0.96, shade * 0.85, a);
        }
        Save(px, size, size, path);
    }
}
