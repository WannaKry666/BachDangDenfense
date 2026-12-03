using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BachDang.Core;
using BachDang.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace BachDang.Tests
{
    /// <summary>
    /// Các lỗi sửa đợt rà soát 2026-10-26: lớp dừng của GameSpeed (menu / màn kết / phim
    /// không trả tốc độ nhầm cho nhau), hệ số nhận đòn khiêu chiến × xung phong, và mọi
    /// chuỗi L.T / L.F trong code đều có bản dịch tiếng Anh.
    /// </summary>
    public sealed class FixRegressionTests
    {
        [TearDown]
        public void TearDown() => GameSpeed.Reset();

        // ------------------------------------------------------------ GameSpeed

        [Test]
        public void Hold_StopsTime_EvenAfterCinematicRestoresSpeed()
        {
            GameSpeed.SetSpeed(2f);
            GameSpeed.SetCinematicScale(0.8f);
            GameSpeed.Hold();                         // menu tạm dừng mở giữa phim
            Assert.AreEqual(0f, Time.timeScale);

            GameSpeed.SetCinematicScale(null);        // phim xong sau lưng menu
            Assert.AreEqual(0f, Time.timeScale, "phim xong không được nhả cú dừng của menu");

            GameSpeed.Release();
            Assert.AreEqual(2f, Time.timeScale);
        }

        [Test]
        public void TwoHolds_NeedTwoReleases()
        {
            GameSpeed.Hold();                         // màn kết thúc
            GameSpeed.Hold();                         // menu tạm dừng
            GameSpeed.Release();                      // Esc đóng menu
            Assert.AreEqual(0f, Time.timeScale, "màn kết thúc vẫn đè dừng");
            Assert.IsTrue(GameSpeed.Held);
        }

        [Test]
        public void PlayerPauseToggle_DoesNotLeakThroughHold()
        {
            GameSpeed.Hold();
            GameSpeed.SetPaused(true);
            GameSpeed.SetPaused(false);
            Assert.AreEqual(0f, Time.timeScale);
        }

        [Test]
        public void Reset_ClearsHoldsAndCinematic()
        {
            GameSpeed.Hold();
            GameSpeed.SetCinematicScale(0.4f);
            GameSpeed.Reset();
            Assert.IsFalse(GameSpeed.Held);
            Assert.AreEqual(1f, Time.timeScale);
        }

        // ------------------------------------------------------------ Lure × Surge

        static EnemyShip MakeShip(out GameObject go)
        {
            go = new GameObject("ship-test");
            var ship = go.AddComponent<EnemyShip>();
            go.GetComponent<Health>().Configure(100f, 0f, 0f);
            // Edit mode không gọi Awake.
            typeof(EnemyShip).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ship, null);
            return ship;
        }

        [Test]
        public void SurgeThenLure_EndingBoth_RestoresDamageScale()
        {
            var ship = MakeShip(out var go);
            var health = ship.Health;

            ship.Surge(0.65f, 1.15f);
            ship.Lure(5f, 1.6f, 1.25f, 0.2f);
            Assert.AreEqual(0.65f * 1.25f, health.DamageScale, 1e-4f);

            ship.EndSurge();
            Assert.AreEqual(1.25f, health.DamageScale, 1e-4f, "hết xung phong, khiêu chiến vẫn còn");

            Object.DestroyImmediate(go);
        }

        [Test]
        public void LureThenSurge_DoesNotLeaveShipTakingExtraDamage()
        {
            var ship = MakeShip(out var go);

            ship.Lure(5f, 1.6f, 1.25f, 0.2f);
            ship.Surge(0.65f, 1.15f);
            ship.EndSurge();
            ship.EndSurge();   // gọi lại không chia thêm lần nữa
            Assert.AreEqual(1.25f, ship.Health.DamageScale, 1e-4f);

            Object.DestroyImmediate(go);
        }

        // ------------------------------------------------------------ khoá phím

        [Test]
        public void InputLocked_WhileAMenuHoldsTheGame()
        {
            Assert.IsFalse(MatchDirector.InputLocked);
            GameSpeed.Hold();
            Assert.IsTrue(MatchDirector.InputLocked, "menu / màn kết đang đè: phím tắt gameplay im");
            GameSpeed.Release();
            Assert.IsFalse(MatchDirector.InputLocked);
        }

        [Test]
        public void PlayerPause_DoesNotLockOrders()
        {
            GameSpeed.SetPaused(true);   // người chơi tự dừng vẫn xây và ra lệnh được
            Assert.IsFalse(MatchDirector.InputLocked);
        }

        // ------------------------------------------------------------ phim kết trận

        static void CallAwake(Object target) =>
            target.GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);

        static void ClearInstance(System.Type type) =>
            type.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public).GetSetMethod(true).Invoke(null, new object[] { null });

        [Test]
        public void LeaksDuringTheSinkFilm_DoNotCostFlags()
        {
            var go = new GameObject("match-test");
            var economy = go.AddComponent<EconomySystem>();
            var director = go.AddComponent<MatchDirector>();
            try
            {
                CallAwake(economy);
                CallAwake(director);
                int flags = economy.Flags;

                economy.RegisterLeak(null);
                Assert.AreEqual(flags - 1, economy.Flags, "ngoài phim: lọt một thuyền là mất cờ");

                typeof(MatchDirector).GetField("finale", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(director, true);
                economy.RegisterLeak(null);
                Assert.AreEqual(flags - 1, economy.Flags, "phim kỳ hạm chìm: thắng đã định, không trừ cờ");
            }
            finally
            {
                Object.DestroyImmediate(go);
                ClearInstance(typeof(EconomySystem));
                ClearInstance(typeof(MatchDirector));
            }
        }

        // ------------------------------------------------------------ phục binh

        [Test]
        public void AmbushTower_BuiltAfterTheSignal_StrikesAtOnce()
        {
            var go = new GameObject("tower");
            var tower = go.AddComponent<Tower>();
            tower.MakeAmbush();
            tower.RevealAmbush(0f);   // TowerPlacer gọi khi MatchDirector.AmbushSignalled
            typeof(Tower).GetMethod("TickAmbush", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(tower, null);
            Assert.IsTrue(tower.AmbushStruck);
            Object.DestroyImmediate(go);
        }

        // ------------------------------------------------------------ bản dịch

        static readonly Regex Call = new(@"\bL\.[TF]\(\s*((?:""(?:[^""\\]|\\.)*""\s*\+?\s*)+)[,\)]");
        static readonly Regex Literal = new(@"""((?:[^""\\]|\\.)*)""");

        [Test]
        public void EveryLocalizedLiteral_HasAnEnglishLine()
        {
            string root = Path.Combine(Application.dataPath, "_Project", "Scripts");
            var missing = new List<string>();

            foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Replace('\\', '/').Contains("/Editor/")) continue;

                // Bỏ dòng chú thích: ví dụ trong tài liệu (L.F("Đợt {0}/{1}", …)) không phải chuỗi thật.
                var code = new StringBuilder();
                foreach (var line in File.ReadAllLines(file))
                    if (!line.TrimStart().StartsWith("//")) code.AppendLine(line);

                foreach (Match m in Call.Matches(code.ToString()))
                {
                    var text = new StringBuilder();
                    foreach (Match part in Literal.Matches(m.Groups[1].Value)) text.Append(part.Groups[1].Value);
                    string key = text.ToString().Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\");
                    if (!L.Has(key)) missing.Add($"{Path.GetFileName(file)}: {key}");
                }
            }

            Assert.IsEmpty(missing, "Thiếu trong Resources/Localization/en.txt:\n" + string.Join("\n", missing));
        }
    }
}
