using UnityEngine;

namespace BachDang.EditorTools.Environment
{
    /// <summary>
    /// Bố cục điểm kể chuyện ngoài vùng chơi (PLAN mục 3.3), theo concept:
    /// trại Đại Việt trên bờ Quảng Yên (Bắc), làng Thủy Nguyên (Tây Nam) và
    /// xóm ven sông thượng nguồn. Scatter tránh các khoảng trống này; làng có
    /// lũy tre bao quanh.
    /// </summary>
    public static class EnvLayout
    {
        public enum Kind { Camp, Village }

        public struct Site
        {
            public string name; public Kind kind; public Vector2 centre; public float radius; public float facingDeg;
        }

        public static readonly Site[] Sites =
        {
            new Site { name = "Trai Dai Viet (Quang Yen)", kind = Kind.Camp, centre = new Vector2(74, 70), radius = 13, facingDeg = 0 },
            new Site { name = "Trai tien tieu (bo Bac)", kind = Kind.Camp, centre = new Vector2(20, 67), radius = 9, facingDeg = 10 },
            new Site { name = "Lang Thuy Nguyen", kind = Kind.Village, centre = new Vector2(-28, -16), radius = 15, facingDeg = 20 },
            new Site { name = "Xom thuong nguon", kind = Kind.Village, centre = new Vector2(-70, 58), radius = 12, facingDeg = 200 },
            new Site { name = "Lang bo Nam", kind = Kind.Village, centre = new Vector2(46, -24), radius = 12, facingDeg = 0 },
        };

        /// <summary>Có nằm trong khoảng trống của một điểm không (cây gỗ tránh).</summary>
        public static bool InClearing(Vector2 p, float margin = 0)
        {
            foreach (var s in Sites)
                if ((p - s.centre).sqrMagnitude < (s.radius + margin) * (s.radius + margin)) return true;
            return false;
        }

        /// <summary>Làng: vành lũy tre ngay ngoài khoảng trống.</summary>
        public static bool InBambooRing(Vector2 p)
        {
            foreach (var s in Sites)
            {
                if (s.kind != Kind.Village) continue;
                float d = (p - s.centre).magnitude;
                if (d > s.radius && d < s.radius + 4.5f) return true;
            }
            return false;
        }
    }
}
