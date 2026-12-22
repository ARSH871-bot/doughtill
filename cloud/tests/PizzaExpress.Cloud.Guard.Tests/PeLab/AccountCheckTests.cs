using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Tests.Adapters;
using PizzaExpress.Cloud.Guard.Tests.Operations;
using PizzaExpress.Cloud.PeLab;

namespace PizzaExpress.Cloud.Guard.Tests.PeLab;

internal sealed class FakeProbe : IAccountProbe
{
    public Reading<IReadOnlyList<string>> Subscriptions { get; set; } = Reading<IReadOnlyList<string>>.Of(new[] { "Pizza Express (Enabled)" });

    public Reading<SubscriptionOffer> Offer { get; set; } = Reading<SubscriptionOffer>.Of(new SubscriptionOffer("PayAsYouGo_2014-09-01", "Off", "Enabled"));

    public Reading<IReadOnlyList<EffectivePermission>> Permissions { get; set; } =
        Reading<IReadOnlyList<EffectivePermission>>.Of(new[] { new EffectivePermission(new[] { "*" }, Array.Empty<string>()) });

    public Task<Reading<IReadOnlyList<string>>> VisibleSubscriptionsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Subscriptions);

    public Task<Reading<SubscriptionOffer>> OfferAsync(CancellationToken cancellationToken = default) => Task.FromResult(Offer);

    public Task<Reading<IReadOnlyList<EffectivePermission>>> PermissionsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Permissions);
}

[TestClass]
public class AccountCheckTests
{
    private static EffectivePermission P(string[] actions, params string[] notActions) => new(actions, notActions);

    // ---- permission matching ----

    [TestMethod]
    public void Allows_Wildcards_CaseInsensitive()
    {
        var owner = new[] { P(new[] { "*" }) };
        var rgAdmin = new[] { P(new[] { "Microsoft.Resources/subscriptions/resourceGroups/*" }) };
        var reader = new[] { P(new[] { "*/read" }) };

        Assert.IsTrue(PermissionMatcher.Allows(owner, "Microsoft.Resources/subscriptions/resourceGroups/delete"));
        Assert.IsTrue(PermissionMatcher.Allows(rgAdmin, "microsoft.resources/subscriptions/resourcegroups/DELETE"));
        Assert.IsFalse(PermissionMatcher.Allows(rgAdmin, "Microsoft.Compute/virtualMachines/delete"));
        Assert.IsTrue(PermissionMatcher.Allows(reader, "Microsoft.CostManagement/query/read"));
        Assert.IsFalse(PermissionMatcher.Allows(reader, "Microsoft.Resources/subscriptions/resourceGroups/delete"));
    }

    [TestMethod]
    public void Allows_NotActionsRemoveWhatTheSameBlockGrants_ButOtherBlocksStillCount()
    {
        var contributor = P(new[] { "*" }, "Microsoft.Authorization/*/Delete", "Microsoft.Authorization/*/Write");

        Assert.IsFalse(PermissionMatcher.Allows(new[] { contributor }, "Microsoft.Authorization/roleAssignments/write"));
        Assert.IsTrue(PermissionMatcher.Allows(new[] { contributor }, "Microsoft.Resources/subscriptions/resourceGroups/delete"));
        Assert.IsTrue(PermissionMatcher.Allows(new[] { contributor, P(new[] { "Microsoft.Authorization/roleAssignments/write" }) }, "Microsoft.Authorization/roleAssignments/write"));
    }

    [TestMethod]
    public void Allows_NothingGranted_IsFalse()
    {
        Assert.IsFalse(PermissionMatcher.Allows(Array.Empty<EffectivePermission>(), "Microsoft.Resources/subscriptions/resourceGroups/delete"));
    }

    [TestMethod]
    public void ParseJson_ReadsActionsAndNotActions()
    {
        var parsed = PermissionMatcher.ParseJson(
            "{ \"value\": [ { \"actions\": [\"*\"], \"notActions\": [\"Microsoft.Authorization/*/Delete\"], \"dataActions\": [], \"notDataActions\": [] },"
            + " { \"actions\": [\"*/read\"], \"notActions\": [] } ] }");

        Assert.AreEqual(2, parsed.Count);
        CollectionAssert.AreEqual(new[] { "*" }, parsed[0].Actions.ToList());
        CollectionAssert.AreEqual(new[] { "Microsoft.Authorization/*/Delete" }, parsed[0].NotActions.ToList());
    }

