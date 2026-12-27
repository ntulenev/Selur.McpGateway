namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Requests an investigation update.
/// </summary>
/// <param name="Result">
/// The controlled effect label.
/// </param>
/// <param name="Evidence">
/// The reference of the verified case.
/// </param>
public sealed record FindingRequest(
    string Result,
    string Evidence);
