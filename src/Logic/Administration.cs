using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Coordinates registration, token issuance and policy changes.
/// </summary>
public sealed class Administration : IAdministration, IAgentIdentity
{
    /// <summary>
    /// Connects account management to storage and service discovery.
    /// </summary>
    /// <param name="registry">
    /// The durable registry.
    /// </param>
    /// <param name="secrets">
    /// Protected service credentials.
    /// </param>
    /// <param name="servers">
    /// The discovery client.
    /// </param>
    /// <param name="audit">
    /// The call history.
    /// </param>
    public Administration(IRegistry registry, ISecretStore secrets, IToolServer servers, IAuditTrail audit)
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
    public DirectorySnapshot Read() => _registry.Read();

    /// <inheritdoc/>
    public ImmutableArray<CallRecord> History() => _audit.History();

    /// <inheritdoc/>
    public AgentId? Authenticate(string token) => _registry.Find(Digest(token));

    /// <inheritdoc/>
    public string Create(AgentId agent)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));
        _registry.Register(agent, Digest(token));
        return token;
    }

    /// <inheritdoc/>
    public void Remove(AgentId agent) => _registry.Remove(agent);

    /// <inheritdoc/>
    public void Assign(Assignment assignment, bool enabled) => _registry.Assign(assignment, enabled);

    /// <inheritdoc/>
    public void Allow(RoleId role, ToolId tool, ImmutableArray<ParameterRule> rules, DateTimeOffset? expires = null)
    {
        var definition = Read().Tools.SingleOrDefault(t => t.Id == tool)
            ?? throw new ConflictException("Unknown tool.");
        if (!definition.Supported)
        {
            throw new ConflictException("This tool has unsupported input constraints.");
        }
        _registry.Permit(new Grant(role, definition, rules) { Expires = expires });
    }

    /// <inheritdoc/>
    public void Deny(RoleId role, ToolId tool) => _registry.Deny(role, tool);

    /// <inheritdoc/>
    public async Task ConnectAsync(Service service, ServiceKey key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(key);
        if (Read().Services.Any(s => s.Id == service.Id))
        {
            throw new ConflictException("Source already registered.");
        }

        var tools = await _servers.DiscoverAsync(service, key, cancellationToken).ConfigureAwait(false);
        _registry.Save(service, key, tools, false);
    }

    /// <inheritdoc/>
    public async Task RefreshAsync(SourceId source, ServiceKey? replacement, CancellationToken cancellationToken)
    {
        var service = Read().Services.SingleOrDefault(s => s.Id == source)
            ?? throw new ConflictException("Unknown source.");
        var key = replacement ?? _secrets.Get(service);
        var tools = await _servers.DiscoverAsync(service, key, cancellationToken).ConfigureAwait(false);
        _registry.Save(service, key, tools, true);
    }

    /// <inheritdoc/>
    public void Suspend(AgentId agent, bool suspended) => _registry.Suspend(agent, suspended);

    /// <inheritdoc/>
    public string Rotate(AgentId agent)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));
        _registry.Rotate(agent, Digest(token));
        return token;
    }

    /// <inheritdoc/>
    public OperatorAccount? AuthenticateOperator(string token) => _registry.FindOperator(Digest(token));

    /// <inheritdoc/>
    public ImmutableArray<OperatorAccount> Operators() => _registry.Operators();

    /// <inheritdoc/>
    public void RevokeOperator(OperatorId id) => _registry.RevokeOperator(id);

    /// <inheritdoc/>
    public ImmutableArray<Change> Changes() => _registry.Changes();

    /// <inheritdoc/>
    public string Issue(OperatorAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (account.Permission is not (OperatorAccount.ADMIN or OperatorAccount.REVIEW or OperatorAccount.READ))
        {
            throw new ArgumentException("Unknown permission.");
        }
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));
        _registry.RegisterOperator(account, Digest(token));
        return token;
    }

    /// <inheritdoc/>
    public ImmutableArray<Approval> Approvals() => _registry.Approvals();

    /// <inheritdoc/>
    public void Review(ToolId tool, bool required, ImmutableArray<ParameterName> projection = default) => _registry.Review(tool, required, projection);

    /// <inheritdoc/>
    public void Decide(Guid id, bool approve, string reason) => _registry.Decide(id, approve, reason);

    /// <inheritdoc/>
    public void Budget(AgentId agent, int limit) => _registry.Budget(agent, limit);

    /// <inheritdoc/>
    public void Capacity(SourceId source, int limit) => _registry.Capacity(source, limit);

    /// <inheritdoc/>
    public void Disable(SourceId source, bool disabled) => _registry.Disable(source, disabled);

    /// <inheritdoc/>
    public void Disconnect(SourceId source) => _registry.Disconnect(source);

    /// <inheritdoc/>
    public async Task<CatalogChange[]> CompareAsync(SourceId source, CancellationToken cancellationToken)
    {
        var current = Read();
        var service = current.Services.SingleOrDefault(s => s.Id == source)
            ?? throw new ConflictException("Unknown service.");
        var catalog = await _servers.DiscoverAsync(service, _secrets.Get(service), cancellationToken)
            .ConfigureAwait(false);
        return Differences(current, source, catalog);
    }

    private static CatalogChange[] Differences(DirectorySnapshot current, SourceId source, ImmutableArray<ToolDefinition> catalog)
    {
        var prior = current.Tools.Where(t => t.Id.Source == source).ToDictionary(t => t.Id);
        var result = new List<CatalogChange>();
        foreach (var item in catalog)
        {
            if (!prior.Remove(item.Id, out var previous))
            {
                result.Add(new(item.Id.Qualified, "Added", []));
            }
            else if (item.Schema != previous.Schema)
            {
                result.Add(new(item.Id.Qualified, "Schema changed", Roles(item.Id)));
            }
            else if (item.Description != previous.Description)
            {
                result.Add(new(item.Id.Qualified, "Description changed", []));
            }
        }
        result.AddRange(prior.Keys.Select(id => new CatalogChange(id.Qualified, "Removed", Roles(id))));
        return [.. result];

        string[] Roles(ToolId id)
        {
            return [.. current.Grants.Where(g => g.Tool.Id == id).Select(g => g.Role.Value)];
        }
    }

    /// <inheritdoc/>
    public ImmutableArray<CallRecord> Search(long? before, string? query, bool unresolved = false) =>
        _audit.Search(before, query, unresolved);

    /// <inheritdoc/>
    public ImmutableArray<ServiceMetric> Metrics() => _audit.Metrics();

    /// <inheritdoc/>
    public CatalogChange Import(Service service, ServiceKey? replacement, bool apply)
    {
        ArgumentNullException.ThrowIfNull(service);
        var binding = service.Binding ?? throw new ArgumentException("Select an operation.");
        var state = Read();
        if (service.Revision != state.Revision)
        {
            throw new ConflictException("The catalog changed. Refresh and review it again.");
        }
        var previous = state.Services.SingleOrDefault(s => s.Id == service.Id);
        if (previous != null && (previous.Binding == null || previous.Endpoint != service.Endpoint || replacement != null))
        {
            throw new ConflictException("Use the existing REST origin and rotate its credential separately.");
        }
        var tool = binding.Definition(service.Id);
        var changed = previous != null && !previous.Binding!.Matches(binding);
        var difference = new CatalogChange(tool.Id.Qualified, previous == null ? "New tool" :
            changed ? "Replaces " + previous.Binding!.Operation : "Unchanged",
            changed ? [.. state.Grants.Where(g => g.Tool.Id.Source == service.Id).Select(g => g.Role.Value)] : []);
        if (apply)
        {
            var key = previous != null ? _secrets.Get(previous) : replacement ?? throw new ArgumentException("Supply a key.");
            _registry.Save(service, key, [tool], previous != null);
        }
        return difference;
    }

    /// <inheritdoc/>
    public Timeline Timeline(string correlation) => _audit.Timeline(correlation);

    /// <inheritdoc/>
    public void RecordFinding(string correlation, string result, string evidence) =>
        _audit.RecordFinding(correlation, result, evidence);

    /// <inheritdoc/>
    public Task<string> LookupAsync(string correlation, CancellationToken token)
    {
        var binding = _audit.LookupBinding(correlation);
        var service = Read().Services.SingleOrDefault(s =>
            s.BindingId == binding && !s.Disabled && s.Binding?.Writes == true)
            ?? throw new ConflictException("Original mapping unavailable. Investigate directly at the destination.");
        return _servers.LookupAsync(service, _secrets.Get(service), correlation, token);
    }

    /// <inheritdoc/>
    public OperatorAlerts Alerts() => _registry.Alerts();

    /// <inheritdoc/>
    public ImmutableArray<Approval> Waiting(bool expiring) => _registry.Waiting(expiring);

    /// <inheritdoc/>
    public ImmutableArray<PolicySuite> Suites() => _registry.Suites();

    /// <inheritdoc/>
    public PolicySuite SaveSuite(PolicySuite suite) => _registry.SaveSuite(suite);

    /// <inheritdoc/>
    public CatalogStatus Monitor(SourceId source) => _registry.Monitor(source);

    /// <inheritdoc/>
    public void Schedule(SourceId source, int minutes) => _registry.Schedule(source, minutes);

    /// <inheritdoc/>
    public async Task<bool> CheckNextAsync(CancellationToken token)
    {
        var job = _registry.ReserveComparison();
        if (job == null)
        {
            return false;
        }
        CatalogChange[]? changes = null;
        try
        {
            var state = Read();
            if (state.Revision == job.Revision &&
                state.Services.SingleOrDefault(s => s.Id == job.Source) is { Disabled: false, Binding: null } service)
            {
                var tools = await _servers.DiscoverAsync(service, _secrets.Get(service), token).ConfigureAwait(false);
                changes = Differences(state, job.Source, tools);
            }
        }
        catch (Exception error) when (error is ServiceException or CryptographicException or ConflictException)
        {
            // Preserve the last successful observation. No upstream text belongs in storage.
        }
        finally
        {
            _registry.FinishComparison(job, changes);
        }
        return true;
    }

    /// <inheritdoc/>
    public async Task<CatalogReview> ReviewCatalogAsync(SourceId source, string? confirmation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        var state = Read();
        var service = state.Services.SingleOrDefault(s => s.Id == source && s.Binding == null && !s.Disabled)
            ?? throw new ConflictException("Select an active MCP service.");
        var key = _secrets.Get(service);
        var tools = await _servers.DiscoverAsync(service, key, token).ConfigureAwait(false);
        var changes = Differences(state, source, tools);
        var affected = changes.Select(c => c.Tool).ToHashSet(StringComparer.Ordinal);
        var suites = _registry.Suites();
        var references = suites.SelectMany(s => s.Cases.Select((c, i) => (Case: c, Number: i + 1))
            .Where(item => affected.Contains(item.Case.Tool.Qualified))
            .Select(item => $"{s.Name} v{s.Version} · case {item.Number} · {item.Case.Tool.Qualified}")).ToArray();
        var fingerprint = Digest(System.Text.Json.JsonSerializer.Serialize(new
        {
            state.Revision,
            Source = source.Value,
            SuiteVersions = suites.Select(s => new { s.Name, s.Version }),
            Definitions = tools.OrderBy(t => t.Id.Qualified, StringComparer.Ordinal)
                .Select(t => new { t.Id.Qualified, t.Schema, t.Description })
        }));
        if (confirmation != null)
        {
            if (confirmation != fingerprint)
            {
                throw new ConflictException("The catalog or local policy changed. Rediscover before applying.");
            }
            _registry.Save(service, key, tools, true, suites);
        }
        return new(fingerprint, state.Revision, changes, references);
    }

    /// <inheritdoc/>
    public string StartHandover(AgentId agent, HandoverWindow window)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));
        _registry.StartHandover(agent, window, Digest(token));
        return token;
    }

    /// <inheritdoc/>
    public CredentialActivity Credentials(AgentId agent) => _registry.Credentials(agent);

    /// <inheritdoc/>
    public void CloseHandover(AgentId agent, Guid current, bool cancel) =>
        _registry.CloseHandover(agent, current, cancel);

    /// <inheritdoc/>
    public AccessReport AccessReview(int days) => _registry.AccessReview(days);

    private static string Digest(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private const int TOKEN_BYTES = 32;
    private readonly IRegistry _registry;
    private readonly ISecretStore _secrets;
    private readonly IToolServer _servers;
    private readonly IAuditTrail _audit;
}
