using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Stores account credentials, quotas and operator registrations.
/// </summary>
public interface IAccountStore
{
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
    /// <param name="digest">
    /// The replacement token digest.
    /// </param>
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    void Rotate(AgentId agent, string digest, long? revision = null);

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
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    void StartHandover(
        AgentId agent,
        HandoverWindow window,
        string digest,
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
