using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Moq;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Mcp;
using Selur.McpGateway.Transport.OpenApi;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class TransportDispatchTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task McpDiscoveryRejectsDuplicatesAndDispatchUsesTheLocalToolNameAsync(bool duplicate)
    {
        var service = _service with { Binding = null };
        var tool = new { name = "read", inputSchema = new { type = "object" } };
        var calls = new List<string>();
        var catalogs = 0;
        var server = Create(async (request, token) =>
        {
            Assert.Equal("Bearer synthetic", request.Headers.Authorization!.ToString());
            var message = await request.Content!.ReadFromJsonAsync<JsonElement>(token);
            if (!message.TryGetProperty("id", out var id))
                return new(HttpStatusCode.Accepted) { RequestMessage = request };
            var method = message.GetProperty("method").GetString()!;
            if (method == "tools/list")
                catalogs++;
            object result = method switch
            {
                "server/discover" => new
                {
                    supportedVersions = new[]
                    {
                        message.GetProperty("params").GetProperty("_meta")
                            .GetProperty("io.modelcontextprotocol/protocolVersion")
                    },
                    capabilities = new { tools = new { } }
                },
                "tools/list" => new { tools = duplicate ? new[] { tool, tool } : [tool] },
                "tools/call" => new { content = new[] { new { type = "text", text = "read" } } },
                _ => throw new InvalidOperationException(method)
            };
            if (method == "tools/call")
                calls.Add(message.GetProperty("params").GetProperty("name").GetString()!);
            return new(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = JsonContent.Create(new { jsonrpc = "2.0", id, result })
            };
        });
        if (duplicate)
        {
            await Assert.ThrowsAsync<ServiceException>(() => server.DiscoverAsync(service, _key, default));
            Assert.Equal(1, catalogs);
            Assert.Empty(calls);
            return;
        }
        var definition = Assert.Single(await server.DiscoverAsync(service, _key, default));
        Assert.Equal("jira__read", definition.Id.Qualified);
        var reply = await server.InvokeAsync(service, _key, definition, [], _correlation, default);
        Assert.Equal("read", Assert.Single(calls));
        Assert.Equal("read", reply.Text);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"project":"CORE","status":"Done","other":1}""", false, false)]
    [InlineData(HttpStatusCode.OK, """{"project":"OPS","status":"Done"}""", true, false)]
    [InlineData(HttpStatusCode.OK, """{"project":1,"status":"Done"}""", true, false)]
    [InlineData(HttpStatusCode.OK, """{"status":"Open","status":"Done"}""", true, false)]
    [InlineData(HttpStatusCode.OK, "[]", true, false)]
    [InlineData(HttpStatusCode.OK, "invalid", true, false)]
    [InlineData(HttpStatusCode.Accepted, "{}", false, true)]
    [InlineData(HttpStatusCode.BadRequest, "{}", false, false)]
    public async Task WritesCarryOneReferenceAndOnlyReturnScopedFieldsAsync(
        HttpStatusCode code, string content, bool withheld, bool uncertain)
    {
        var calls = 0;
        var server = Create(async (request, token) =>
        {
            calls++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/items/CORE", request.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer synthetic", request.Headers.Authorization!.ToString());
            Assert.Equal(_correlation, Assert.Single(request.Headers.GetValues("Idempotency-Key")));
            var body = JsonElement.Parse(await request.Content!.ReadAsStringAsync(token));
            Assert.Equal("Done", body.GetProperty("status").GetString());
            return new(code) { Content = new StringContent(content) };
        });
        var definition = Assert.Single(await server.DiscoverAsync(_service, _key, default));
        Assert.True(definition.Review);
        var reply = await server.InvokeAsync(_service, _key, definition,
            [new(new("project"), "CORE", TypeCode.String), new(new("status"), "Done", TypeCode.String)],
            _correlation, default);
        Assert.Equal(1, calls);
        Assert.Equal(withheld, reply.Withheld);
        Assert.Equal(uncertain, reply.Uncertain);
        Assert.Equal(withheld || code != HttpStatusCode.OK, reply.Failed);
        if (!reply.Failed)
            Assert.Equal("""{"status":"Done"}""", reply.Text);
    }

    [Theory]
    [InlineData("Applied", true, HttpStatusCode.OK, "Applied")]
    [InlineData("Not applied", true, HttpStatusCode.OK, "Not applied")]
    [InlineData("Applied", false, HttpStatusCode.OK, "Still unknown")]
    [InlineData("Unexpected", true, HttpStatusCode.OK, "Still unknown")]
    [InlineData("Applied", true, HttpStatusCode.NotFound, "Still unknown")]
    public async Task LookupsAcceptOnlyMatchingDefinitiveFindingsAsync(
        string outcome, bool matches, HttpStatusCode code, string expected)
    {
        var reference = matches ? _correlation : "other";
        string? path = null;
        var server = Create((request, _) =>
        {
            path = request.RequestUri!.AbsolutePath;
            return Task.FromResult(new HttpResponseMessage(code)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { reference, outcome }))
            });
        });
        await Assert.ThrowsAsync<ArgumentException>(() =>
            server.LookupAsync(_service, _key, "invalid", default));
        Assert.Null(path);
        var result = await server.LookupAsync(_service, _key, _correlation, default);
        Assert.Equal("/operations/" + _correlation, path);
        Assert.Equal(expected, result.Value);
    }

    [Fact]
    public async Task ReadsKeepCancellationSeparateFromNetworkFailureAsync()
    {
        var read = _service with { Binding = new("read", "/items/{id}", "id", ["title"], "{}") };
        var server = Create((_, token) =>
        {
            token.ThrowIfCancellationRequested();
            throw new HttpRequestException("offline");
        });
        var definition = read.Binding.Definition(read.Id);
        Task<ToolReply> InvokeAsync(CancellationToken token)
        {
            return server.InvokeAsync(read, _key, definition,
                [new(new("project"), "CORE", TypeCode.String)], _correlation, token);
        }
        await Assert.ThrowsAsync<ServiceException>(() => InvokeAsync(default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => InvokeAsync(new(true)));
    }

    [Fact]
    public async Task OversizeBodiesAreRejectedBeforeParsingAsync()
    {
        using var buffer = new ByteArrayContent(new byte[4 * 1024 * 1024 + 1]);
        using var client = new HttpClient(new ResponseLimitHandler
        {
            InnerHandler = new StubHttpHandler((_, _) =>
                Task.FromResult(new HttpResponseMessage { Content = buffer }))
        });
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.GetAsync("https://example.test/large"));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => buffer.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task CancelledDiscoveryPropagatesCancellationWithoutDispatchAsync()
    {
        var attempts = 0;
        var server = Create((_, token) =>
        {
            token.ThrowIfCancellationRequested();
            attempts++;
            throw new InvalidOperationException("Unexpected discovery request.");
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            server.DiscoverAsync(_service with { Binding = null }, _key, new CancellationToken(true)));
        Assert.Equal(0, attempts);
    }

    private static ToolServer Create(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
    {
        var factory = new Mock<IHttpClientFactory>(MockBehavior.Strict);
        factory.Setup(f => f.CreateClient(ToolServer.CLIENT)).Returns(() =>
            new HttpClient(new ResponseLimitHandler { InnerHandler = new StubHttpHandler(send) }));
        var options = Options.Create(new McpOptions());
        var codec = new ToolCodec();
        var rest = new RestAdapter(factory.Object, codec, options);
        return new(rest, factory.Object, codec, options, new Mock<ILogger<ToolServer>>().Object);
    }

    private readonly string _correlation = Guid.NewGuid().ToString("N");
    private readonly ServiceKey _key = new("synthetic");
    private readonly Service _service = new(new("jira"), new(new Uri("https://example.test")))
    {
        Binding = new("move", "/items/{id}", "id", ["status"], "{}", 24)
    };
}
