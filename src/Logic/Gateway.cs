using System.Collections.Immutable;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Evaluates each request against current policy before contacting a service.
/// </summary>
public sealed class Gateway : IGateway
{
    /// <summary>
    /// Connects the policy reader to the credential store, dispatcher and audit sink.
    /// </summary>
    /// <param name="registry">
    /// The current policy store.
    /// </param>
    /// <param name="secrets">
    /// Protected service credentials.
    /// </param>
    /// <param name="servers">
    /// The downstream client.
    /// </param>
    /// <param name="audit">
    /// The durable call history.
    /// </param>
    public Gateway(
        IRegistry registry,
        ISecretStore secrets,
        IToolServer servers,
        IAuditTrail audit)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(servers);
        ArgumentNullException.ThrowIfNull(audit);
        _registry = registry;
        _secrets = secrets;
        _servers = servers;
        _audit = audit;
    }

    /// <inheritdoc/>
    public ImmutableArray<ToolDefinition> List(AgentId agent) =>
        [.. _registry.Read().Effective(agent).Select(pair => pair.Grant.Tool)
            .DistinctBy(tool => tool.Id).OrderBy(tool =>
                tool.Id.Qualified, StringComparer.Ordinal)];

    /// <inheritdoc/>
    public async Task<ToolReply> CallAsync(
        AgentId agent,
        string name,
        ImmutableArray<Argument> arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(agent);
        var timer = Stopwatch.StartNew();
        var directory = _registry.Read();
        var tool = directory.Tools.SingleOrDefault(t => t.Id.Qualified == name);
        var decision = directory.Evaluate(agent, name, arguments);
        var match = decision.Binding;
        var allowed = match.HasValue;
        var entry = new CallRecord(directory.AsOf, agent, tool?.Id,
            allowed, allowed ? "Pending" : "Denied", timer.Elapsed)
        {
            Policy = new(directory.Revision, decision.Reason, match?.Grant.Role.Value,
                match?.Assignment.Version, match?.Grant.Version)
        };
        if (match is not { } binding || tool is null)
        {
            _audit.Append(entry);
            return new("Access denied.", true);
        }
        var service = directory.Services.Single(s => s.Id == tool.Id.Source);
        var ordered = arguments.OrderBy(a => a.Name.Value,
            StringComparer.Ordinal).ToArray();
        var fingerprint = tool.Review ? Convert
            .ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { agent.Value, name, tool.Schema, directory.Revision, ordered }))) : null;
        var intent = new DispatchIntent(directory.Revision,
            new[] { binding.Assignment.Expires, binding.Grant.Expires }.Min(),
            binding.Assignment.Project.Value,
            fingerprint, string.Join(", ", ordered.Select(a => a.Name.Value)))
        { RetentionHours = service.Binding?.RetentionHours ?? 0 };
        if (_audit.Reserve(entry, intent) is { } blocked)
        {
            return new(blocked, true);
        }
        var outcome = "Failed";
        try
        {
            var key = _secrets.Get(service);
            var reply = await _servers.InvokeAsync(service, key,
                tool, arguments, entry.Correlation, cancellationToken)
                .ConfigureAwait(false);
            outcome = reply switch
            {
                { Uncertain: true } => "Outcome unknown",
                { Withheld: true } => "Response withheld",
                { Failed: true } => "Failed",
                _ => "Succeeded"
            };
            return reply;
        }
        catch (Exception exception)
            when (exception is ServiceException or CryptographicException)
        {
            return new("Service unavailable.", true);
        }
        catch (OperationCanceledException)
        {
            outcome = "Cancelled";
            throw;
        }
        finally
        {
            _audit.Finish(entry.Correlation, outcome, timer.Elapsed);
        }
    }

    private readonly IRegistry _registry;
    private readonly ISecretStore _secrets;
    private readonly IToolServer _servers;
    private readonly IAuditTrail _audit;
}
