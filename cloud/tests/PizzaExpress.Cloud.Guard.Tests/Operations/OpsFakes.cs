using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Operations;

internal sealed class ListLog : IGuardLog
{
    private readonly List<string> _lines = new();

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_lines)
            {
                return _lines.ToList();
            }
        }
    }

    public void Info(string message) => Add("INFO " + message);

    public void Warning(string message) => Add("WARN " + message);

    public void Error(string message) => Add("ERROR " + message);

    public bool Contains(string text) => Lines.Any(l => l.Contains(text, StringComparison.Ordinal));

    private void Add(string line)
    {
        lock (_lines)
        {
            _lines.Add(line);
        }
    }
}

/// <summary>Records every message; can be told to fail like a broken email service.</summary>
internal sealed class RecordingNotifier : INotifier
{
    private readonly List<(string Subject, string Text)> _sent = new();

    public bool Fail { get; set; }

    public string Channel { get; set; } = "Recording";

    public IReadOnlyList<(string Subject, string Text)> Sent
    {
        get
        {
            lock (_sent)
            {
                return _sent.ToList();
            }
        }
    }

    public Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default)
    {
        if (Fail)
        {
            return Task.FromResult(new NotifyResult(false, null, new[] { Channel + ": it is broken" }));
        }

        lock (_sent)
        {
            _sent.Add((subject, text));
        }

        return Task.FromResult(new NotifyResult(true, Channel, Array.Empty<string>()));
    }
}

/// <summary>A scripted resource group service: a list of groups, deletes that succeed unless told otherwise, and a record of every call.</summary>
internal sealed class FakeGroups : IResourceGroups
{
    private readonly object _gate = new();
    private readonly List<ResourceGroupInfo> _groups = new();
    private readonly List<string> _attempts = new();
    private readonly List<(string Name, DateTimeOffset Expires)> _created = new();

    public Exception? ListFailure { get; set; }

    public int ListCalls { get; private set; }

    /// <summary>Decides a delete; return null for the default (the group is removed and the delete succeeds).</summary>
    public Func<string, DeleteResult?>? DeleteBehavior { get; set; }

    /// <summary>When set, every delete waits here first (to keep two runs overlapping).</summary>
    public Task? DeleteGate { get; set; }

    public IReadOnlyList<string> DeleteAttempts
    {
        get
        {
            lock (_gate)
            {
                return _attempts.ToList();
            }
        }
    }

    public IReadOnlyList<(string Name, DateTimeOffset Expires)> Created
    {
        get
        {
            lock (_gate)
            {
                return _created.ToList();
            }
        }
    }

    public IReadOnlyList<ResourceGroupInfo> Current
    {
        get
        {
            lock (_gate)
            {
                return _groups.ToList();
            }
        }
    }

    public FakeGroups With(params ResourceGroupInfo[] groups)
    {
        lock (_gate)
        {
            _groups.AddRange(groups);
        }

        return this;
    }

    public Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            ListCalls++;
            return ListFailure is not null ? throw ListFailure : Task.FromResult<IReadOnlyList<ResourceGroupInfo>>(_groups.ToList());
        }
    }

    public async Task<DeleteResult> DeleteAsync(string name, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _attempts.Add(name);
        }

        if (DeleteGate is not null)
        {
            await DeleteGate;
        }

        var scripted = DeleteBehavior?.Invoke(name);
        if (scripted is not null)
        {
            return scripted;
        }

        lock (_gate)
        {
            _groups.RemoveAll(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        return DeleteResult.Success;
    }

    public Task<ResourceGroupInfo> CreateLabAsync(string name, DateTimeOffset expiresUtc, CancellationToken cancellationToken = default)
    {
        var info = new ResourceGroupInfo(
            name,
            new Dictionary<string, string>
            {
                ["project"] = "pizza-express",
                ["tier"] = "lab",
                ["expires"] = LabRules.FormatExpires(expiresUtc),
            },
            "Succeeded");
        lock (_gate)
        {
            _created.Add((name, expiresUtc));
            _groups.Add(info);
        }

        return Task.FromResult(info);
    }
}

internal sealed class FakeCosts : ICostQuery
{
    public Reading<decimal> MonthToDate { get; set; } = Reading<decimal>.Of(1.00m);

    public Reading<decimal> LabSpend { get; set; } = Reading<decimal>.Of(0m);

    public Reading<IReadOnlyDictionary<string, decimal>> GroupCosts { get; set; } =
        Reading<IReadOnlyDictionary<string, decimal>>.Of(new Dictionary<string, decimal>());

    public Reading<IReadOnlyList<CostItem>> Top { get; set; } = Reading<IReadOnlyList<CostItem>>.Of(Array.Empty<CostItem>());

