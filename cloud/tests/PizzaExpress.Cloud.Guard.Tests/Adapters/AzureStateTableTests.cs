using System.Diagnostics.CodeAnalysis;
using Azure;
using Azure.Core;
using Azure.Data.Tables;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

/// <summary>
/// The mapping layer between Azure Table storage and the guard's rules (fix round 1, M1). A substituted <see cref="TableClient"/> stands in
/// for Azure, so what Azure's answers MEAN (created, already exists, changed, no ETag) is tested without a network.
/// The emergency stop rests on this: "lease held by someone else" must never be read from a response that merely lacks a header.
/// </summary>
[TestClass]
public class AzureStateTableTests
{
    private sealed class FakeResponse : Response
    {
        private readonly Dictionary<string, string> _headers = new(StringComparer.OrdinalIgnoreCase);

        public FakeResponse(int status, string? eTag)
        {
            Status = status;
            if (eTag is not null)
            {
                _headers["ETag"] = eTag;
            }
        }

        public override int Status { get; }

        public override string ReasonPhrase => string.Empty;

        public override Stream? ContentStream { get; set; }

        public override string ClientRequestId { get; set; } = string.Empty;

        public override void Dispose()
        {
        }

        protected override bool TryGetHeader(string name, [NotNullWhen(true)] out string? value) => _headers.TryGetValue(name, out value);

        protected override bool TryGetHeaderValues(string name, [NotNullWhen(true)] out IEnumerable<string>? values)
        {
            var found = _headers.TryGetValue(name, out var single);
            values = found ? new[] { single! } : null;
            return found;
        }

        protected override bool ContainsHeader(string name) => _headers.ContainsKey(name);

        protected override IEnumerable<HttpHeader> EnumerateHeaders() => _headers.Select(h => new HttpHeader(h.Key, h.Value));
    }

    private sealed class FakeNullable : NullableResponse<TableEntity>
    {
        private readonly TableEntity? _entity;

        public FakeNullable(TableEntity? entity) => _entity = entity;

        public override bool HasValue => _entity is not null;

        public override TableEntity? Value => _entity;

        public override Response GetRawResponse() => new FakeResponse(_entity is null ? 404 : 200, null);
    }

    private static (AzureStateTable Table, TableClient Client) Make()
    {
        var client = Substitute.For<TableClient>();
        return (new AzureStateTable(client), client);
    }

    private static StateRow Row() =>
        new("lease", "emergency-stop", new Dictionary<string, string> { ["holder"] = "h", ["expiresUtc"] = "x" });

    // ---- TryAdd ----

    [TestMethod]
    public async Task TryAdd_Created_ReturnsTheETagAzureSent()
    {
        var (table, client) = Make();
        client.AddEntityAsync(Arg.Any<TableEntity>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Response>(new FakeResponse(204, "W/\"tag-1\"")));

        Assert.AreEqual("W/\"tag-1\"", await table.TryAddAsync(Row(), CancellationToken.None));
    }

