using System.Collections.Immutable;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Keeps one short-lived comparison per administrator on the active host.
/// </summary>
public sealed class PolicyEditor : IPolicyEditor, IDisposable
{
    /// <summary>
    /// Creates an isolated policy workspace.
    /// </summary>
    /// <param name="registry">
    /// The active policy store.
    /// </param>
    /// <param name="reviews">
    /// Current approval references.
    /// </param>
    /// <param name="reports">
    /// Evidence of permission use.
    /// </param>
    /// <param name="baselines">
    /// Pinned role versions and exceptions.
    /// </param>
    /// <param name="actor">
    /// The authenticated editor.
    /// </param>
    /// <param name="clock">
    /// The clock governing review expiration.
    /// </param>
    /// <param name="proposals">
    /// Private proposal storage.
    /// </param>
    public PolicyEditor(
        IPolicyStore registry,
        IApprovalStore reviews,
        IAccessReportReader reports,
        IBaselineStore baselines,
        ICurrentOperator actor,
        TimeProvider clock,
        IProposalStore proposals)
    {
        _reviews = reviews ?? throw new ArgumentNullException(nameof(reviews));
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _baselines = baselines ?? throw new ArgumentNullException(nameof(baselines));
        _proposals = proposals ?? throw new ArgumentNullException(nameof(proposals));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _actor = actor ?? throw new ArgumentNullException(nameof(actor));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _drafts = new(clock);
        _published = new(clock);
    }

    /// <inheritdoc/>
    public ImmutableArray<PolicyRevision> History(HistoryQuery query) =>
        _registry.History(query);

    /// <inheritdoc/>
    public PolicyPreview Revert(long revision, ImmutableArray<string> keys)
    {
        var retained = History(new(Revision: revision)).SingleOrDefault()
            ?? throw new ConflictException(
                "This policy revision is no longer available.");
        var state = _registry.Workspace();
        return StageCore(state.Directory, state.Directory.Revision,
            retained.Reverse(state, keys), null,
            null, $"Reversal of revision {revision}");
    }

    /// <inheritdoc/>
    public PolicyPreview Stage(long revision, ImmutableArray<PolicyEdit> edits) =>
        StageCore(_registry.Read(), revision, edits, null, null);

    /// <inheritdoc/>
    public PolicyPreview StageReview(
        long revision,
        int days,
        ImmutableArray<PermissionVersion> versions,
        DateTimeOffset? until)
    {
        var selection = _reports.AccessReview(days).Select(versions);
        var state = _registry.Read();
        return StageCore(state, revision,
            selection.Edits(state, until), selection, until);
    }

    private PolicyPreview StageCore(
        DirectorySnapshot state,
        long revision,
        ImmutableArray<PolicyEdit> edits,
        AccessReport? selection,
        DateTimeOffset? until,
        string source = "Draft",
        ProposalReference? proposal = null,
        Submission? submission = null)
    {
        if (state.Revision != revision)
        {
            throw new ConflictException("Refresh and compare the latest policy.");
        }
        var draft = PolicyDraft.Create(state, edits, _reviews.ActiveReviews());
        var checks = _registry.Suites().Select(s => s.Check(draft.Before, draft.After));
        var review = selection == null ? null :
            ReviewEvidence.Compare(draft, selection, until);
        draft = draft with
        {
            Preview = draft.Preview with
            {
                Checks = [.. checks],
                Review = review,
                Proposal = proposal,
                Source = selection == null ? source : "Access review"
            }
        };
        if (submission != null)
        {
            submission.Verify(revision, draft.Preview, _clock.GetUtcNow());
            if (draft.Preview.Until > submission.Until)
                draft = draft with
                {
                    Preview =
                    draft.Preview with { Until = submission.Until }
                };
        }
        _drafts.Put(OperatorKey, draft.Preview.Until, draft);
        return draft.Preview;
    }

    /// <inheritdoc/>
    public (AccessDecision Before, AccessDecision After) Compare(
        DraftId id,
        AgentId agent,
        string tool,
        ImmutableArray<Argument> arguments)
    {
        var draft = Get(id);
        return (draft.Before.Evaluate(agent, tool, arguments),
            draft.After.Evaluate(agent, tool, arguments));
    }

    /// <inheritdoc/>
    public void Publish(DraftId id)
    {
        var draft = Get(id);
        var revision = _registry.Publish(draft);
        _published.Put(OperatorKey, draft.Preview.Until,
            new(id, revision, draft.Inverse));
        _drafts.Remove(OperatorKey, draft);
    }

    /// <inheritdoc/>
    public PolicyPreview Reverse(DraftId id)
    {
        if (_published.Get(OperatorKey) is not { } saved || saved.Id != id)
        {
            throw new ConflictException("No recent publication is available to reverse.");
        }
        return StageCore(_registry.Read(), saved.Revision, saved.Inverse,
            null, null, $"Reversal of revision {saved.Revision}");
    }

    /// <inheritdoc/>
    public ImmutableArray<Proposal> Proposals() => _proposals.Proposals();

    /// <inheritdoc/>
    public Proposal Save(DraftId id, string title)
    {
        var draft = Get(id);
        if (draft.Preview.Proposal?.Author != null)
            throw new ConflictException("Only the author can revise a submission.");
        var plan = ProposalPlan.Capture(_registry.Workspace(), draft);
        return _proposals.Save(Proposal.Label(title), plan);
    }

    /// <inheritdoc/>
    public Proposal Rename(ProposalId id, long version, string title) =>
        _proposals.Rename(id, version, Proposal.Label(title));

    /// <inheritdoc/>
    public void Discard(ProposalId id, long version) => _proposals.Discard(id, version);

