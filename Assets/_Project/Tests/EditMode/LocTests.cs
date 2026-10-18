using BachDang.Core;
using NUnit.Framework;

namespace BachDang.Tests
{
    /// <summary>Bảng dịch: câu có trong bảng thì dịch, câu thiếu thì giữ tiếng Việt, mẫu {0} vẫn điền số.</summary>
    public sealed class LocTests
    {
        Language saved;

        [SetUp]
        public void SetUp() => saved = L.Current;

        [TearDown]
        public void TearDown() => L.Current = saved;

        [Test]
        public void Vietnamese_ReturnsSourceUnchanged()
        {
            L.Current = Language.Vietnamese;
            Assert.AreEqual("Bắt đầu", L.T("Bắt đầu"));
        }

        [Test]
        public void English_TranslatesKnownLines()
        {
            L.Current = Language.English;
            Assert.AreEqual("Start", L.T("Bắt đầu"));
            Assert.AreEqual("Quit", L.T("Thoát"));
        }

        [Test]
        public void English_FallsBackToSourceForUnknownLines()
        {
            L.Current = Language.English;
            Assert.AreEqual("câu chưa dịch", L.T("câu chưa dịch"));
        }

        [Test]
        public void Format_FillsPlaceholdersAfterTranslating()
        {
            L.Current = Language.English;
            StringAssert.Contains("3", L.F("ĐỢT {0}/{1}", 3, 8));
            StringAssert.Contains("8", L.F("ĐỢT {0}/{1}", 3, 8));
        }

        [Test]
        public void MultilineKey_UsesRealNewlines()
        {
            L.Current = Language.English;
            string vi = "Thuỷ triều quyết định thắng bại, không phải hoả lực.\nCọc chỉ giết khi nước rút — nhử chúng vào rồi đợi.";
            Assert.IsTrue(L.Has(vi));
            StringAssert.Contains("\n", L.T(vi));
        }
    }
}
