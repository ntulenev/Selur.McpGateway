using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Application;

/// <summary>
/// Manages access to gateway services.
/// </summary>
public interface IAdministration
{
    /// <summary>
    /// Reads the current registrations and policy.
    /// </summary>
    DirectorySnapshot Read();

    /// <summary>
    /// Registers an account and returns its token once.
    /// </summary>
    /// <param name="agent">
    /// The new account name.
    /// </param>
    string Create(AgentId agent);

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
    /// Approves one tool for a role.
    /// </summary>
    /// <param name="role">
    /// The role to grant.
    /// </param>
    /// <param name="tool">
    /// The tool to expose.
    /// </param>
    /// <param name="rules">
    /// Permitted argument values.
    /// </param>
    /// <param name="expires">
    /// The optional exclusive expiry.
    /// </param>
    void Allow(RoleId role, ToolId tool, ImmutableArray<ParameterRule> rules, DateTimeOffset? expires = null);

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
    /// Discovers and registers a service.
    /// </summary>
    /// <param name="service">
    /// The new source.
    /// </param>
    /// <param name="key">
    /// The service credential.
    /// </param>
    /// <param name="cancellationToken">
    /// Signals cancellation.
    /// </param>
    Task ConnectAsync(Service service, ServiceKey key, CancellationToken cancellationToken);

    /// <summary>
    /// Refreshes discovery, optionally replacing the key.
    /// </summary>
    /// <param name="source">
    /// The existing source.
    /// </param>
    /// <param name="replacement">
    /// A new key or null to reuse the current key.
    /// </param>
    /// <param name="cancellationToken">
    /// Signals cancellation.
    /// </param>
    Task RefreshAsync(SourceId source, ServiceKey? replacement, CancellationToken cancellationToken);

    /// <summary>
    /// Reads recent calls in reverse chronological order.
    /// </summary>
    ImmutableArray<CallRecord> History();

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
    string Rotate(AgentId agent);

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
    /// Issues a one-time operator credential.
    /// </summary>
    /// <param name="account">
    /// The named account.
    /// </param>
    string Issue(OperatorAccount account);

    /// <summary>
    /// Identifies an operator.
    /// </summary>
    /// <param name="token">
    /// The submitted bearer token.
    /// </param>
    OperatorAccount? AuthenticateOperator(string token);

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
    /// Discovers pending changes without committing them.
    /// </summary>
    /// <param name="source">
    /// The service.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation signal.
    /// </param>
    Task<CatalogChange[]> CompareAsync(SourceId source, CancellationToken cancellationToken);

    /// <summary>
    /// Finds an older page by safe metadata.
    /// </summary>
    /// <param name="before">
    /// Exclusive cursor, null for the newest page.
    /// </param>
    /// <param name="query">
    /// Optional agent, tool or reference fragment.
    /// </param>
    /// <param name="unresolved">
    /// Restrict the page to dispatches requiring investigation.
    /// </param>
    ImmutableArray<CallRecord> Search(long? before, string? query, bool unresolved = false);

    /// <summary>
    /// Summarizes retained service dispatches.
    /// </summary>
    ImmutableArray<ServiceMetric> Metrics();

    /// <summary>
    /// Compares or applies an explicit REST binding.
    /// </summary>
    /// <param name="service">
    /// The proposed mapping and preview revision.
    /// </param>
    /// <param name="replacement">
    /// A credential for a new source.
    /// </param>
    /// <param name="apply">
    /// Whether to commit the comparison.
    /// </param>
    CatalogChange Import(Service service, ServiceKey? replacement, bool apply);

    /// <summary>
    /// Reads the evidence associated with an attempt.
    /// </summary>
    /// <param name="correlation">
    /// The exact audit reference.
    /// </param>
    Timeline Timeline(string correlation);

    /// <summary>
    /// Appends a finding to an unresolved dispatch.
    /// </summary>
    /// <param name="correlation">
    /// The exact audit reference.
    /// </param>
    /// <param name="result">
    /// The observed effect.
    /// </param>
    /// <param name="evidence">
    /// A case identifier without payloads.
    /// </param>
    void RecordFinding(string correlation, string result, string evidence);

    /// <summary>
    /// Checks an uncertain REST write at the original destination.
    /// </summary>
    /// <param name="correlation">
    /// The persisted operation reference.
    /// </param>
    /// <param name="token">
    /// Signals caller cancellation.
    /// </param>
    Task<string> LookupAsync(string correlation, CancellationToken token);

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
    /// Compares one due source without changing the catalog.
    /// </summary>
    /// <param name="token">
    /// Signals host shutdown.
    /// </param>
    Task<bool> CheckNextAsync(CancellationToken token);

    /// <summary>
    /// Checks a fresh discovery before applying a reviewed catalog.
    /// </summary>
    /// <param name="source">
    /// The MCP source.
    /// </param>
    /// <param name="confirmation">
    /// The prior fingerprint to apply, or null to preview.
    /// </param>
    /// <param name="token">
    /// Signals caller cancellation.
    /// </param>
    Task<CatalogReview> ReviewCatalogAsync(SourceId source, string? confirmation, CancellationToken token);

    /// <summary>
    /// Issues a replacement while the original remains temporarily valid.
    /// </summary>
    /// <param name="agent">
    /// The existing agent.
    /// </param>
    /// <param name="window">
    /// The bounded overlap.
    /// </param>
    string StartHandover(AgentId agent, HandoverWindow window);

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
}
