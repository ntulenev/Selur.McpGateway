using System.Collections.Immutable;
using System.Diagnostics;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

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
    public Gateway(IRegistry registry, ISecretStore secrets, IToolServer servers, IAuditTrail audit)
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
            .DistinctBy(tool => tool.Id).OrderBy(tool => tool.Id.Qualified, StringComparer.Ordinal)];

    /// <inheritdoc/>
    public async Task<ToolReply> CallAsync(AgentId agent, string name, ImmutableArray<Argument> arguments,
        CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var timer = Stopwatch.StartNew();
        var directory = _registry.Read();
        var tool = directory.Tools.SingleOrDefault(t => t.Id.Qualified == name);
        var allowed = tool != null && directory.Effective(agent).Any(pair =>
            pair.Grant.Tool.Id == tool.Id && pair.Grant.Allows(pair.Assignment, arguments));
        var outcome = "Failed";
        try
        {
            if (!allowed || tool is null)
            {
                outcome = "Denied";
                return new("Access denied.", true);
            }

            var service = directory.Services.Single(s => s.Id == tool.Id.Source);
            var key = _secrets.Get(service.Id);
            var reply = await _servers.InvokeAsync(service, key, tool.Id.Name, arguments, cancellationToken)
                .ConfigureAwait(false);
            outcome = reply.Failed ? "Failed" : "Succeeded";
            return reply;
        }
        catch (ServiceException)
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
            _audit.Append(new(started, agent, tool?.Id, allowed, outcome, timer.Elapsed));
        }
    }

    private readonly IRegistry _registry;
    private readonly ISecretStore _secrets;
    private readonly IToolServer _servers;
    private readonly IAuditTrail _audit;
}
