using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Stores accounts, service catalogs and access policies.
/// </summary>
public interface IRegistry
{
    /// <summary>
    /// Reads the current registrations and policy.
    /// </summary>
    DirectorySnapshot Read();

    /// <summary>
    /// Looks up a bearer token without persisting the token.
    /// </summary>
    /// <param name="digest">
    /// The digest of the submitted token.
    /// </param>
    AgentId? Find(string digest);

    /// <summary>
    /// Creates an account and its token verifier.
    /// </summary>
    /// <param name="agent">
    /// The account name.
    /// </param>
    /// <param name="digest">
    /// The token digest.
    /// </param>
    void Register(AgentId agent, string digest);

    /// <summary>
    /// Removes an account and all role bindings.
    /// </summary>
    /// <param name="agent">
    /// The account to revoke.
    /// </param>
    void Remove(AgentId agent);

    /// <summary>
    /// Adds or revokes one role binding.
    /// </summary>
    /// <param name="assignment">
    /// The complete binding.
    /// </param>
    /// <param name="enabled">
    /// Whether access should be enabled.
    /// </param>
    void Assign(Assignment assignment, bool enabled);

    /// <summary>
    /// Saves an approved tool policy.
    /// </summary>
    /// <param name="grant">
    /// The validated permission.
    /// </param>
    void Permit(Grant grant);

    /// <summary>
    /// Withdraws a tool permission.
    /// </summary>
    /// <param name="role">
    /// The affected role.
    /// </param>
    /// <param name="tool">
    /// The qualified tool.
    /// </param>
    void Deny(RoleId role, ToolId tool);

    /// <summary>
    /// Commits discovery and credentials together.
    /// </summary>
    /// <param name="service">
    /// The fixed service destination.
    /// </param>
    /// <param name="key">
    /// The verified credential.
    /// </param>
    /// <param name="tools">
    /// The latest set of advertised tools.
    /// </param>
    /// <param name="replace">
    /// Whether to refresh an existing registration.
    /// </param>
    /// <param name="compared">
    /// The suite versions included in a confirmed comparison, when applicable.
    /// </param>
    void Save(Service service, ServiceKey key, ImmutableArray<ToolDefinition> tools, bool replace,
        ImmutableArray<PolicySuite> compared = default);

    /// <summary>
    /// Suspends or resumes an agent without changing its assignments.
    /// </summary>
    /// <param name="agent">
    /// The account.
    /// </param>
    /// <param name="suspended">
    /// Whether to block access.
    /// </param>
    void Suspend(AgentId agent, bool suspended);

    /// <summary>
    /// Invalidates the old token and replaces its verifier.
    /// </summary>
    /// <param name="agent">
    /// The account.
    /// </param>
    /// <param name="digest">
    /// The replacement token digest.
    /// </param>
    void Rotate(AgentId agent, string digest);

    /// <summary>
    /// Lists named operators without their credentials.
    /// </summary>
    ImmutableArray<OperatorAccount> Operators();

    /// <summary>
    /// Returns the latest policy changes.
    /// </summary>
    ImmutableArray<Change> Changes();

    /// <summary>
    /// Revokes an operator credential.
    /// </summary>
    /// <param name="id">
    /// The operator identity.
    /// </param>
    void RevokeOperator(OperatorId id);

    /// <summary>
    /// Creates a named operator.
    /// </summary>
    /// <param name="account">
    /// The validated operator.
    /// </param>
    /// <param name="digest">
    /// The token verifier.
    /// </param>
    void RegisterOperator(OperatorAccount account, string digest);

    /// <summary>
    /// Looks up an operator by credential verifier.
    /// </summary>
    /// <param name="digest">
    /// The token verifier.
    /// </param>
    OperatorAccount? FindOperator(string digest);

    /// <summary>
    /// Lists the most recent review requests.
    /// </summary>
    ImmutableArray<Approval> Approvals();

    /// <summary>
    /// Updates a tool review requirement.
    /// </summary>
    /// <param name="tool">
    /// The affected tool.
    /// </param>
    /// <param name="required">
    /// Whether review is required.
    /// </param>
    /// <param name="projection">
    /// Approved response fields or a default array to keep existing settings.
    /// </param>
    void Review(ToolId tool, bool required, ImmutableArray<ParameterName> projection = default);

    /// <summary>
    /// Decides an active review request.
    /// </summary>
    /// <param name="id">
    /// The review reference.
    /// </param>
    /// <param name="approve">
    /// Whether to approve.
    /// </param>
    /// <param name="reason">
    /// The reason code.
    /// </param>
    void Decide(Guid id, bool approve, string reason);

