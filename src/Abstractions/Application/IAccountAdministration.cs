using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Application;

/// <summary>
/// Manages account identities and credential handover.
/// </summary>
public interface IAccountAdministration
{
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
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    void Remove(AgentId agent, long? revision = null);

    /// <summary>
    /// Suspends or resumes an agent without changing its assignments.
    /// </summary>
    /// <param name="agent">
    /// The account.
    /// </param>
    /// <param name="suspended">
    /// Whether to block access.
    /// </param>
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    void Suspend(AgentId agent, bool suspended, long? revision = null);

    /// <summary>
    /// Invalidates the old token and replaces its verifier.
    /// </summary>
    /// <param name="agent">
    /// The account.
    /// </param>
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    string Rotate(AgentId agent, long? revision = null);

    /// <summary>
    /// Lists named operators without their credentials.
    /// </summary>
    ImmutableArray<OperatorAccount> Operators();

    /// <summary>
    /// Revokes an operator credential.
    /// </summary>
    /// <param name="id">
    /// The operator identity.
    /// </param>
    /// <param name="registration">
    /// The observed operator registration, if supplied.
    /// </param>
    void RevokeOperator(OperatorId id, RegistrationId? registration = null);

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
    /// Sets a rolling minute budget.
    /// </summary>
    /// <param name="agent">
    /// The account.
    /// </param>
    /// <param name="limit">
    /// The maximum, zero to disable.
    /// </param>
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    void Budget(AgentId agent, int limit, long? revision = null);

    /// <summary>
    /// Issues a replacement while the original remains temporarily valid.
    /// </summary>
    /// <param name="agent">
    /// The existing agent.
    /// </param>
    /// <param name="window">
    /// The bounded overlap.
    /// </param>
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    string StartHandover(
        AgentId agent,
        HandoverWindow window,
        long? revision = null);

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
    void CloseHandover(AgentId agent, CredentialId current, bool cancel);
}
