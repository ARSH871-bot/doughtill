using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class NoteFormatterTests
    {
        [TestMethod]
        public void ChipsOnly_JoinedByCommaSpace()
        {
            string s = NoteFormatter.Format(new List<string> { "No onion", "Extra hot" }, "");
            Assert.AreEqual("No onion, Extra hot", s);
        }

        [TestMethod]
        public void FreeTextOnly_ReturnsTrimmedText()
        {
            string s = NoteFormatter.Format(new List<string>(), "  ring on arrival  ");
            Assert.AreEqual("ring on arrival", s);
        }

        [TestMethod]
        public void ChipsAndFreeText_JoinedByAsciiDashSeparator()
        {
            string s = NoteFormatter.Format(new List<string> { "No onion", "Extra hot" }, "ring on arrival");
            Assert.AreEqual("No onion, Extra hot - ring on arrival", s);
            Assert.IsFalse(s.Contains("—"), "Must not contain an em dash.");
        }

        [TestMethod]
        public void Neither_ReturnsEmptyString()
        {
            Assert.AreEqual(string.Empty, NoteFormatter.Format(new List<string>(), ""));
            Assert.AreEqual(string.Empty, NoteFormatter.Format(null, null));
        }

        [TestMethod]
        public void Chips_TrimmedEmptyFiltered_OrderPreserved()
        {
            string s = NoteFormatter.Format(new List<string> { "  Extra hot ", "", "  ", "No onion" }, "");
            Assert.AreEqual("Extra hot, No onion", s);
        }
    }
}
