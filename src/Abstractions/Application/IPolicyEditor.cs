using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Application;

/// <summary>
/// Stages policy edits independently of live access.
/// </summary>
public interface IPolicyEditor
{
    /// <summary>
    /// Creates a comparison for the current operator.
    /// </summary>
    /// <param name="revision">
    /// The policy revision visible to the caller.
    /// </param>
    /// <param name="edits">
    /// The desired changes.
    /// </param>
    PolicyPreview Stage(long revision, ImmutableArray<PolicyEdit> edits);

    /// <summary>
    /// Checks a sample against both snapshots without dispatch.
    /// </summary>
    /// <param name="id">
    /// The reviewed draft.
    /// </param>
    /// <param name="agent">
    /// The simulated agent.
    /// </param>
    /// <param name="tool">
    /// The qualified tool.
    /// </param>
    /// <param name="arguments">
    /// The typed sample inputs.
    /// </param>
    (AccessDecision Before, AccessDecision After) Compare(
        DraftId id,
        AgentId agent,
        string tool,
        ImmutableArray<Argument> arguments);

    /// <summary>
    /// Publishes the previously staged changes.
    /// </summary>
    /// <param name="id">
    /// The current operator's draft reference.
    /// </param>
    void Publish(DraftId id);

    /// <summary>
    /// Stages an inverse change for separate review.
    /// </summary>
    /// <param name="id">
    /// The last published draft reference.
    /// </param>
    PolicyPreview Reverse(DraftId id);

    /// <summary>
    /// Stages a reviewed selection without modifying live access.
    /// </summary>
    /// <param name="revision">
    /// The policy revision from the report.
    /// </param>
    /// <param name="days">
    /// The period to refresh.
    /// </param>
    /// <param name="versions">
    /// The selected permission versions.
    /// </param>
    /// <param name="until">
    /// The new deadline, or null to remove.
    /// </param>
    PolicyPreview StageReview(
        long revision,
        int days,
        ImmutableArray<PermissionVersion> versions,
        DateTimeOffset? until);

    /// <summary>
    /// Returns administrative policy history.
    /// </summary>
    /// <param name="query">
    /// The cursor and optional filters.
    /// </param>
    ImmutableArray<PolicyRevision> History(HistoryQuery query);

    /// <summary>
    /// Compares selected inverse edits against current policy.
    /// </summary>
    /// <param name="revision">
    /// The retained history revision.
    /// </param>
    /// <param name="keys">
    /// The distinct target keys.
    /// </param>
    PolicyPreview Revert(long revision, ImmutableArray<string> keys);

    /// <summary>
    /// Lists the current administrator's saved proposals.
    /// </summary>
    ImmutableArray<Proposal> Proposals();

    /// <summary>
    /// Renames a proposal if the version still matches.
    /// </summary>
    /// <param name="id">
    /// The saved work item.
    /// </param>
    /// <param name="version">
    /// The expected proposal version.
    /// </param>
    /// <param name="title">
    /// The new label.
    /// </param>
    Proposal Rename(ProposalId id, long version, string title);

    /// <summary>
    /// Deletes one private version.
    /// </summary>
    /// <param name="id">
    /// The saved work item.
    /// </param>
    /// <param name="version">
    /// The expected proposal version.
    /// </param>
    void Discard(ProposalId id, long version);

    /// <summary>
    /// Saves the current draft as a private proposal.
    /// </summary>
    /// <param name="id">
    /// The live comparison ID.
    /// </param>
    /// <param name="title">
    /// The private label.
    /// </param>
    Proposal Save(DraftId id, string title);

    /// <summary>
    /// Compares saved, live and requested permissions.
    /// </summary>
    /// <param name="id">
    /// The proposal identifier.
    /// </param>
    /// <param name="version">
    /// The saved version.
    /// </param>
    ProposalComparison Inspect(ProposalId id, long version);

    /// <summary>
    /// Stages an explicitly resolved proposal with fresh checks.
    /// </summary>
    /// <param name="id">
    /// The proposal identifier.
    /// </param>
    /// <param name="version">
    /// The saved version.
    /// </param>
    /// <param name="revision">
    /// The inspected live revision.
    /// </param>
    /// <param name="apply">
    /// Accepted conflicts.
    /// </param>
    /// <param name="omit">
    /// Targets to skip.
    /// </param>
    PolicyPreview Resume(
        ProposalId id,
        long version,
        long revision,
        ImmutableArray<string> apply,
        ImmutableArray<string> omit);

