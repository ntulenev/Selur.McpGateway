using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Persists reviewed changes and policy assignments.
/// </summary>
public interface IPolicyStore : IRegistry, ISuiteReader
{
    /// <summary>
    /// Adds or revokes one role binding.
    /// </summary>
    /// <param name="assignment">
    /// The complete binding.
    /// </param>
    /// <param name="enabled">
    /// Whether access should be enabled.
    /// </param>
    /// <param name="condition">
    /// The observed revision and target state for a conditional write.
    /// </param>
    void Assign(
        Assignment assignment,
        bool enabled,
        PolicyCondition? condition = null);

    /// <summary>
    /// Saves an approved tool policy.
    /// </summary>
    /// <param name="grant">
    /// The validated permission.
    /// </param>
    /// <param name="condition">
    /// The observed revision and target state for a conditional write.
    /// </param>
    void Permit(
        Grant grant,
        PolicyCondition? condition = null);

    /// <summary>
    /// Withdraws a tool permission.
    /// </summary>
    /// <param name="role">
    /// The affected role.
    /// </param>
    /// <param name="tool">
    /// The qualified tool.
    /// </param>
    /// <param name="condition">
    /// The observed revision and target state for a conditional write.
    /// </param>
    void Deny(
        RoleId role,
        ToolId tool,
        PolicyCondition? condition = null);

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
    /// <param name="condition">
    /// The observed revision and target state for a conditional write.
    /// </param>
    void Review(
        ToolId tool,
        bool required,
        ImmutableArray<ParameterName> projection = default,
        PolicyCondition? condition = null);

    /// <summary>
    /// Applies a reviewed policy and records its audit event atomically.
    /// </summary>
    /// <param name="draft">
    /// The exact comparison authorized by the operator.
    /// </param>
    long Publish(PolicyDraft draft);

    /// <summary>
    /// Saves a revision after checking the previous version.
    /// </summary>
    /// <param name="suite">
    /// The proposed examples and observed revision.
    /// </param>
    PolicySuite SaveSuite(PolicySuite suite);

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
}