    /// <inheritdoc/>
    public ProposalComparison Inspect(ProposalId id, long version)
    {
        var item = Proposals().SingleOrDefault(p => p.Id == id &&
            p.Version == version && p.Submission == null)
            ?? throw new ConflictException("Refresh your saved proposals.");
        return ProposalComparison.Inspect(item, _registry.Workspace());
    }

    /// <inheritdoc/>
    public PolicyPreview Resume(
        ProposalId id,
        long version,
        long revision,
        ImmutableArray<string> apply,
        ImmutableArray<string> omit)
    {
        var comparison = Inspect(id, version);
        var edits = comparison.Resolve(revision, apply, omit);
        return ResumeCore(comparison, edits);
    }

    private PolicyPreview ResumeCore(
        ProposalComparison comparison,
        ImmutableArray<PolicyEdit> edits)
    {
        var item = comparison.Proposal;
        var state = _registry.Read();
        AccessReport? selection = null;
        if (item.Plan.Days is int days)
        {
            var keys = edits.Select(e => e.Key).ToHashSet();
            var versions = comparison.Current.Where(p =>
                keys.Contains(p.Edit.Key)).Select(p => p.Version
                ?? throw new ConflictException("Selected access no longer exists."));
            selection = _reports.AccessReview(days).Select([.. versions]);
            edits = selection.Edits(state, item.Plan.Until);
        }
        return StageCore(state, comparison.Revision, edits, selection, item.Plan.Until,
            item.Plan.Source, new(item.Id, item.Version)
            {
                Author =
                item.Submission == null ? null : item.Author
            }, item.Submission);
    }

    /// <inheritdoc/>
    public ImmutableArray<Proposal> Inbox() => _proposals.Inbox();

    /// <inheritdoc/>
    public void Submit(ProposalId id, long version)
    {
        var comparison = Inspect(id, version);
        var preview = ResumeCore(comparison,
            comparison.Resolve(comparison.Revision, [], []));
        _proposals.Submit(id, version,
            new(comparison.Revision, preview.Until, [.. preview.Impact],
            [.. preview.Approvals], preview.Checks));
    }

    /// <inheritdoc/>
    public void Respond(
        ProposalId id,
        long version,
        string action) => _proposals.Respond(id, version, action);

    /// <inheritdoc/>
    public PolicyPreview ReviewRequest(ProposalId id, long version)
    {
        var item = Inbox().SingleOrDefault(p => p.Id == id && p.Version == version)
            ?? throw new ConflictException(
                "A different named administrator must review a pending request.");
        var comparison = ProposalComparison.Inspect(item, _registry.Workspace());
        return ResumeCore(comparison, comparison.Resolve(comparison.Revision, [], []));
    }

    /// <inheritdoc/>
    public RoleTemplate Export(RoleId role, ImmutableArray<string> tools) =>
        RoleTemplate.Export(_registry.Read(), role, tools);

    /// <inheritdoc/>
    public TemplatePreview Import(
        RoleTemplate template,
        RoleId role,
        ImmutableArray<SourceMapping> sources,
        ImmutableArray<string> selected)
    {
        ArgumentNullException.ThrowIfNull(template);
        var state = _registry.Read();
        var edits = template.Import(state, role, sources, selected);
        var members = state.Assignments.Where(a => a.Role == role)
            .Select(a => $"{a.Agent.Value} / {a.Project.Value}" +
            (a.Expires == null ? "" : $" until {a.Expires:O}") +
                (state.Suspended.Contains(a.Agent) ? " (suspended)" : ""));
        return new([.. members], edits.IsEmpty ? null : StageCore(state,
            state.Revision, edits, null, null, $"Template {template.Role}"));
    }

    /// <inheritdoc/>
    public ImmutableArray<BaselineVersion> Baselines() => _baselines.Baselines();

    /// <inheritdoc/>
    public RoleBaseline Pin(
        string name,
        RoleId role,
        long revision,
        long replace) => _baselines.Pin(name, role, revision, replace);

    /// <inheritdoc/>
    public RoleComparison CompareRole(
        string name,
        long version) => _baselines.CompareRole(name, version);

    /// <inheritdoc/>
    public void Except(
        string name,
        long version,
        long revision,
        string key,
        string reason,
        DateTimeOffset until) =>
        _baselines.Except(name, version, revision, key, reason, until);

    /// <inheritdoc/>
    public PolicyPreview Correct(
        string name,
        long version,
        long revision,
        ImmutableArray<string> keys)
    {
        var edits = CompareRole(name, version).Select(revision, keys);
        return StageCore(_registry.Read(), revision, edits,
            null, null, $"Baseline {name} v{version}");
    }

    private string OperatorKey =>
        _actor.Registration is string id ? "named/" + id : _actor.Name;

    private PolicyDraft Get(DraftId id)
    {
        if (_drafts.Get(OperatorKey) is not { } draft || draft.Preview.Id != id ||
            draft.Before.Revision != _registry.Read().Revision)
        {
            throw new ConflictException(
                "This comparison is stale. Refresh and review the change again.");
        }
        return draft;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _drafts.Dispose();
        _published.Dispose();
    }

    private readonly EditorCache<PolicyDraft> _drafts;
    private readonly EditorCache<PublishedEdits> _published;

    private readonly IProposalStore _proposals;
    private readonly IPolicyStore _registry;
    private readonly IApprovalStore _reviews;
    private readonly IAccessReportReader _reports;
    private readonly IBaselineStore _baselines;
    private readonly ICurrentOperator _actor;
    private readonly TimeProvider _clock;
}
