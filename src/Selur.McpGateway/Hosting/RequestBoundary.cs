using System.Net;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Hosting;

/// <summary>
/// Enforces same-origin access and emits only controlled errors.
/// </summary>
internal static class RequestBoundary
{
    /// <summary>
    /// Checks origin and transport before accepting any credentials.
    /// </summary>
    /// <param name="context">
    /// The current HTTP exchange.
    /// </param>
    /// <param name="next">
    /// The remaining pipeline.
    /// </param>
    internal static async Task HandleAsync(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        const int importLimit = 1024 * 1024;
        const int suiteLimit = 96 * 1024;
        if ((request.Path.StartsWithSegments("/api/role-templates") ||
            request.Path.StartsWithSegments("/api/openapi") ||
                request.Path.StartsWithSegments("/api/suites")) &&
            context.Features.Get<Microsoft.AspNetCore.Http.Features
                .IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize =
                request.Path.StartsWithSegments("/api/suites") ? suiteLimit : importLimit;
        }
        var local = context.Connection.RemoteIpAddress is { } ip &&
            IPAddress.IsLoopback(ip);
        var origin = request.Headers.Origin;
        if ((!request.IsHttps && !local) || (origin.Count != 0 &&
            !string.Equals(origin, $"{request.Scheme}://{request.Host}",
                StringComparison.OrdinalIgnoreCase)))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers.ContentSecurityPolicy =
            "default-src 'self'; frame-ancestors 'none';" +
            " base-uri 'none'; form-action 'self'";
        try
        {
            await next(context);
        }
        catch (Exception error) when (!context.Response.HasStarted &&
            !context.RequestAborted.IsCancellationRequested)
        {
            var (status, detail) = error switch
            {
                ConflictException => (StatusCodes.Status409Conflict, error.Message),
                ArgumentException or FormatException or BadHttpRequestException =>
                    (StatusCodes.Status400BadRequest, "Check the submitted fields."),
                ServiceException => (StatusCodes.Status502BadGateway,
                    "Check the service endpoint and key."),
                _ => (StatusCodes.Status500InternalServerError,
                    "The operation could not be completed.")
            };
            await Results.Problem(statusCode: status,
                detail: detail).ExecuteAsync(context);
        }
    }
}
