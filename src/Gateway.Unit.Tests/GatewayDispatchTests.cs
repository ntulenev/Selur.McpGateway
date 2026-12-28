using System.Collections.Immutable;

using Moq;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Logic;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class GatewayDispatchTests
{
    [Theory]
    [InlineData("success", "Succeeded")]
    [InlineData("error", "Failed")]
    [InlineData("withheld", "Response withheld")]
    [InlineData("uncertain", "Outcome unknown")]
    [InlineData("offline", "Failed")]
    [InlineData("cancel", "Cancelled")]
    public async Task ExactlyOneCompletionFollowsEachReservationAsync(string mode, string expected)
    {
        var entry = default(CallRecord);
        var intent = default(DispatchIntent);
        var reply = new ToolReply("result", mode != "success")
        {
            Uncertain = mode == "uncertain",
            Withheld = mode == "withheld"
        };
        var state = _case.Review.Apply(_case.State).Directory;
        _directory.Setup(d => d.Read()).Returns(state);
        _audit.Setup(a => a.Reserve(It.IsAny<CallRecord>(), It.IsAny<DispatchIntent>()))
            .Callback<CallRecord, DispatchIntent>((record, request) =>
            {
                entry = record;
                intent = request;
            }).Returns((string?)null);
        _secrets.Setup(s => s.Get(_case.Service)).Returns(_key);
        _server.Setup(s => s.InvokeAsync(_case.Service, _key, state.Tools[0],
            _case.Arguments, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((Service _, ServiceKey _, ToolDefinition _, ImmutableArray<Argument> _,
                string correlation, CancellationToken _) =>
            {
                Assert.Equal(entry!.Correlation, correlation);
                return mode switch
                {
                    "offline" => Task.FromException<ToolReply>(new ServiceException()),
                    "cancel" => Task.FromCanceled<ToolReply>(new CancellationToken(true)),
                    _ => Task.FromResult(reply)
                };
            });
        var gateway = Create();
        Assert.Equal(_case.Tool.Id, Assert.Single(gateway.List(_case.Agent)).Id);
        var pending = gateway.CallAsync(_case.Agent, _case.Name, _case.Arguments, default);
        if (mode == "cancel")
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        else if (mode == "offline")
            Assert.Equal("Service unavailable.", (await pending).Text);
        else
            Assert.Same(reply, await pending);
        Assert.NotNull(entry);
        Assert.True(entry.Allowed);
        Assert.Equal(_case.Grant.Version, entry.Policy!.GrantVersion);
        Assert.NotNull(intent);
        Assert.Equal("status", intent.Fields);
        Assert.NotNull(intent.Fingerprint);
        Assert.Equal(state.Revision, intent.Revision);
        _audit.Verify(a => a.Finish(entry.Correlation, expected, It.IsAny<TimeSpan>()), Times.Once);
        _server.VerifyAll();
    }

    [Fact]
    public async Task UnknownSuspendedAndRestrictedCallsCannotReadSecretsAsync()
    {
        var gateway = Create();
        foreach (var (snapshot, name, reason) in new[]
        {
            (_case.State, "other__read", "No applicable grant"),
            (_case.State with { Suspended = [_case.Agent] }, _case.Name, "Agent suspended"),
            (_case.State with { Services = [_case.Service with { Disabled = true }] },
                _case.Name, "Service suspended"),
            (_case.State with { Grants = [] }, _case.Name, "No applicable grant"),
            (_case.State, _case.Name, "Value outside grant")
        })
        {
            _directory.Setup(r => r.Read()).Returns(snapshot);
            var result = await gateway.CallAsync(_case.Agent, name,
                [new(new("status"), "Other", TypeCode.String)], default);
            Assert.Equal("Access denied.", result.Text);
            _audit.Verify(a => a.Append(It.Is<CallRecord>(r =>
                !r.Allowed && r.Policy!.Reason == reason)), Times.AtLeastOnce);
        }
        _audit.VerifyNoOtherCalls();
        _secrets.VerifyNoOtherCalls();
        _server.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task FailedReservationStopsBeforeDispatchAndCompletionAsync()
    {
        _directory.Setup(r => r.Read()).Returns(_case.State);
        _audit.Setup(a => a.Reserve(It.IsAny<CallRecord>(),
            It.Is<DispatchIntent>(intent => intent.Fingerprint == null)))
            .Returns("Budget exceeded");
        var reply = await Create().CallAsync(_case.Agent, _case.Name, _case.Arguments, default);
        Assert.True(reply.Failed);
        Assert.Equal("Budget exceeded", reply.Text);
        _audit.VerifyAll();
        _audit.VerifyNoOtherCalls();
        _server.VerifyNoOtherCalls();
        _secrets.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InvestigationRequiresTheOriginalActiveWriteBindingAsync()
    {
        const string reference = "ref";
        var reports = new Mock<IAccessReportReader>();
        var app = new AuditAdministration(_audit.Object, _directory.Object,
            _secrets.Object, _server.Object, reports.Object);
        _audit.Setup(a => a.LookupBinding(reference)).Returns("original");
        var service = _case.Service with
        {
            Binding = new("move", "/items/{id}", "id", ["title"], _case.Tool.Schema, 24),
            BindingId = "original"
        };
        foreach (var invalid in new[]
        {
            service with { Disabled = true }, service with { Binding = null },
            service with { BindingId = "replacement" }
        })
        {
            _directory.Setup(r => r.Read()).Returns(_case.State with { Services = [invalid] });
            await Assert.ThrowsAsync<ConflictException>(() => app.LookupAsync(reference, default));
        }
        _secrets.VerifyNoOtherCalls();
        _directory.Setup(r => r.Read()).Returns(_case.State with { Services = [service] });
        _secrets.Setup(s => s.Get(service)).Returns(_key);
        _server.Setup(s => s.LookupAsync(service, _key, reference, default))
            .ReturnsAsync(FindingOutcome.Unknown);
        var outcome = await app.LookupAsync(reference, default);
        Assert.False(outcome.Resolves);
        var evidence = new EvidenceReference("OPS-1");
        app.RecordFinding(reference, outcome, evidence);
        _audit.Verify(a => a.RecordFinding(reference, outcome, evidence), Times.Once);
    }

    private Logic.Gateway Create() =>
        new(_directory.Object, _secrets.Object, _server.Object, _audit.Object);

    private readonly PolicyScenario _case = new();
    private readonly Mock<IRegistry> _directory = new();
    private readonly Mock<ISecretStore> _secrets = new();
    private readonly Mock<IToolServer> _server = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly ServiceKey _key = new("synthetic");
}
