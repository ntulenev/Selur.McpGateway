using System.Text;
using System.Text.Json;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Inspects inline OpenAPI definitions without resolving network references.
/// </summary>
public static class OpenApiReader
{
    /// <summary>
    /// Returns candidate operations and explicit exclusion reasons.
    /// </summary>
    /// <param name="document">
    /// The local JSON document supplied by an administrator.
    /// </param>
    public static OperationChoice[] Inspect(string document)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(document);
        if (Encoding.UTF8.GetByteCount(document) > MAX_BYTES)
        {
            throw new ConflictException("The OpenAPI document exceeds 256 KiB.");
        }
        try
        {
            using var json = JsonDocument.Parse(document, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = MAX_DEPTH
            });
            var root = json.RootElement;
            RejectReferences(root);
            if (root.GetProperty("openapi").GetString() is not { } version ||
                !(version.StartsWith("3.0.", StringComparison.Ordinal) ||
                    version.StartsWith("3.1.", StringComparison.Ordinal)))
            {
                throw new ConflictException("Use an OpenAPI 3.0 or 3.1 document.");
            }
            var result = new List<OperationChoice>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in root.GetProperty("paths").EnumerateObject())
            {
                foreach (var method in path.Value.EnumerateObject())
                {
                    if (method.Name is not ("get" or "post" or "put"
                        or "patch" or "delete" or "head" or "options" or "trace"))
                    {
                        continue;
                    }
                    var name = method.Value.TryGetProperty("operationId",
                        out var id) ? id.GetString() ?? "" : "";
                    if (name.Length > 0 && !names.Add(name))
                    {
                        throw new ConflictException(
                            "Use distinct operation identifiers.");
                    }
                    if (result.Count >= MAX_OPERATIONS)
                    {
                        throw new ConflictException("Use at most 100 operations.");
                    }
                    try
                    {
                        result.Add(Read(root, path, method, name));
                    }
                    catch (Exception error) when (error is NotSupportedException or
                        InvalidOperationException
                            or ArgumentException or KeyNotFoundException)
                    {
                        result.Add(new(name, path.Name,
                            "", [], "", error is NotSupportedException
                            ? error.Message :
                                "Check the identifier, route and inline JSON schema."));
                    }
                }
            }
            return [.. result];
        }
        catch (Exception error) when (error is JsonException
            or InvalidOperationException or KeyNotFoundException)
        {
            throw new ArgumentException("Invalid OpenAPI document.", nameof(document));
        }
    }

    private static OperationChoice Read(
        JsonElement root,
        JsonProperty path,
        JsonProperty method,
        string name)
    {
        var operation = method.Value;
        var writes = method.Name == "post";
        if (path.Name == RestBinding.OutcomePath || !writes &&
            (method.Name != "get" || operation.TryGetProperty("requestBody", out _)))
        {
            throw new NotSupportedException(
                "Use a scoped GET or an explicitly supported status transition.");
        }
        const int writeParameters = 2;
        if (path.Value.TryGetProperty("parameters", out _) ||
            !operation.TryGetProperty("parameters", out var parameters) ||
                parameters.GetArrayLength() != (writes ? writeParameters : 1))
        {
            throw new NotSupportedException(
                "Declare one project path parameter on the operation.");
        }
        var parameter = parameters.EnumerateArray().Single(p =>
            p.GetProperty("in").GetString() == "path");
        var field = parameter.GetProperty("name").GetString()!;
        var input = parameter.GetProperty("schema");
        if (parameter.GetProperty("in").GetString() != "path" ||
            !parameter.GetProperty("required").GetBoolean() ||
            input.GetProperty("type").GetString() != "string" ||
            input.EnumerateObject().Any(p =>
                p.Name is not ("type" or "enum" or "minLength" or "maxLength")))
        {
            throw new NotSupportedException(
                "The project must be a required string in the path.");
        }
        var schema = JsonSerializer.Serialize(new
        {
            type = "object",
            properties = new { project = input },
            required = new[] { "project" },
            additionalProperties = false
        });
        var retention = 0;
        if (writes)
        {
            (schema, retention) = Transition(root, operation, input, parameters);
        }
        var shape = operation.GetProperty("responses")
            .GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        var fields = shape.GetProperty("properties").EnumerateObject()
            .Where(p => p.Value.TryGetProperty("type", out var type) &&
                type.GetString() is "string" or "number" or "integer" or "boolean")
            .Select(p => p.Name).ToArray();
        if (shape.GetProperty("type").GetString() != "object" || fields.Length == 0)
        {
            throw new NotSupportedException(
                "The 200 response needs scalar JSON properties.");
        }
        _ = new RestBinding(name, path.Name, field, [fields[0]], schema, retention);
        return new(name, path.Name, field, fields,
            schema, null)
        { RetentionHours = retention };
    }

    private static (string Schema,
        int Hours) Transition(
        JsonElement root,
        JsonElement operation,
        JsonElement project,
        JsonElement parameters)
    {
        if (!operation.TryGetProperty("x-selur-idempotency-hours", out var window) ||
            !window.TryGetInt32(out var hours) || hours <= 0 ||
            !operation.TryGetProperty("x-selur-outcome-path", out var path) ||
                path.GetString() != RestBinding.OutcomePath ||
            !root.GetProperty("paths").TryGetProperty(RestBinding.OutcomePath,
                out var lookup) ||
            !lookup.TryGetProperty("get", out _) ||
            !parameters.EnumerateArray().Any(p =>
                p.GetProperty("name").GetString() == "Idempotency-Key"
                && p.GetProperty("in").GetString() == "header" &&
                    p.GetProperty("required").GetBoolean()
                && p.GetProperty("schema").GetProperty("type").GetString() == "string"))
        {
            throw new NotSupportedException(
                "Declare a verified idempotency window, header" +
                " and independent outcome lookup.");
        }
        var body = operation.GetProperty("requestBody");
        var shape = body.GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        var properties = shape.GetProperty("properties");
        var status = properties.GetProperty("status");
        if (!body.GetProperty("required").GetBoolean() ||
            shape.GetProperty("type").GetString() != "object" ||
            shape.EnumerateObject().Any(p => p.Name is not ("properties"
                or "type" or "required" or "additionalProperties")) ||
            shape.GetProperty("required").EnumerateArray().Single()
                .GetString() != "status" ||
            properties.EnumerateObject().Count() != 1 ||
                status.GetProperty("type").GetString() != "string" ||
            status.EnumerateObject().Any(p => p.Name is not ("type" or "enum")) ||
            status.GetProperty("enum").EnumerateArray()
                .Any(v => string.IsNullOrWhiteSpace(v.GetString())))
        {
            throw new NotSupportedException(
                "Require exactly one status field with an explicit string enum.");
        }
        return (JsonSerializer.Serialize(new
        {
            type = "object",
            properties = new { project, status },
            required = new[] { "project", "status" },
            additionalProperties = false
        }), hours);
    }

    private static void RejectReferences(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var member in value.EnumerateObject())
            {
                if (member.Name is "$ref" or "$dynamicRef" or "$recursiveRef")
                {
                    throw new ConflictException(
                        "Inline all references before importing.");
                }
                RejectReferences(member.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                RejectReferences(item);
            }
        }
    }

    private const int MAX_BYTES = 256 * 1024;
    private const int MAX_DEPTH = 32;
    private const int MAX_OPERATIONS = 100;
}
