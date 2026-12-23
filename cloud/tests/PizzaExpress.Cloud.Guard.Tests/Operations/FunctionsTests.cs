using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using PizzaExpress.Cloud.Functions;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Adapters;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests.Operations;

/// <summary>The three Functions: timers and HTTP wiring only; the decisions are tested against the runners.</summary>
[TestClass]
public class FunctionsTests
{
    private static ResourceGroupInfo ActiveLab(string name) => Lab(name, Utc(Now.AddHours(1)));

    private static ResourceGroupInfo ExpiredLab(string name) => Lab(name, Utc(Now.AddMinutes(-30)));

    private static ReaperTimer Timer(Rig rig) => new(rig.Reaper(), NullLogger<ReaperTimer>.Instance);

    private static async Task SeedHeartbeatB(Rig rig) => await rig.Heartbeats.RecordAsync(GuardSettings.ReaperBName, rig.Time.Now.AddMinutes(-20));

    // ---- ReaperTimer: the hourly cost check (ruling R-C6) ----

    [TestMethod]
    public async Task ReaperTimer_HourlyCostCheck_At60Percent_DeletesLabs()
    {
        var rig = new Rig();
        await SeedHeartbeatB(rig);
        rig.Groups.With(ExpiredLab("rg-pe-lab-old"), ActiveLab("rg-pe-lab-new-1"), ActiveLab("rg-pe-lab-new-2"));
        rig.Costs.MonthToDate = Reading<decimal>.Of(6.00m);

        await Timer(rig).Run(new TimerInfo(), CancellationToken.None);

        Assert.IsEmpty(rig.Groups.Current, "labs-off deletes the expired lab AND the two that had not expired");
        Assert.AreEqual(0, rig.CoreApps.StopCalls, "60% stops labs, not the core apps");
        Assert.IsTrue(rig.Notifier.Sent.Any(s => s.Subject.Contains("EMERGENCY labs-off", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ReaperTimer_HourlyCostCheck_At80Percent_StopsCore()
    {
        var rig = new Rig();
        await SeedHeartbeatB(rig);
        rig.Groups.With(ActiveLab("rg-pe-lab-new"));
        rig.Costs.MonthToDate = Reading<decimal>.Of(8.00m);
        rig.CoreApps.Result = new CoreAppsResult(new[] { "api" }, Array.Empty<string>(), "Stopped 1 core app.");

        await Timer(rig).Run(new TimerInfo(), CancellationToken.None);

        Assert.IsEmpty(rig.Groups.Current);
        Assert.AreEqual(1, rig.CoreApps.StopCalls, "80% also stops the core apps");
        Assert.IsTrue(rig.Notifier.Sent.Any(s => s.Subject.Contains("EMERGENCY core-off", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ReaperTimer_CostDataUnavailable_StillReapsByTime()
    {
        var rig = new Rig();
        await SeedHeartbeatB(rig);
        rig.Groups.With(ExpiredLab("rg-pe-lab-old"), ActiveLab("rg-pe-lab-new"));
        rig.Costs.MonthToDate = Reading<decimal>.Unavailable("Cost Management has no cost rows yet");

        await Timer(rig).Run(new TimerInfo(), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-new" }, rig.Groups.Current.Select(g => g.Name).ToList(), "only the expired lab is gone");
        Assert.AreEqual(0, rig.CoreApps.StopCalls);
        Assert.IsTrue(rig.Notifier.Sent.Any(s => s.Subject.Contains("unavailable", StringComparison.OrdinalIgnoreCase)), "and it says so");
        var beat = (await rig.Heartbeats.ReadAllAsync()).Single(b => b.Name == GuardSettings.ReaperAName);
        Assert.AreEqual(Now, beat.LastRunUtc, "the heartbeat is recorded: the reaper did its job");
    }

    [TestMethod]
    public async Task ReaperTimer_CredentialFailure_IsReported_NoHeartbeat_AndDoesNotThrow()
    {
        var rig = new Rig();
        await SeedHeartbeatB(rig);
        rig.Groups.ListFailure = new Azure.RequestFailedException(403, Sensitive.AuthorizationFailedMessage());

        await Timer(rig).Run(new TimerInfo(), CancellationToken.None);

        Assert.IsNull((await rig.Heartbeats.ReadAllAsync()).Single(b => b.Name == GuardSettings.ReaperAName).LastRunUtc);
        Assert.AreEqual(1, rig.Notifier.Sent.Count);
        Sensitive.AssertClean(rig.Notifier.Sent[0].Subject + rig.Notifier.Sent[0].Text);
    }

    [TestMethod]
    public async Task ReaperTimer_UnexpectedException_FailsTheInvocation_Visibly()
    {
        var rig = new Rig();
        var buggy = new ReaperRunner(
            GuardSettings.ReaperAName, rig.Groups, rig.Heartbeats, rig.Alerts, rig.Emergency, null, rig.Time, new ThrowingLog());
        var timer = new ReaperTimer(buggy, NullLogger<ReaperTimer>.Instance);

        // Expected failures are reported by the runner and never thrown; an exception that still escapes is a bug and must fail the run.
        await Assert.ThrowsAsync<InvalidOperationException>(() => timer.Run(new TimerInfo(), CancellationToken.None));
    }

    // ---- the function metadata Task 4 and the owner rely on ----

    private static MethodInfo RunMethod(Type type) => type.GetMethod("Run")!;

    [TestMethod]
    public void Functions_HaveTheAgreedNamesAndSchedules()
    {
        Assert.AreEqual("ReaperTimer", RunMethod(typeof(ReaperTimer)).GetCustomAttribute<FunctionAttribute>()!.Name);
        Assert.AreEqual("EmergencyStop", RunMethod(typeof(EmergencyStop)).GetCustomAttribute<FunctionAttribute>()!.Name);
        Assert.AreEqual("DailySummaryTimer", RunMethod(typeof(DailySummaryTimer)).GetCustomAttribute<FunctionAttribute>()!.Name);

        var reaperTrigger = RunMethod(typeof(ReaperTimer)).GetParameters()[0].GetCustomAttribute<TimerTriggerAttribute>()!;
        var summaryTrigger = RunMethod(typeof(DailySummaryTimer)).GetParameters()[0].GetCustomAttribute<TimerTriggerAttribute>()!;
        Assert.AreEqual("0 */15 * * * *", reaperTrigger.Schedule);
        Assert.AreEqual("0 */15 * * * *", summaryTrigger.Schedule);
        Assert.IsFalse(reaperTrigger.RunOnStartup, "a cold start must not trigger an extra run");
    }

    [TestMethod]
    public void EmergencyStop_RequiresTheFunctionKey_AndPostOnly()
    {
        var trigger = RunMethod(typeof(EmergencyStop)).GetParameters()[0].GetCustomAttribute<HttpTriggerAttribute>()!;

        Assert.AreEqual(AuthorizationLevel.Function, trigger.AuthLevel);
        CollectionAssert.AreEqual(new[] { "post" }, trigger.Methods);
    }

    // ---- EmergencyStop over HTTP (fix round 1, I2: accepted at once, run on the host's token, request written down) ----

    private sealed class TestLifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource _stopping = new();

        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => _stopping.Token;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => _stopping.Cancel();
    }

    private static EmergencyStop Stop(Rig rig, IHostApplicationLifetime? lifetime = null) =>
        new(rig.Emergency, lifetime ?? new TestLifetime(), NullLogger<EmergencyStop>.Instance);

    private static async Task<HttpResponseData> Post(EmergencyStop stop, string body, string query = "")
    {
        var response = await stop.Run(FakeRequest.Post(body, query), CancellationToken.None);
        await stop.WaitForRunsAsync();
        return response;
    }

    [TestMethod]
    public async Task EmergencyStop_Labs_DeletesEveryLab_AndAnswers202()
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-a"), ExpiredLab("rg-pe-lab-b"));

        var response = await Post(Stop(rig), "{ \"level\": \"labs\" }");

        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode);
        Assert.IsEmpty(rig.Groups.Current);
        Assert.AreEqual(0, rig.CoreApps.StopCalls);
        var json = JsonDocument.Parse(((FakeResponse)response).Text());
        Assert.AreEqual("accepted", json.RootElement.GetProperty("status").GetString());
        Assert.AreEqual("labs", json.RootElement.GetProperty("level").GetString());
        Assert.AreEqual(0, (await rig.Requests.PendingAsync(rig.Time.Now)).Count, "finished, so the written-down request is cleared");
    }

    [TestMethod]
    public async Task EmergencyStop_Core_AlsoStopsCoreApps()
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-a"));

        var response = await Post(Stop(rig), "{\"level\":\"CORE\"}");

        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode);
        Assert.AreEqual(1, rig.CoreApps.StopCalls);
        Assert.IsEmpty(rig.Groups.Current);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task EmergencyStop_AnswersAtOnce_WhileTheStopIsStillRunning()
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-a"));
        var release = new TaskCompletionSource();
        rig.Groups.DeleteGate = release.Task;
        var stop = Stop(rig);

        var response = await stop.Run(FakeRequest.Post("{\"level\":\"labs\"}"), CancellationToken.None);

        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode, "the caller is answered long before a resource group is gone");
        Assert.AreEqual(1, rig.Groups.Current.Count, "the stop is still working");
        Assert.AreEqual(1, (await rig.Requests.PendingAsync(rig.Time.Now)).Count, "and the request is already written down");
        release.SetResult();
        await stop.WaitForRunsAsync();
        Assert.IsEmpty(rig.Groups.Current);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task EmergencyStop_DoesNotRunOnTheRequestsToken_ACallerWhoHangsUpDoesNotStopIt()
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-b"));
        var release = new TaskCompletionSource();
        rig.Groups.DeleteGate = release.Task;
        var stop = Stop(rig);
        using var request = new CancellationTokenSource();

        await stop.Run(FakeRequest.Post("{\"level\":\"labs\"}"), request.Token);
        request.Cancel(); // the client disconnected / the invocation was cancelled
        release.SetResult();
        await stop.WaitForRunsAsync();

        Assert.IsEmpty(rig.Groups.Current, "both labs were deleted anyway");
        Assert.AreEqual(1, rig.Notifier.Sent.Count);
        StringAssert.Contains(rig.Notifier.Sent[0].Subject, "deleted", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task EmergencyStop_HostShutsDownMidStop_IsReported_AndTheReaperFinishesTheJob()
    {
        var rig = new Rig();
        await rig.Heartbeats.RecordAsync(GuardSettings.ReaperBName, rig.Time.Now.AddMinutes(-20));
        rig.Groups.With(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-b"));
        var lifetime = new TestLifetime();
        rig.Groups.DeleteBehavior = _ =>
        {
            lifetime.StopApplication(); // the host starts shutting down during the first delete
            return null;
        };
        var stop = Stop(rig, lifetime);

        var response = await Post(stop, "{\"level\":\"labs\"}");

        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode);
        Assert.AreEqual(1, rig.Groups.Current.Count, "the second lab was not reached");
        Assert.IsTrue(rig.Notifier.Sent.Any(s => s.Subject.Contains("interrupted", StringComparison.OrdinalIgnoreCase)), "the owner is told");
        Assert.AreEqual(1, (await rig.Requests.PendingAsync(rig.Time.Now)).Count, "the request stays written down");

        rig.Groups.DeleteBehavior = null;
        rig.Time.Now = Now.AddMinutes(15);
        await rig.Heartbeats.RecordAsync(GuardSettings.ReaperBName, rig.Time.Now.AddMinutes(-5));
        await Timer(rig).Run(new TimerInfo(), CancellationToken.None);

        Assert.IsEmpty(rig.Groups.Current, "the next reaper run finished the stop");
        Assert.AreEqual(0, (await rig.Requests.PendingAsync(rig.Time.Now)).Count);
    }

    [TestMethod]
    public async Task EmergencyStop_LevelInTheUrl_IsUsed_WhenTheBodyIsAnAlertPayloadWithoutOne()
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-a"));
        var alertPayload = "{ \"schemaId\": \"azureMonitorCommonAlertSchema\", \"data\": { \"essentials\": { \"alertRule\": \"budget\" } } }";

        var response = await Post(Stop(rig), alertPayload, "?code=SECRET&level=core");

        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode);
        Assert.AreEqual(1, rig.CoreApps.StopCalls);
    }

    [TestMethod]
    public async Task EmergencyStop_BodyLevelWinsOverTheUrl()
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-a"));

        await Post(Stop(rig), "{\"level\":\"labs\"}", "?level=core");

        Assert.AreEqual(0, rig.CoreApps.StopCalls);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("{}")]
    [DataRow("not json")]
    [DataRow("{\"level\":\"everything\"}")]
    [DataRow("{\"level\":3}")]
    [DataRow("{\"level\":null}")]
    [DataRow("[\"labs\"]")]
    public async Task EmergencyStop_MissingOrUnknownLevel_Is400_AndDoesNothing(string body)
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-a"));

        var response = await Post(Stop(rig), body);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual(1, rig.Groups.Current.Count);
        Assert.AreEqual(0, rig.Groups.DeleteAttempts.Count);
        Assert.AreEqual(0, rig.CoreApps.StopCalls);
        Assert.AreEqual(0, rig.Notifier.Sent.Count);
        Assert.AreEqual(0, (await rig.Requests.PendingAsync(rig.Time.Now)).Count, "nothing is written down for a request that was refused");
    }

    [TestMethod]
    public async Task EmergencyStop_InvalidBodyLevel_IsNotRescuedByTheUrl()
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-a"));

        var response = await Post(Stop(rig), "{\"level\":\"everything\"}", "?level=labs");

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode, "a wrong value is refused, never guessed around");
        Assert.AreEqual(1, rig.Groups.Current.Count);
    }

    [TestMethod]
    public async Task EmergencyStop_HugeBody_IsTreatedAsNoLevel()
    {
        var rig = new Rig();

        var response = await Post(Stop(rig), "{\"level\":\"labs\",\"junk\":\"" + new string('x', 200_000) + "\"}");

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task EmergencyStop_TwiceConcurrently_OneRun()
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-b"));
        var release = new TaskCompletionSource();
        rig.Groups.DeleteGate = release.Task;
        var stop = Stop(rig);

        var first = await stop.Run(FakeRequest.Post("{\"level\":\"labs\"}"), CancellationToken.None);
        var second = await stop.Run(FakeRequest.Post("{\"level\":\"labs\"}"), CancellationToken.None);
        release.SetResult();
        await stop.WaitForRunsAsync();

        Assert.AreEqual(HttpStatusCode.Accepted, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.Accepted, second.StatusCode, "no exception, no error for the second caller");
        Assert.AreEqual(2, rig.Groups.DeleteAttempts.Count, "each lab was deleted by exactly one run");
        Assert.AreEqual(1, rig.Notifier.Sent.Count, "one email");
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task EmergencyStop_DeleteFailure_IsEmailed_AndTheRequestStaysSoTheReaperRetries()
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-locked"));
        rig.Groups.DeleteBehavior = _ => DeleteResult.Failed("scope locked " + Sensitive.Email, DeleteFailureKind.Conflict);

        var response = await Post(Stop(rig), "{\"level\":\"labs\"}");

        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode);
        var text = ((FakeResponse)response).Text();
        Assert.DoesNotContain("scope locked", text, StringComparison.Ordinal);
        Sensitive.AssertClean(text);
        Assert.IsTrue(rig.Notifier.Sent.Any(s => s.Subject.Contains("rg-pe-lab-locked", StringComparison.Ordinal)));
        Assert.AreEqual(1, (await rig.Requests.PendingAsync(rig.Time.Now)).Count);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task EmergencyStop_RequestCannotBeWrittenDown_StillRunsTheStop()
    {
        var rig = new Rig();
        rig.Groups.With(ActiveLab("rg-pe-lab-a"));
        var emergency = new EmergencyStopper(rig.Groups, rig.CoreApps, rig.Leases, new FailingRequestsOnWrite(), rig.Alerts, rig.Time, rig.Log);
        var stop = new EmergencyStop(emergency, new TestLifetime(), NullLogger<EmergencyStop>.Instance);

        var response = await Post(stop, "{\"level\":\"labs\"}");

        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode);
        Assert.IsEmpty(rig.Groups.Current, "the stop does not depend on the note");
    }

    private sealed class FailingRequestsOnWrite : IEmergencyRequests
    {
        public Task RequestAsync(EmergencyLevel level, DateTimeOffset requestedUtc, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("table down");

        public Task<IReadOnlyList<PendingEmergency>> PendingAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PendingEmergency>>(Array.Empty<PendingEmergency>());

        public Task CompleteAsync(EmergencyLevel level, DateTimeOffset coveredUpToUtc, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    [TestMethod]
    public void EmergencyStop_TryReadLevel_Rules()
    {
        Assert.IsTrue(EmergencyStop.TryReadLevel("{\"level\":\" Labs \"}", null, out var a, out _));
        Assert.AreEqual(EmergencyLevel.Labs, a);
        Assert.IsTrue(EmergencyStop.TryReadLevel(null, "?level=CORE", out var b, out _));
        Assert.AreEqual(EmergencyLevel.Core, b);
        Assert.IsFalse(EmergencyStop.TryReadLevel(null, null, out _, out var problem));
        Assert.IsFalse(string.IsNullOrWhiteSpace(problem));
    }

    // ---- DailySummaryTimer ----

    [TestMethod]
    public async Task DailySummaryTimer_SendsAtNz2000_AndNotAgainThatDay()
    {
        var rig = new Rig(NzLocal(2026, 12, 22, 19, 45));
        await rig.Heartbeats.RecordAsync(GuardSettings.ReaperAName, rig.Time.Now.AddMinutes(-3));
        await rig.Heartbeats.RecordAsync(GuardSettings.ReaperBName, rig.Time.Now.AddMinutes(-30));
        var timer = new DailySummaryTimer(rig.Summary(), NullLogger<DailySummaryTimer>.Instance);

        foreach (var minute in new[] { 0, 15, 30, 45, 60, 75 })
        {
            rig.Time.Now = NzLocal(2026, 12, 22, 19, 45).AddMinutes(minute);
            await timer.Run(new TimerInfo(), CancellationToken.None);
        }

        Assert.AreEqual(1, rig.Notifier.Sent.Count);
    }

    // ---- fakes ----

    private sealed class ThrowingLog : IGuardLog
    {
        public void Info(string message) => throw new InvalidOperationException("log sink broke");

        public void Warning(string message) => throw new InvalidOperationException("log sink broke");

        public void Error(string message) => throw new InvalidOperationException("log sink broke");
    }

    private sealed class FakeRequest : HttpRequestData
    {
        private FakeRequest(FunctionContext context, string body, Uri url)
            : base(context)
        {
            Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
            Url = url;
        }

        public override Stream Body { get; }

        public override HttpHeadersCollection Headers { get; } = new();

        public override IReadOnlyCollection<IHttpCookie> Cookies { get; } = Array.Empty<IHttpCookie>();

        public override Uri Url { get; }

        public override IEnumerable<ClaimsIdentity> Identities { get; } = Array.Empty<ClaimsIdentity>();

        public override string Method => "POST";

        public static FakeRequest Post(string body, string query = "") =>
            new(Substitute.For<FunctionContext>(), body, new Uri("https://guard.example.net/api/EmergencyStop" + query));

        public override HttpResponseData CreateResponse() => new FakeResponse(FunctionContext);
    }

    private sealed class FakeResponse : HttpResponseData
    {
        public FakeResponse(FunctionContext context)
            : base(context)
        {
            StatusCode = HttpStatusCode.OK;
            Headers = new HttpHeadersCollection();
            Body = new MemoryStream();
        }

        public override HttpStatusCode StatusCode { get; set; }

        public override HttpHeadersCollection Headers { get; set; }

        public override Stream Body { get; set; }

        public override HttpCookies Cookies => throw new NotSupportedException();

        public string Text()
        {
            Body.Position = 0;
            return new StreamReader(Body, Encoding.UTF8).ReadToEnd();
        }
    }
}
