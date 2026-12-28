using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

using Moq;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Routing;
using Selur.McpGateway.Transport.Mcp;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class McpHandlerTests : IDisposable
{
    public McpHandlerTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_gateway.Object);
        services.AddSingleton<IToolCodec, ToolCodec>();
        _services = services.BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task DiscoveryEncodesOnlyTheToolsReturnedForTheAuthenticatedAgentAsync()
    {
        var request = Context(new ListToolsRequestParams(), "tools/list");
        _gateway.Setup(g => g.List(_case.Agent)).Returns([_case.Tool]);
        var result = await McpHandlers.ListAsync(request, default);
        var tool = Assert.Single(result.Tools);
        Assert.Equal(_case.Name, tool.Name);
        Assert.Equal("status", tool.InputSchema.GetProperty("required")[0].GetString());
        _gateway.Verify(g => g.List(_case.Agent), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CallsForwardScalarArgumentsCancellationAndFailureStateAsync(bool failed)
    {
        using var source = new CancellationTokenSource();
        var request = Context(new CallToolRequestParams
        {
            Name = _case.Name,
            Arguments = new Dictionary<string, JsonElement> { ["status"] = JsonElement.Parse("\"Open\"") }
        }, "tools/call");
        _gateway.Setup(g => g.CallAsync(_case.Agent, _case.Name,
            It.Is<ImmutableArray<Models.Access.Argument>>(args => args.SequenceEqual(_case.Arguments)), source.Token))
            .ReturnsAsync(new ToolReply("result", failed));
        var result = await McpHandlers.CallAsync(request, source.Token);
        Assert.Equal(failed, result.IsError);
        Assert.Equal("result", Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
        _gateway.VerifyAll();
    }

    [Fact]
    public async Task CancelledDiscoveryAndAnonymousCallsNeverReachTheGatewayAsync()
    {
        var list = Context(new ListToolsRequestParams(), "tools/list");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            McpHandlers.ListAsync(list, new CancellationToken(true)).AsTask());
        var call = Context(new CallToolRequestParams { Name = _case.Name }, "tools/call");
        call.User = null;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => McpHandlers.CallAsync(call, default).AsTask());
        _gateway.VerifyNoOtherCalls();
    }

    private RequestContext<T> Context<T>(T parameters, string method)
    {
        var server = Mock.Of<McpServer>();
        return new(server, new JsonRpcRequest { Id = new RequestId(1), Method = method }, parameters)
        {
            Services = _services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "bot")], "test"))
        };
    }

    private readonly ServiceProvider _services;
    private readonly Mock<IGateway> _gateway = new(MockBehavior.Strict);
    private readonly PolicyScenario _case = new();
}
