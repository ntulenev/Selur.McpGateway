using System.Collections.Immutable;

using Moq;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Logic;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class CatalogTests
{
    public CatalogTests()
    {
        _directory.Setup(d => d.Read()).Returns(_case.State);
        _secrets.Setup(s => s.Get(_case.Service)).Returns(_key);
        _catalog = new(_store.Object, _directory.Object, _suites.Object,
            _secrets.Object, _server.Object);
    }

    [Fact]
    public async Task DiscoveryDiffDistinguishesGrantLossFromMetadataAsync()
    {
        var renamed = _case.Tool with { Description = "Move a ticket" };
        var second = _case.Tool with { Id = new(_case.Service.Id, new("new")) };
        Discover([renamed, second]);
        var changes = await _catalog.CompareAsync(_case.Service.Id, default);
        Assert.Collection(changes, c =>
        {
            Assert.Equal("Description changed", c.Change);
            Assert.Empty(c.Roles);
        }, c => Assert.Equal("Added", c.Change));
        Discover([]);
        var removal = Assert.Single(await _catalog.CompareAsync(_case.Service.Id, default));
        Assert.Equal("Removed", removal.Change);
        Assert.Equal("reader", Assert.Single(removal.Roles));
        _store.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ReviewChecksBothSuiteAndCatalogVersionsBeforeSavingAsync()
    {
        var source = _case.Service.Id;
        var suite = _case.Suite();
        _suites.Setup(s => s.Suites()).Returns([suite]);
        ImmutableArray<ToolDefinition> tools = [_case.Tool with { Schema = "{}" }];
        Discover(tools);
        var preview = await _catalog.ReviewCatalogAsync(source, null, default);
        Assert.Equal("Schema changed", Assert.Single(preview.Changes).Change);
        Assert.Contains("case 1", Assert.Single(preview.Examples));
        _suites.Setup(s => s.Suites()).Returns([suite with { Version = 3 }]);
        await Assert.ThrowsAsync<ConflictException>(() =>
            _catalog.ReviewCatalogAsync(source, preview.Confirmation, default));
        _suites.Setup(s => s.Suites()).Returns([suite]);
        Discover([]);
        await Assert.ThrowsAsync<ConflictException>(() =>
            _catalog.ReviewCatalogAsync(source, preview.Confirmation, default));
        _store.VerifyNoOtherCalls();
        Discover(tools);
        await _catalog.ReviewCatalogAsync(source, preview.Confirmation, default);
        _store.Verify(s => s.Save(_case.Service, _key, tools, true,
            It.Is<ImmutableArray<PolicySuite>>(x => x.Single() == suite)), Times.Once);
        Discover([_case.Tool]);
        var unchanged = await _catalog.ReviewCatalogAsync(source, null, default);
        await _catalog.ReviewCatalogAsync(source, unchanged.Confirmation, default);
        _store.Verify(s => s.ConfirmUnchanged(_case.Service,
            It.IsAny<ImmutableArray<PolicySuite>>()), Times.Once);
    }

    [Fact]
    public async Task RegistrationAndRefreshRespectIdentityAndExplicitRotationAsync()
    {
        var service = _case.Service;
        var source = service.Id;
        await Assert.ThrowsAsync<ConflictException>(() =>
            _catalog.ConnectAsync(service, _key, default));
        await Assert.ThrowsAsync<ConflictException>(() =>
            _catalog.RefreshAsync(source, null, default, 6));
        await Assert.ThrowsAsync<ConflictException>(() =>
            _catalog.RefreshAsync(new("missing"), null, default));
        _server.VerifyNoOtherCalls();
        _directory.Setup(r => r.Read()).Returns(_case.State with { Services = [] });
        Discover(_case.State.Tools);
        await _catalog.ConnectAsync(service, _key, default);
        _store.Verify(s => s.Save(service, _key, _case.State.Tools, false, default));
        _directory.Setup(r => r.Read()).Returns(_case.State);
        await _catalog.RefreshAsync(source, null, default);
        _store.Verify(s => s.ConfirmUnchanged(service, default), Times.Once);
        var rotated = new ServiceKey("replacement");
        _server.Setup(s => s.DiscoverAsync(service, rotated, default))
            .ReturnsAsync(_case.State.Tools);
        await _catalog.RefreshAsync(source, rotated, default, 7);
        _store.Verify(s => s.Save(service, rotated, _case.State.Tools, true, default));
    }

    [Fact]
    public async Task FailedAndObsoleteJobsDoNotOverwriteLastKnownDriftAsync()
    {
        Assert.False(await _catalog.CheckNextAsync(default));
        var job = new CatalogJob(_case.Service.Id, 7, "job");
        _store.Setup(x => x.ReserveComparison()).Returns(job);
        _server.Setup(x => x.DiscoverAsync(_case.Service, _key, default))
            .ThrowsAsync(new ServiceException());
        Assert.True(await _catalog.CheckNextAsync(default));
        foreach (var state in new[]
        {
            _case.State with { Revision = 8 }, _case.State with { Services = [] },
            _case.State with { Services = [_case.Service with { Disabled = true }] }
        })
        {
            _directory.Setup(r => r.Read()).Returns(state);
            Assert.True(await _catalog.CheckNextAsync(default));
        }
        _server.Verify(s => s.DiscoverAsync(_case.Service, _key, default), Times.Once);
        _store.Verify(s => s.FinishComparison(job, null), Times.Exactly(4));
        _directory.Setup(r => r.Read()).Returns(_case.State);
        Discover([]);
        Assert.True(await _catalog.CheckNextAsync(default));
        _store.Verify(s => s.FinishComparison(job,
            It.Is<CatalogChange[]>(c => c != null && c.Length == 1 && c[0].Change == "Removed")));
    }

    [Fact]
    public void RestImportChecksOriginAndRevisionAndSkipsIdenticalPublications()
    {
        var service = _case.Service with
        {
            Binding = new("move", "/items/{id}", "id", ["title"], "{}")
        };
        Assert.Throws<ConflictException>(() => _catalog.Import(service, null, true));
        Assert.Throws<ArgumentException>(() => _catalog.Import(_case.Service, null, true));
        _directory.Setup(r => r.Read()).Returns(_case.State with { Services = [] });
        Assert.Throws<ConflictException>(() =>
            _catalog.Import(service with { Revision = 1 }, null, true));
        Assert.Throws<ArgumentException>(() => _catalog.Import(service, null, true));
        Assert.Equal("New tool", _catalog.Import(service, _key, false).Change);
        _store.VerifyNoOtherCalls();
        _catalog.Import(service, _key, true);
        _store.Verify(s => s.Save(service, _key, It.IsAny<ImmutableArray<ToolDefinition>>(),
            false, default));
        _directory.Setup(r => r.Read()).Returns(_case.State with { Services = [service] });
        Assert.Throws<ConflictException>(() => _catalog.Import(service, _key, true));
        Assert.Equal("Unchanged", _catalog.Import(service, null, true).Change);
        _store.Verify(s => s.ConfirmUnchanged(service, default));
        var changed = service with { Binding = new("edit", "/v2/{id}", "id", ["title"], "{}") };
        _secrets.Setup(s => s.Get(service)).Returns(_key);
        var result = _catalog.Import(changed, null, true);
        Assert.Equal("reader", Assert.Single(result.Roles));
        _store.Verify(s => s.Save(changed, _key,
            It.Is<ImmutableArray<ToolDefinition>>(t => t.Single().Id.Name.Value == "edit"),
            true, default));
    }

    [Fact]
    public void SchedulePreservesObservedIntervalAndAllServiceEditsCarryRevision()
    {
        var source = _case.Service.Id;
        var observed = new CatalogStatus(15, 2, 1, true, [], 7);
        _store.Setup(s => s.Monitor(source)).Returns(observed);
        var status = _catalog.Monitor(source);
        _catalog.Schedule(source, 60, status.Revision, status.Minutes);
        _catalog.Capacity(source, 4, status.Revision);
        _catalog.Disable(source, true, status.Revision);
        _catalog.Disconnect(source, status.Revision);
        _store.Verify(s => s.Schedule(source, 60, 7, 15), Times.Once);
        _store.Verify(s => s.Capacity(source, 4, 7), Times.Once);
        _store.Verify(s => s.Disable(source, true, 7), Times.Once);
        _store.Verify(s => s.Disconnect(source, 7), Times.Once);
        _server.VerifyNoOtherCalls();
    }

    private void Discover(ImmutableArray<ToolDefinition> tools) =>
        _server.Setup(s => s.DiscoverAsync(_case.Service, _key, default)).ReturnsAsync(tools);

    private readonly Mock<ICatalogStore> _store = new();
    private readonly Mock<IRegistry> _directory = new();
    private readonly Mock<ISuiteReader> _suites = new();
    private readonly Mock<ISecretStore> _secrets = new();
    private readonly Mock<IToolServer> _server = new();
    private readonly ServiceKey _key = new("synthetic");
    private readonly PolicyScenario _case = new();
    private readonly CatalogAdministration _catalog;
}