    [TestMethod]
    public async Task TryAdd_CreatedButNoETag_IsAnError_NotReadAsHeldBySomeoneElse()
    {
        var (table, client) = Make();
        client.AddEntityAsync(Arg.Any<TableEntity>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Response>(new FakeResponse(204, null)));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => table.TryAddAsync(Row(), CancellationToken.None));
        StringAssert.Contains(ex.Message, "ETag", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task TryAdd_AlreadyExists409_IsNull()
    {
        var (table, client) = Make();
        client.AddEntityAsync(Arg.Any<TableEntity>(), Arg.Any<CancellationToken>()).ThrowsAsync(new RequestFailedException(409, "EntityAlreadyExists"));

        Assert.IsNull(await table.TryAddAsync(Row(), CancellationToken.None));
    }

    [TestMethod]
    public async Task TryAdd_OtherFailures_Propagate_NeverNull()
    {
        var (table, client) = Make();
        client.AddEntityAsync(Arg.Any<TableEntity>(), Arg.Any<CancellationToken>()).ThrowsAsync(new RequestFailedException(403, "AuthorizationFailure"));

        await Assert.ThrowsAsync<RequestFailedException>(() => table.TryAddAsync(Row(), CancellationToken.None));
    }

    // ---- TryReplace ----

    [TestMethod]
    public async Task TryReplace_Replaced_ReturnsTheNewETag()
    {
        var (table, client) = Make();
        client.UpdateEntityAsync(Arg.Any<TableEntity>(), new ETag("old"), TableUpdateMode.Replace, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Response>(new FakeResponse(204, "W/\"tag-2\"")));

        Assert.AreEqual("W/\"tag-2\"", await table.TryReplaceAsync(Row(), "old", CancellationToken.None));
    }

    [TestMethod]
    public async Task TryReplace_ReplacedButNoETag_IsAnError()
    {
        var (table, client) = Make();
        client.UpdateEntityAsync(Arg.Any<TableEntity>(), Arg.Any<ETag>(), TableUpdateMode.Replace, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Response>(new FakeResponse(204, null)));

        await Assert.ThrowsAsync<InvalidOperationException>(() => table.TryReplaceAsync(Row(), "old", CancellationToken.None));
    }

    [TestMethod]
    public async Task TryReplace_ChangedOrGone_IsNull_ButOtherFailuresPropagate()
    {
        foreach (var status in new[] { 412, 404 })
        {
            var (table, client) = Make();
            client.UpdateEntityAsync(Arg.Any<TableEntity>(), Arg.Any<ETag>(), TableUpdateMode.Replace, Arg.Any<CancellationToken>())
                .ThrowsAsync(new RequestFailedException(status, "changed"));

            Assert.IsNull(await table.TryReplaceAsync(Row(), "old", CancellationToken.None), $"status {status}");
        }

        var (failing, failingClient) = Make();
        failingClient.UpdateEntityAsync(Arg.Any<TableEntity>(), Arg.Any<ETag>(), TableUpdateMode.Replace, Arg.Any<CancellationToken>())
            .ThrowsAsync(new RequestFailedException(503, "unavailable"));
        await Assert.ThrowsAsync<RequestFailedException>(() => failing.TryReplaceAsync(Row(), "old", CancellationToken.None));
    }

    // ---- TryDelete ----

    [TestMethod]
    public async Task TryDelete_Deleted_IsTrue()
    {
        var (table, client) = Make();
        client.DeleteEntityAsync("lease", "emergency-stop", new ETag("tag"), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Response>(new FakeResponse(204, null)));

        Assert.IsTrue(await table.TryDeleteAsync("lease", "emergency-stop", "tag", CancellationToken.None));
    }

    [TestMethod]
    public async Task TryDelete_ChangedOrGone_IsFalse_ButOtherFailuresPropagate()
    {
        foreach (var status in new[] { 412, 404 })
        {
            var (table, client) = Make();
            client.DeleteEntityAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ETag>(), Arg.Any<CancellationToken>()).ThrowsAsync(new RequestFailedException(status, "x"));

            Assert.IsFalse(await table.TryDeleteAsync("lease", "emergency-stop", "tag", CancellationToken.None), $"status {status}");
        }

        var (failing, failingClient) = Make();
        failingClient.DeleteEntityAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ETag>(), Arg.Any<CancellationToken>()).ThrowsAsync(new RequestFailedException(500, "x"));
        await Assert.ThrowsAsync<RequestFailedException>(() => failing.TryDeleteAsync("lease", "emergency-stop", "tag", CancellationToken.None));
    }

    // ---- Get ----

    [TestMethod]
    public async Task Get_Found_MapsTextValuesAndETag_NotTheKeys()
    {
        var (table, client) = Make();
        var entity = new TableEntity("lease", "emergency-stop") { ["holder"] = "h1", ["number"] = 5 };
        entity.ETag = new ETag("W/\"tag-9\"");
        client.GetEntityIfExistsAsync<TableEntity>("lease", "emergency-stop", Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<NullableResponse<TableEntity>>(new FakeNullable(entity)));

        var row = await table.GetAsync("lease", "emergency-stop", CancellationToken.None);

        Assert.IsNotNull(row);
        Assert.AreEqual("W/\"tag-9\"", row.ETag);
        Assert.AreEqual("h1", row.Values["holder"]);
        Assert.IsFalse(row.Values.ContainsKey("PartitionKey"));
        Assert.IsFalse(row.Values.ContainsKey("number"), "only text values are guard state");
    }

    [TestMethod]
    public async Task Get_Missing_IsNull()
    {
        var (table, client) = Make();
        client.GetEntityIfExistsAsync<TableEntity>("lease", "x", Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<NullableResponse<TableEntity>>(new FakeNullable(null)));

        Assert.IsNull(await table.GetAsync("lease", "x", CancellationToken.None));
    }

    // ---- the lease on top of the real mapping (the emergency-stop path) ----

    [TestMethod]
    public async Task Lease_WhenTheInsertReturnsNoETag_Throws_SoTheEmergencyStopIsNotSilentlySkipped()
    {
        var (table, client) = Make();
        client.GetEntityIfExistsAsync<TableEntity>(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<NullableResponse<TableEntity>>(new FakeNullable(null)));
        client.AddEntityAsync(Arg.Any<TableEntity>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Response>(new FakeResponse(204, null)));
        var leases = new Leases(table, new FakeTime(TestData.Now));

        // null would mean "someone else holds the lease, skip": that is not what happened, so the caller must see an error instead.
        await Assert.ThrowsAsync<InvalidOperationException>(() => leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10)));
    }

    [TestMethod]
    public async Task Lease_WhenTheInsertConflicts_IsNull_HeldBySomeoneElse()
    {
        var (table, client) = Make();
        client.GetEntityIfExistsAsync<TableEntity>(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<NullableResponse<TableEntity>>(new FakeNullable(null)));
        client.AddEntityAsync(Arg.Any<TableEntity>(), Arg.Any<CancellationToken>()).ThrowsAsync(new RequestFailedException(409, "EntityAlreadyExists"));
        var leases = new Leases(table, new FakeTime(TestData.Now));

        Assert.IsNull(await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10)));
    }

    [TestMethod]
    public void Constructor_NullClient_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new AzureStateTable(null!));
}
