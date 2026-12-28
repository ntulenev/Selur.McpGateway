using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Binds a single approved operation to a fixed project path and result shape.
/// </summary>
public sealed class RestBinding
{
    /// <summary>
    /// Validates the operation before activation or reuse.
    /// </summary>
    /// <param name="operation">
    /// The local tool name.
    /// </param>
    /// <param name="route">
    /// The path relative to the registered origin.
    /// </param>
    /// <param name="parameter">
    /// The required placeholder receiving the project identifier.
    /// </param>
    /// <param name="fields">
    /// The only result fields that may leave the gateway.
    /// </param>
    /// <param name="schema">
    /// The validated flat input schema.
    /// </param>
    /// <param name="retentionHours">
    /// The verified idempotency window, zero for a read.
    /// </param>
    public RestBinding(
        string operation,
        string route,
        string parameter,
        ImmutableArray<string> fields,
        string schema,
        int retentionHours = 0)
    {
        const int maxHours = 8760;
        ArgumentOutOfRangeException.ThrowIfNegative(retentionHours);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(retentionHours, maxHours);
        RetentionHours = retentionHours;
        Operation = new ToolName(operation).Value;
        Parameter = new ParameterName(parameter).Value;
        var placeholder = "{" + Parameter + "}";
        if (route is null || !route.StartsWith('/') || route.Length > MAX_PATH ||
            route.Split('/').Skip(1).Count(s => s == placeholder) != 1 ||
            route.Split('/').Skip(1).Any(s => s != placeholder && !_segment.IsMatch(s)) ||
            fields.IsDefaultOrEmpty || fields.Length > MAX_FIELDS ||
                fields.Distinct().Count() != fields.Length ||
            !ScalarSchema.Supports(schema))
        {
            throw new ArgumentException("Invalid REST mapping.");
        }
        Fields = [.. fields.Select(field => new ParameterName(field).Value)
            .Order(StringComparer.Ordinal)];
        Route = route;
        Schema = schema;
    }

    /// <summary>
    /// Constructs the sole tool published for this source.
    /// </summary>
    /// <param name="source">
    /// The immutable source prefix.
    /// </param>
    public ToolDefinition Definition(SourceId source) =>
        new(new(source, new(Operation)),
            $"{(Writes ? "POST" : "GET")} {Route}", Schema, Inputs, Inputs)
        { MandatoryReview = Writes, Review = Writes };

    private ImmutableArray<ParameterName> Inputs => Writes ?
        [ToolDefinition.ProjectParameter, new("status")] :
            [ToolDefinition.ProjectParameter];

    /// <summary>
    /// Gets how long the service stores each operation reference.
    /// </summary>
    public int RetentionHours { get; }

    /// <summary>
    /// Indicates an explicitly bound status change.
    /// </summary>
    public bool Writes => RetentionHours > 0;

    /// <summary>
    /// The independent read endpoint for the transition profile.
    /// </summary>
    public static string OutcomePath => "/operations/{reference}";

    /// <summary>
    /// Gets the imported operation identifier.
    /// </summary>
    public string Operation { get; }

    /// <summary>
    /// Gets the immutable path template.
    /// </summary>
    public string Route { get; }

    /// <summary>
    /// Gets the project path parameter.
    /// </summary>
    public string Parameter { get; }

    /// <summary>
    /// Gets the allowed response fields.
    /// </summary>
    public ImmutableArray<string> Fields { get; }

    /// <summary>
    /// Gets the MCP input schema.
    /// </summary>
    public string Schema { get; }

    /// <summary>
    /// Tests whether existing grants still refer to the same operation.
    /// </summary>
    /// <param name="other">
    /// The proposed mapping.
    /// </param>
    public bool Matches(RestBinding other) =>
        other != null && Operation == other.Operation &&
            Route == other.Route && Parameter == other.Parameter &&
            RetentionHours == other.RetentionHours &&
            Fields.SequenceEqual(other.Fields) &&
            SchemaComparison.Equivalent(Schema, other.Schema);

    private const int MAX_PATH = 512;
    private const int MAX_FIELDS = 32;
    private static readonly Regex _segment = new(@"\A[a-zA-Z0-9_-][a-zA-Z0-9._-]*\z",
        RegexOptions.CultureInvariant);
}
