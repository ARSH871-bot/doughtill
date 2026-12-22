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

    private static RequestFailedException Failure(int status, string? errorCode) => new(status, "from the table service", errorCode, innerException: null);

    [TestMethod]
    public async Task TryAdd_EntityAlreadyExists409_IsNull()
    {
        var (table, client) = Make();
        client.AddEntityAsync(Arg.Any<TableEntity>(), Arg.Any<CancellationToken>()).ThrowsAsync(Failure(409, "EntityAlreadyExists"));

        Assert.IsNull(await table.TryAddAsync(Row(), CancellationToken.None));
    }

    [TestMethod]
    public async Task TryAdd_ConflictThatIsNotTheRowExisting_Throws_NeverReadAsHeld()
    {
        // 409 TableBeingDeleted (and an unlabelled 409 / a missing table) says nothing about another run holding the lease.
        foreach (var (status, code) in new (int, string?)[] { (409, "TableBeingDeleted"), (409, "TableAlreadyExists"), (409, null), (409, ""), (404, "TableNotFound"), (404, "ResourceNotFound") })
        {
            var (table, client) = Make();
            client.AddEntityAsync(Arg.Any<TableEntity>(), Arg.Any<CancellationToken>()).ThrowsAsync(Failure(status, code));

            var ex = await Assert.ThrowsAsync<RequestFailedException>(() => table.TryAddAsync(Row(), CancellationToken.None), $"{status} {code}");
            Assert.AreEqual(status, ex.Status);
        }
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
    public async Task TryReplace_LostRace_IsNull()
    {
        // 412 is "the ETag no longer matches" whatever the code says; 404 EntityNotFound is the row deleted between our read and our write.
        foreach (var (status, code) in new (int, string?)[] { (412, "UpdateConditionNotSatisfied"), (412, null), (404, "EntityNotFound") })
        {
            var (table, client) = Make();
            client.UpdateEntityAsync(Arg.Any<TableEntity>(), Arg.Any<ETag>(), TableUpdateMode.Replace, Arg.Any<CancellationToken>())
                .ThrowsAsync(Failure(status, code));

            Assert.IsNull(await table.TryReplaceAsync(Row(), "old", CancellationToken.None), $"{status} {code}");
        }
    }

    [TestMethod]
    public async Task TryReplace_AnythingElse_Throws_NeverReadAsHeld()
    {
        // A missing table, a table being deleted, a generic "resource not found", an unlabelled 404, throttling and permission errors.
        foreach (var (status, code) in new (int, string?)[]
        {
            (404, "TableNotFound"), (404, "ResourceNotFound"), (404, null), (409, "TableBeingDeleted"), (409, "EntityAlreadyExists"),
            (503, "ServerBusy"), (403, "AuthorizationFailure"),
        })
        {
            var (table, client) = Make();
            client.UpdateEntityAsync(Arg.Any<TableEntity>(), Arg.Any<ETag>(), TableUpdateMode.Replace, Arg.Any<CancellationToken>())
                .ThrowsAsync(Failure(status, code));

            var ex = await Assert.ThrowsAsync<RequestFailedException>(() => table.TryReplaceAsync(Row(), "old", CancellationToken.None), $"{status} {code}");
            Assert.AreEqual(status, ex.Status);
        }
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
    public async Task TryDelete_ChangedOrRowGone_IsFalse()
    {
        // 412: somebody else's newer lease. 404 on the ROW (EntityNotFound / ResourceNotFound): already gone, which is what a release wants.
        foreach (var (status, code) in new (int, string?)[] { (412, "UpdateConditionNotSatisfied"), (412, null), (404, "EntityNotFound"), (404, "ResourceNotFound") })
        {
            var (table, client) = Make();
            client.DeleteEntityAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ETag>(), Arg.Any<CancellationToken>()).ThrowsAsync(Failure(status, code));

            Assert.IsFalse(await table.TryDeleteAsync("lease", "emergency-stop", "tag", CancellationToken.None), $"{status} {code}");
        }
    }

    [TestMethod]
    public async Task TryDelete_MissingTableOrOtherFailure_Throws()
    {
        foreach (var (status, code) in new (int, string?)[] { (404, "TableNotFound"), (404, null), (409, "TableBeingDeleted"), (500, "InternalError") })
        {
            var (table, client) = Make();
            client.DeleteEntityAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ETag>(), Arg.Any<CancellationToken>()).ThrowsAsync(Failure(status, code));

            await Assert.ThrowsAsync<RequestFailedException>(() => table.TryDeleteAsync("lease", "emergency-stop", "tag", CancellationToken.None), $"{status} {code}");
        }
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
    public async Task Lease_WhenTheInsertLosesTheRace_IsNull_HeldBySomeoneElse()
    {
        var (table, client) = Make();
        NoLeaseRow(client);
        client.AddEntityAsync(Arg.Any<TableEntity>(), Arg.Any<CancellationToken>()).ThrowsAsync(Failure(409, "EntityAlreadyExists"));
        var leases = new Leases(table, new FakeTime(TestData.Now));

        Assert.IsNull(await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10)));
    }

    [TestMethod]
    public async Task Lease_WhenTheLeasesTableIsMissingOrBeingDeleted_Throws_SoTheEmergencyStopStillRuns()
    {
        foreach (var (status, code) in new (int, string?)[] { (404, "TableNotFound"), (404, "ResourceNotFound"), (409, "TableBeingDeleted") })
        {
            var (table, client) = Make();
            NoLeaseRow(client);
            client.AddEntityAsync(Arg.Any<TableEntity>(), Arg.Any<CancellationToken>()).ThrowsAsync(Failure(status, code));
            var leases = new Leases(table, new FakeTime(TestData.Now));

            // null would read as "another run holds the lease, skip the stop": here nothing holds anything.
            await Assert.ThrowsAsync<RequestFailedException>(() => leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10)), $"{status} {code}");
        }
    }

    [TestMethod]
    public async Task Lease_TakeOverOfAnExpiredLease_LostRaceIsNull_ButAMissingTableThrows()
    {
        var expired = new TableEntity("lease", "emergency-stop")
        {
            ["holder"] = "old",
            ["expiresUtc"] = TestData.Now.AddMinutes(-5).ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture),
        };
        expired.ETag = new ETag("W/\"old\"");

        var (raced, racedClient) = Make();
        racedClient.GetEntityIfExistsAsync<TableEntity>(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<NullableResponse<TableEntity>>(new FakeNullable(expired)));
        racedClient.UpdateEntityAsync(Arg.Any<TableEntity>(), Arg.Any<ETag>(), TableUpdateMode.Replace, Arg.Any<CancellationToken>())
            .ThrowsAsync(Failure(412, "UpdateConditionNotSatisfied"));
        Assert.IsNull(await new Leases(raced, new FakeTime(TestData.Now)).TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10)));

        var (missing, missingClient) = Make();
        missingClient.GetEntityIfExistsAsync<TableEntity>(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<NullableResponse<TableEntity>>(new FakeNullable(expired)));
        missingClient.UpdateEntityAsync(Arg.Any<TableEntity>(), Arg.Any<ETag>(), TableUpdateMode.Replace, Arg.Any<CancellationToken>())
            .ThrowsAsync(Failure(404, "TableNotFound"));
        await Assert.ThrowsAsync<RequestFailedException>(
            () => new Leases(missing, new FakeTime(TestData.Now)).TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10)));
    }

    private static void NoLeaseRow(TableClient client) =>
        client.GetEntityIfExistsAsync<TableEntity>(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<NullableResponse<TableEntity>>(new FakeNullable(null)));

    [TestMethod]
    public void Constructor_NullClient_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new AzureStateTable(null!));
}
