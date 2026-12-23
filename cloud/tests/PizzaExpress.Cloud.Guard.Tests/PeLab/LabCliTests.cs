using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Adapters;
using PizzaExpress.Cloud.Guard.Tests.Operations;
using PizzaExpress.Cloud.PeLab;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests.PeLab;

[TestClass]
public class LabCliTests
{
    private const string VmMeter = "11111111-aaaa-bbbb-cccc-000000000001";
    private const string IpMeter = "11111111-aaaa-bbbb-cccc-000000000002";

    private sealed class FakePrices : IPriceList
    {
        public Dictionary<string, PriceLine?> ByMeterId { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, PriceLine?> ByName { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Exception? Failure { get; set; }

        public Task<PriceLine?> PriceAsync(
            string serviceName, string armSkuName, string meterName, string region, string? excludeProductNameContaining = null,
            CancellationToken cancellationToken = default) =>
            Failure is not null ? throw Failure : Task.FromResult(ByName.GetValueOrDefault($"{serviceName}|{armSkuName}|{meterName}|{region}|{excludeProductNameContaining}"));

        public Task<PriceLine?> PriceByMeterIdAsync(string meterId, string region, CancellationToken cancellationToken = default) =>
            Failure is not null ? throw Failure : Task.FromResult(ByMeterId.GetValueOrDefault(meterId));
    }

    private sealed class FakeClock : IAzureClock
    {
        public DateTimeOffset? AzureNow { get; set; }

        public Task<DateTimeOffset?> GetAzureTimeAsync(CancellationToken cancellationToken = default) => Task.FromResult(AzureNow);
    }

    private sealed class Harness
    {
        public Harness()
        {
            Rig = new Rig();
            Api = new FakeResourceGroupApi();
            Prices.ByMeterId[VmMeter] = new PriceLine(VmMeter, "B1s", "1 Hour", 0.10m);
            Prices.ByMeterId[IpMeter] = new PriceLine(IpMeter, "Standard", "1 Hour", 0.01m);
            Clock.AzureNow = Rig.Time.Now;
            Service = new ResourceGroupService(
                Api, new ResourceGroupOptions { RetryBackoff = TimeSpan.Zero, PollInterval = TimeSpan.FromMilliseconds(1), PollTimeout = TimeSpan.FromMilliseconds(5) }, Rig.Time,
                (_, _) => Task.CompletedTask);
            Cli = new LabCli(
                new LabServices
                {
                    Groups = Service,
                    Costs = Rig.Costs,
                    Prices = Prices,
                    Clock = Clock,
                    Time = Rig.Time,
                    Defender = new FakeDefender(),
                    Probe = Probe,
                    Notes = Notes,
                    NewReaper = () => Rig.Reaper(GuardSettings.ReaperBName),
                    ReadFile = path => Files.TryGetValue(path, out var text) ? Task.FromResult(text) : throw new FileNotFoundException("no such file"),
                },
                Output,
                Output);
        }

        public Rig Rig { get; }

        public FakeResourceGroupApi Api { get; }

        public ResourceGroupService Service { get; }

        public FakePrices Prices { get; } = new();

        public FakeClock Clock { get; } = new();

        public FakeProbe Probe { get; } = new();

        public LabNotes Notes => new(Rig.Table);

        /// <summary>The same services, with another note store.</summary>
        public LabServices ServicesWith(ILabNotes notes) => new()
        {
            Groups = Service,
            Costs = Rig.Costs,
            Prices = Prices,
            Clock = Clock,
            Time = Rig.Time,
            Defender = new FakeDefender(),
            Probe = Probe,
            Notes = notes,
            NewReaper = () => Rig.Reaper(GuardSettings.ReaperBName),
            ReadFile = path => Files.TryGetValue(path, out var text) ? Task.FromResult(text) : throw new FileNotFoundException("no such file"),
        };

        public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);

        public StringWriter Output { get; } = new();

        public LabCli Cli { get; }

        public async Task<int> Run(params string[] args) => await Cli.RunAsync(args, CancellationToken.None);

        public string Text => Output.ToString();

        public void AddLab(string name, DateTimeOffset expires) =>
            Api.Groups[name] = Lab(name, Utc(expires));
    }

