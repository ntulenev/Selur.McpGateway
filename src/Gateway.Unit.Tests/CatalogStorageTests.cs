using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class CatalogStorageTests
{
    [Fact]
    public void DiscoveryRoundTripsTheSecretAndPreservesToolsWithUnchangedSchemas()
    {
        var catalog = Catalog();
        var connect = _storage.ExpectTransaction();
        connect.Rows("SELECT binding", new { binding = DBNull.Value });
        connect.Rows("FROM tools");
        connect.Revision(8);
        catalog.Save(_case.Service, new("service-key"), [_case.Tool], false);
        var secret = Assert.Single(connect.Writes, w => w.Sql.Contains("INTO secrets"));
        var protectedKey = Assert.IsType<string>(secret.Values[1]);
        Assert.NotEqual("service-key", protectedKey);
        connect.Verify(true);

        var read = _storage.ExpectTransaction();
        read.Rows("protected_key", new { protectedKey });
        Assert.Equal("service-key", catalog.Get(_case.Service).Value);
        Assert.Equal(new object?[] { "jira", _case.Service.Endpoint.Address.AbsoluteUri, null }, read.Queries[0].Values);
        read.Verify();
        var missing = _storage.ExpectTransaction();
        missing.Rows("protected_key");
        Assert.Throws<ServiceException>(() => catalog.Get(_case.Service));
        missing.Verify();

        var refresh = _storage.ExpectTransaction();
        refresh.Revision(8);
        refresh.Rows("SELECT binding", new { binding = DBNull.Value });
        refresh.Rows("FROM tools", new { name = "move", schema = _case.Tool.Schema },
            new { name = "removed", schema = "{}" });
        refresh.Revision(9);
        catalog.Save(_case.Service with { Revision = 8 }, new("rotated-key"), [_case.Tool], true);
        var deleted = Assert.Single(refresh.Writes, w => w.Sql.Contains("DELETE FROM tools"));
        Assert.Equal(new object?[] { "jira", "removed" }, deleted.Values);
        refresh.Verify(true);
    }

    [Fact]
    public void ImportedWritesReplaceBindingsAndRequireReviewWithoutChangingTransportOnRefresh()
    {
        var catalog = Catalog();
        var service = _case.Service with { Binding = new("move", "/items/{id}", "id", ["status"], "{}", 24) };
        var connect = _storage.ExpectTransaction();
        connect.Rows("SELECT binding", new { binding = DBNull.Value });
        connect.Rows("FROM tools");
        connect.Revision(8);
        catalog.Save(service, new("service-key"), [service.Binding.Definition(service.Id)], false);
        Assert.Contains(connect.Writes, w => w.Sql.Contains("binding_id="));
        Assert.Contains(connect.Writes, w => w.Sql.Contains("SET review=1"));
        connect.Verify(true);
        var refresh = _storage.ExpectTransaction();
        refresh.Revision();
        refresh.Rows("SELECT binding", new { binding = JsonSerializer.Serialize(service.Binding) });
        Assert.Throws<ConflictException>(() => catalog.Save(_case.Service, new("service-key"), [], true));
        Assert.DoesNotContain(refresh.Writes, w => w.Sql.Contains("DELETE FROM tools"));
        refresh.Verify();
    }

    [Theory]
    [InlineData(30, 30, false)]
    [InlineData(60, 30, true)]
    [InlineData(60, 15, false)]
    public void ReschedulingRequiresTheObservedInterval(int minutes, int expected, bool update)
    {
        var tx = _storage.ExpectTransaction();
        tx.Revision();
        tx.Rows("LEFT JOIN catalog_checks", new { current = 30 });
        void Schedule()
        {
            Catalog().Schedule(_case.Service.Id, minutes, 7, expected);
        }

        if (expected != 30)
            Assert.Throws<ConflictException>(Schedule);
        else
            Schedule();
        if (update)
            Assert.Equal(new object?[] { "jira", minutes, "@system" }, Assert.Single(tx.Writes).Values);
        else
            Assert.Empty(tx.Writes);
        tx.Verify(update);
    }

    [Theory]
    [InlineData(7, true, true)]
    [InlineData(8, true, false)]
    [InlineData(7, false, false)]
    public void ComparisonTicketRecordsDifferencesOnlyAtTheReservedRevision(long revision, bool received, bool success)
    {
        var catalog = Catalog();
        var reserve = _storage.ExpectTransaction();
        reserve.Rows("FROM catalog_checks", new { source = "jira", minutes = 5 });
        reserve.Revision();
        var job = catalog.ReserveComparison()!;
        Assert.Equal(new object?[] { 0L, 300000L, job.Ticket, "jira" }, Assert.Single(reserve.Writes).Values);
        reserve.Verify(true);
        var finish = _storage.ExpectTransaction();
        finish.Revision(revision);
        CatalogChange[] changes = [new(_case.Name, "Removed", ["reader"])];
        catalog.FinishComparison(job, received ? changes : null);
        var update = Assert.Single(finish.Writes);
        Assert.Equal(job.Ticket, update.Values[1]);
        Assert.Contains(success ? "failed=0" : "failed=1", update.Sql);
        if (success)
        {
            var monitor = _storage.ExpectTransaction();
            monitor.Rows("FROM catalog_checks", new
            {
                minutes = 5L,
                attempted = 0L,
                succeeded = 1L,
                failed = 0L,
                differences = update.Values[3],
                observed = update.Values[4]
            });
            var status = catalog.Monitor(_case.Service.Id);
            Assert.Equal(7, status.Revision);
            Assert.Equal("Removed", Assert.Single(status.Changes).Change);
            monitor.Verify();
        }
        finish.Verify(true);
    }

    [Fact]
    public void ConfirmationChecksTheComparedSuitesAndTheRegistration()
    {
        var catalog = Catalog();
        var changed = _storage.ExpectTransaction();
        changed.Rows("FROM current_suites", new { name = "smoke", version = 3L });
        Assert.Throws<ConflictException>(() => catalog.ConfirmUnchanged(_case.Service, [_case.Suite()]));
        changed.Verify();
        var current = _storage.ExpectTransaction();
        current.Rows("FROM current_suites", new { name = "smoke", version = 2L });
        current.Revision();
        current.Rows("FROM services", new { exists = 1 });
        catalog.ConfirmUnchanged(_case.Service, [_case.Suite()]);
        Assert.Equal(new object?[] { 0L, "jira" }, Assert.Single(current.Writes).Values);
        current.Verify(true);
        var removed = _storage.ExpectTransaction();
        removed.Revision();
        removed.Affected = sql => sql.Contains("DELETE FROM services") ? 0 : 1;
        Assert.Throws<ConflictException>(() => catalog.Disconnect(_case.Service.Id, 7));
        Assert.Equal(3, removed.Writes.Count);
        removed.Verify();
    }

    [Fact]
    public void DiscoveryCannotReplaceAChangedRegistrationOrEmbedAKeyInTheMapping()
    {
        var catalog = Catalog();
        var changed = _storage.ExpectTransaction();
        changed.Revision();
        changed.Affected = _ => 0;
        Assert.Throws<ConflictException>(() => catalog.Save(_case.Service, new("service-key"), [], true));
        Assert.Contains("UPDATE services", Assert.Single(changed.Writes).Sql);
        changed.Verify();
        var unsafeDefinition = _case.Service with
        {
            Binding = new("move", "/items/{id}", "id", ["status"], "{}", 24)
        };
        var embedded = _storage.ExpectTransaction();
        Assert.Throws<ConflictException>(() => catalog.Save(unsafeDefinition, new("status"), [], false));
        Assert.DoesNotContain(embedded.Writes, w => w.Sql.Contains("SET binding="));
        embedded.Verify();
    }

    [Fact]
    public void NoDueWorkOrStaleConfirmationsNeverAdvanceDiscoveryTime()
    {
        var catalog = Catalog();
        var idle = _storage.ExpectTransaction();
        idle.Rows("FROM catalog_checks");
        Assert.Null(catalog.ReserveComparison());
        Assert.Empty(idle.Writes);
        idle.Verify();
        var stale = _storage.ExpectTransaction();
        stale.Revision(8);
        Assert.Throws<ConflictException>(() => catalog.ConfirmUnchanged(_case.Service));
        Assert.Empty(stale.Writes);
        stale.Verify();
        var removed = _storage.ExpectTransaction();
        removed.Revision();
        removed.Rows("FROM services");
        Assert.Throws<ConflictException>(() => catalog.ConfirmUnchanged(_case.Service));
        Assert.Empty(removed.Writes);
        removed.Verify();
    }

    private CatalogStore Catalog()
    {
        var actor = new SystemOperator();
        var clock = new TestClock();
        return new(new RegistryWriter(_storage, actor, clock), _storage, clock, actor,
            new EphemeralDataProtectionProvider());
    }

    private readonly ScriptedDatabase _storage = new();
    private readonly PolicyScenario _case = new();
}