    public Reading<IReadOnlyList<ForeignGroup>> Foreign { get; set; } = Reading<IReadOnlyList<ForeignGroup>>.Of(Array.Empty<ForeignGroup>());

    public Exception? Failure { get; set; }

    public int MonthToDateCalls { get; private set; }

    public Task<Reading<decimal>> MonthToDateNzdAsync(CancellationToken cancellationToken = default)
    {
        MonthToDateCalls++;
        return Failure is not null ? throw Failure : Task.FromResult(MonthToDate);
    }

    public Task<Reading<decimal>> LabSpendThisMonthNzdAsync(CancellationToken cancellationToken = default) =>
        Failure is not null ? throw Failure : Task.FromResult(LabSpend);

    public Task<Reading<IReadOnlyList<ForeignGroup>>> NonProjectGroupCostsAsync(CancellationToken cancellationToken = default) =>
        Failure is not null ? throw Failure : Task.FromResult(Foreign);

    public Task<Reading<IReadOnlyDictionary<string, decimal>>> GroupCostsThisMonthNzdAsync(CancellationToken cancellationToken = default) =>
        Failure is not null ? throw Failure : Task.FromResult(GroupCosts);

    public Task<Reading<IReadOnlyList<CostItem>>> TopCostItemsAsync(int count, CancellationToken cancellationToken = default) =>
        Failure is not null ? throw Failure : Task.FromResult(Top);
}

internal sealed class FakeCoreApps : ICoreApps
{
    public int StopCalls { get; private set; }

    public CoreAppsResult Result { get; set; } = new(Array.Empty<string>(), Array.Empty<string>(), "No core apps exist yet.");

    public Exception? Failure { get; set; }

    public Task<CoreAppsResult> StopAsync(CancellationToken cancellationToken = default)
    {
        StopCalls++;
        return Failure is not null ? throw Failure : Task.FromResult(Result);
    }
}

internal sealed class FakeDefender : IDefenderPlans
{
    public Reading<IReadOnlyList<string>> Plans { get; set; } = Reading<IReadOnlyList<string>>.Of(Array.Empty<string>());

    public Task<Reading<IReadOnlyList<string>>> PaidPlansOnAsync(CancellationToken cancellationToken = default) => Task.FromResult(Plans);
}

internal sealed class FakeAlertRules : IAlertRuleCounter
{
    public Reading<int> Count { get; set; } = Reading<int>.Of(3);

    public Task<Reading<int>> CountAsync(CancellationToken cancellationToken = default) => Task.FromResult(Count);
}

/// <summary>Everything a host needs, wired to fakes and an in-memory state table, with a movable clock.</summary>
internal sealed class Rig
{
    public Rig(DateTimeOffset? now = null)
    {
        Time = new FakeTime(now ?? TestData.Now);
        Table = new InMemoryStateTable();
        Gate = new AlertGate(Table, Time);
        Heartbeats = new Heartbeats(Table);
        Leases = new Leases(Table, Time);
        Alerts = new AlertCenter(Notifier, Gate, Log);
        Requests = new EmergencyRequests(Table);
        Emergency = new EmergencyStopper(Groups, CoreApps, Leases, Requests, Alerts, Time, Log);
        Schedule = new CostCheckSchedule(Table);
    }

    public FakeTime Time { get; }

    public InMemoryStateTable Table { get; }

    public AlertGate Gate { get; }

    public Heartbeats Heartbeats { get; }

    public Leases Leases { get; }

    public ListLog Log { get; } = new();

    public RecordingNotifier Notifier { get; } = new();

    public FakeGroups Groups { get; } = new();

    public FakeCosts Costs { get; } = new();

    public FakeCoreApps CoreApps { get; } = new();

    public AlertCenter Alerts { get; }

    public EmergencyRequests Requests { get; }

    public EmergencyStopper Emergency { get; }

    public CostCheckSchedule Schedule { get; }

    public ReaperRunner Reaper(string name = GuardSettings.ReaperAName) =>
        new(name, Groups, Heartbeats, Alerts, Emergency, new CostWatch(Costs, Schedule, Emergency, Alerts, Time, Log, name), Time, Log);

    public DailySummaryRunner Summary(
        FakeDefender? defender = null, FakeAlertRules? rules = null, ISummaryLog? summaryLog = null) =>
        new(
            Groups,
            Costs,
            defender ?? new FakeDefender(),
            rules ?? new FakeAlertRules(),
            Heartbeats,
            summaryLog ?? new SummaryLog(Table),
            Notifier,
            Time,
            Log);
}
