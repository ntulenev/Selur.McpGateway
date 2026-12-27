using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

using ModelContextProtocol.Protocol;

using Selur.McpGateway.Models.Access;

using Argument = Selur.McpGateway.Models.Access.Argument;

namespace Selur.McpGateway.Transport.Mcp;

/// <summary>
/// Preserves scalar types and strips upstream errors and metadata.
/// </summary>
public sealed class ToolCodec : IToolCodec
{
    /// <inheritdoc/>
    public ToolDefinition Decode(SourceId source, Tool tool, ServiceKey key)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(key);
        var schema = tool.InputSchema;
        var description = tool.Description ?? string.Empty;
        if (tool.Name.Contains(key.Value, StringComparison.Ordinal) ||
            description.Contains(key.Value, StringComparison.Ordinal) ||
                ContainsSecret(schema, key.Value))
        {
            throw new ServiceException();
        }

        ImmutableArray<ParameterName> parameters =
            schema.TryGetProperty("properties", out var properties)
            ? [.. properties.EnumerateObject()
                .Select(p => new ParameterName(p.Name))] : [];
        ImmutableArray<ParameterName> required =
            schema.TryGetProperty("required", out var fields)
            ? [.. fields.EnumerateArray().Select(p =>
                new ParameterName(p.GetString()!))] : [];
        if (required.Except(parameters).Any() ||
            parameters.Distinct().Count() != parameters.Length)
        {
            throw new ServiceException();
        }

        return new(new(source, new(tool.Name)), description,
            schema.GetRawText(), parameters, required);
    }

    /// <inheritdoc/>
    public ImmutableArray<Argument> Parse(CallToolRequestParams request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ParseFields(request.Arguments ?? new Dictionary<string, JsonElement>());
    }

    /// <summary>
    /// Maps scalar JSON values while retaining their types.
    /// </summary>
    /// <param name="fields">
    /// The supplied fields.
    /// </param>
    internal static ImmutableArray<Argument> ParseFields(
        IEnumerable<KeyValuePair<string, JsonElement>> fields)
    {
        var inputs = ImmutableArray.CreateBuilder<Argument>();
        try
        {
            foreach (var (name, value) in fields)
            {
                var field = new ParameterName(name);
                switch (value.ValueKind)
                {
                    case JsonValueKind.String:
                        inputs.Add(new(field, value.GetString()!, TypeCode.String));
                        break;
                    case JsonValueKind.Number:
                        inputs.Add(new(field, value.GetRawText(), TypeCode.Decimal));
                        break;
                    case JsonValueKind.True:
                    case JsonValueKind.False:
                        inputs.Add(new(field, value.GetRawText(), TypeCode.Boolean));
                        break;
                    default:
                        return default;
                }
            }

            return inputs.ToImmutable();
        }
        catch (ArgumentException)
        {
            return default;
        }
    }

    /// <inheritdoc/>
    public Tool Encode(ToolDefinition tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        return new()
        {
            Name = tool.Id.Qualified,
            Description = tool.Description,
            InputSchema = JsonSerializer.Deserialize<JsonElement>(tool.Schema)
        };
    }

    /// <inheritdoc/>
    public CallToolRequestParams Request(
        ToolName name,
        ImmutableArray<Argument> arguments)
    {
        ArgumentNullException.ThrowIfNull(name);
        return new()
        {
            Name = name.Value,
            Arguments = arguments.ToDictionary(a => a.Name.Value,
                a => a.Kind == TypeCode.String
                ? JsonSerializer.SerializeToElement(a.Value) :
                    JsonSerializer.Deserialize<JsonElement>(a.Value))
        };
    }

    /// <inheritdoc/>
    public ToolReply Reply(
        CallToolResult result,
        ServiceKey key,
        ImmutableArray<ParameterName> projection)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(key);
        if (result.IsError == true)
        {
            return new("Tool execution failed.", true);
        }

        string text;
        if (!projection.IsDefaultOrEmpty)
        {
            if (result.StructuredContent is not { ValueKind: JsonValueKind.Object } data)
            {
                return Withhold();
            }
            var output = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var field in projection)
            {
                if (!data.TryGetProperty(field.Value, out var value) ||
                    value.ValueKind is JsonValueKind.Array
                        or JsonValueKind.Object or JsonValueKind.Null ||
                    ContainsSecret(value, key.Value))
                {
                    return Withhold();
                }
                output.Add(field.Value, value);
            }
            text = JsonSerializer.Serialize(output);
        }
        else
        {
            text = string.Join("\n",
                result.Content.OfType<TextContentBlock>().Select(block => block.Text));
            if (text.Length == 0 && result.StructuredContent is { } content)
            {
                if (ContainsSecret(content, key.Value))
                {
                    return Withhold();
                }
                text = content.GetRawText();
            }
        }

        return Encoding.UTF8.GetByteCount(text) > MAX_RESULT_BYTES ||
            text.Contains(key.Value, StringComparison.Ordinal)
            ? Withhold() : new(text, false);
    }

    private static ToolReply Withhold() =>
        new("Service response withheld.", true) { Withheld = true };

    private static bool ContainsSecret(
        JsonElement element,
        string key) => element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().Any(p =>
                p.Name.Contains(key, StringComparison.Ordinal) ||
                    ContainsSecret(p.Value, key)),
            JsonValueKind.Array =>
                element.EnumerateArray().Any(item => ContainsSecret(item, key)),
            JsonValueKind.String => element.GetString()!
                .Contains(key, StringComparison.Ordinal),
            _ => false
        };

    private const int MAX_RESULT_BYTES = 64 * 1024;
}