    private const string TwoItemEstimate =
        "{ \"items\": [ { \"name\": \"VM\", \"meterId\": \"" + VmMeter + "\", \"perHour\": 1 }, { \"name\": \"IP\", \"meterId\": \"" + IpMeter + "\", \"perHour\": 1, \"once\": 0 } ] }";

    // ---- up: the cost gate comes first ----

    [TestMethod]
    public async Task Up_Allowed_CreatesTaggedGroup()
    {
        var h = new Harness();
        h.Files["costs.json"] = TwoItemEstimate;

        var exit = await h.Run("up", "vnet-basics", "--hours", "3", "--estimate", "costs.json");

        Assert.AreEqual(0, exit, h.Text);
        var created = h.Api.Created.Single();
        Assert.AreEqual("rg-pe-lab-vnet-basics", created.Name);
        Assert.AreEqual("australiaeast", created.Location);
        CollectionAssert.AreEquivalent(new[] { "project", "tier", "expires" }, created.Tags.Keys.ToList());
        Assert.AreEqual("pizza-express", created.Tags["project"]);
        Assert.AreEqual("lab", created.Tags["tier"]);
        Assert.AreEqual(LabRules.FormatExpires(Now.AddHours(3)), created.Tags["expires"]);
        StringAssert.Contains(h.Text, "rg-pe-lab-vnet-basics", StringComparison.Ordinal);
        StringAssert.Contains(h.Text, "NZ$0.33", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Up_RefusedByCostGate_CreatesNothing()
    {
        var h = new Harness();
        h.Files["costs.json"] = TwoItemEstimate;
        h.Rig.Costs.MonthToDate = Reading<decimal>.Of(4.90m);
        h.Rig.Costs.LabSpend = Reading<decimal>.Of(4.90m);

        var exit = await h.Run("up", "vnet-basics", "--hours", "4", "--estimate", "costs.json");

        Assert.AreEqual(1, exit);
        Assert.AreEqual(0, h.Api.Created.Count);
        Assert.AreEqual(0, h.Api.Groups.Count);
        StringAssert.Contains(h.Text, "Lab refused", StringComparison.Ordinal);
        StringAssert.Contains(h.Text, "allowance", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Up_MissingPrice_IsRefused_NeverStartedOnAGuess()
    {
        var h = new Harness();
        h.Prices.ByMeterId.Remove(IpMeter);
        h.Files["costs.json"] = TwoItemEstimate;

        var exit = await h.Run("up", "x", "--estimate", "costs.json");

        Assert.AreEqual(1, exit);
        Assert.AreEqual(0, h.Api.Created.Count);
        StringAssert.Contains(h.Text, "IP", StringComparison.Ordinal);
        StringAssert.Contains(h.Text, "no price", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task Up_PriceListDown_IsRefused()
    {
        var h = new Harness();
        h.Prices.Failure = new HttpRequestException("offline " + Sensitive.Email);
        h.Files["costs.json"] = TwoItemEstimate;

        var exit = await h.Run("up", "x", "--estimate", "costs.json");

        Assert.AreEqual(1, exit);
        Assert.AreEqual(0, h.Api.Created.Count);
        Sensitive.AssertClean(h.Text);
    }

    // ---- fix round 1 (R-C16, M7): no estimate only with --manual ----

    [TestMethod]
    public async Task Up_WithNeitherEstimateNorManual_IsRefused_AndSaysWhichToUse()
    {
        var h = new Harness();

        var exit = await h.Run("up", "bare");

        Assert.AreEqual(2, exit);
        Assert.AreEqual(0, h.Api.Created.Count);
        StringAssert.Contains(h.Text, "--estimate", StringComparison.Ordinal);
        StringAssert.Contains(h.Text, "--manual", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Up_EstimateAndManualTogether_IsAUsageError()
    {
        var h = new Harness();
        h.Files["costs.json"] = TwoItemEstimate;

        Assert.AreEqual(2, await h.Run("up", "x", "--estimate", "costs.json", "--manual"));
        Assert.AreEqual(0, h.Api.Created.Count);
    }

    [TestMethod]
    public async Task Up_Manual_CreatesTheLab_ForTwoHours_AndRecordsItAsUnestimated()
    {
        var h = new Harness();

        var exit = await h.Run("up", "portal-lab", "--manual");

        Assert.AreEqual(0, exit, h.Text);
        Assert.AreEqual(LabRules.FormatExpires(Now.AddHours(2)), h.Api.Created.Single().Tags["expires"]);
        StringAssert.Contains(h.Text, "No --estimate", StringComparison.Ordinal);
        var ledger = h.Text.Split('\n').Single(l => l.StartsWith("LEDGER", StringComparison.Ordinal));
        StringAssert.Contains(ledger, "rg-pe-lab-portal-lab", StringComparison.Ordinal);
        StringAssert.Contains(ledger, "UNESTIMATED", StringComparison.Ordinal);
        StringAssert.Contains(ledger, "2 h", StringComparison.Ordinal);
        Assert.IsTrue(await h.Notes.IsUnestimatedAsync("rg-pe-lab-portal-lab"), "recorded where the summary and status can see it");
    }

    [TestMethod]
    [DataRow("2.01")]
    [DataRow("3")]
    [DataRow("8")]
    public async Task Up_Manual_IsCappedAtTwoHours(string hours)
    {
        var h = new Harness();

        var exit = await h.Run("up", "x", "--manual", "--hours", hours);

        Assert.AreEqual(2, exit);
        Assert.AreEqual(0, h.Api.Created.Count);
        StringAssert.Contains(h.Text, "2", StringComparison.Ordinal);
        StringAssert.Contains(h.Text, "--estimate", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("0.5", 30)]
    [DataRow("2", 120)]
    public async Task Up_Manual_AllowsUpToTwoHours(string hours, int minutes)
    {
        var h = new Harness();

        Assert.AreEqual(0, await h.Run("up", "x", "--manual", "--hours", hours));

        Assert.AreEqual(LabRules.FormatExpires(Now.AddMinutes(minutes)), h.Api.Created.Single().Tags["expires"]);
    }

    [TestMethod]
    public async Task Up_Manual_StillChecksWhatIsAlreadySpent()
    {
        var over = new Harness();
        over.Rig.Costs.LabSpend = Reading<decimal>.Of(5.20m);

        Assert.AreEqual(1, await over.Run("up", "bare", "--manual"), "labs already over their allowance: no new lab");
        Assert.AreEqual(0, over.Api.Created.Count);
        Assert.IsFalse(await over.Notes.IsUnestimatedAsync("rg-pe-lab-bare"), "nothing is recorded for a lab that was not created");
    }

    [TestMethod]
    public async Task Up_Manual_NoteCannotBeSaved_StillCreatesTheLab_AndWarns_AndPrintsTheLedgerLine()
    {
        var h = new Harness();
        var cli = new LabCli(h.ServicesWith(new ThrowingNotes()), h.Output, h.Output);

        var exit = await cli.RunAsync(new[] { "up", "x", "--manual" }, CancellationToken.None);

        Assert.AreEqual(0, exit, h.Text);
        Assert.AreEqual(1, h.Api.Created.Count);
        StringAssert.Contains(h.Text, "could not be saved", StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(h.Text, "LEDGER", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Up_WithAnEstimate_ForgetsAnOldManualNoteForThatName()
    {
        var h = new Harness();
        await h.Notes.RecordUnestimatedAsync("rg-pe-lab-x", Now.AddDays(-1), TimeSpan.FromHours(2));
        h.Files["costs.json"] = TwoItemEstimate;

        Assert.AreEqual(0, await h.Run("up", "x", "--estimate", "costs.json"));

        Assert.IsFalse(await h.Notes.IsUnestimatedAsync("rg-pe-lab-x"));
    }

    [TestMethod]
    public async Task Down_ForgetsTheManualNote()
    {
        var h = new Harness();
        h.AddLab("rg-pe-lab-x", Now.AddHours(1));
        await h.Notes.RecordUnestimatedAsync("rg-pe-lab-x", Now, TimeSpan.FromHours(2));

        Assert.AreEqual(0, await h.Run("down", "x"));

        Assert.IsFalse(await h.Notes.IsUnestimatedAsync("rg-pe-lab-x"));
    }

    [TestMethod]
    public async Task Status_MarksAManualLabAsUnestimated()
    {
        var h = new Harness();
        h.AddLab("rg-pe-lab-manual", Now.AddMinutes(40));
        h.AddLab("rg-pe-lab-priced", Now.AddMinutes(40));
        await h.Notes.RecordUnestimatedAsync("rg-pe-lab-manual", Now, TimeSpan.FromHours(2));

        Assert.AreEqual(0, await h.Run("status"));

        var manual = h.Text.Split('\n').Single(l => l.Contains("rg-pe-lab-manual", StringComparison.Ordinal));
        var priced = h.Text.Split('\n').Single(l => l.Contains("rg-pe-lab-priced", StringComparison.Ordinal));
        StringAssert.Contains(manual, "UNESTIMATED", StringComparison.Ordinal);
        Assert.DoesNotContain("UNESTIMATED", priced, StringComparison.Ordinal);
    }

    // ---- fix round 1 (M6): no new lab at or above the labs-off threshold ----

    [TestMethod]
    [DataRow("--manual")]
    [DataRow("--estimate")]
    public async Task Up_AtOrAboveSixtyPercentOfTheBudget_IsRefused_BecauseTheHourlyCheckWouldDeleteIt(string mode)
    {
        var h = new Harness();
        h.Files["costs.json"] = TwoItemEstimate;
        h.Rig.Costs.MonthToDate = Reading<decimal>.Of(6.00m);
        h.Rig.Costs.LabSpend = Reading<decimal>.Of(1.00m);

        var exit = mode == "--manual" ? await h.Run("up", "x", "--manual") : await h.Run("up", "x", "--estimate", "costs.json");

        Assert.AreEqual(1, exit);
        Assert.AreEqual(0, h.Api.Created.Count);
        StringAssert.Contains(h.Text, "60%", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Up_JustBelowTheThreshold_IsAllowed()
    {
        var h = new Harness();
        h.Rig.Costs.MonthToDate = Reading<decimal>.Of(5.99m);
        h.Rig.Costs.LabSpend = Reading<decimal>.Of(1.00m);

        Assert.AreEqual(0, await h.Run("up", "x", "--manual"), h.Text);
    }

    [TestMethod]
    public async Task Up_CostDataUnavailable_IsRefused_UnlessTheLedgerSpendIsGiven()
    {
        var h = new Harness();
        h.Rig.Costs.MonthToDate = Reading<decimal>.Unavailable("Cost Management has no cost rows yet");

        var refused = await h.Run("up", "x", "--manual");
        Assert.AreEqual(1, refused);
        Assert.AreEqual(0, h.Api.Created.Count);
        StringAssert.Contains(h.Text, "--ledger-spend", StringComparison.Ordinal);

        var allowed = new Harness();
        allowed.Rig.Costs.MonthToDate = Reading<decimal>.Unavailable("no rows");
        allowed.Rig.Costs.LabSpend = Reading<decimal>.Unavailable("no rows");
        Assert.AreEqual(0, await allowed.Run("up", "x", "--manual", "--ledger-spend", "1.25"), allowed.Text);
        Assert.AreEqual(1, allowed.Api.Created.Count);

        var tooMuch = new Harness();
        tooMuch.Rig.Costs.MonthToDate = Reading<decimal>.Unavailable("no rows");
        tooMuch.Rig.Costs.LabSpend = Reading<decimal>.Unavailable("no rows");
        Assert.AreEqual(1, await tooMuch.Run("up", "x", "--manual", "--ledger-spend", "5.01"), "the ledger figure is held to the same limits");
        Assert.AreEqual(0, tooMuch.Api.Created.Count);
    }

    [TestMethod]
    public async Task Up_CostQueryThrows_IsRefused_AndRedacted()
    {
        var h = new Harness();
        h.Rig.Costs.Failure = new RequestFailedException(403, Sensitive.AuthorizationFailedMessage());

        var exit = await h.Run("up", "x", "--manual");

        Assert.AreEqual(1, exit);
        Assert.AreEqual(0, h.Api.Created.Count);
        Sensitive.AssertClean(h.Text);
    }

    [TestMethod]
    public async Task Up_NameIsLowerCasedAndValidated()
    {
        var h = new Harness();

        Assert.AreEqual(0, await h.Run("up", "VNet-Basics", "--manual"));
        Assert.AreEqual("rg-pe-lab-vnet-basics", h.Api.Created.Single().Name);

        var full = new Harness();
        Assert.AreEqual(0, await full.Run("up", "RG-PE-LAB-Full", "--manual"));
        Assert.AreEqual("rg-pe-lab-full", full.Api.Created.Single().Name);

        foreach (var bad in new[] { "bad name", "-x", "x-", "x_y", "a/b", "ünï", new string('a', 51), "" })
        {
            var b = new Harness();
            Assert.AreEqual(2, await b.Run("up", bad, "--manual"), "name: '" + bad + "'");
            Assert.AreEqual(0, b.Api.Created.Count);
        }
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    [DataRow("8.01")]
    [DataRow("9")]
    [DataRow("abc")]
    [DataRow("2,5")]
    [DataRow("NaN")]
    [DataRow("Infinity")]
    [DataRow("")]
    public async Task Up_HoursOutOfRange_IsAUsageError_AndCreatesNothing(string hours)
    {
        var h = new Harness();
        h.Files["costs.json"] = TwoItemEstimate;

        var exit = await h.Run("up", "x", "--estimate", "costs.json", "--hours", hours);

        Assert.AreEqual(2, exit);
        Assert.AreEqual(0, h.Api.Created.Count);
    }

    [TestMethod]
    [DataRow("0.5", 30)]
    [DataRow("8", 480)]
    [DataRow("2", 120)]
    public async Task Up_HoursInRange_SetsTheExpiry(string hours, int minutes)
    {
        var h = new Harness();
        h.Files["costs.json"] = TwoItemEstimate;

        Assert.AreEqual(0, await h.Run("up", "x", "--estimate", "costs.json", "--hours", hours));

        Assert.AreEqual(LabRules.FormatExpires(Now.AddMinutes(minutes)), h.Api.Created.Single().Tags["expires"]);
    }

    [TestMethod]
    public async Task Up_DefaultLengthIsTwoHours()
    {
        var h = new Harness();

        await h.Run("up", "x", "--manual");

        Assert.AreEqual(LabRules.FormatExpires(Now.AddHours(2)), h.Api.Created.Single().Tags["expires"]);
    }

    [TestMethod]
    public async Task Up_LocalClockOffFromAzure_IsRefused()
    {
        var h = new Harness();
        h.Clock.AzureNow = Now.AddMinutes(10);
        Assert.AreEqual(1, await h.Run("up", "x", "--manual"));
        Assert.AreEqual(0, h.Api.Created.Count);
        StringAssert.Contains(h.Text, "clock", StringComparison.OrdinalIgnoreCase);

        var behind = new Harness();
        behind.Clock.AzureNow = Now.AddMinutes(-6);
        Assert.AreEqual(1, await behind.Run("up", "x", "--manual"));

        var fine = new Harness();
        fine.Clock.AzureNow = Now.AddMinutes(4);
        Assert.AreEqual(0, await fine.Run("up", "x", "--manual"));
    }

    [TestMethod]
    public async Task Up_AzureClockUnreadable_IsRefused()
    {
        var h = new Harness();
        h.Clock.AzureNow = null;

        Assert.AreEqual(1, await h.Run("up", "x", "--manual"));
        Assert.AreEqual(0, h.Api.Created.Count);
    }

    [TestMethod]
    public async Task Up_GroupAlreadyExists_IsRefused_AndItsTagsAreNotTouched()
    {
        var h = new Harness();
        h.Api.Groups["rg-pe-lab-x"] = Rg("rg-pe-lab-x", ("owner", "someone"));

        var exit = await h.Run("up", "x", "--manual");

        Assert.AreEqual(1, exit);
        Assert.AreEqual(0, h.Api.Created.Count);
        StringAssert.Contains(h.Text, "already exists", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Up_BadEstimateFile_IsAUsageError()
    {
        var h = new Harness();
        h.Files["bad.json"] = "{ not json";
        h.Files["empty.json"] = "{ \"items\": [] }";
        h.Files["neg.json"] = "{ \"items\": [ { \"name\": \"VM\", \"meterId\": \"" + VmMeter + "\", \"perHour\": -1 } ] }";

        Assert.AreEqual(2, await h.Run("up", "x", "--estimate", "bad.json"));
        Assert.AreEqual(2, await h.Run("up", "x", "--estimate", "empty.json"));
        Assert.AreEqual(2, await h.Run("up", "x", "--estimate", "neg.json"));
        Assert.AreEqual(2, await h.Run("up", "x", "--estimate", "missing.json"));
        Assert.AreEqual(0, h.Api.Created.Count);
    }

    [TestMethod]
    public async Task Up_UnknownOption_IsAUsageError()
    {
        var h = new Harness();

        Assert.AreEqual(2, await h.Run("up", "x", "--hourz", "2"));
        Assert.AreEqual(2, await h.Run("up"));
        Assert.AreEqual(2, await h.Run("up", "a", "b"));
        Assert.AreEqual(0, h.Api.Created.Count);
    }

    // ---- down ----

    [TestMethod]
    public async Task Down_DeletesTheLab()
    {
        var h = new Harness();
        h.AddLab("rg-pe-lab-x", Now.AddHours(1));

        var exit = await h.Run("down", "X");

        Assert.AreEqual(0, exit, h.Text);
        Assert.AreEqual(0, h.Api.Groups.Count);
        StringAssert.Contains(h.Text, "rg-pe-lab-x", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Down_NeverDeletesAGroupThatIsNotProvablyALab()
    {
        var h = new Harness();
        h.Api.Groups["rg-pe-lab-core"] = Rg("rg-pe-lab-core", ("project", "pizza-express"), ("tier", "core"));
        h.Api.Groups["rg-pe-lab-other"] = Rg("rg-pe-lab-other", ("project", "someone-else"), ("tier", "lab"));

        Assert.AreEqual(1, await h.Run("down", "core"));
        Assert.AreEqual(1, await h.Run("down", "other"));
        Assert.AreEqual(2, h.Api.Groups.Count);
        Assert.AreEqual(0, h.Api.BeginDeleteCalls);
    }

    [TestMethod]
    public async Task Down_InvalidName_IsAUsageError()
    {
        var h = new Harness();

        Assert.AreEqual(2, await h.Run("down", "bad name"));
        Assert.AreEqual(2, await h.Run("down"));
    }

    [TestMethod]
    public async Task Down_DeleteFails_IsExit1_WithTheReason()
    {
        var h = new Harness();
        h.AddLab("rg-pe-lab-x", Now.AddHours(1));
        h.Api.BeginDeleteFailure = _ => FakeResourceGroupApi.Locked();

        var exit = await h.Run("down", "x");

        Assert.AreEqual(1, exit);
        StringAssert.Contains(h.Text, "locked", StringComparison.OrdinalIgnoreCase);
    }

    // ---- status ----

    [TestMethod]
    public async Task Status_ListsRunningLabs_WithExpiryAndCost_AndTheMonth()
    {
        var h = new Harness();
        h.AddLab("rg-pe-lab-vnet", Now.AddMinutes(40));
        h.AddLab("rg-pe-lab-old", Now.AddMinutes(-30));
        h.Api.Groups["rg-pe-lab-odd"] = Rg("rg-pe-lab-odd", ("project", "pizza-express"), ("tier", "core"));
        h.Rig.Costs.GroupCosts = Reading<IReadOnlyDictionary<string, decimal>>.Of(new Dictionary<string, decimal> { ["rg-pe-lab-vnet"] = 0.42m });
        h.Rig.Costs.MonthToDate = Reading<decimal>.Of(2.50m);

        var exit = await h.Run("status");

        Assert.AreEqual(0, exit);
        var text = h.Text;
        StringAssert.Contains(text, "rg-pe-lab-vnet", StringComparison.Ordinal);
        StringAssert.Contains(text, "16:40", StringComparison.Ordinal);   // now is 16:00 NZDT; the lab expires 40 minutes later
        StringAssert.Contains(text, "NZ$0.42", StringComparison.Ordinal);
        StringAssert.Contains(text, "rg-pe-lab-old", StringComparison.Ordinal);
        StringAssert.Contains(text, "overdue", StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(text, "rg-pe-lab-odd", StringComparison.Ordinal);
        StringAssert.Contains(text, "NZ$2.50", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Status_NothingRunning_SaysSo()
    {
        var h = new Harness();

        Assert.AreEqual(0, await h.Run("status"));
        StringAssert.Contains(h.Text, "No labs are running", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Status_CostUnavailable_SaysUnavailable_NotZero()
    {
        var h = new Harness();
        h.AddLab("rg-pe-lab-vnet", Now.AddMinutes(40));
        h.Rig.Costs.GroupCosts = Reading<IReadOnlyDictionary<string, decimal>>.Unavailable("no rows");
        h.Rig.Costs.MonthToDate = Reading<decimal>.Unavailable("no rows");
        h.Rig.Costs.LabSpend = Reading<decimal>.Unavailable("no rows");

        Assert.AreEqual(0, await h.Run("status"));
        StringAssert.Contains(h.Text, "unavailable", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("NZ$0.00", h.Text, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Status_ListFails_IsExit1_AndRedacted()
    {
        var failing = new Harness();
        failing.Rig.Groups.ListFailure = new RequestFailedException(403, Sensitive.AuthorizationFailedMessage());
        var cli = new LabCli(
            new LabServices
            {
                Groups = failing.Rig.Groups,
                Costs = failing.Rig.Costs,
                Prices = failing.Prices,
                Clock = failing.Clock,
                Time = failing.Rig.Time,
                Defender = new FakeDefender(),
                Probe = new FakeProbe(),
                NewReaper = () => failing.Rig.Reaper(GuardSettings.ReaperBName),
                ReadFile = _ => Task.FromResult(string.Empty),
            },
            failing.Output,
            failing.Output);

        var exit = await cli.RunAsync(new[] { "status" }, CancellationToken.None);

        Assert.AreEqual(1, exit);
        Sensitive.AssertClean(failing.Text);
    }

    // ---- reap (Reaper B) ----

    [TestMethod]
    public async Task Reap_DryRun_DeletesNothing()
    {
        var h = new Harness();
        h.Rig.Groups.With(Lab("rg-pe-lab-old", Utc(Now.AddMinutes(-30))));
        await h.Rig.Heartbeats.RecordAsync(GuardSettings.ReaperAName, Now.AddMinutes(-5));

        var exit = await h.Run("reap", "--once", "--dry-run");

        Assert.AreEqual(0, exit, h.Text);
        Assert.AreEqual(0, h.Rig.Groups.DeleteAttempts.Count);
        Assert.AreEqual(1, h.Rig.Groups.Current.Count);
        StringAssert.Contains(h.Text, "would delete", StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(h.Text, "rg-pe-lab-old", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Reap_Once_DeletesExpiredLabs_AndExitsZeroWhenAllIsWell()
    {
        var h = new Harness();
        h.Rig.Groups.With(Lab("rg-pe-lab-old", Utc(Now.AddMinutes(-30))), Lab("rg-pe-lab-new", Utc(Now.AddHours(1))));
        await h.Rig.Heartbeats.RecordAsync(GuardSettings.ReaperAName, Now.AddMinutes(-5));

        var exit = await h.Run("reap", "--once");

        Assert.AreEqual(0, exit, h.Text);
        CollectionAssert.AreEqual(new[] { "rg-pe-lab-new" }, h.Rig.Groups.Current.Select(g => g.Name).ToList());
        var beat = (await h.Rig.Heartbeats.ReadAllAsync()).Single(b => b.Name == GuardSettings.ReaperBName);
        Assert.AreEqual(Now, beat.LastRunUtc, "Reaper B records its own heartbeat");
    }

    [TestMethod]
    public async Task Reap_AnAlertIsRaised_ExitsNonZero_SoGitHubEmailsTheOwner()
    {
        var h = new Harness();
        h.Rig.Groups.With(Lab("rg-pe-lab-locked", Utc(Now.AddMinutes(-30))));
        h.Rig.Groups.DeleteBehavior = _ => DeleteResult.Failed("The scope is locked and cannot be deleted.");
        await h.Rig.Heartbeats.RecordAsync(GuardSettings.ReaperAName, Now.AddMinutes(-5));

        var exit = await h.Run("reap", "--once");

        Assert.AreEqual(1, exit);
        StringAssert.Contains(h.Text, "rg-pe-lab-locked", StringComparison.Ordinal);
        Assert.AreEqual(1, h.Rig.Notifier.Sent.Count);
    }

    [TestMethod]
    public async Task Reap_StaleReaperA_ExitsNonZero()
    {
        var h = new Harness();
        await h.Rig.Heartbeats.RecordAsync(GuardSettings.ReaperAName, Now.AddHours(-5));

        Assert.AreEqual(1, await h.Run("reap", "--once"));
    }

    [TestMethod]
    public async Task Reap_CouldNotList_ExitsNonZero_Redacted()
    {
        var h = new Harness();
        h.Rig.Groups.ListFailure = new RequestFailedException(403, Sensitive.AuthorizationFailedMessage());

        var exit = await h.Run("reap", "--once");

        Assert.AreEqual(1, exit);
        Sensitive.AssertClean(h.Text);
    }

    [TestMethod]
    public async Task Reap_WithoutOnce_IsAUsageError()
    {
        var h = new Harness();

        Assert.AreEqual(2, await h.Run("reap"));
        Assert.AreEqual(2, await h.Run("reap", "--dry-run"));
        Assert.AreEqual(2, await h.Run("reap", "--once", "--bogus"));
    }

    // ---- check-account (read-only) ----

    [TestMethod]
    public async Task CheckAccount_HealthyAccount_PrintsTheReport_AndExitsZero()
    {
        var h = new Harness();

        var exit = await h.Run("check-account");

        Assert.AreEqual(0, exit, h.Text);
        StringAssert.Contains(h.Text, "Pizza Express (Enabled)", StringComparison.Ordinal);
        StringAssert.Contains(h.Text, "No problems found", StringComparison.Ordinal);
        Assert.AreEqual(0, h.Api.Created.Count, "read-only");
        Assert.AreEqual(0, h.Api.BeginDeleteCalls, "read-only");
    }

    [TestMethod]
    public async Task CheckAccount_AProblem_IsListed_AndExitsNonZero()
    {
        var h = new Harness();
        h.Rig.Costs.MonthToDate = Reading<decimal>.Unavailable("Cost Management has no cost rows yet");

        var exit = await h.Run("check-account");

        Assert.AreEqual(1, exit);
        StringAssert.Contains(h.Text, "PROBLEMS", StringComparison.Ordinal);
        StringAssert.Contains(h.Text, "48 hours", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task CheckAccount_ExtraArguments_AreAUsageError()
    {
        var h = new Harness();

        Assert.AreEqual(2, await h.Run("check-account", "now"));
    }

    // ---- the basics ----

    [TestMethod]
    public async Task NoCommand_UnknownCommand_AndHelp()
    {
        var h = new Harness();

        Assert.AreEqual(2, await h.Run());
        StringAssert.Contains(h.Text, "pe-lab up", StringComparison.Ordinal);
        Assert.AreEqual(2, await h.Run("frobnicate"));
        Assert.AreEqual(0, await h.Run("--help"));
        Assert.AreEqual(0, await h.Run("help"));
    }

    [TestMethod]
    public async Task UnexpectedException_IsReportedRedacted_AsExit1()
    {
        var h = new Harness();
        var cli = new LabCli(
            new LabServices
            {
                Groups = new ThrowingGroups(),
                Costs = h.Rig.Costs,
                Prices = h.Prices,
                Clock = h.Clock,
                Time = h.Rig.Time,
                Defender = new FakeDefender(),
                Probe = new FakeProbe(),
                NewReaper = () => h.Rig.Reaper(GuardSettings.ReaperBName),
                ReadFile = _ => Task.FromResult(string.Empty),
            },
            h.Output,
            h.Output);

        var exit = await cli.RunAsync(new[] { "up", "x", "--manual" }, CancellationToken.None);

        Assert.AreEqual(1, exit);
        Sensitive.AssertClean(h.Text);
    }

    private sealed class ThrowingGroups : IResourceGroups
    {
        public Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("boom " + Sensitive.Email);

        public Task<DeleteResult> DeleteAsync(string name, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("boom " + Sensitive.Email);

        public Task<ResourceGroupInfo> CreateLabAsync(string name, DateTimeOffset expiresUtc, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("boom " + Sensitive.Email + " /subscriptions/" + Sensitive.SubscriptionId + "/x");
    }

    private sealed class ThrowingNotes : ILabNotes
    {
        public Task RecordUnestimatedAsync(string group, DateTimeOffset createdUtc, TimeSpan length, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("table down");

        public Task<bool> IsUnestimatedAsync(string group, CancellationToken cancellationToken = default) => throw new InvalidOperationException("table down");

        public Task ClearAsync(string group, CancellationToken cancellationToken = default) => throw new InvalidOperationException("table down");
    }
}
