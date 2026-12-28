using System.Text.Json.Serialization;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Specifies one change to an assignment, grant or review control.
/// </summary>
/// <param name="Kind">
/// The assignment, grant or review discriminator.
/// </param>
/// <param name="Enabled">
/// The proposed enabled state.
/// </param>
/// <param name="Assignment">
/// The proposed membership.
/// </param>
/// <param name="Grant">
/// The target grant and input restrictions.
/// </param>
/// <param name="Review">
/// The review requirement without response changes.
/// </param>
public sealed record DraftEdit(
    string Kind,
    [property: JsonRequired] bool Enabled,
    AssignmentRequest? Assignment,
    PolicyContract? Grant,
    ReviewRequest? Review)
{
    /// <summary>
    /// Maps exactly one target and validates each argument.
    /// </summary>
    public PolicyEdit ToEdit() => (Kind, Assignment, Grant, Review) switch
    {
        ("assignment", { } member, null, null) =>
            new(AdminMapper.Binding(member), null, null, [], null, Enabled),
        ("grant", null, { } grant, null) => new(null,
            new(new(grant.Source), new(grant.Tool)),
            new(grant.Role), AdminMapper.Rules(grant.Rules), grant.Expires, Enabled),
        ("review", null, null,
            { Projection: null } review) when review.Review == Enabled =>
            new(null, new(new(review.Source), new(review.Tool)), null, [], null, Enabled),
        _ => throw new ArgumentException("Choose a single policy target.")
    };
}