    [TestMethod]
    public void ParseJson_Junk_Throws()
    {
        Assert.ThrowsExactly<FormatException>(() => PermissionMatcher.ParseJson("not json"));
        Assert.ThrowsExactly<FormatException>(() => PermissionMatcher.ParseJson("{}"));
    }

    // ---- the report ----

    private static async Task<AccountReport> Report(FakeProbe probe, FakeCosts? costs = null, FakeDefender? defender = null) =>
        await AccountCheck.RunAsync(probe, costs ?? new FakeCosts(), defender ?? new FakeDefender());

    [TestMethod]
    public async Task Report_AHealthyAccount_HasNoProblems()
    {
        var report = await Report(new FakeProbe());

        Assert.AreEqual(0, report.Problems.Count, string.Join("; ", report.Problems));
        var text = report.ToText();
        StringAssert.Contains(text, "Pizza Express (Enabled)", StringComparison.Ordinal);
        StringAssert.Contains(text, "Pay-As-You-Go", StringComparison.Ordinal);
        StringAssert.Contains(text, "NZD", StringComparison.Ordinal);
        StringAssert.Contains(text, "can delete resource groups: yes", StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(text, "no paid plans", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task Report_CostManagementUnavailable_IsAProblem_AndMentionsThe48Hours()
    {
        var costs = new FakeCosts { MonthToDate = Reading<decimal>.Unavailable("Cost Management has no cost rows yet") };

        var report = await Report(new FakeProbe(), costs);

        Assert.IsTrue(report.Problems.Any(p => p.Contains("cost", StringComparison.OrdinalIgnoreCase)));
        StringAssert.Contains(report.ToText(), "48 hours", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Report_NotNzd_IsAProblem()
    {
        var costs = new FakeCosts { MonthToDate = Reading<decimal>.Unavailable("The cost data is in 'USD', not NZD; it is not used.") };

        var report = await Report(new FakeProbe(), costs);

        Assert.IsTrue(report.Problems.Any(p => p.Contains("USD", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Report_CannotDeleteResourceGroups_IsAProblem()
    {
        var probe = new FakeProbe
        {
            Permissions = Reading<IReadOnlyList<EffectivePermission>>.Of(new[] { P(new[] { "*/read" }) }),
        };

        var report = await Report(probe);

        Assert.IsTrue(report.Problems.Any(p => p.Contains("delete resource groups", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task Report_PaidDefender_IsAProblem()
    {
        var defender = new FakeDefender { Plans = Reading<IReadOnlyList<string>>.Of(new[] { "VirtualMachines (P2)" }) };

        var report = await Report(new FakeProbe(), defender: defender);

        Assert.IsTrue(report.Problems.Any(p => p.Contains("Defender", StringComparison.Ordinal)));
        StringAssert.Contains(report.ToText(), "VirtualMachines (P2)", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Report_StudentOffer_WarnsThatCostAnalysisMayNotWork()
    {
        var probe = new FakeProbe { Offer = Reading<SubscriptionOffer>.Of(new SubscriptionOffer("AzureForStudents_2018-01-01", "On", "Enabled")) };

        var text = (await Report(probe)).ToText();

        StringAssert.Contains(text, "Students", StringComparison.Ordinal);
        StringAssert.Contains(text, "spending limit: On", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task Report_SpendingLimitOffOnAFreeTrial_IsCalledOut()
    {
        var probe = new FakeProbe { Offer = Reading<SubscriptionOffer>.Of(new SubscriptionOffer("FreeTrial_2014-09-01", "Off", "Enabled")) };

        var report = await Report(probe);

        Assert.IsTrue(report.Problems.Any(p => p.Contains("spending limit", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task Report_EverythingUnreadable_IsReportedNotThrown_AndRedacted()
    {
        var probe = new FakeProbe
        {
            Subscriptions = Reading<IReadOnlyList<string>>.Unavailable(Sensitive.AuthorizationFailedMessage()),
            Offer = Reading<SubscriptionOffer>.Unavailable("no access"),
            Permissions = Reading<IReadOnlyList<EffectivePermission>>.Unavailable("no access"),
        };
        var costs = new FakeCosts { Failure = new RequestFailedException(403, Sensitive.AuthorizationFailedMessage()) };

        var report = await Report(probe, costs);

        Assert.IsGreaterThanOrEqualTo(3, report.Problems.Count);
        Sensitive.AssertClean(report.ToText());
    }
}
