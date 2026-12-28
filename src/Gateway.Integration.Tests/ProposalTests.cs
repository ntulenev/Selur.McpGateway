using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class ProposalTests
{
    internal static async Task<ProposalResponse> SaveAsync(HttpClient client, long revision, string project = "APP")
    {
        var draft = await client.PostAsJsonAsync("/api/drafts", new
        {
            revision,
            edits = new[] { new { kind = "assignment", enabled = true, assignment = new { agent = "reports", role = "reporting", project } } }
        });
        var preview = await draft.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<PolicyPreviewResponse>();
        var save = await client.PostAsJsonAsync("/api/proposals/save/" + preview!.Id, new { title = "Add project" });
        return (await save.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ProposalResponse>())!;
    }

    [Fact]
    public async Task PrivateWorkSurvivesRestartButCannotPassToARecreatedAccountAsync()
    {
        var clock = new TestClock();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        host.Accounts.Create(new("reports"));
        var owner = host.Accounts.Issue(new(new("author"), "Administrator"));
        var other = host.Accounts.Issue(new(new("other"), "Administrator"));
        var revision = host.Admin.Read().Revision;
        using var shared = host.Client(host.OperatorToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await shared.GetAsync("/api/proposals")).StatusCode);
        using var first = host.Client(owner);
        var saved = await SaveAsync(first, revision);
        await host.RestartAsync();
        using var author = host.Client(owner);
        using var outsider = host.Client(other);
        const string path = "/api/proposals";
        Assert.Empty((await outsider.GetFromJsonAsync<ProposalResponse[]>(path))!);
        Assert.Equal(saved.Id, Assert.Single((await author.GetFromJsonAsync<ProposalResponse[]>(path))!).Id);
        var item = path + "/" + saved.Id + "/1";
        Assert.Equal(HttpStatusCode.Conflict, (await outsider.DeleteAsync(item)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await author.PostAsJsonAsync(item + "/rename", new { title = "Renamed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await author.DeleteAsync(item)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await author.DeleteAsync(path + "/" + saved.Id + "/2")).StatusCode);
        await SaveAsync(author, revision);
        Assert.Equal(revision, host.Admin.Read().Revision);
        clock.Now = clock.Now.AddDays(30);
        Assert.Empty((await author.GetFromJsonAsync<ProposalResponse[]>(path))!);
        await SaveAsync(author, revision);
        host.Accounts.RevokeOperator(new("author"));
        using var replacement = host.Client(host.Accounts.Issue(new(new("author"), "Administrator")));
        Assert.Empty((await replacement.GetFromJsonAsync<ProposalResponse[]>(path))!);
    }

    [Fact]
    public async Task ResumptionRequiresResolutionAndRechecksTheSavedVersionAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        host.Accounts.Create(new("reports"));
        var token = host.Accounts.Issue(new(new("author"), "Administrator"));
        using var first = host.Client(token);
        var saved = await SaveAsync(first, host.Admin.Read().Revision);
        var path = "/api/proposals/" + saved.Id + "/1";
        var deadline = TestClock.UtcMilliseconds().AddHours(1);
        host.Admin.Assign(new(new("reports"), new("reporting"), new("APP")) { Expires = deadline }, true);
        await host.RestartAsync();
        using var client = host.Client(token);
        var check = (await client.GetFromJsonAsync<ProposalComparisonResponse>(path))!;
        var key = Assert.Single(check.Conflicts);
        Assert.NotNull(Assert.Single(check.Current).Edit.Assignment!.Expires);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync(path + "/resume", new { check.Revision })).StatusCode);
        var response = await client.PostAsJsonAsync(path + "/resume", new { check.Revision, apply = new[] { key } });
        var preview = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<PolicyPreviewResponse>();
        Assert.Single(preview!.Changes);
        Assert.Equal(saved.Id, preview.Proposal!.Id);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(path + "/rename", new { title = "Revised" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/api/drafts/" + preview.Id + "/publish", null)).StatusCode);
        Assert.NotNull(Assert.Single(host.Admin.Read().Assignments).Expires);
    }

    [Fact]
    public async Task SubmissionsAreImmutableAndResponsesAreBoundToDistinctAdministratorsAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        host.Accounts.Create(new("reports"));
        using var author = host.Client(host.Accounts.Issue(new(new("author"), "Administrator")));
        using var other = host.Client(host.Accounts.Issue(new(new("peer"), "Administrator")));
        using var reviewer = host.Client(host.Accounts.Issue(new(new("limited"), "Reviewer")));
        var revision = host.Admin.Read().Revision;
        var item = await SaveAsync(author, revision);
        var path = "/api/proposals/" + item.Id + "/";
        (await author.PostAsync(path + "1/submit", null)).EnsureSuccessStatusCode();
        const string inbox = "/api/proposals/inbox";
        Assert.Empty((await author.GetFromJsonAsync<ProposalResponse[]>(inbox))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.GetAsync(inbox)).StatusCode);
        Assert.Equal("author", Assert.Single((await other.GetFromJsonAsync<ProposalResponse[]>(inbox))!).Author);
        Assert.Equal(HttpStatusCode.Conflict, (await author.DeleteAsync(path + "2")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await author.PostAsync(path + "2/actions/decline", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsync(path + "2/actions/withdraw", null)).StatusCode);
        (await other.PostAsync(path + "2/actions/return", null)).EnsureSuccessStatusCode();
        (await author.PostAsync(path + "3/submit", null)).EnsureSuccessStatusCode();
        (await author.PostAsync(path + "4/actions/withdraw", null)).EnsureSuccessStatusCode();
        (await author.PostAsync(path + "5/submit", null)).EnsureSuccessStatusCode();
        (await other.PostAsync(path + "6/actions/decline", null)).EnsureSuccessStatusCode();
        Assert.Empty((await other.GetFromJsonAsync<ProposalResponse[]>(inbox))!);
        Assert.Equal(revision, host.Admin.Read().Revision);
    }

    [Fact]
    public async Task OnlyOneEligiblePeerCanCommitTheReviewedVersionAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        host.Accounts.Create(new("reports"));
        using var author = host.Client(host.Accounts.Issue(new(new("author"), "Administrator")));
        using var first = host.Client(host.Accounts.Issue(new(new("first"), "Administrator")));
        using var second = host.Client(host.Accounts.Issue(new(new("second"), "Administrator")));
        using var retired = host.Client(host.Accounts.Issue(new(new("retired"), "Administrator")));
        var item = await SaveAsync(author, host.Admin.Read().Revision);
        var path = "/api/proposals/" + item.Id + "/";
        (await author.PostAsync(path + "1/submit", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await author.PostAsync(path + "2/review", null)).StatusCode);
        async Task<string> PreviewAsync(HttpClient client, int version)
        {
            var reply = await client.PostAsync(path + version + "/review", null);
            var result = await reply.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<PolicyPreviewResponse>();
            Assert.Equal("author", result!.Proposal!.Author);
            return "/api/drafts/" + result.Id + "/publish";
        }
        var stale = await PreviewAsync(first, 2);
        var removed = await PreviewAsync(retired, 2);
        host.Admin.SaveSuite(new("scope", 0, true, [new(new("reports"), new(new("jira"), new("read")), [], "Deny")]));
        Assert.Equal(HttpStatusCode.Conflict, (await first.PostAsync(stale, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await first.PostAsync(path + "2/review", null)).StatusCode);
        host.Accounts.RevokeOperator(new("retired"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await retired.PostAsync(removed, null)).StatusCode);
        (await author.PostAsync(path + "2/actions/withdraw", null)).EnsureSuccessStatusCode();
        (await author.PostAsync(path + "3/submit", null)).EnsureSuccessStatusCode();
        var revision = host.Admin.Read().Revision;
        var a = await PreviewAsync(first, 4);
        var b = await PreviewAsync(second, 4);
        var results = await Task.WhenAll(first.PostAsync(a, null), second.PostAsync(b, null));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        await host.RestartAsync();
        Assert.Equal(revision + 1, host.Admin.Read().Revision);
        Assert.Single(host.Admin.Read().Assignments);
        var change = host.Audit.Changes()[0];
        Assert.Contains(change.Actor, new[] { "first", "second" });
        Assert.Contains("submitted by author", change.Target);
    }

    [Fact]
    public async Task ResumedAccessReviewCannotSilentlyExtendAShortenedGrantAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        var token = host.Accounts.Issue(new(new("author"), "Administrator"));
        using var owner = host.Client(token);
        var state = host.Admin.Read();
        var grant = Assert.Single(state.Grants);
        var until = TestClock.UtcMilliseconds().AddDays(2);
        var draft = await owner.PostAsJsonAsync("/api/access-review/drafts", new
        {
            state.Revision,
            days = 30,
            versions = new[] { grant.Version!.Value },
            until
        });
        var preview = (await draft.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<PolicyPreviewResponse>())!;
        var saved = await owner.PostAsJsonAsync("/api/proposals/save/" + preview.Id, new { title = "Shorten access" });
        var proposal = (await saved.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ProposalResponse>())!;
        Assert.Equal(30, proposal.Plan.Days);
        Assert.Equal(state.Revision, host.Admin.Read().Revision);
        await host.RestartAsync();
        var shorter = DateTimeOffset.FromUnixTimeMilliseconds(until.AddDays(-1).ToUnixTimeMilliseconds());
        host.Admin.Allow(grant.Role, grant.Tool.Id, grant.Rules, shorter);
        var revision = host.Admin.Read().Revision;
        using var client = host.Client(token);
        var path = "/api/proposals/" + proposal.Id + "/1";
        var inspected = (await client.GetFromJsonAsync<ProposalComparisonResponse>(path))!;
        var key = Assert.Single(inspected.Conflicts);
        Assert.Equal(shorter, Assert.Single(inspected.Current).Edit.Expires);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync(path + "/resume", new { revision, apply = new[] { key } })).StatusCode);
        (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
        Assert.Equal(shorter, Assert.Single(host.Admin.Read().Grants).Expires);
        Assert.Equal(revision, host.Admin.Read().Revision);
    }

    [Fact]
    public async Task SubmittedApprovalReferencesKeepTheirStoredAndWireFormatAfterRestartAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var owner = host.Accounts.Issue(new(new("author"), "Administrator"));
        var peer = host.Accounts.Issue(new(new("peer"), "Administrator"));
        host.Admin.Review(new(new("jira"), new("read")), true);
        await using (var client = await GatewayTests.ClientAsync(host.Endpoint, token))
            Assert.Contains("Approval required", await GatewayTests.ReadAsync(client, "jira"));

        var reference = Assert.Single(host.Reviews.Waiting(false)).Id.Value.ToString("N");
        using var author = host.Client(owner);
        var saved = await SaveAsync(author, host.Admin.Read().Revision);
        (await author.PostAsync($"/api/proposals/{saved.Id}/1/submit", null)).EnsureSuccessStatusCode();
        using (var connection = host.Resolve<Persistence.IDatabase>().Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT submission FROM proposals";
            using var document = System.Text.Json.JsonDocument.Parse((string)command.ExecuteScalar()!);
            Assert.Equal(reference, document.RootElement.GetProperty("Approvals")[0].GetString());
        }

        await host.RestartAsync();
        using var reviewer = host.Client(peer);
        var inbox = await reviewer.GetFromJsonAsync<ProposalResponse[]>("/api/proposals/inbox");
        Assert.Equal(reference, Assert.Single(Assert.Single(inbox!).Submission!.Approvals));
    }
}
