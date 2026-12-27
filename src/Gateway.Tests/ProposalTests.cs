using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class ProposalTests
{
    internal static async Task<Proposal> SaveAsync(HttpClient client, long revision, string project = "APP")
    {
        var draft = await client.PostAsJsonAsync("/api/drafts", new
        {
            revision,
            edits = new[] { new { kind = "assignment", enabled = true, assignment = new { agent = "reports", role = "reporting", project } } }
        });
        var preview = await draft.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<PolicyPreview>();
        var save = await client.PostAsJsonAsync("/api/proposals/save/" + preview!.Id, new { title = "Add project" });
        return (await save.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Proposal>())!;
    }

    [Fact]
    public async Task PrivateWorkSurvivesRestartButCannotPassToARecreatedAccountAsync()
    {
        var clock = new TestClock();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        host.Admin.Create(new("reports"));
        var owner = host.Admin.Issue(new(new("author"), "Administrator"));
        var other = host.Admin.Issue(new(new("other"), "Administrator"));
        var revision = host.Admin.Read().Revision;
        using var shared = host.Client(host.OperatorToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await shared.GetAsync("/api/proposals")).StatusCode);
        using var first = host.Client(owner);
        var saved = await SaveAsync(first, revision);
        await host.RestartAsync();
        using var author = host.Client(owner);
        using var outsider = host.Client(other);
        const string path = "/api/proposals";
        Assert.Empty((await outsider.GetFromJsonAsync<Proposal[]>(path))!);
        Assert.Equal(saved.Id, Assert.Single((await author.GetFromJsonAsync<Proposal[]>(path))!).Id);
        var item = path + "/" + saved.Id + "/1";
        Assert.Equal(HttpStatusCode.Conflict, (await outsider.DeleteAsync(item)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await author.PostAsJsonAsync(item + "/rename", new { title = "Renamed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await author.DeleteAsync(item)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await author.DeleteAsync(path + "/" + saved.Id + "/2")).StatusCode);
        await SaveAsync(author, revision);
        Assert.Equal(revision, host.Admin.Read().Revision);
        clock.Now = clock.Now.AddDays(30);
        Assert.Empty((await author.GetFromJsonAsync<Proposal[]>(path))!);
        await SaveAsync(author, revision);
        host.Admin.RevokeOperator(new("author"));
        using var replacement = host.Client(host.Admin.Issue(new(new("author"), "Administrator")));
        Assert.Empty((await replacement.GetFromJsonAsync<Proposal[]>(path))!);
    }
}
