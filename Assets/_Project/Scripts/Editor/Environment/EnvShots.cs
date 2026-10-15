using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Chụp một bộ góc máy CỐ ĐỊNH để so trước / sau khi sửa phông nền.
    ///
    /// Đặt camera đúng như Camera Rig (tâm nhìn, yaw, pitch, khoảng cách), bằng
    /// một camera tạm ẩn khỏi cảnh — không dùng capture_game_view vì nó có thể
    /// để sót camera "__cap" vào cảnh. Mỗi góc cũng đẩy _EnvFocus và giảm sương
    /// theo độ cao như lúc Play (EnvironmentGlobals chỉ làm việc đó trong Play),
    /// nên ảnh chụp ở Edit mode trông giống lúc chơi.
    /// </summary>
    public static class EnvShots
    {
        public struct Shot
        {
            public string name; public Vector3 focus; public float yaw, pitch, dist;
            public Shot(string n, float fx, float fz, float yaw, float pitch, float dist)
            { name = n; focus = new Vector3(fx, 0, fz); this.yaw = yaw; this.pitch = pitch; this.dist = dist; }
        }

        /// <summary>Tâm nhìn nằm trong giới hạn Camera Rig (x −19…115, z −19…75), zoom tới 140.</summary>
        public static readonly Shot[] Set =
        {
            new Shot("1_bac_thap", 48, 20, 0, 22, 95),        // nhìn lên bờ Bắc, góc thấp
            new Shot("2_nam_thap", 48, 40, 180, 22, 95),      // nhìn xuống bờ Nam
            new Shot("3_tay_thap", 0, 28, 270, 20, 90),       // ngược lên thượng nguồn
            new Shot("4_bien_thap", 96, 28, 90, 20, 90),      // nhìn ra biển
            new Shot("5_bien_cao", 115, 28, 90, 62, 140),     // trên cửa sông, zoom xa nhất
            new Shot("6_xa_cheo", 48, 28, 35, 40, 140),       // toàn cảnh chéo
            new Shot("7_ra_ngoai_nam", 48, -19, 0, 29, 140),  // camera lùi ra ngoài bờ Nam
            new Shot("8_ra_ngoai_bac", 74, 75, 160, 29, 140), // camera lùi ra ngoài bờ Bắc
            new Shot("9_ngang_bac", 48, 30, 10, 12, 40),      // cúi thấp nhất trong thung lũng: núi trên nền trời
            new Shot("10_ngang_tay", 10, 28, 280, 12, 40),
            new Shot("11_ngang_bien", 88, 28, 90, 12, 40),
            new Shot("12_ngang_nam", 48, 30, 190, 12, 40),
        };

        public const string DefaultDir = "D:/Study/ky7/AGU301/research/_downloads/shots/backdrop";
        static readonly int FocusId = Shader.PropertyToID("_EnvFocus");

        public static string Capture(string prefix, string only = null, int w = 1280, int h = 720)
        {
            var main = Camera.main;
            if (main == null) return "Không có Camera.main";
            System.IO.Directory.CreateDirectory(DefaultDir);

            var go = new GameObject("__envshot") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main);
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            if (main.TryGetComponent<UniversalAdditionalCameraData>(out var md))
            {
                data.renderPostProcessing = md.renderPostProcessing;
                data.antialiasing = md.antialiasing;
                data.requiresDepthTexture = md.requiresDepthTexture;
                data.requiresColorTexture = md.requiresColorTexture;
            }
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var oldFocus = Shader.GetGlobalVector(FocusId);
            float oldFog = RenderSettings.fogDensity;
            var env = Object.FindFirstObjectByType<BachDang.Gameplay.Environment.EnvironmentGlobals>();
            var done = new List<string>();
            // Biên dịch shader bất đồng bộ làm khung đầu thiếu vật (vd. mặt nước biến mất): tắt khi chụp.
            bool oldAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                foreach (var s in Set)
                {
                    if (!string.IsNullOrEmpty(only) && !s.name.Contains(only)) continue;
                    var rot = Quaternion.Euler(s.pitch, s.yaw, 0);
                    var pos = s.focus - rot * Vector3.forward * s.dist;
                    pos.y = Mathf.Max(pos.y, 4f);
                    cam.transform.SetPositionAndRotation(pos, rot);
                    Shader.SetGlobalVector(FocusId, new Vector4(s.focus.x, 0, s.focus.z, Mathf.Lerp(4.5f, 11f, Mathf.InverseLerp(18f, 105f, s.dist))));
                    if (env != null)
                    {
                        float t = Mathf.InverseLerp(env.fogFadeHeight.x, env.fogFadeHeight.y, pos.y);
                        RenderSettings.fogDensity = oldFog * Mathf.Lerp(1f, env.fogAtHeight, t * t * (3f - 2f * t));
                    }
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;
                    string file = $"{DefaultDir}/{prefix}_{s.name}.png";
                    System.IO.File.WriteAllBytes(file, tex.EncodeToPNG());
                    done.Add(file);
                }
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = oldAsync;
                RenderSettings.fogDensity = oldFog;
                Shader.SetGlobalVector(FocusId, oldFocus);
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(go);
            }
            return string.Join("\n", done);
        }

        /// <summary>Ghép các ảnh cùng tiền tố thành một tờ 2 cột (thu nửa) để xem nhanh.</summary>
        public static string Sheet(string prefix)
        {
            var files = new List<string>();
            foreach (var s in Set) { string f = $"{DefaultDir}/{prefix}_{s.name}.png"; if (System.IO.File.Exists(f)) files.Add(f); }
            if (files.Count == 0) return "Không có ảnh";
            const int cw = 640, ch = 360;
            int rows = (files.Count + 1) / 2;
            var sheet = new Texture2D(cw * 2, ch * rows, TextureFormat.RGB24, false);
            for (int i = 0; i < files.Count; i++)
            {
                var src = new Texture2D(2, 2);
                src.LoadImage(System.IO.File.ReadAllBytes(files[i]));
                int ox = (i % 2) * cw, oy = (rows - 1 - i / 2) * ch;
                for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                    sheet.SetPixel(ox + x, oy + y, src.GetPixelBilinear((x + 0.5f) / cw, (y + 0.5f) / ch));
                Object.DestroyImmediate(src);
            }
            sheet.Apply();
            string outPath = $"{DefaultDir}/{prefix}_sheet.png";
            System.IO.File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            return outPath;
        }
    }
}
