using System.Reflection;
using System.Text.Json;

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
        var version = typeof(AdminEndpoints).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion.Split('+')[0];
        app.MapGet("/version", () => Results.Text($"v{version}"));
        var read = app.MapGroup("/api")
            .RequireAuthorization(GatewayAuthentication.OPERATOR);
        read.MapGet("/access-review",
            (IAuditAdministration admin, int days) =>
                AccessReportResponse.Map(admin.AccessReview(days)));
        read.MapGet("/state",
            (IAdministration admin) => AdminMapper.Directory(admin.Read()));
        read.MapGet("/audit", (IAuditAdministration admin,
            long? before, string? query, bool? unresolved) =>
            admin.Search(before, query, unresolved == true).Select(AdminMapper.Call));
        read.MapGet("/audit/{correlation}",
            (string correlation, IAuditAdministration admin) =>
            TimelineResponse.From(admin.Timeline(correlation)));
        read.MapGet("/metrics",
            (IAuditAdministration admin) =>
                admin.Metrics().Select(ServiceMetricResponse.From).ToArray());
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
        read.MapGet("/changes",
            (IAuditAdministration admin) =>
                admin.Changes().Select(ChangeResponse.From).ToArray());
        read.MapGet("/operators", (IAccountAdministration admin) => admin.Operators()
            .Select(o => new { Name = o.Id.Value, o.Permission, o.Registration }));
        read.MapPost("/preview", (JsonElement sample, IAdministration admin) =>
        {
            var input = PreviewRequest.Read(sample);
            var state = admin.Read();
            var decision = state.Evaluate(new(input.Agent),
                input.Tool, AdminMapper.Arguments(input.Arguments));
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
        api.MapDelete("/operators/{name}",
            (string name, string? registration, IAccountAdministration admin) =>
        {
            admin.RevokeOperator(new(name),
                registration == null ? null : new(registration));
            return Results.NoContent();
        });
        api.MapPost("/agents", (AgentRequest input, IAccountAdministration admin) =>
            new TokenResponse(admin.Create(new(input.Agent))));
        api.MapDelete("/agents/{agent}",
            (string agent, long? revision, IAccountAdministration admin) =>
        {
            admin.Remove(new(agent), revision);
            return Results.NoContent();
        });
        api.MapGet("/agents/{agent}/credentials",
            (string agent, IAccountAdministration admin) =>
            CredentialActivityResponse.From(admin.Credentials(new(agent))));
        api.MapPost("/agents/{agent}/handover/{current:guid}/{action}",
            (string agent, Guid current, string action, IAccountAdministration admin) =>
                {
                    if (action is not ("finish" or "cancel"))
                    {
                        throw new ArgumentException("Choose finish or cancel.");
                    }
                    admin.CloseHandover(new(agent), new(current), action == "cancel");
                    return Results.NoContent();
                });
        api.MapPost("/agents/{agent}/handover",
            (string agent, long? revision, HandoverRequest input,
                IAccountAdministration admin) =>
                new TokenResponse(admin.StartHandover(
                    new(agent), new(input.Until), revision)));
        api.MapPost("/agents/{agent}/rotate",
            (string agent, long? revision, IAccountAdministration admin) =>
            new TokenResponse(admin.Rotate(new(agent), revision)));
        api.MapPost("/agents/{agent}/suspension/{suspended:bool}",
            (string agent, bool suspended, long? revision,
                IAccountAdministration admin) =>
            {
                admin.Suspend(new(agent), suspended, revision);
                return Results.NoContent();
            });
        read.MapGet("/deliveries",
            (IDeliveryMonitor monitor) =>
                DeliveryStatusResponse.From(monitor.Status()));
        read.MapGet("/alerts",
            (IApprovalAdministration admin) =>
                OperatorAlertsResponse.From(admin.Alerts()));
        read.MapGet("/approvals", (IApprovalAdministration admin, bool? expiring) =>
            (expiring.HasValue ? admin.Waiting(expiring.Value) : admin.Approvals())
                .Select(ApprovalResponse.From).ToArray());
        read.MapGet("/approvals/{id:guid}", (Guid id, IApprovalAdministration admin) =>
            ApprovalResponse.From(admin.Waiting(false)
                .SingleOrDefault(a => a.Id.Value == id)
                ?? throw new ConflictException(
                    "This operation no longer awaits a decision.")))
            .RequireAuthorization(OperatorAccount.REVIEW);
        read.MapPost("/approvals/{id:guid}",
            (Guid id, DecisionRequest input, IApprovalAdministration admin) =>
            {
                admin.Decide(new(id), input.Approve, new(input.Reason));
                return Results.NoContent();
            }).RequireAuthorization(OperatorAccount.REVIEW);
        api.MapPost("/review", (ReviewRequest input, IAdministration admin) =>
        {
            admin.Review(new(new(input.Source), new(input.Tool)), input.Review,
                input.Projection == null ? default : [.. input.Projection.Distinct()
                    .Select(field => new ParameterName(field))],
                input.Condition?.ToCondition());
            return Results.NoContent();
        });
        api.MapPost("/agents/{agent}/budget/{limit:int}",
            (string agent, int limit, long? revision,
                IAccountAdministration admin) =>
            {
                admin.Budget(new(agent), limit, revision);
                return Results.NoContent();
            });
        api.MapPost("/services/{source}/capacity/{limit:int}",
            (string source, int limit, long? revision,
                ICatalogAdministration admin) =>
            {
                admin.Capacity(new(source), limit, revision);
                return Results.NoContent();
            });
        api.MapGet("/services/{source}/monitor",
            (string source, ICatalogAdministration admin) =>
            CatalogStatusResponse.From(admin.Monitor(new(source))));
        api.MapPost("/services/{source}/monitor/{minutes:int}",
            (string source, int minutes, long? revision, int? expectedMinutes,
                ICatalogAdministration admin) =>
            {
                admin.Schedule(new(source), minutes, revision, expectedMinutes);
                return Results.NoContent();
            });
        api.MapPost("/services/{source}/catalog",
            async (string source, ICatalogAdministration admin,
                CancellationToken token) =>
                CatalogReviewResponse
                    .From(await admin.ReviewCatalogAsync(new(source), null, token)));
        api.MapPost("/services/{source}/catalog/{confirmation}",
            async (string source, string confirmation,
                ICatalogAdministration admin, CancellationToken token) =>
                CatalogReviewResponse.From(await admin
                    .ReviewCatalogAsync(new(source), confirmation, token)));
        api.MapPost("/services/{source}/compare",
            async (string source, ICatalogAdministration admin,
                CancellationToken token) =>
                (await admin.CompareAsync(new(source), token))
                    .Select(CatalogChangeResponse.From).ToArray());
        api.MapPost("/services/{source}/suspension/{disabled:bool}",
            (string source, bool disabled, long? revision,
                ICatalogAdministration admin) =>
            {
                admin.Disable(new(source), disabled, revision);
                return Results.NoContent();
            });
        api.MapDelete("/services/{source}",
            (string source, long? revision, ICatalogAdministration admin) =>
        {
            admin.Disconnect(new(source), revision);
            return Results.NoContent();
        });
        api.MapPost("/openapi/inspect", (string[] documents) =>
            documents.Length == 1
                ? OpenApiReader.Inspect(documents[0])
                : throw new ArgumentException("Provide one definition."));
        api.MapPost("/openapi/preview",
            (ImportRequest input, ICatalogAdministration admin) =>
            CatalogChangeResponse.From(admin.Import(input.Bind(),
                input.Key == null ? null : new(input.Key), false)));
        api.MapPost("/openapi", (ImportRequest input, ICatalogAdministration admin) =>
        {
            admin.Import(input.Bind(), input.Key == null ? null : new(input.Key), true);
            return Results.NoContent();
        });
        api.MapPost("/audit/{correlation}/findings",
            (string correlation, FindingRequest input, IAuditAdministration admin) =>
            {
                admin.RecordFinding(correlation, new(input.Result), new(input.Evidence));
                return Results.NoContent();
            });
        api.MapGet("/suites", (IAdministration admin) =>
            admin.Suites().Select(SuiteRequest.From));
        api.MapPost("/suites", (JsonElement input, IAdministration admin) =>
            SuiteRequest.From(admin.SaveSuite(SuiteRequest.Read(input).ToSuite())));
        api.MapPost("/access-review/drafts",
            (ReviewSelection input, IPolicyEditor editor) =>
            PolicyPreviewResponse.From(
                editor.StageReview(input.Revision, input.Days, [.. (input.Versions ?? [])
                    .Select(value => new PermissionVersion(value))], input.Until)));
        api.MapGet("/policy-history",
            (IPolicyEditor editor, long? before, long? revision, string? actor,
            string? agent, string? role, string? tool, string? version) =>
            editor.History(new(before, revision, actor, agent, role, tool, version))
                .Select(PolicyRevisionResponse.From).ToArray());
        api.MapPost("/policy-history/{revision:long}/reverse",
            (long revision, string[] keys, IPolicyEditor editor) =>
                PolicyPreviewResponse.From(editor.Revert(revision, [.. keys])));
        api.MapPost("/baselines/{name}/{version:long}/exceptions",
            (string name, long version, ExceptionRequest input, IPolicyEditor editor) =>
            {
                editor.Except(name, version, input.Revision,
                    input.Key, input.Reason, input.Until);
                return Results.NoContent();
            });
        api.MapPost("/baselines/{name}/{version:long}/correct",
            (string name, long version, CorrectionRequest input, IPolicyEditor editor) =>
                PolicyPreviewResponse.From(editor.Correct(name,
                    version, input.Revision, [.. input.Keys ?? []])));

        api.MapGet("/baselines",
            (IPolicyEditor editor) =>
                editor.Baselines().Select(BaselineVersionResponse.From).ToArray());
        api.MapPost("/baselines", (PinRequest input, IPolicyEditor editor) =>
            RoleBaselineResponse.From(editor.Pin(input.Name,
                new(input.Role), input.Revision, input.Replace)));
        api.MapGet("/baselines/{name}/{version:long}",
            (string name, long version, IPolicyEditor editor) =>
            RoleComparisonResponse.From(editor.CompareRole(name, version)));

        api.MapPost("/role-templates/inspect",
            (JsonElement input) => TemplateImport.ReadFile(input));

        api.MapPost("/role-templates/import",
            (TemplateImport input, IPolicyEditor editor) =>
            TemplatePreviewResponse.From(
                editor.Import(input.Read(), new(input.Role),
                    input.Mappings(), [.. input.Selected ?? []])));

        api.MapPost("/role-templates/export",
            (TemplateSelection selection, IPolicyEditor editor) =>
            RoleTemplateResponse
                .From(editor.Export(new(selection.Role), [.. selection.Tools ?? []])));

        var proposals = api.MapGroup("/proposals").RequireAuthorization(policy =>
            policy.RequireClaim(System.Security.Claims.ClaimTypes.NameIdentifier));
        proposals.MapPost("/{id:guid}/{version:long}/review",
            (Guid id, long version, IPolicyEditor editor) =>
                PolicyPreviewResponse.From(editor.ReviewRequest(new(id), version)));

        proposals.MapGet("/inbox",
            (IPolicyEditor editor) =>
                editor.Inbox().Select(ProposalResponse.From).ToArray());
        proposals.MapPost("/{id:guid}/{version:long}/submit",
            (Guid id, long version, IPolicyEditor editor) =>
            {
                editor.Submit(new(id), version);
                return Results.NoContent();
            });
        proposals.MapPost("/{id:guid}/{version:long}/actions/{action}",
            (Guid id, long version, string action, IPolicyEditor editor) =>
            {
                editor.Respond(new(id), version, action);
                return Results.NoContent();
            });

        proposals.MapGet("", (IPolicyEditor editor) =>
            editor.Proposals().Select(ProposalResponse.From).ToArray());
        proposals.MapPost("/save/{id:guid}",
            (Guid id, ProposalName input, IPolicyEditor editor) =>
                ProposalResponse.From(editor.Save(new(id), input.Title)));
        proposals.MapPost("/{id:guid}/{version:long}/rename",
            (Guid id, long version, ProposalName input, IPolicyEditor editor) =>
                ProposalResponse.From(editor.Rename(new(id), version, input.Title)));
        proposals.MapGet("/{id:guid}/{version:long}",
            (Guid id, long version, IPolicyEditor editor) =>
                ProposalComparisonResponse.From(editor.Inspect(new(id), version)));
        proposals.MapPost("/{id:guid}/{version:long}/resume",
            (Guid id, long version, ProposalResolution input, IPolicyEditor editor) =>
                PolicyPreviewResponse.From(
                    editor.Resume(new(id), version, input.Revision,
                        [.. input.Apply ?? []], [.. input.Omit ?? []])));
        proposals.MapDelete("/{id:guid}/{version:long}",
            (Guid id, long version, IPolicyEditor editor) =>
        {
            editor.Discard(new(id), version);
            return Results.NoContent();
        });
        api.MapPost("/drafts", (DraftRequest input, IPolicyEditor editor) =>
        {
            ArgumentNullException.ThrowIfNull(input.Edits);
            return PolicyPreviewResponse.From(editor.Stage(input.Revision,
                [.. input.Edits.Select(edit =>
                (edit ?? throw new ArgumentException("Supply an edit.")).ToEdit())]));
        });
        api.MapPost("/drafts/{id:guid}/test",
            (Guid id, JsonElement sample, IPolicyEditor editor) =>
        {
            var input = PreviewRequest.Read(sample);
            var (before, after) = editor.Compare(new(id), new(input.Agent),
                input.Tool, AdminMapper.Arguments(input.Arguments));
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
            editor.Publish(new(id));
            return Results.NoContent();
        });
        api.MapPost("/drafts/{id:guid}/reverse",
            (Guid id, IPolicyEditor editor) =>
                PolicyPreviewResponse.From(editor.Reverse(new(id))));
        api.MapPost("/audit/{correlation}/lookup",
            async (string correlation,
                IAuditAdministration admin, CancellationToken token) =>
                Results.Ok(new
                {
                    outcome =
                    (await admin.LookupAsync(correlation, token)).Value
                }));
        api.MapPost("/services", ConnectAsync);
        api.MapPost("/refresh", RefreshAsync);
        api.MapPost("/assign", (AssignmentRequest input, IAdministration admin) =>
        {
            admin.Assign(AdminMapper.Binding(input), true,
                input.Condition?.ToCondition());
            return Results.NoContent();
        });
        api.MapPost("/revoke", (AssignmentRequest input, IAdministration admin) =>
        {
            admin.Assign(AdminMapper.Binding(input), false,
                input.Condition?.ToCondition());
            return Results.NoContent();
        });
        api.MapPost("/grant", (PolicyContract input, IAdministration admin) =>
        {
            admin.Allow(new(input.Role), new(new(input.Source), new(input.Tool)),
                AdminMapper.Rules(input.Rules), input.Expires,
                input.Condition?.ToCondition());
            return Results.NoContent();
        });
        api.MapPost("/deny", (PolicyContract input, IAdministration admin) =>
        {
            admin.Deny(new(input.Role), new(new(input.Source), new(input.Tool)),
                input.Condition?.ToCondition());
            return Results.NoContent();
        });
    }

    private static async Task<IResult> ConnectAsync(
        ConnectRequest input,
        ICatalogAdministration admin,
        CancellationToken cancellationToken)
    {
        var service = new Service(new(input.Source),
            new(new Uri(input.Endpoint, UriKind.Absolute)));
        await admin.ConnectAsync(service, new(input.Key), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RefreshAsync(
        RefreshRequest input,
        long? revision,
        ICatalogAdministration admin,
        CancellationToken cancellationToken)
    {
        var replacement = input.Key == null ? null : new ServiceKey(input.Key);
        await admin.RefreshAsync(new(input.Source), replacement,
            cancellationToken, revision);
        return Results.NoContent();
    }
}