    /// <summary>
    /// Lists pending changes by other named administrators.
    /// </summary>
    ImmutableArray<Proposal> Inbox();

    /// <summary>
    /// Requests peer review for an exact version.
    /// </summary>
    /// <param name="id">
    /// The proposal identifier.
    /// </param>
    /// <param name="version">
    /// The expected proposal version.
    /// </param>
    void Submit(ProposalId id, long version);

    /// <summary>
    /// Withdraws, returns or declines a pending change.
    /// </summary>
    /// <param name="id">
    /// The proposal identifier.
    /// </param>
    /// <param name="version">
    /// The expected proposal version.
    /// </param>
    /// <param name="action">
    /// The requested transition.
    /// </param>
    void Respond(ProposalId id, long version, string action);

    /// <summary>
    /// Compares a submitted request for a second administrator.
    /// </summary>
    /// <param name="id">
    /// The proposal identifier.
    /// </param>
    /// <param name="version">
    /// The submitted version.
    /// </param>
    PolicyPreview ReviewRequest(ProposalId id, long version);

    /// <summary>
    /// Exports a limited selection of MCP grants.
    /// </summary>
    /// <param name="role">
    /// The source role.
    /// </param>
    /// <param name="tools">
    /// The selected qualified tool names.
    /// </param>
    RoleTemplate Export(RoleId role, ImmutableArray<string> tools);

    /// <summary>
    /// Compares selected MCP grants against a destination role.
    /// </summary>
    /// <param name="template">
    /// The portable grants.
    /// </param>
    /// <param name="role">
    /// The local role.
    /// </param>
    /// <param name="sources">
    /// The source prefix mappings.
    /// </param>
    /// <param name="selected">
    /// Selected qualified tool names.
    /// </param>
    TemplatePreview Import(
        RoleTemplate template,
        RoleId role,
        ImmutableArray<SourceMapping> sources,
        ImmutableArray<string> selected);

    /// <summary>
    /// Lists baseline versions in descending order.
    /// </summary>
    ImmutableArray<BaselineVersion> Baselines();

    /// <summary>
    /// Pins a local role or explicitly replaces its latest pinned version.
    /// </summary>
    /// <param name="name">
    /// The baseline identifier.
    /// </param>
    /// <param name="role">
    /// The local role.
    /// </param>
    /// <param name="revision">
    /// The reviewed policy revision.
    /// </param>
    /// <param name="replace">
    /// The version confirmed for replacement, or zero to create.
    /// </param>
    RoleBaseline Pin(string name, RoleId role, long revision, long replace);

    /// <summary>
    /// Compares a retained version with the live directory.
    /// </summary>
    /// <param name="name">
    /// The baseline identifier.
    /// </param>
    /// <param name="version">
    /// The pinned version.
    /// </param>
    RoleComparison CompareRole(string name, long version);

    /// <summary>
    /// Defers review of one observed difference.
    /// </summary>
    /// <param name="name">
    /// The baseline name.
    /// </param>
    /// <param name="version">
    /// The pinned version.
    /// </param>
    /// <param name="revision">
    /// The inspected policy revision.
    /// </param>
    /// <param name="key">
    /// The exact permission key.
    /// </param>
    /// <param name="reason">
    /// The selected reason code.
    /// </param>
    /// <param name="until">
    /// The UTC deadline.
    /// </param>
    void Except(
        string name,
        long version,
        long revision,
        string key,
        string reason,
        DateTimeOffset until);

    /// <summary>
    /// Stages explicitly selected corrections.
    /// </summary>
    /// <param name="name">
    /// The baseline name.
    /// </param>
    /// <param name="version">
    /// The pinned version.
    /// </param>
    /// <param name="revision">
    /// The inspected policy revision.
    /// </param>
    /// <param name="keys">
    /// Selected permission keys.
    /// </param>
    PolicyPreview Correct(
        string name,
        long version,
        long revision,
        ImmutableArray<string> keys);
}
