using System.Collections.Concurrent;
using System.Collections.Immutable;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Keeps one short-lived comparison per administrator on the active host.
/// </summary>
public sealed class PolicyEditor : IPolicyEditor
{
    /// <summary>
    /// Creates an isolated policy workspace.
    /// </summary>
    /// <param name="registry">
    /// The active policy store.
    /// </param>
    /// <param name="actor">
    /// The authenticated editor.
    /// </param>
    /// <param name="clock">
    /// The clock governing review expiration.
    /// </param>
    public PolicyEditor(IRegistry registry, ICurrentOperator actor, TimeProvider clock)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _actor = actor ?? throw new ArgumentNullException(nameof(actor));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc/>
    public ImmutableArray<PolicyRevision> History(HistoryQuery query) => _registry.History(query);

    /// <inheritdoc/>
    public PolicyPreview Revert(long revision, ImmutableArray<string> keys)
    {
        var retained = History(new(Revision: revision)).SingleOrDefault()
            ?? throw new ConflictException("This policy revision is no longer available.");
        var state = _registry.Workspace();
        return Stage(state.Directory.Revision, retained.Reverse(state, keys));
    }

    /// <inheritdoc/>
    public PolicyPreview Stage(long revision, ImmutableArray<PolicyEdit> edits) =>
        StageCore(_registry.Read(), revision, edits, null, null);

    /// <inheritdoc/>
    public PolicyPreview StageReview(long revision, int days, ImmutableArray<string> versions, DateTimeOffset? until)
    {
        var selection = _registry.AccessReview(days).Select(versions);
        var state = _registry.Read();
        return StageCore(state, revision, selection.Edits(state, until), selection, until);
    }

    private PolicyPreview StageCore(DirectorySnapshot state, long revision, ImmutableArray<PolicyEdit> edits,
        AccessReport? selection, DateTimeOffset? until)
    {
        if (state.Revision != revision)
        {
            throw new ConflictException("Refresh and compare the latest policy.");
        }
        var draft = PolicyDraft.Create(state, edits, _registry.ActiveReviews());
        var checks = _registry.Suites().Select(s => s.Check(draft.Before, draft.After));
        var review = selection == null ? null : ReviewEvidence.Compare(draft, selection, until);
        draft = draft with { Preview = draft.Preview with { Checks = [.. checks], Review = review } };
        _drafts[_actor.Name] = draft;
        return draft.Preview;
    }

    /// <inheritdoc/>
    public (AccessDecision Before, AccessDecision After) Compare(Guid id, AgentId agent, string tool, ImmutableArray<Argument> arguments)
    {
        var draft = Get(id);
        return (draft.Before.Evaluate(agent, tool, arguments), draft.After.Evaluate(agent, tool, arguments));
    }

    /// <inheritdoc/>
    public void Publish(Guid id)
    {
        var draft = Get(id);
        var revision = _registry.Publish(draft);
        _published[_actor.Name] = (revision, draft);
    }

    /// <inheritdoc/>
    public PolicyPreview Reverse(Guid id)
    {
        if (!_published.TryGetValue(_actor.Name, out var saved) || saved.Draft.Preview.Id != id ||
            saved.Draft.Preview.Until <= _clock.GetUtcNow())
        {
            throw new ConflictException("No recent publication is available to reverse.");
        }
        return Stage(saved.Revision, saved.Draft.Inverse);
    }

    private PolicyDraft Get(Guid id)
    {
        if (!_drafts.TryGetValue(_actor.Name, out var draft) || draft.Preview.Id != id ||
            draft.Preview.Until <= _clock.GetUtcNow() || draft.Before.Revision != _registry.Read().Revision)
        {
            throw new ConflictException("This comparison is stale. Refresh and review the change again.");
        }
        return draft;
    }

    private readonly ConcurrentDictionary<string, PolicyDraft> _drafts = new();
    private readonly ConcurrentDictionary<string, (long Revision, PolicyDraft Draft)> _published = new();

    private readonly IRegistry _registry;
    private readonly ICurrentOperator _actor;
    private readonly TimeProvider _clock;
}
