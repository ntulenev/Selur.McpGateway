using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class DeadlineTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task RejectsExpiredReplacementsWithoutChangingPolicyAsync(int offset)
    {
        var clock = new TestClock();
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var op = host.Client(host.OperatorToken);
        var state = host.Admin.Read();
        var member = Assert.Single(state.Assignments);
        var grant = Assert.Single(state.Grants);
        var expires = clock.Now.AddSeconds(offset);
        var assignment = new { agent = "reports", role = "reporting", project = "CORE", expires };
        var policy = new { role = "reporting", source = "jira", tool = "read", rules = Array.Empty<object>(), expires };
        var editor = host.Resolve<IPolicyEditor>();
        Assert.Throws<ConflictException>(() => editor.Stage(state.Revision,
            [new(member with { Expires = expires }, null, null, [], null, true)]));
        Assert.Throws<ConflictException>(() => editor.Stage(state.Revision,
            [new(null, grant.Tool.Id, grant.Role, [], expires, true)]));
        Assert.Equal(HttpStatusCode.Conflict, (await op.PostAsJsonAsync("/api/assign", assignment)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await op.PostAsJsonAsync("/api/grant", policy)).StatusCode);
        var current = host.Admin.Read();
        Assert.Equal(state.Revision, current.Revision);
        Assert.Equal(member.Version, Assert.Single(current.Assignments).Version);
        Assert.Equal(grant.Version, Assert.Single(current.Grants).Version);
        Assert.Single(current.Effective(member.Agent));

        var future = clock.Now.AddMinutes(1);
        host.Admin.Assign(member with { Expires = future }, true);
        host.Admin.Allow(grant.Role, grant.Tool.Id, [], future);
        clock.Now = future;
        host.Admin.Assign(member with { Expires = future }, false);
        host.Admin.Deny(grant.Role, grant.Tool.Id);
        Assert.Empty(host.Admin.Read().Assignments);
        Assert.Empty(host.Admin.Read().Grants);
    }
}
