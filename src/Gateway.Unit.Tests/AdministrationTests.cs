using Moq;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Logic;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class AdministrationTests
{
    [Fact]
    public void AgentTokensAreDistinctAndOnlyTheirDigestsReachTheStore()
    {
        var store = new Mock<IAccountStore>();
        var app = new AccountAdministration(store.Object);
        var agent = new AgentId("reports");
        var window = new HandoverWindow(DateTimeOffset.UnixEpoch.AddHours(1));
        var issued = app.Create(agent);
        var rotated = app.Rotate(agent, 4);
        var next = app.StartHandover(agent, window, 5);
        Assert.Equal(3, new[] { issued, rotated, next }.Distinct().Count());
        store.Verify(s => s.Register(agent, CredentialDigest.Compute(issued)));
        store.Verify(s => s.Rotate(agent, CredentialDigest.Compute(rotated), 4));
        store.Verify(s => s.StartHandover(agent, window, CredentialDigest.Compute(next), 5));
        store.Setup(s => s.Find(CredentialDigest.Compute(next))).Returns(agent);
        Assert.Equal(agent, app.Authenticate(next));
        Assert.Null(app.Authenticate(issued));
        var id = new CredentialId(Guid.NewGuid());
        var activity = new CredentialActivity(id, null, null, null, null);
        store.Setup(s => s.Credentials(agent)).Returns(activity);
        app.CloseHandover(agent, app.Credentials(agent).Current, true);
        app.Suspend(agent, true, 6);
        app.Budget(agent, 10, 7);
        app.Remove(agent, 8);
        store.Verify(s => s.CloseHandover(agent, id, true));
        store.Verify(s => s.Suspend(agent, true, 6));
        store.Verify(s => s.Budget(agent, 10, 7));
        store.Verify(s => s.Remove(agent, 8));
    }

    [Theory]
    [InlineData(OperatorAccount.ADMIN)]
    [InlineData(OperatorAccount.REVIEW)]
    [InlineData(OperatorAccount.READ)]
    public void OperatorRegistrationRequiresKnownPermissions(string permission)
    {
        var store = new Mock<IAccountStore>();
        var app = new AccountAdministration(store.Object);
        var account = new OperatorAccount(new("alice"), permission);
        Assert.Throws<ArgumentException>(() => new OperatorId("invalid name"));
        Assert.Throws<ArgumentException>(() => app.Issue(account with { Permission = "owner" }));
        store.VerifyNoOtherCalls();
        var issued = app.Issue(account);
        var digest = CredentialDigest.Compute(issued);
        store.Verify(s => s.RegisterOperator(account, digest));
        store.Setup(s => s.FindOperator(digest)).Returns(account);
        store.Setup(s => s.Operators()).Returns([account]);
        Assert.Equal(account, Assert.Single(app.Operators()));
        Assert.Equal(account, app.AuthenticateOperator(issued));
        Assert.Null(app.AuthenticateOperator("unknown"));
        app.RevokeOperator(account.Id);
        store.Verify(s => s.RevokeOperator(account.Id, null));
    }

    [Fact]
    public void InvalidDefinitionsNeverReachTheWriterAndValidChangesKeepTheirConditions()
    {
        var scenario = new PolicyScenario();
        var store = new Mock<IPolicyStore>();
        var app = new Administration(store.Object);
        var tool = scenario.Tool;
        var condition = new PolicyCondition(7, false);
        foreach (var state in new[]
        {
            scenario.State with { Tools = [] },
            scenario.State with { Tools = [tool with { Schema = "[]" }] }
        })
        {
            store.Setup(s => s.Read()).Returns(state);
            Assert.Throws<ConflictException>(() => app.Allow(scenario.Role, tool.Id, []));
        }
        store.Verify(s => s.Permit(It.IsAny<Grant>(), It.IsAny<PolicyCondition>()), Times.Never);
        store.Setup(s => s.Read()).Returns(scenario.State);
        var until = scenario.State.AsOf.AddHours(2);
        app.Allow(scenario.Role, tool.Id, scenario.Grant.Rules, until, condition);
        store.Verify(s => s.Permit(It.Is<Grant>(g =>
            g.Tool == tool && g.Expires == until && g.Role == scenario.Role), condition));
        app.Assign(scenario.Member, true, condition);
        app.Deny(scenario.Role, tool.Id, condition);
        app.Review(tool.Id, true, default, condition);
        store.Verify(s => s.Assign(scenario.Member, true, condition));
        store.Verify(s => s.Deny(scenario.Role, tool.Id, condition));
        store.Verify(s => s.Review(tool.Id, true, default, condition));
        var suite = scenario.Suite();
        store.Setup(s => s.Suites()).Returns([suite]);
        store.Setup(s => s.SaveSuite(suite)).Returns(suite with { Version = 3 });
        Assert.Equal(3, app.SaveSuite(Assert.Single(app.Suites())).Version);
    }

    [Fact]
    public void ReviewDecisionsPreserveTheSelectedApprovalAndReason()
    {
        var store = new Mock<IApprovalStore>();
        var approval = new Approval(new(Guid.NewGuid()), "bot", "jira__move", "global",
            "status", DateTimeOffset.UnixEpoch.AddHours(1), "Pending", null, null);
        store.Setup(s => s.Waiting(true)).Returns([approval]);
        store.Setup(s => s.Approvals()).Returns([approval]);
        store.Setup(s => s.Alerts()).Returns(new OperatorAlerts(1, 1, 0));
        var app = new ApprovalAdministration(store.Object);
        Assert.Equal(1, app.Alerts().Expiring);
        Assert.Equal(approval, Assert.Single(app.Approvals()));
        app.Decide(Assert.Single(app.Waiting(true)).Id, false, new("Outside scope"));
        store.Verify(s => s.Decide(approval.Id, false, new ApprovalReason("Outside scope")));
    }
}
