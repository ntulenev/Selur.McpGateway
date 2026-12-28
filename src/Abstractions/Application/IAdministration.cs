using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Application;

/// <summary>
/// Edits the live directory and policy test suites.
/// </summary>
public interface IAdministration
{
    /// <summary>
    /// Reads the current registrations and policy.
    /// </summary>
    DirectorySnapshot Read();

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
    /// <param name="condition">
    /// The observed revision and target state for a conditional write.
    /// </param>
    void Allow(
        RoleId role,
        ToolId tool,
        ImmutableArray<ParameterRule> rules,
        DateTimeOffset? expires = null,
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
}
