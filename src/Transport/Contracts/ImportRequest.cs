using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Selects one scoped operation from a local document.
/// </summary>
/// <param name="Document">
/// The bounded JSON definition.
/// </param>
/// <param name="Source">
/// The registered source prefix.
/// </param>
/// <param name="Endpoint">
/// The explicit destination origin.
/// </param>
/// <param name="Operation">
/// The selected operation identifier.
/// </param>
/// <param name="Parameter">
/// The confirmed project field.
/// </param>
/// <param name="Fields">
/// The selected scalar results.
/// </param>
/// <param name="Key">
/// An optional replacement credential.
/// </param>
/// <param name="Revision">
/// The previewed policy revision.
/// </param>
public sealed record ImportRequest(
    string Document,
    string Source,
    string Endpoint,
    string Operation,
    string Parameter,
    string[] Fields,
    string? Key,
    long Revision)
{
    /// <summary>
    /// Validates the mapping against the document again before committing.
    /// </summary>
    public Service Bind()
    {
        var choice = OpenApiReader.Inspect(Document)
            .SingleOrDefault(c => c.Name == Operation && c.Reason == null);
        if (choice == null || choice.Parameter != Parameter ||
            Fields == null || Fields.Except(choice.Fields).Any())
        {
            throw new ArgumentException("Choose a supported mapping.");
        }
        if ((choice.RetentionHours > 0) != ConfirmWrite)
        {
            throw new ConflictException(
                "Verify idempotency and independent lookup before enabling a write.");
        }
        var endpoint = new ServiceEndpoint(new Uri(Endpoint, UriKind.Absolute));
        if (endpoint.Address.AbsolutePath != "/")
        {
            throw new ArgumentException("Enter the origin only.");
        }
        return new(new(Source), endpoint)
        {
            Revision = Revision,
            Binding = new(Operation, choice.Route, Parameter,
                [.. Fields], choice.Schema, choice.RetentionHours)
        };
    }

    /// <summary>
    /// Confirms verified idempotency and outcome lookup at the destination.
    /// </summary>
    public bool ConfirmWrite { get; init; }
}
