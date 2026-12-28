using System.Text.Json.Serialization;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// A reviewer decision on one pending call.
/// </summary>
/// <param name="Approve">
/// Whether a retry is allowed.
/// </param>
/// <param name="Reason">
/// The controlled reason code.
/// </param>
public sealed record DecisionRequest(
    [property: JsonRequired] bool Approve,
    string Reason);
