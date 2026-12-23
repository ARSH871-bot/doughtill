using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Operations;
using PizzaExpress.Cloud.PeLab;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests.PeLab;

/// <summary>
/// Fix round 1 (M9): in GitHub mode an alert always reaches the Actions log as a GUARD-ALERT line and always fails the run, even when
/// the email channel is broken, and even when the log line itself cannot be written.
/// </summary>
[TestClass]
public class GitHubModeTests
{
    private sealed class NoPrices : IPriceList
    {
        public Task<PriceLine?> PriceAsync(
            string serviceName, string armSkuName, string meterName, string region, string? excludeProductNameContaining = null,
            CancellationToken cancellationToken = default) => Task.FromResult<PriceLine?>(null);

        public Task<PriceLine?> PriceByMeterIdAsync(string meterId, string region, CancellationToken cancellationToken = default) =>
            Task.FromResult<PriceLine?>(null);
    }

    private sealed class NoClock : IAzureClock
    {
        public Task<DateTimeOffset?> GetAzureTimeAsync(CancellationToken cancellationToken = default) => Task.FromResult<DateTimeOffset?>(null);
    }

    /// <summary>`pe-lab reap --once` wired the way GitHub mode wires it: broadcast to the email and to the console line writer.</summary>
    private static (LabCli Cli, StringWriter Output, Rig Rig, RecordingNotifier Email) GitHub(Action<string>? lineWriter = null)
    {
        var rig = new Rig();
        var output = new StringWriter();
        var email = new RecordingNotifier { Channel = "Email" };
        var logLine = new LogAlertNotifier(lineWriter ?? (line => output.WriteLine(line)));
        var alerts = new AlertCenter(new BroadcastNotifier(email, logLine), rig.Gate, rig.Log);
        var emergency = new EmergencyStopper(rig.Groups, rig.CoreApps, rig.Leases, rig.Requests, alerts, rig.Time, rig.Log);
        var reaper = new ReaperRunner(
            GuardSettings.ReaperBName,
            rig.Groups,
            rig.Heartbeats,
            alerts,
            emergency,
            new CostWatch(rig.Costs, rig.Schedule, emergency, alerts, rig.Time, rig.Log, GuardSettings.ReaperBName),
            rig.Time,
            rig.Log);
        var cli = new LabCli(
            new LabServices
            {
                Groups = rig.Groups,
                Costs = rig.Costs,
                Prices = new NoPrices(),
                Clock = new NoClock(),
                Time = rig.Time,
                Defender = new FakeDefender(),
                Probe = new FakeProbe(),
                NewReaper = () => reaper,
                ReadFile = _ => Task.FromResult(string.Empty),
            },
            output,
            output);
        return (cli, output, rig, email);
    }

    private static async Task MakeReaperAStale(Rig rig) =>
        await rig.Heartbeats.RecordAsync(GuardSettings.ReaperAName, Now.AddHours(-5));

    [TestMethod]
    public async Task AnAlert_WritesTheGuardAlertLineToTheRunLog_AndFailsTheRun()
    {
        var (cli, output, rig, email) = GitHub();
        await MakeReaperAStale(rig);

        var exit = await cli.RunAsync(new[] { "reap", "--once" }, CancellationToken.None);

        Assert.AreEqual(1, exit);
        var line = output.ToString().Split('\n').Single(l => l.StartsWith("GUARD-ALERT", StringComparison.Ordinal));
        StringAssert.Contains(line, "Reaper A", StringComparison.Ordinal);
        Assert.AreEqual(1, email.Sent.Count, "the email goes out as well as the log line");
    }

    [TestMethod]
    public async Task EmailBroken_TheLogLineIsStillWritten_AndTheRunStillFails()
    {
        var (cli, output, rig, email) = GitHub();
        email.Fail = true;
        await MakeReaperAStale(rig);

        var exit = await cli.RunAsync(new[] { "reap", "--once" }, CancellationToken.None);

        Assert.AreEqual(1, exit);
        Assert.IsTrue(output.ToString().Split('\n').Any(l => l.StartsWith("GUARD-ALERT", StringComparison.Ordinal)), output.ToString());
    }

    [TestMethod]
    public async Task EveryChannelBroken_TheRunStillFails_AndTheNextRunTriesAgain()
    {
        var logWorks = false;
        var written = new List<string>();
        var (cli, output, rig, email) = GitHub(line =>
        {
            if (!logWorks)
            {
                throw new IOException("console closed");
            }

            written.Add(line);
        });
        email.Fail = true;
        await MakeReaperAStale(rig);

        var first = await cli.RunAsync(new[] { "reap", "--once" }, CancellationToken.None);

        Assert.AreEqual(1, first, "nobody could be told, so the GitHub run itself must fail");
        Assert.AreEqual(0, written.Count);

        logWorks = true;
        rig.Time.Now = Now.AddMinutes(15);
        var second = await cli.RunAsync(new[] { "reap", "--once" }, CancellationToken.None);

        Assert.AreEqual(1, second);
        Assert.AreEqual(1, written.Count, "the daily slot was not used up by the failed attempt, so the next run delivered it");
    }

    [TestMethod]
    public async Task NothingWrong_NoAlertLine_ExitZero()
    {
        var (cli, output, rig, _) = GitHub();
        await rig.Heartbeats.RecordAsync(GuardSettings.ReaperAName, Now.AddMinutes(-5));

        var exit = await cli.RunAsync(new[] { "reap", "--once" }, CancellationToken.None);

        Assert.AreEqual(0, exit, output.ToString());
        Assert.DoesNotContain("GUARD-ALERT", output.ToString(), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task AnAlertAlreadySentToday_DoesNotFailTheRunAgain()
    {
        var (cli, _, rig, _) = GitHub();
        await MakeReaperAStale(rig);

        var first = await cli.RunAsync(new[] { "reap", "--once" }, CancellationToken.None);
        rig.Time.Now = Now.AddHours(1);
        var second = await cli.RunAsync(new[] { "reap", "--once" }, CancellationToken.None);

        Assert.AreEqual(1, first);
        Assert.AreEqual(0, second, "once per day: the owner has been told; an hourly red run would only add noise");
    }
}
