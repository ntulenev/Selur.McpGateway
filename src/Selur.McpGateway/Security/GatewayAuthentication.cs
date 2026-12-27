using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Security;

/// <summary>
/// Authenticates operator and agent bearer tokens into disjoint roles.
/// </summary>
internal sealed class GatewayAuthentication :
    AuthenticationHandler<AuthenticationSchemeOptions>
{
    /// <summary>
    /// Connects the authentication handler to both credential authorities.
    /// </summary>
    /// <param name="options">
    /// The authentication scheme settings.
    /// </param>
    /// <param name="logger">
    /// The framework logger factory.
    /// </param>
    /// <param name="encoder">
    /// The framework URL encoder.
    /// </param>
    /// <param name="identity">
    /// The active agent directory.
    /// </param>
    /// <param name="credentials">
    /// The validated operator credential.
    /// </param>
    /// <param name="operators">
    /// The named operator directory.
    /// </param>
    public GatewayAuthentication(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IAgentIdentity identity,
        IOptions<OperatorOptions> credentials,
        IAccountAdministration operators)
        : base(options, logger, encoder)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(credentials);
        _identity = identity;
        _operators = operators ?? throw new ArgumentNullException(nameof(operators));
        _operatorToken = credentials.Value.BootstrapEnabled
            ? Encoding.UTF8.GetBytes(credentials.Value.Token) : [];
    }

    /// <inheritdoc/>
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization,
            out var header) ||
            !header.Scheme.Equals(BEARER, StringComparison.OrdinalIgnoreCase) ||
                header.Parameter is not { } token)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        if (_operatorToken.Length > 0 && CryptographicOperations
            .FixedTimeEquals(_operatorToken, Encoding.UTF8.GetBytes(token)))
        {
            return Task.FromResult(Ticket("@bootstrap", OperatorAccount.ADMIN));
        }

        if (_operators.AuthenticateOperator(token) is { } account)
        {
            return Task.FromResult(Ticket(account.Id.Value,
                account.Permission, account.Registration));
        }
        var agent = _identity.Authenticate(token);
        return Task.FromResult(agent == null
            ? AuthenticateResult.Fail("Invalid credential.") :
                Ticket(agent.Value, AGENT));
    }

    /// <inheritdoc/>
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = BEARER;
        return base.HandleChallengeAsync(properties);
    }

    private AuthenticateResult Ticket(
        string name,
        string role,
        string? registration = null)
    {
        Response.Headers["X-Selur-Permission"] = role;
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, name), new Claim(ClaimTypes.Role, role)], BEARER);
        if (registration != null)
        {
            identity.AddClaim(new(ClaimTypes.NameIdentifier, registration));
            Response.Headers["X-Selur-Named"] = "true";
        }
        return AuthenticateResult
            .Success(new AuthenticationTicket(new ClaimsPrincipal(identity), BEARER));
    }

    /// <summary>
    /// Names the authorization scheme.
    /// </summary>
    internal const string BEARER = "Bearer";

    /// <summary>
    /// Names the agent policy.
    /// </summary>
    internal const string AGENT = "Agent";

    /// <summary>
    /// Names the administration policy.
    /// </summary>
    internal const string OPERATOR = "Operator";

    private readonly IAgentIdentity _identity;
    private readonly IAccountAdministration _operators;
    private readonly byte[] _operatorToken;
}
