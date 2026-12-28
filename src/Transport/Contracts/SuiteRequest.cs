using System.Text.Json;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Transfers a bounded suite through the administration API.
/// </summary>
/// <param name="Name">
/// The suite identifier.
/// </param>
/// <param name="Version">
/// The revision seen by the editor.
/// </param>
/// <param name="Required">
/// Whether this suite blocks failing drafts.
/// </param>
/// <param name="Cases">
/// The synthetic cases.
/// </param>
public sealed record SuiteRequest(
    string Name,
    long Version,
    bool Required,
    CaseRequest[] Cases)
{
    /// <summary>
    /// Checks the fixtures and creates an immutable suite.
    /// </summary>
    public PolicySuite ToSuite()
    {
        ArgumentNullException.ThrowIfNull(Cases);
        const int maxBytes = 64 * 1024;
        if (Cases.Any(c => c == null || c.Arguments.ValueKind != JsonValueKind.Object)
            || JsonSerializer.SerializeToUtf8Bytes(this).Length > maxBytes)
        {
            throw new ArgumentException("Check suite size and cases.");
        }
        var suite = new PolicySuite(Name, Version,
            Required, [.. Cases.Select(c => c.ToCase())]);
        suite.Validate();
        return suite;
    }

    /// <summary>
    /// Maps stored cases to the editable import format.
    /// </summary>
    /// <param name="suite">
    /// The saved suite revision.
    /// </param>
    public static SuiteRequest From(PolicySuite suite)
    {
        ArgumentNullException.ThrowIfNull(suite);
        return new(suite.Name, suite.Version, suite.Required,
            [.. suite.Cases.Select(CaseRequest.From)]);
    }

    /// <summary>
    /// Reads a suite without accepting repeated properties in the wire format.
    /// </summary>
    /// <param name="input">
    /// The original JSON document.
    /// </param>
    public static SuiteRequest Read(JsonElement input) =>
        PolicyJsonReader.Read<SuiteRequest>(input);
}
