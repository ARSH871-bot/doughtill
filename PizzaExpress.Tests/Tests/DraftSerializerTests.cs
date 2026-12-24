using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class DraftSerializerTests
    {
        private static readonly PropertyInfo[] SettableProperties =
            typeof(CartLine).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetSetMethod() != null)
                .ToArray();

        /// <summary>A value that differs from what a new CartLine holds. New property types must be added here.</summary>
        private static object NonDefaultValue(PropertyInfo property)
        {
            Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (type == typeof(Guid)) return Guid.NewGuid();
            if (type == typeof(string)) return property.Name + " \"quoted\" \\ Jalape\u00f1o\r\nline\ttwo </>";
            if (type == typeof(PizzaSize)) return PizzaSize.ExtraLarge;
            if (type == typeof(CrustType)) return CrustType.Sausage;
            if (type == typeof(int)) return 7;
            if (type == typeof(decimal)) return 12.35m;
            if (type == typeof(bool)) return true;
            if (type == typeof(List<string>)) return new List<string> { property.Name + " one", "two, with comma" };

            Assert.Fail("Add a test value (and draft support) for CartLine." + property.Name + " of type " + type.Name);
            return null;
        }

        private static CartLine FullyPopulatedLine()
        {
            var line = new CartLine();
            foreach (var property in SettableProperties)
                property.SetValue(line, NonDefaultValue(property));
            return line;
        }

        private static List<CartLine> RoundTrip(params CartLine[] lines)
        {
            string json = DraftSerializer.Serialize(lines);
            Assert.IsTrue(DraftSerializer.TryDeserialize(json, out var loaded, out var error), error);
            Assert.IsNull(error);
            return loaded;
        }

        private static void AssertSameLine(CartLine expected, CartLine actual)
        {
            foreach (var property in SettableProperties)
            {
                object want = property.GetValue(expected);
                object got = property.GetValue(actual);
                if (want is IList wantList)
                    CollectionAssert.AreEqual(wantList, (IList)got, property.Name);
                else
                    Assert.AreEqual(want, got, property.Name);
            }
        }

        [TestMethod]
        public void Serialize_RoundTrip_EveryPublicCartLineProperty()
        {
            var original = FullyPopulatedLine();
            var untouched = new CartLine();
            foreach (var property in SettableProperties)
                Assert.AreNotEqual(property.GetValue(untouched), property.GetValue(original), property.Name);

            var loaded = RoundTrip(original);

            Assert.AreEqual(1, loaded.Count);
            AssertSameLine(original, loaded[0]);
            Assert.AreEqual(original.LineTotal, loaded[0].LineTotal);
        }

        [TestMethod]
        public void Serialize_RoundTrip_KeepsLineOrderGroupsAndEmptyOptionalValues()
        {
            Guid group = Guid.NewGuid();
            var pizza = new CartLine { Kind = "pizza", Name = "Large Pizza", Size = PizzaSize.Large, Crust = CrustType.Normal, UnitPrice = 10m, GroupId = group };
            var topping = new CartLine { Kind = "topping", Name = "Ham", UnitPrice = 0.75m, GroupId = group };
            var drink = new CartLine { Kind = "drink", Name = "Coke", Quantity = 3, UnitPrice = 1.45m };

            var loaded = RoundTrip(pizza, topping, drink);

            Assert.AreEqual(3, loaded.Count);
            AssertSameLine(pizza, loaded[0]);
            AssertSameLine(topping, loaded[1]);
            AssertSameLine(drink, loaded[2]);
            Assert.IsNull(loaded[2].GroupId);
            Assert.IsNull(loaded[2].Size);
        }

        [TestMethod]
        public void Serialize_RoundTrip_IgnoresTheCurrentCulture()
        {
            CultureInfo previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                string json = DraftSerializer.Serialize(new[] { new CartLine { UnitPrice = 1234.56m } });
                Thread.CurrentThread.CurrentCulture = new CultureInfo("en-NZ");

                Assert.IsTrue(DraftSerializer.TryDeserialize(json, out var lines, out var error), error);
                Assert.AreEqual(1234.56m, lines[0].UnitPrice);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [TestMethod]
        public void TryDeserialize_FieldsAddedByANewerAppVersion_AreIgnored()
        {
            string json = "{\"Version\":1,\"SomethingNew\":5,\"Lines\":[{\"Name\":\"Coke\",\"Quantity\":2,\"UnitPrice\":1.45,\"Later\":[1]}]}";

            Assert.IsTrue(DraftSerializer.TryDeserialize(json, out var lines, out var error), error);
            Assert.AreEqual("Coke", lines[0].Name);
            Assert.AreEqual(2, lines[0].Quantity);
            Assert.IsNotNull(lines[0].Toppings);
            Assert.IsNotNull(lines[0].NoteChips);
            Assert.AreEqual(string.Empty, lines[0].FreeTextNote);
            Assert.AreNotEqual(Guid.Empty, lines[0].Id, "A line without an id still needs a unique one.");
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("not json at all")]
        [DataRow("{\"Version\":1,\"Lines\":[{\"Name\":\"Co")]
        [DataRow("null")]
        [DataRow("{}")]
        [DataRow("[1,2,3]")]
        [DataRow("{\"Version\":1}")]
        [DataRow("{\"Version\":1,\"Lines\":[null]}")]
        [DataRow("{\"Version\":2,\"Lines\":[]}")]
        [DataRow("{\"Version\":1,\"Lines\":[{\"Quantity\":0,\"UnitPrice\":1}]}")]
        [DataRow("{\"Version\":1,\"Lines\":[{\"Quantity\":1,\"UnitPrice\":-1}]}")]
        [DataRow("{\"Version\":1,\"Lines\":[{\"Quantity\":1,\"UnitPrice\":1,\"Size\":99}]}")]
        [DataRow("{\"Version\":1,\"Lines\":[{\"Quantity\":1,\"UnitPrice\":1,\"Crust\":99}]}")]
        [DataRow("{\"Version\":1,\"Lines\":[{\"Quantity\":1,\"UnitPrice\":1,\"Id\":\"xyz\"}]}")]
        public void TryDeserialize_Garbage_ReturnsFalseWithReason(string json)
        {
            Assert.IsFalse(DraftSerializer.TryDeserialize(json, out var lines, out var error));
            Assert.IsFalse(string.IsNullOrWhiteSpace(error));
            Assert.IsNotNull(lines);
            Assert.AreEqual(0, lines.Count);
        }
    }
}
