using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using WindowsFormsApplication3.Infrastructure;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    /// <summary>v2.83: every cart change is recorded as the unfinished order.</summary>
    [TestClass]
    public class DraftRecorderTests
    {
        private string _dir;

        public TestContext TestContext { get; set; }

        [TestInitialize]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "PizzaExpressRecorder_" + Guid.NewGuid().ToString("N"));
            DatabaseMigrator.Run(_dir);
        }

        [TestCleanup]
        public void TearDown()
        {
            SQLiteConnection.ClearAllPools();
            try { Directory.Delete(_dir, true); } catch (IOException) { }
        }

        private static readonly PizzaGroupBuilder Pizzas = new PizzaGroupBuilder(new CartService());

        private static Guid AddPizza(CartStateService cart, params string[] toppings)
        {
            var group = Guid.NewGuid();
            var choice = new PizzaChoice
            {
                Size = PizzaSize.Large, Crust = CrustType.Normal, Quantity = 1, Toppings = toppings,
            };
            foreach (var line in Pizzas.Build(choice, group)) cart.AddLine(line);
            return group;
        }

        private static CartLine Drink() => new CartLine { Kind = "drink", Name = "Coke - Can", Quantity = 1, UnitPrice = 1.45m };

        // ── The cart service ─────────────────────────────────────────────────

        [TestMethod]
        public void Changed_RaisedOnce_PerMutation()
        {
            var cart = new CartStateService();
            var group = AddPizza(cart, "Ham");
            var drink = cart.AddLine(Drink());
            var baseId = cart.Lines[0].Id;

            int events = 0;
            cart.Mutated += (s, e) => events++;
            void Once(string what, Action act)
            {
                events = 0;
                act();
                Assert.AreEqual(1, events, what);
            }

            Once("AddLine", () => cart.AddLine(Drink()));
            Once("AddOrMergeLine (merge)", () => cart.AddOrMergeLine(Drink()));
            Once("AddOrMergeLine (new)", () => cart.AddOrMergeLine(new CartLine { Kind = "side", Name = "Poutine", UnitPrice = 3m }));
            Once("Increment", () => cart.Increment(drink));
            Once("Decrement", () => cart.Decrement(drink));
            Once("DuplicateLine", () => cart.DuplicateLine(drink));
            Once("IncrementGroup", () => cart.IncrementGroup(group));
            Once("DecrementGroup", () => cart.DecrementGroup(group));
            Once("IncrementLineOrGroup", () => cart.IncrementLineOrGroup(baseId));
            Once("DecrementLineOrGroup", () => cart.DecrementLineOrGroup(baseId));
            Once("DuplicateLineOrGroup", () => cart.DuplicateLineOrGroup(baseId));
            Once("DuplicateGroup", () => cart.DuplicateGroup(group));
            Once("ReplaceGroup", () => cart.ReplaceGroup(group,
                Pizzas.Build(new PizzaChoice { Size = PizzaSize.Small, Crust = CrustType.Normal, Quantity = 1, Toppings = new string[0] }, group)));
            Once("ToggleNoteChip", () => cart.ToggleNoteChip(drink, "Cold"));
            Once("SetNoteChips", () => cart.SetNoteChips(drink, new[] { "Cold" }));
            Once("SetFreeTextNote", () => cart.SetFreeTextNote(drink, "no ice"));
            Once("BeginEdit", () => cart.BeginEdit(drink));
            Once("SaveEdit", () => cart.SaveEdit(Drink()));
            cart.BeginEdit(drink);
            Once("CancelEdit", () => cart.CancelEdit());
            Once("RemoveLine", () => cart.RemoveLine(drink));
            Once("RemoveLineOrGroup", () => cart.RemoveLineOrGroup(cart.Lines[0].Id));
            var other = AddPizza(cart);
            Once("RemoveGroup", () => cart.RemoveGroup(other));
            Once("RestoreLines", () => cart.RestoreLines(new[] { Drink(), Drink() }));
            Once("Clear", () => cart.Clear());
        }

        [TestMethod]
        public void RestoreLines_KeepsIdsAndGroups_TotalsRecalculated()
        {
            var original = new CartStateService();
            var group = AddPizza(original, "Ham", "Bacon");
            original.IncrementGroup(group);
            original.AddLine(Drink());

            var restored = new CartStateService();
            restored.RestoreLines(original.Lines);

            CollectionAssert.AreEqual(original.Lines.Select(l => l.Id).ToList(), restored.Lines.Select(l => l.Id).ToList());
            CollectionAssert.AreEqual(original.Lines.Select(l => l.GroupId).ToList(), restored.Lines.Select(l => l.GroupId).ToList());
            Assert.AreEqual(original.GetTotals().Total, restored.GetTotals().Total);
            Assert.IsTrue(restored.GetTotals().Total > 0m);
            restored.IncrementGroup(group);
            Assert.AreEqual(2, original.Lines[0].Quantity, "Restored lines are copies.");
        }

        [TestMethod]
        public void RestoreLines_SkipsALineAlreadyInTheCart()
        {
            var cart = new CartStateService();
            cart.AddLine(Drink());
            var same = cart.Lines[0];

            cart.RestoreLines(new[] { same, Drink() });

            Assert.AreEqual(2, cart.Lines.Count, "One line must never be in the cart twice.");
        }

        // ── The recorder ─────────────────────────────────────────────────────

        [TestMethod]
        public void Recorder_SavesOnChange_ClearsWhenEmpty()
        {
            var cart = new CartStateService();
            var repo = new DraftRepository(_dir);
            new DraftRecorder(cart, repo);

            var id = cart.AddLine(Drink());
            Assert.AreEqual(1, repo.Load().Draft.Lines.Count);

            cart.Increment(id);
            Assert.AreEqual(2, repo.Load().Draft.Lines[0].Quantity);

            cart.RemoveLine(id);
            Assert.IsNull(repo.Load().Draft, "An empty cart means no draft.");
        }

        [TestMethod]
        public void Recorder_SaveFailure_DoesNotThrow_ReportsOnce()
        {
            var cart = new CartStateService();
            var repo = Substitute.For<IDraftRepository>();
            bool broken = true;
            repo.When(r => r.Save(Arg.Any<IReadOnlyList<CartLine>>()))
                .Do(c => { if (broken) throw new IOException("disk full"); });
            var logger = Substitute.For<ILogger>();
            var recorder = new DraftRecorder(cart, repo, logger);
            int reports = 0;
            recorder.FailingChanged += (s, e) => reports++;

            var id = cart.AddLine(Drink());
            cart.Increment(id);
            cart.Increment(id);

            Assert.IsTrue(recorder.IsFailing);
            Assert.AreEqual(1, reports, "Reported once, not on every change.");
            logger.Received(1).Error(Arg.Any<string>(), Arg.Any<Exception>());
            Assert.AreEqual(3, cart.Lines[0].Quantity, "The till keeps working.");

            broken = false;
            cart.Increment(id);
            Assert.IsFalse(recorder.IsFailing);
            Assert.AreEqual(2, reports);
        }

        [TestMethod]
        public void Recorder_LoadFailure_BehavesLikeAnUnreadableDraft()
        {
            var repo = Substitute.For<IDraftRepository>();
            repo.Load().Returns(x => throw new IOException("database is locked"));

            var load = new DraftRecorder(new CartStateService(), repo, Substitute.For<ILogger>()).Load();

            Assert.IsNull(load.Draft);
            Assert.IsTrue(load.WasRejected);
            StringAssert.Contains(load.RejectReason, "database is locked");
        }

        [TestMethod]
        public void Recorder_100Changes_StayWithinTheTimeBudget()
        {
            var cart = new CartStateService();
            var repo = new DraftRepository(_dir);
            new DraftRecorder(cart, repo);
            var group = AddPizza(cart, "Ham", "Bacon", "Mushroom");

            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 100; i++) cart.IncrementGroup(group);
            watch.Stop();

            TestContext.WriteLine("100 recorded changes: " + watch.ElapsedMilliseconds + " ms");
            Assert.IsTrue(watch.ElapsedMilliseconds < 3000, "100 changes took " + watch.ElapsedMilliseconds + " ms");
            Assert.AreEqual(101, repo.Load().Draft.Lines[0].Quantity);
        }

        // ── Saving the order removes the draft in the same transaction ───────

        [TestMethod]
        public void OrderSave_RemovesTheDraftInTheSameTransaction()
        {
            var orders = new OrderRepository(_dir);
            var drafts = new DraftRepository(_dir);
            drafts.Save(new[] { Drink() });

            orders.Save(new OrderRecord { Id = "ORD-1", OrderDate = DateTime.Now });

            Assert.IsNull(drafts.Load().Draft, "A saved order can never be offered for resume.");
        }

        [TestMethod]
        public void OrderSave_StillWorksWhenTheDraftTableIsMissing()
        {
            var orders = new OrderRepository(_dir);
            using (var conn = new SQLiteConnection($"Data Source={Path.Combine(_dir, "orders.db")};Version=3;"))
            {
                conn.Open();
                using (var command = new SQLiteCommand("DROP TABLE DraftOrder", conn))
                    command.ExecuteNonQuery();
            }

            orders.Save(new OrderRecord { Id = "ORD-2", OrderDate = DateTime.Now });

            Assert.AreEqual(1, orders.LoadAll().Count, "The draft must never block a sale.");
        }
    }
}
