using System.Text.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class PolicyTransactionTests
{
    [Fact]
    public void PublicationJournalsTheTransitionAndRestoresHistoryByRevision()
    {
        var scenario = _rows.Case;
        var registry = Store();
        var tx = _storage.ExpectTransaction();
        _rows.Workspace(tx);
        tx.Rows("FROM current_suites");
        tx.Rows("FROM approvals");
        tx.Revision();
        tx.Revision(8);
        _rows.Workspace(tx, 8, false);
        var draft = PolicyDraft.Create(scenario.State, [scenario.Revoke], []);
        Assert.Equal(8, registry.Publish(draft));
        var deletion = Assert.Single(tx.Writes, w => w.Sql.Contains("DELETE FROM grants"));
        Assert.Equal(new object?[] { "reader", "jira", "move" }, deletion.Values);
        var history = Assert.Single(tx.Writes, w => w.Sql.Contains("INTO policy_history"));
        Assert.Equal(8L, history.Values[0]);
        Assert.Equal(scenario.Revoke.Key, history.Values[1]);
        Assert.Null(history.Values[5]);
        tx.Verify(true);

        var lookup = _storage.ExpectTransaction();
        lookup.Rows("FROM changes", new
        {
            id = 8L,
            at = _clock.Now.ToString("O"),
            actor = "alice",
            action = "Withdraw",
            target = scenario.Name,
            review_evidence = DBNull.Value
        });
        lookup.Rows("FROM policy_history", new { delta = history.Values[6] });
        var result = Assert.Single(registry.History(new(10, 8, "alice", null, "reader", scenario.Name)));
        Assert.Equal(new object?[] { 10L, 8L, "alice", null, "reader", scenario.Name, null, 25 },
            lookup.Queries[0].Values);
        Assert.Equal(8L, lookup.Queries[1].Values[0]);
        var delta = Assert.Single(result.Changes);
        Assert.True(delta.Before.Edit.Enabled);
        Assert.False(delta.After.Edit.Enabled);
        Assert.Equal(scenario.Grant.Version, delta.Before.Version);
        lookup.Verify();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PublicationRechecksSuitesAndPendingReviewsInsideTheTransaction(bool changedSuite)
    {
        var scenario = _rows.Case;
        var draft = PolicyDraft.Create(scenario.State, [scenario.Revoke], []);
        var tx = _storage.ExpectTransaction();
        _rows.Workspace(tx);
        if (changedSuite)
            tx.Rows("FROM current_suites", new { name = "new", version = 1L });
        else
        {
            tx.Rows("FROM current_suites");
            tx.Rows("FROM approvals", new { id = Guid.NewGuid().ToString("N") });
            tx.Revision();
        }
        Assert.Throws<ConflictException>(() => Store().Publish(draft));
        Assert.Empty(tx.Writes);
        tx.Verify();
    }

    [Fact]
    public void UnchangedMembershipAndMovedGrantAvoidPartialHistory()
    {
        var membership = _storage.ExpectTransaction();
        _rows.Workspace(membership);
        Store().Assign(_rows.Case.Member, true);
        Assert.Empty(membership.Writes);
        membership.Verify();
        var grant = _storage.ExpectTransaction();
        _rows.Workspace(grant);
        grant.Affected = _ => 0;
        Assert.Throws<ConflictException>(() => Store().Permit(_rows.Case.Grant));
        var mutation = Assert.Single(grant.Writes);
        Assert.Contains("INTO grants", mutation.Sql);
        Assert.Equal(_rows.Case.Tool.Schema, mutation.Values[4]);
        Assert.Contains("Open", Assert.IsType<string>(mutation.Values[3]));
        grant.Verify();
    }

    [Fact]
    public void ImportedOperationsRejectDisablingMandatoryReviewDuringTheWrite()
    {
        var tx = _storage.ExpectTransaction();
        _rows.Workspace(tx);
        var mapping = new RestBinding("move", "/items/{id}", "id", ["status"], "{}", 24);
        tx.Rows("SELECT binding", new { binding = JsonSerializer.Serialize(mapping) });
        Assert.Throws<ConflictException>(() => Store().Review(_rows.Case.Tool.Id, false, [new("title")]));
        Assert.Empty(tx.Writes);
        tx.Verify();
    }

    [Fact]
    public void SuiteVersionsRoundTripAndCannotOverwriteNewerCases()
    {
        var registry = Store();
        var suite = _rows.Case.Suite();
        var tx = _storage.ExpectTransaction();
        tx.Rows("SELECT version", new { version = 2L });
        var saved = registry.SaveSuite(suite);
        Assert.Equal(3, saved.Version);
        var values = Assert.Single(tx.Writes).Values;
        Assert.Equal("@system", values[4]);
        tx.Verify(true);
        var read = _storage.ExpectTransaction();
        read.Rows("FROM current_suites", new { name = "smoke", version = 3L, required = 1L, examples = values[3] });
        var restored = Assert.Single(registry.Suites());
        Assert.Equal(saved.Version, restored.Version);
        Assert.Equal("Allow", Assert.Single(restored.Cases).Expected);
        read.Verify();
        var stale = _storage.ExpectTransaction();
        stale.Rows("SELECT version", new { version = 3L });
        Assert.Throws<ConflictException>(() => registry.SaveSuite(suite));
        stale.Verify();
        var full = _storage.ExpectTransaction();
        full.Rows("SELECT version");
        full.Rows("count(*)", new { count = 20 });
        Assert.Throws<ConflictException>(() => registry.SaveSuite(suite with { Version = 0 }));
        full.Verify();
    }

    [Fact]
    public void BaselineComparisonAttributesDriftAndRestoresAnExceptionOnlyForTheObservedTarget()
    {
        var registry = Store();
        var scenario = _rows.Case;
        var pin = _storage.ExpectTransaction();
        pin.Rows("MAX(version)", new { version = 0L });
        pin.Revision();
        _rows.Workspace(pin);
        var baseline = registry.Pin("standard", scenario.Role, 7, 0);
        Assert.Equal(1, baseline.Version);
        var detail = Assert.IsType<string>(Assert.Single(pin.Writes).Values[5]);
        pin.Verify(true);
        var list = _storage.ExpectTransaction();
        list.Rows("FROM role_baselines", new
        {
            name = "standard",
            version = 1L,
            role = "reader",
            author = "@system",
            revision = 7L
        });
        Assert.Equal("reader", Assert.Single(registry.Baselines()).Role);
        list.Verify();

        ScriptedTransaction Comparison(string? exception, long revision)
        {
            var tx = _storage.ExpectTransaction();
            tx.Rows("SELECT detail", new { detail });
            _rows.Workspace(tx, revision, false);
            tx.Rows("FROM target_revisions", new { revision, actor = "alice" });
            if (exception == null)
                tx.Rows("FROM baseline_exceptions");
            else
                tx.Rows("FROM baseline_exceptions", new { key = scenario.Revoke.Key, exception });
            tx.Rows("MAX(version)", new { version = 1L });
            return tx;
        }
        var record = Comparison(null, 8);
        registry.Except("standard", 1, 8, scenario.Revoke.Key, "Migration", _clock.Now.AddMinutes(10));
        var exception = Assert.IsType<string>(Assert.Single(record.Writes).Values[3]);
        record.Verify(true);
        foreach (var revision in new[] { 8L, 9L })
        {
            var read = Comparison(exception, revision);
            var change = Assert.Single(registry.CompareRole("standard", 1).Differences);
            Assert.Equal("alice", change.Actor);
            Assert.Equal("Removed", change.Kind);
            Assert.Equal(revision == 8 ? "Migration" : null, change.Exception?.Reason);
            read.Verify();
        }
    }

    [Fact]
    public void MixedPolicyChangesAbortAsAUnitWhenTheToolSchemaChanges()
    {
        var scenario = _rows.Case;
        var grant = scenario.Revoke with { Enabled = true, Rules = PolicyScenario.Rules("Closed") };
        var draft = PolicyDraft.Create(scenario.State, [scenario.Unassign, scenario.Review, grant], []);
        var tx = _storage.ExpectTransaction();
        _rows.Workspace(tx);
        tx.Rows("FROM current_suites");
        tx.Rows("FROM approvals");
        tx.Revision();
        tx.Affected = sql => sql.Contains("INTO grants") ? 0 : 1;
        Assert.Throws<ConflictException>(() => Store().Publish(draft));
        Assert.Collection(tx.Writes,
            remove => Assert.Contains("DELETE FROM assignments", remove.Sql),
            review => Assert.Contains("UPDATE tools SET review", review.Sql),
            allow => Assert.Contains("Closed", Assert.IsType<string>(allow.Values[3])));
        tx.Verify();
    }

    [Fact]
    public void DirectEditsCheckTheActiveRegistrationAndDetectMissingTargets()
    {
        var registry = Store();
        var scenario = _rows.Case;
        var snapshot = _storage.ExpectTransaction();
        _rows.Workspace(snapshot);
        var point = registry.Workspace().Capture(scenario.Revoke);
        Assert.Equal(7, point.Generation);
        Assert.Equal(scenario.Grant.Version, point.Version);
        snapshot.Verify();
        var change = _storage.ExpectTransaction();
        _rows.Workspace(change);
        change.Rows("SELECT binding");
        change.Affected = _ => 0;
        Assert.Throws<ConflictException>(() => registry.Review(scenario.Tool.Id, true));
        Assert.Equal(new object?[] { true, "jira", "move", null }, Assert.Single(change.Writes).Values);
        change.Verify();
        var withdrawn = _storage.ExpectTransaction();
        _rows.Workspace(withdrawn);
        withdrawn.Revision(8);
        _rows.Workspace(withdrawn, 8, false);
        registry.Deny(scenario.Role, scenario.Tool.Id);
        Assert.Contains("DELETE FROM grants", withdrawn.Writes[0].Sql);
        withdrawn.Verify(true);
        var stale = _storage.ExpectTransaction();
        stale.Rows("MAX(version)", new { version = 2L });
        stale.Revision();
        Assert.Throws<ConflictException>(() => registry.Pin("standard", scenario.Role, 7, 1));
        Assert.Empty(stale.Writes);
        stale.Verify();
    }

    [Fact]
    public void PublicationRechecksACorrectionAgainstTheCurrentBaseline()
    {
        var registry = Store();
        var scenario = _rows.Case;
        var baseline = RoleBaseline.Pin(scenario.Workspace(), "normal", 1, scenario.Role, "alice");
        var point = scenario.Workspace().Capture(scenario.Revoke);
        var correction = scenario.Revoke with { Correction = new("normal", 1, point) };
        var draft = PolicyDraft.Create(scenario.State, [correction], []);
        var tx = _storage.ExpectTransaction();
        _rows.Workspace(tx);
        tx.Rows("FROM current_suites");
        tx.Rows("FROM approvals");
        tx.Revision();
        tx.Rows("SELECT detail", new { detail = PolicyJson.Serialize(baseline) });
        _rows.Workspace(tx);
        tx.Rows("FROM target_revisions");
        tx.Rows("FROM baseline_exceptions");
        tx.Rows("MAX(version)", new { version = 2L });
        Assert.Throws<ConflictException>(() => registry.Publish(draft));
        Assert.Empty(tx.Writes);
        tx.Verify();
    }

    private Registry Store()
    {
        var actor = new SystemOperator();
        return new(new RegistryWriter(_storage, actor, _clock), _storage, actor, _clock);
    }

    private readonly DirectoryRows _rows = new();
    private readonly TestClock _clock = new();
    private readonly ScriptedDatabase _storage = new();
}
