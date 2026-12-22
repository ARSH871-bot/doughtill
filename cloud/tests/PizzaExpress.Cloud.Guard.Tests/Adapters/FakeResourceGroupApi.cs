using Azure;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

/// <summary>A scripted stand-in for Azure's resource group calls. It records every call and can be told to fail.</summary>
internal sealed class FakeResourceGroupApi : IResourceGroupApi
{
    public Dictionary<string, ResourceGroupInfo> Groups { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Called for each BeginDelete; throw to simulate a failure. The default removes the group when it was called enough times.</summary>
    public Func<int, Exception?> BeginDeleteFailure { get; set; } = _ => null;

    /// <summary>Called for each Get with the call number; return an exception to throw, or null to answer normally.</summary>
    public Func<int, Exception?> GetFailure { get; set; } = _ => null;

    /// <summary>How many Get calls still see the group (as Deleting) after a successful BeginDelete before it disappears.</summary>
    public int GetsUntilGone { get; set; } = 1;

    /// <summary>When true the group never disappears (a delete that Azure accepts but cannot finish).</summary>
    public bool NeverGoes { get; set; }

    /// <summary>The state the group reports while it is being deleted.</summary>
    public string StateWhileDeleting { get; set; } = "Deleting";

    public int ListCalls { get; private set; }

    public int GetCalls { get; private set; }

    public int BeginDeleteCalls { get; private set; }

    public List<(string Name, string Location, IReadOnlyDictionary<string, string> Tags)> Created { get; } = new();

    public List<string> CallLog { get; } = new();

    private readonly Dictionary<string, int> _getsSinceDelete = new(StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken)
    {
        ListCalls++;
        CallLog.Add("list");
        return Task.FromResult<IReadOnlyList<ResourceGroupInfo>>(Groups.Values.ToList());
    }

    public Task<ResourceGroupInfo?> GetAsync(string name, CancellationToken cancellationToken)
    {
        GetCalls++;
        CallLog.Add("get " + name);
        var failure = GetFailure(GetCalls);
        if (failure is not null)
        {
            throw failure;
        }

        if (!Groups.TryGetValue(name, out var group))
        {
            return Task.FromResult<ResourceGroupInfo?>(null);
        }

        if (_getsSinceDelete.TryGetValue(name, out var seen))
        {
            _getsSinceDelete[name] = seen + 1;
            if (!NeverGoes && seen + 1 > GetsUntilGone)
            {
                Groups.Remove(name);
                return Task.FromResult<ResourceGroupInfo?>(null);
            }

            return Task.FromResult<ResourceGroupInfo?>(group with { ProvisioningState = StateWhileDeleting });
        }

        return Task.FromResult<ResourceGroupInfo?>(group);
    }

    public Task BeginDeleteAsync(string name, CancellationToken cancellationToken)
    {
        BeginDeleteCalls++;
        CallLog.Add("delete " + name);
        var failure = BeginDeleteFailure(BeginDeleteCalls);
        if (failure is not null)
        {
            throw failure;
        }

        _getsSinceDelete[name] = 0;
        return Task.CompletedTask;
    }

    public Task<ResourceGroupInfo> CreateOrUpdateAsync(
        string name, string location, IReadOnlyDictionary<string, string> tags, CancellationToken cancellationToken)
    {
        CallLog.Add("create " + name);
        Created.Add((name, location, new Dictionary<string, string>(tags, StringComparer.Ordinal)));
        var info = new ResourceGroupInfo(name, new Dictionary<string, string>(tags, StringComparer.Ordinal), "Succeeded");
        Groups[name] = info;
        return Task.FromResult(info);
    }

    public static RequestFailedException Throttled() => new(429, "Too Many Requests");

    public static RequestFailedException Locked() =>
        new(409, "The scope is locked and cannot be deleted.", "ScopeLocked", innerException: null);
}

internal sealed class FakeTime : TimeProvider
{
    public FakeTime(DateTimeOffset now) => Now = now;

    public DateTimeOffset Now { get; set; }

    public override DateTimeOffset GetUtcNow() => Now;
}
