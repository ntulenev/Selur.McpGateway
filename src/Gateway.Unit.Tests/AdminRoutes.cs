using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using Moq;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Routing;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class AdminRoutes : IAsyncLifetime
{
    public AdminRoutes()
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        var services = builder.Services;
        services.AddRouting();
        services.AddSingleton(Mock.Of<IServer>());
        services.AddScoped(_ => Mock.Of<IAdministration>());
        services.AddScoped(_ => Mock.Of<IAuditAdministration>());
        services.AddScoped(_ => Mock.Of<IApprovalAdministration>());
        services.AddScoped(_ => Mock.Of<ICatalogAdministration>());
        services.AddScoped(_ => Mock.Of<IAccountAdministration>());
        services.AddScoped(_ => Mock.Of<IDeliveryMonitor>());
        services.AddScoped(_ => Mock.Of<IPolicyEditor>());
        _app = builder.Build();
        _app.MapAdministration();
        _endpoints = [.. ((IEndpointRouteBuilder)_app).DataSources
            .SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()];
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    internal IServiceScope CreateScope() => _app.Services.CreateScope();

    internal RouteEndpoint Find(string method, string pattern) =>
        _endpoints.Single(endpoint => endpoint.RoutePattern.RawText == pattern &&
            endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));

    private readonly WebApplication _app;
    private readonly RouteEndpoint[] _endpoints;
}
