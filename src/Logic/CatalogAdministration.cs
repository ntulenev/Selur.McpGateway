using System.Collections.Immutable;
using System.Security.Cryptography;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Discovers, compares and updates downstream service catalogs.
/// </summary>
public sealed class CatalogAdministration : ICatalogAdministration
{
    /// <summary>
    /// Sets up service discovery, catalog comparison and refresh.
    /// </summary>
    /// <param name="registry">
    /// Persists service registrations, catalogs and monitoring schedules.
    /// </param>
    /// <param name="directory">
    /// Reads the current registrations and policy for impact analysis.
    /// </param>
    /// <param name="suites">
    /// Provides saved access tests for catalog comparisons.
    /// </param>
    /// <param name="secrets">
    /// Supplies the credential for the selected upstream service.
    /// </param>
    /// <param name="servers">
    /// Discovers the tools advertised by an upstream service.
    /// </param>
    public CatalogAdministration(
        ICatalogStore registry,
        IRegistry directory,
        ISuiteReader suites,
        ISecretStore secrets,
        IToolServer servers)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(suites);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(servers);
        _registry = registry;
        _directory = directory;
        _suites = suites;
        _secrets = secrets;
        _servers = servers;
    }

    /// <inheritdoc/>
    public async Task ConnectAsync(
        Service service,
        ServiceKey key,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(key);
        if (_directory.Read().Services.Any(s => s.Id == service.Id))
        {
            throw new ConflictException("Source already registered.");
        }

        var tools = await _servers.DiscoverAsync(service,
            key, cancellationToken).ConfigureAwait(false);
        _registry.Save(service, key, tools, false);
    }

    /// <inheritdoc/>
    public async Task RefreshAsync(
        SourceId source,
        ServiceKey? replacement,
        CancellationToken cancellationToken,
        long? revision = null)
    {
        var current = _directory.Read();
        var service = current.Services.SingleOrDefault(s => s.Id == source)
            ?? throw new ConflictException("Unknown source.");
        if (revision.HasValue && service.Revision != revision)
            throw new ConflictException(
                "Directory changed. Refresh before rotating a service key.");
        var key = replacement ?? _secrets.Get(service);
        var tools = await _servers.DiscoverAsync(service,
            key, cancellationToken).ConfigureAwait(false);
        if (replacement == null && Differences(current, source, tools).Length == 0)
            _registry.ConfirmUnchanged(service);
        else
            _registry.Save(service, key, tools, true);
    }

    /// <inheritdoc/>
    public void Capacity(SourceId source, int limit, long? revision = null) =>
        _registry.Capacity(source, limit, revision);

    /// <inheritdoc/>
    public void Disable(SourceId source, bool disabled, long? revision = null) =>
        _registry.Disable(source, disabled, revision);

    /// <inheritdoc/>
    public void Disconnect(SourceId source, long? revision = null) =>
        _registry.Disconnect(source, revision);

    /// <inheritdoc/>
    public async Task<CatalogChange[]> CompareAsync(
        SourceId source,
        CancellationToken cancellationToken)
    {
        var current = _directory.Read();
        var service = current.Services.SingleOrDefault(s => s.Id == source)
            ?? throw new ConflictException("Unknown service.");
        var catalog = await _servers.DiscoverAsync(service,
            _secrets.Get(service), cancellationToken)
            .ConfigureAwait(false);
        return Differences(current, source, catalog);
    }

    private static CatalogChange[] Differences(
        DirectorySnapshot current,
        SourceId source,
        ImmutableArray<ToolDefinition> catalog)
    {
        var prior = current.Tools.Where(t => t.Id.Source == source)
            .ToDictionary(t => t.Id);
        var result = new List<CatalogChange>();
        foreach (var item in catalog)
        {
            if (!prior.Remove(item.Id, out var previous))
            {
                result.Add(new(item.Id.Qualified, "Added", []));
            }
            else if (!SchemaComparison.Equivalent(previous.Schema, item.Schema))
            {
                result.Add(new(item.Id.Qualified, "Schema changed", Roles(item.Id)));
            }
            else if (item.Description != previous.Description)
            {
                result.Add(new(item.Id.Qualified, "Description changed", []));
            }
        }
        result.AddRange(prior.Keys.Select(id =>
            new CatalogChange(id.Qualified, "Removed", Roles(id))));
        return [.. result];

        string[] Roles(ToolId id)
        {
            return [.. current.Grants.Where(g => g.Tool.Id == id)
                .Select(g => g.Role.Value)];
        }
    }

    /// <inheritdoc/>
    public CatalogChange Import(Service service, ServiceKey? replacement, bool apply)
    {
        ArgumentNullException.ThrowIfNull(service);
        var binding = service.Binding ??
            throw new ArgumentException("Select an operation.");
        var state = _directory.Read();
        if (service.Revision != state.Revision)
        {
            throw new ConflictException(
                "The catalog changed. Refresh and review it again.");
        }
        var previous = state.Services.SingleOrDefault(s => s.Id == service.Id);
        if (previous != null && (previous.Binding == null ||
            previous.Endpoint != service.Endpoint || replacement != null))
        {
            throw new ConflictException(
                "Use the existing REST origin and rotate its credential separately.");
        }
        var tool = binding.Definition(service.Id);
        var changed = previous != null && !previous.Binding!.Matches(binding);
        var difference = new CatalogChange(tool.Id.Qualified,
            previous == null ? "New tool" :
            changed ? "Replaces " + previous.Binding!.Operation : "Unchanged",
            changed ? [.. state.Grants.Where(g =>
                g.Tool.Id.Source == service.Id).Select(g => g.Role.Value)] : []);
        if (apply && previous != null && !changed)
        {
            _registry.ConfirmUnchanged(previous);
        }
        else if (apply)
        {
            var key = previous != null ? _secrets.Get(previous) :
                replacement ?? throw new ArgumentException("Supply a key.");
            _registry.Save(service, key, [tool], previous != null);
        }
        return difference;
    }

    /// <inheritdoc/>
    public CatalogStatus Monitor(SourceId source) => _registry.Monitor(source);

    /// <inheritdoc/>
    public void Schedule(
        SourceId source,
        int minutes,
        long? revision = null,
        int? expectedMinutes = null) =>
        _registry.Schedule(source, minutes, revision, expectedMinutes);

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
            var state = _directory.Read();
            if (state.Revision == job.Revision &&
                state.Services.SingleOrDefault(s =>
                    s.Id == job.Source) is { Disabled: false, Binding: null } service)
            {
                var tools = await _servers.DiscoverAsync(service,
                    _secrets.Get(service), token).ConfigureAwait(false);
                changes = Differences(state, job.Source, tools);
            }
        }
        catch (Exception error) when (
            error is ServiceException or CryptographicException or ConflictException)
        {
            // Keep the last successful observation. Never store upstream error text.
        }
        finally
        {
            _registry.FinishComparison(job, changes);
        }
        return true;
    }

    /// <inheritdoc/>
    public async Task<CatalogReview> ReviewCatalogAsync(
        SourceId source,
        string? confirmation,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        var state = _directory.Read();
        var service = state.Services.SingleOrDefault(s =>
            s.Id == source && s.Binding == null && !s.Disabled)
            ?? throw new ConflictException("Select an active MCP service.");
        var key = _secrets.Get(service);
        var tools = await _servers.DiscoverAsync(service,
            key, token).ConfigureAwait(false);
        var changes = Differences(state, source, tools);
        var affected = changes.Select(c => c.Tool).ToHashSet(StringComparer.Ordinal);
        var suites = _suites.Suites();
        var references =
            suites.SelectMany(s => s.Cases.Select((c, i) => (Case: c, Number: i + 1))
            .Where(item => affected.Contains(item.Case.Tool.Qualified))
            .Select(item =>
                $"{s.Name} v{s.Version} · case {item.Number}" +
                $" · {item.Case.Tool.Qualified}"))
            .ToArray();
        var fingerprint = CredentialDigest.Compute(
            System.Text.Json.JsonSerializer.Serialize(new
            {
                state.Revision,
                Source = source.Value,
                SuiteVersions = suites.Select(s => new { s.Name, s.Version }),
                Definitions = tools.OrderBy(t => t.Id.Qualified, StringComparer.Ordinal)
                    .Select(t => new
                    {
                        t.Id.Qualified,
                        Schema = SchemaComparison.ComparisonKey(t.Schema),
                        t.Description
                    })
            }));
        if (confirmation != null)
        {
            if (confirmation != fingerprint)
            {
                throw new ConflictException(
                    "The catalog or local policy changed. Rediscover before applying.");
            }
            if (changes.Length == 0)
                _registry.ConfirmUnchanged(service, suites);
            else
                _registry.Save(service, key, tools, true, suites);
        }
        return new(fingerprint, state.Revision, changes, references);
    }

    private readonly ICatalogStore _registry;
    private readonly IRegistry _directory;
    private readonly ISuiteReader _suites;
    private readonly ISecretStore _secrets;
    private readonly IToolServer _servers;
}
