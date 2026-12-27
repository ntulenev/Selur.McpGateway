using System.Reflection;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Security;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Routing;

/// <summary>
/// Maps the operator console to authenticated application use cases.
/// </summary>
internal static class AdminEndpoints
{
    /// <summary>
    /// Registers the public version and restricted administration API.
    /// </summary>
    /// <param name="app">
    /// The gateway host.
    /// </param>
    internal static void MapAdministration(this WebApplication app)
    {
        var version = typeof(AdminEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion.Split('+')[0];
        app.MapGet("/version", () => Results.Text($"v{version}"));
        var read = app.MapGroup("/api").RequireAuthorization(GatewayAuthentication.OPERATOR);
        read.MapGet("/access-review", (IAuditAdministration admin, int days) => admin.AccessReview(days));
        read.MapGet("/state", (IAdministration admin) => AdminMapper.Directory(admin.Read()));
        read.MapGet("/audit", (IAuditAdministration admin, long? before, string? query, bool? unresolved) =>
            admin.Search(before, query, unresolved == true).Select(AdminMapper.Call));
        read.MapGet("/audit/{correlation}", (string correlation, IAuditAdministration admin) =>
            admin.Timeline(correlation));
        read.MapGet("/metrics", (IAuditAdministration admin) => admin.Metrics());
        app.MapGet("/ready", (IAdministration admin) =>
        {
            try
            {
                _ = admin.Read();
                return Results.Ok();
            }
            catch (Exception)
            {
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        });
        read.MapGet("/changes", (IAuditAdministration admin) => admin.Changes());
        read.MapGet("/operators", (IAccountAdministration admin) => admin.Operators()
            .Select(o => new OperatorRequest(o.Id.Value, o.Permission)));
        read.MapPost("/preview", (PreviewRequest input, IAdministration admin) =>
        {
            var state = admin.Read();
            var decision = state.Evaluate(new(input.Agent), input.Tool, AdminMapper.Arguments(input.Arguments));
            var match = decision.Binding;
            return Results.Ok(new
            {
                allowed = match.HasValue,
                decision.Reason,
                decision.Result,
                state.Revision,
                state.AsOf,
                role = match?.Grant.Role.Value,
                project = match?.Assignment.Project.Value,
                assignmentExpires = match?.Assignment.Expires,
                grantExpires = match?.Grant.Expires
            });
        });
        var api = read.MapGroup("").RequireAuthorization(OperatorAccount.ADMIN);
        api.MapPost("/operators", (OperatorRequest input, IAccountAdministration admin) =>
            new TokenResponse(admin.Issue(new(new(input.Name), input.Permission))));
        api.MapDelete("/operators/{name}", (string name, IAccountAdministration admin) =>
        {
            admin.RevokeOperator(new(name));
            return Results.NoContent();
        });
        api.MapPost("/agents", (AgentRequest input, IAccountAdministration admin) =>
            new TokenResponse(admin.Create(new(input.Agent))));
        api.MapDelete("/agents/{agent}", (string agent, IAccountAdministration admin) =>
        {
            admin.Remove(new(agent));
            return Results.NoContent();
        });
        api.MapGet("/agents/{agent}/credentials", (string agent, IAccountAdministration admin) =>
            admin.Credentials(new(agent)));
        api.MapPost("/agents/{agent}/handover/{current:guid}/{action}",
            (string agent, Guid current, string action, IAccountAdministration admin) =>
            {
                if (action is not ("finish" or "cancel"))
                {
                    throw new ArgumentException("Choose finish or cancel.");
                }
                admin.CloseHandover(new(agent), current, action == "cancel");
                return Results.NoContent();
            });
        api.MapPost("/agents/{agent}/handover", (string agent, HandoverRequest input, IAccountAdministration admin) =>
            new TokenResponse(admin.StartHandover(new(agent), new(input.Until))));
        api.MapPost("/agents/{agent}/rotate", (string agent, IAccountAdministration admin) =>
            new TokenResponse(admin.Rotate(new(agent))));
        api.MapPost("/agents/{agent}/suspension/{suspended:bool}", (string agent, bool suspended, IAccountAdministration admin) =>
        {
            admin.Suspend(new(agent), suspended);
            return Results.NoContent();
        });
        read.MapGet("/deliveries", (IDeliveryMonitor monitor) => monitor.Status());
        read.MapGet("/alerts", (IApprovalAdministration admin) => admin.Alerts());
        read.MapGet("/approvals", (IApprovalAdministration admin, bool? expiring) =>
            expiring.HasValue ? admin.Waiting(expiring.Value) : admin.Approvals());
        read.MapGet("/approvals/{id:guid}", (Guid id, IApprovalAdministration admin) =>
            admin.Waiting(false).SingleOrDefault(a => a.Id == id.ToString("N"))
                ?? throw new ConflictException("This operation no longer awaits a decision."))
            .RequireAuthorization(OperatorAccount.REVIEW);
        read.MapPost("/approvals/{id:guid}", (Guid id, DecisionRequest input, IApprovalAdministration admin) =>
        {
            admin.Decide(id, input.Approve, input.Reason);
            return Results.NoContent();
        }).RequireAuthorization(OperatorAccount.REVIEW);
        api.MapPost("/review", (ReviewRequest input, IAdministration admin) =>
        {
            admin.Review(new(new(input.Source), new(input.Tool)), input.Review,
                input.Projection == null ? default : [.. input.Projection.Distinct().Select(field => new ParameterName(field))]);
            return Results.NoContent();
        });
        api.MapPost("/agents/{agent}/budget/{limit:int}", (string agent, int limit, IAccountAdministration admin) =>
        {
            admin.Budget(new(agent), limit);
            return Results.NoContent();
        });
        api.MapPost("/services/{source}/capacity/{limit:int}", (string source, int limit, ICatalogAdministration admin) =>
        {
            admin.Capacity(new(source), limit);
            return Results.NoContent();
        });
        api.MapGet("/services/{source}/monitor", (string source, ICatalogAdministration admin) =>
            admin.Monitor(new(source)));
        api.MapPost("/services/{source}/monitor/{minutes:int}", (string source, int minutes, ICatalogAdministration admin) =>
        {
            admin.Schedule(new(source), minutes);
            return Results.NoContent();
        });
        api.MapPost("/services/{source}/catalog", (string source, ICatalogAdministration admin, CancellationToken token) =>
            admin.ReviewCatalogAsync(new(source), null, token));
        api.MapPost("/services/{source}/catalog/{confirmation}",
            (string source, string confirmation, ICatalogAdministration admin, CancellationToken token) =>
                admin.ReviewCatalogAsync(new(source), confirmation, token));
        api.MapPost("/services/{source}/compare", (string source, ICatalogAdministration admin, CancellationToken token) =>
            admin.CompareAsync(new(source), token));
        api.MapPost("/services/{source}/suspension/{disabled:bool}", (string source, bool disabled, ICatalogAdministration admin) =>
        {
            admin.Disable(new(source), disabled);
            return Results.NoContent();
        });
        api.MapDelete("/services/{source}", (string source, ICatalogAdministration admin) =>
        {
            admin.Disconnect(new(source));
            return Results.NoContent();
        });
        api.MapPost("/openapi/inspect", (string[] documents) =>
            documents.Length == 1 ? OpenApiReader.Inspect(documents[0]) : throw new ArgumentException("Provide one definition."));
        api.MapPost("/openapi/preview", (ImportRequest input, ICatalogAdministration admin) =>
            admin.Import(input.Bind(), input.Key == null ? null : new(input.Key), false));
        api.MapPost("/openapi", (ImportRequest input, ICatalogAdministration admin) =>
        {
            admin.Import(input.Bind(), input.Key == null ? null : new(input.Key), true);
            return Results.NoContent();
        });
        api.MapPost("/audit/{correlation}/findings", (string correlation, FindingRequest input, IAuditAdministration admin) =>
        {
            admin.RecordFinding(correlation, input.Result, input.Evidence);
            return Results.NoContent();
        });
        api.MapGet("/suites", (IAdministration admin) => admin.Suites().Select(SuiteRequest.From));
        api.MapPost("/suites", (SuiteRequest input, IAdministration admin) =>
            SuiteRequest.From(admin.SaveSuite(input.ToSuite())));
        api.MapPost("/access-review/drafts", (ReviewSelection input, IPolicyEditor editor) =>
            editor.StageReview(input.Revision, input.Days, [.. input.Versions ?? []], input.Until));
        api.MapGet("/policy-history", (IPolicyEditor editor, long? before, long? revision, string? actor,
            string? agent, string? role, string? tool, string? version) =>
            editor.History(new(before, revision, actor, agent, role, tool, version)));
        api.MapPost("/policy-history/{revision:long}/reverse", (long revision, string[] keys, IPolicyEditor editor) =>
            editor.Revert(revision, [.. keys]));
        api.MapPost("/baselines/{name}/{version:long}/exceptions", (string name, long version, ExceptionRequest input, IPolicyEditor editor) =>
        {
            editor.Except(name, version, input.Revision, input.Key, input.Reason, input.Until);
            return Results.NoContent();
        });
        api.MapPost("/baselines/{name}/{version:long}/correct", (string name, long version, CorrectionRequest input, IPolicyEditor editor) =>
            editor.Correct(name, version, input.Revision, [.. input.Keys ?? []]));

        api.MapGet("/baselines", (IPolicyEditor editor) => editor.Baselines());
        api.MapPost("/baselines", (PinRequest input, IPolicyEditor editor) =>
            editor.Pin(input.Name, new(input.Role), input.Revision, input.Replace));
        api.MapGet("/baselines/{name}/{version:long}", (string name, long version, IPolicyEditor editor) =>
            editor.CompareRole(name, version));

        api.MapPost("/role-templates/import", (TemplateImport input, IPolicyEditor editor) =>
            editor.Import(input.Read(), new(input.Role), [.. input.Sources ?? []], [.. input.Selected ?? []]));

        api.MapPost("/role-templates/export", (TemplateSelection selection, IPolicyEditor editor) =>
            editor.Export(new(selection.Role), [.. selection.Tools ?? []]));

        var proposals = api.MapGroup("/proposals").RequireAuthorization(policy =>
            policy.RequireClaim(System.Security.Claims.ClaimTypes.NameIdentifier));
        proposals.MapPost("/{id:guid}/{version:long}/review", (Guid id, long version, IPolicyEditor editor) =>
            editor.ReviewRequest(id, version));

        proposals.MapGet("/inbox", (IPolicyEditor editor) => editor.Inbox());
        proposals.MapPost("/{id:guid}/{version:long}/submit", (Guid id, long version, IPolicyEditor editor) =>
        {
            editor.Submit(id, version);
            return Results.NoContent();
        });
        proposals.MapPost("/{id:guid}/{version:long}/actions/{action}", (Guid id, long version, string action, IPolicyEditor editor) =>
        {
            editor.Respond(id, version, action);
            return Results.NoContent();
        });

        proposals.MapGet("", (IPolicyEditor editor) => editor.Proposals());
        proposals.MapPost("/save/{id:guid}", (Guid id, ProposalName input, IPolicyEditor editor) => editor.Save(id, input.Title));
        proposals.MapPost("/{id:guid}/{version:long}/rename", (Guid id, long version, ProposalName input, IPolicyEditor editor) =>
            editor.Rename(id, version, input.Title));
        proposals.MapGet("/{id:guid}/{version:long}", (Guid id, long version, IPolicyEditor editor) => editor.Inspect(id, version));
        proposals.MapPost("/{id:guid}/{version:long}/resume", (Guid id, long version, ProposalResolution input, IPolicyEditor editor) =>
            editor.Resume(id, version, input.Revision, [.. input.Apply ?? []], [.. input.Omit ?? []]));
        proposals.MapDelete("/{id:guid}/{version:long}", (Guid id, long version, IPolicyEditor editor) =>
        {
            editor.Discard(id, version);
            return Results.NoContent();
        });
        api.MapPost("/drafts", (DraftRequest input, IPolicyEditor editor) =>
        {
            ArgumentNullException.ThrowIfNull(input.Edits);
            return editor.Stage(input.Revision, [.. input.Edits.Select(edit =>
                (edit ?? throw new ArgumentException("Supply an edit.")).ToEdit())]);
        });
        api.MapPost("/drafts/{id:guid}/test", (Guid id, PreviewRequest input, IPolicyEditor editor) =>
        {
            var (before, after) = editor.Compare(id, new(input.Agent), input.Tool, AdminMapper.Arguments(input.Arguments));
            return Results.Ok(new
            {
                before = before.Binding.HasValue,
                after = after.Binding.HasValue,
                beforeReason = before.Reason,
                afterReason = after.Reason,
                beforeResult = before.Result,
                afterResult = after.Result
            });
        });
        api.MapPost("/drafts/{id:guid}/publish", (Guid id, IPolicyEditor editor) =>
        {
            editor.Publish(id);
            return Results.NoContent();
        });
        api.MapPost("/drafts/{id:guid}/reverse", (Guid id, IPolicyEditor editor) => editor.Reverse(id));
        api.MapPost("/audit/{correlation}/lookup", async (string correlation, IAuditAdministration admin, CancellationToken token) =>
            Results.Ok(new { outcome = await admin.LookupAsync(correlation, token) }));
        api.MapPost("/services", ConnectAsync);
        api.MapPost("/refresh", RefreshAsync);
        api.MapPost("/assign", (AssignmentRequest input, IAdministration admin) =>
        {
            admin.Assign(AdminMapper.Binding(input), true);
            return Results.NoContent();
        });
        api.MapPost("/revoke", (AssignmentRequest input, IAdministration admin) =>
        {
            admin.Assign(AdminMapper.Binding(input), false);
            return Results.NoContent();
        });
        api.MapPost("/grant", (PolicyContract input, IAdministration admin) =>
        {
            admin.Allow(new(input.Role), new(new(input.Source), new(input.Tool)), AdminMapper.Rules(input.Rules), input.Expires);
            return Results.NoContent();
        });
        api.MapPost("/deny", (PolicyContract input, IAdministration admin) =>
        {
            admin.Deny(new(input.Role), new(new(input.Source), new(input.Tool)));
            return Results.NoContent();
        });
    }

    private static async Task<IResult> ConnectAsync(ConnectRequest input, ICatalogAdministration admin,
        CancellationToken cancellationToken)
    {
        var service = new Service(new(input.Source), new(new Uri(input.Endpoint, UriKind.Absolute)));
        await admin.ConnectAsync(service, new(input.Key), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RefreshAsync(RefreshRequest input, ICatalogAdministration admin,
        CancellationToken cancellationToken)
    {
        var replacement = input.Key == null ? null : new ServiceKey(input.Key);
        await admin.RefreshAsync(new(input.Source), replacement, cancellationToken);
        return Results.NoContent();
    }
}
