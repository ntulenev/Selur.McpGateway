using System.Net;
using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;

using Moq;

using Selur.McpGateway.Hosting;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class RequestBoundaryTests
{
    [Theory]
    [InlineData(false, "127.0.0.1", "http://localhost", true)]
    [InlineData(false, "::1", null, true)]
    [InlineData(false, "192.0.2.1", null, false)]
    [InlineData(false, null, null, false)]
    [InlineData(true, "192.0.2.1", "https://LOCALHOST", true)]
    [InlineData(true, "192.0.2.1", "https://other.example.test", false)]
    [InlineData(true, "::1", "http://localhost", false)]
    public async Task OriginAndTransportDecideWhetherTheHandlerRunsAsync(
        bool https, string? remote, string? origin, bool allowed)
    {
        var context = Request();
        context.Request.IsHttps = https;
        context.Request.Headers.Origin = origin;
        context.Connection.RemoteIpAddress = remote == null ? null : IPAddress.Parse(remote);
        var invoked = false;
        await RequestBoundary.HandleAsync(context, _ =>
        {
            invoked = true;
            return Task.CompletedTask;
        });
        Assert.Equal(allowed, invoked);
        if (!allowed)
        {
            Assert.Equal(403, context.Response.StatusCode);
            return;
        }
        var headers = context.Response.Headers;
        Assert.Equal("no-store", headers.CacheControl.ToString());
        Assert.Equal("nosniff", headers.XContentTypeOptions.ToString());
        Assert.Contains("frame-ancestors 'none'", headers.ContentSecurityPolicy.ToString());
    }

    [Theory]
    [InlineData("/api/openapi/preview", false, 1048576)]
    [InlineData("/api/role-templates/import", false, 1048576)]
    [InlineData("/api/suites", false, 98304)]
    [InlineData("/api/suites", true, 500)]
    [InlineData("/api/suites-extra", false, 500)]
    public async Task ImportLimitsAreScopedToMutableFeaturesAsync(
        string path, bool readOnly, int expected)
    {
        var context = Request();
        context.Request.Path = path;
        var size = new Mock<IHttpMaxRequestBodySizeFeature>();
        size.SetupGet(f => f.IsReadOnly).Returns(readOnly);
        size.SetupProperty(f => f.MaxRequestBodySize, 500);
        context.Features.Set(size.Object);
        await RequestBoundary.HandleAsync(context, _ => Task.CompletedTask);
        Assert.Equal(expected, size.Object.MaxRequestBodySize);
    }

    [Theory]
    [InlineData("conflict", 409)]
    [InlineData("argument", 400)]
    [InlineData("format", 400)]
    [InlineData("http", 400)]
    [InlineData("service", 502)]
    [InlineData("internal", 500)]
    public async Task ErrorsExposeOnlyActionableDetailsAsync(string kind, int status)
    {
        Exception error = kind switch
        {
            "conflict" => new ConflictException("Refresh the catalog."),
            "argument" => new ArgumentException("internal-marker"),
            "format" => new FormatException("internal-marker"),
            "http" => new BadHttpRequestException("internal-marker"),
            "service" => new ServiceException(),
            _ => new InvalidOperationException("internal-marker")
        };
        using var provider = new ServiceCollection().AddLogging().AddOptions().BuildServiceProvider();
        var context = Request();
        context.RequestServices = provider;
        using var stream = new MemoryStream();
        context.Response.Body = stream;
        await RequestBoundary.HandleAsync(context, _ => throw error);
        Assert.Equal(status, context.Response.StatusCode);
        var result = JsonElement.Parse(stream.ToArray());
        Assert.Equal(status, result.GetProperty("status").GetInt32());
        Assert.DoesNotContain("internal-marker", result.GetRawText());
        if (status == 409)
            Assert.Equal(error.Message, result.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task CancelledRequestIsNotRewrittenAsAnInternalErrorAsync()
    {
        var context = Request();
        context.RequestAborted = new(true);
        var error = new OperationCanceledException(context.RequestAborted);
        var thrown = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            RequestBoundary.HandleAsync(context, _ => throw error));
        Assert.Same(error, thrown);
        Assert.False(context.Response.HasStarted);
    }

    private static DefaultHttpContext Request()
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("localhost");
        context.Request.IsHttps = true;
        return context;
    }
}
