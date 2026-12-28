using System.Collections.Immutable;
using System.Security.Cryptography;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Manages account identities and credential handover.
/// </summary>
public sealed class AccountAdministration : IAccountAdministration, IAgentIdentity
{
    /// <summary>
    /// Sets up agent and operator authentication and credential handover.
    /// </summary>
    /// <param name="registry">
    /// Stores accounts, credential versions and agent budgets.
    /// </param>
    public AccountAdministration(
        IAccountStore registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
    }

    /// <inheritdoc/>
    public AgentId? Authenticate(string token) =>
        _registry.Find(CredentialDigest.Compute(token));

    /// <inheritdoc/>
    public string Create(AgentId agent)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));
        _registry.Register(agent, CredentialDigest.Compute(token));
        return token;
    }

    /// <inheritdoc/>
    public void Remove(AgentId agent, long? revision = null) =>
        _registry.Remove(agent, revision);

    /// <inheritdoc/>
    public void Suspend(AgentId agent, bool suspended, long? revision = null) =>
        _registry.Suspend(agent, suspended, revision);

    /// <inheritdoc/>
    public string Rotate(AgentId agent, long? revision = null)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));
        _registry.Rotate(agent, CredentialDigest.Compute(token), revision);
        return token;
    }

    /// <inheritdoc/>
    public OperatorAccount? AuthenticateOperator(string token) =>
        _registry.FindOperator(CredentialDigest.Compute(token));

    /// <inheritdoc/>
    public ImmutableArray<OperatorAccount> Operators() => _registry.Operators();

    /// <inheritdoc/>
    public void RevokeOperator(OperatorId id, RegistrationId? registration = null) =>
        _registry.RevokeOperator(id, registration);

    /// <inheritdoc/>
    public string Issue(OperatorAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (account.Permission is not (
            OperatorAccount.ADMIN or OperatorAccount.REVIEW or OperatorAccount.READ))
        {
            throw new ArgumentException("Unknown permission.");
        }
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));
        _registry.RegisterOperator(account, CredentialDigest.Compute(token));
        return token;
    }

    /// <inheritdoc/>
    public void Budget(AgentId agent, int limit, long? revision = null) =>
        _registry.Budget(agent, limit, revision);

    /// <inheritdoc/>
    public string StartHandover(
        AgentId agent,
        HandoverWindow window,
        long? revision = null)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));
        _registry.StartHandover(agent, window, CredentialDigest.Compute(token),
            revision);
        return token;
    }

    /// <inheritdoc/>
    public CredentialActivity Credentials(AgentId agent) => _registry.Credentials(agent);

    /// <inheritdoc/>
    public void CloseHandover(AgentId agent, CredentialId current, bool cancel) =>
        _registry.CloseHandover(agent, current, cancel);

    private const int TOKEN_BYTES = 32;
    private readonly IAccountStore _registry;
}