    /// <summary>
    /// Sets a rolling minute budget.
    /// </summary>
    /// <param name="agent">
    /// The account.
    /// </param>
    /// <param name="limit">
    /// The maximum, zero to disable.
    /// </param>
    void Budget(AgentId agent, int limit);

    /// <summary>
    /// Sets the in-flight call ceiling.
    /// </summary>
    /// <param name="source">
    /// The service.
    /// </param>
    /// <param name="limit">
    /// Maximum concurrent calls, zero to disable.
    /// </param>
    void Capacity(SourceId source, int limit);

    /// <summary>
    /// Suspends or resumes a destination.
    /// </summary>
    /// <param name="source">
    /// The service.
    /// </param>
    /// <param name="disabled">
    /// Whether agent use is blocked.
    /// </param>
    void Disable(SourceId source, bool disabled);

    /// <summary>
    /// Removes a destination, its key, catalog and grants.
    /// </summary>
    /// <param name="source">
    /// The service.
    /// </param>
    void Disconnect(SourceId source);

    /// <summary>
    /// Lists every review invalidated by a policy change.
    /// </summary>
    ImmutableArray<Approval> ActiveReviews();

    /// <summary>
    /// Applies a reviewed policy and records its audit event atomically.
    /// </summary>
    /// <param name="draft">
    /// The exact comparison authorized by the operator.
    /// </param>
    long Publish(PolicyDraft draft);

    /// <summary>
    /// Counts actionable items beyond the first history page.
    /// </summary>
    OperatorAlerts Alerts();

    /// <summary>
    /// Lists currently actionable review requests.
    /// </summary>
    /// <param name="expiring">
    /// Whether to include only items due within two minutes.
    /// </param>
    ImmutableArray<Approval> Waiting(bool expiring);

    /// <summary>
    /// Lists the current revision of each policy test suite.
    /// </summary>
    ImmutableArray<PolicySuite> Suites();

    /// <summary>
    /// Saves a revision after checking the previous version.
    /// </summary>
    /// <param name="suite">
    /// The proposed examples and observed revision.
    /// </param>
    PolicySuite SaveSuite(PolicySuite suite);

    /// <summary>
    /// Reads the latest scheduled discovery result.
    /// </summary>
    /// <param name="source">
    /// The MCP source.
    /// </param>
    CatalogStatus Monitor(SourceId source);

    /// <summary>
    /// Sets or disables periodic comparison for a trusted MCP source.
    /// </summary>
    /// <param name="source">
    /// The MCP source.
    /// </param>
    /// <param name="minutes">
    /// The interval in minutes, or zero to stop.
    /// </param>
    void Schedule(SourceId source, int minutes);

    /// <summary>
    /// Claims one due check outside the policy revision.
    /// </summary>
    CatalogJob? ReserveComparison();

    /// <summary>
    /// Saves the latest observation if the registration is still current.
    /// </summary>
    /// <param name="job">
    /// The expected schedule and revision.
    /// </param>
    /// <param name="changes">
    /// The observed differences or null on failure.
    /// </param>
    void FinishComparison(CatalogJob job, CatalogChange[]? changes);

    /// <summary>
    /// Atomically moves the current credential into a bounded overlap.
    /// </summary>
    /// <param name="agent">
    /// The existing agent.
    /// </param>
    /// <param name="window">
    /// The bounded overlap.
    /// </param>
    /// <param name="digest">
    /// The verifier for the new credential.
    /// </param>
    void StartHandover(AgentId agent, HandoverWindow window, string digest);

    /// <summary>
    /// Returns the active credentials and their last use.
    /// </summary>
    /// <param name="agent">
    /// The account to inspect.
    /// </param>
    CredentialActivity Credentials(AgentId agent);

    /// <summary>
    /// Retires one of the credentials during a live handover.
    /// </summary>
    /// <param name="agent">
    /// The account being updated.
    /// </param>
    /// <param name="current">
    /// The expected replacement credential ID.
    /// </param>
    /// <param name="cancel">
    /// Whether to discard the replacement and retain the original.
    /// </param>
    void CloseHandover(AgentId agent, Guid current, bool cancel);

    /// <summary>
    /// Lists standing access and its attributed dispatch history.
    /// </summary>
    /// <param name="days">
    /// The rolling period in days, from one to 365.
    /// </param>
    AccessReport AccessReview(int days);

    /// <summary>
    /// Reads the directory with its durable target identities.
    /// </summary>
    PolicyWorkspace Workspace();

    /// <summary>
    /// Pages through retained changes and versioned details.
    /// </summary>
    /// <param name="query">
    /// The exact search filters.
    /// </param>
    ImmutableArray<PolicyRevision> History(HistoryQuery query);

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
    void Except(string name, long version, long revision, string key, string reason, DateTimeOffset until);
}
