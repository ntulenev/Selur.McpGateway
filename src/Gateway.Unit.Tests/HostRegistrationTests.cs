using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Moq;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Hosting;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;
using Selur.McpGateway.Security;
using Selur.McpGateway.Transport.Mcp;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class HostRegistrationTests
{
    [Theory]
    [InlineData("Operator:Token", "short", typeof(OperatorOptions))]
    [InlineData("Operator:Token", "a configured token containing spaces", typeof(OperatorOptions))]
    [InlineData("Notifications:Endpoint", "http://example.test", typeof(NotificationOptions))]
    [InlineData("Storage:RetentionDays", "-1", typeof(StorageOptions))]
    [InlineData("Storage:RetentionDays", "36501", typeof(StorageOptions))]
    [InlineData("Storage:Path", " ", typeof(StorageOptions))]
    [InlineData("Storage:ApplicationName", " ", typeof(StorageOptions))]
    [InlineData("Storage:KeyRing", "relative/path", typeof(StorageOptions))]
    [InlineData("Downstream:Timeout", "00:00:00", typeof(McpOptions))]
    [InlineData("Downstream:Timeout", "00:01:01", typeof(McpOptions))]
    public async Task InvalidConfigurationFailsBeforeStorageIsOpenedAsync(
        string key, string value, Type type)
    {
        using var provider = Configure(key, value).BuildServiceProvider();
        var validator = provider.GetRequiredService<IAsyncStartupValidator>();
        var error = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
            await validator.ValidateAsync(default));
        Assert.Equal(type, error.OptionsType);
    }

    [Fact]
    public async Task AliasesShareOneRegistryAndClockAndUseAnIsolatedNotificationClientAsync()
    {
        var services = Configure("Storage:ApplicationName", "test-instance");
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        services.AddSingleton(db.Object);
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        using var provider = services.BuildServiceProvider();
        await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(default);
        Assert.IsType<TestClock>(provider.GetRequiredService<TimeProvider>());
        var registry = provider.GetRequiredService<IRegistry>();
        Assert.Same(registry, provider.GetRequiredService<ISuiteReader>());
        Assert.Same(registry, provider.GetRequiredService<IBaselineStore>());
        Assert.Same(registry, provider.GetRequiredService<IPolicyStore>());
        Assert.Same(provider.GetRequiredService<ISecretStore>(),
            provider.GetRequiredService<ICatalogStore>());
        Assert.Same(provider.GetRequiredService<IAccountAdministration>(),
            provider.GetRequiredService<IAgentIdentity>());
        Assert.Same(provider.GetRequiredService<INotificationQueue>(),
            provider.GetRequiredService<IDeliveryMonitor>());
        Assert.Equal("test-instance", provider.GetRequiredService<IOptions<DataProtectionOptions>>()
            .Value.ApplicationDiscriminator);
        var clients = provider.GetRequiredService<IHttpClientFactory>();
        using var webhook = clients.CreateClient(WebhookWorker.CLIENT);
        using var downstream = clients.CreateClient(ToolServer.CLIENT);
        Assert.Equal(TimeSpan.FromSeconds(5), webhook.Timeout);
        Assert.NotSame(webhook, downstream);
        db.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("bootstrap", "@bootstrap", OperatorAccount.ADMIN, true, true, true)]
    [InlineData("named", "alice", OperatorAccount.REVIEW, true, true, false)]
    [InlineData("reader", "bob", OperatorAccount.READ, true, false, false)]
    [InlineData("agent", "bot", GatewayAuthentication.AGENT, false, false, false)]
    public async Task TicketsAndAuthorizationPoliciesAgreeAsync(
        string credential, string name, string role, bool read, bool review, bool admin)
    {
        var services = Configure();
        var accounts = new Mock<IAccountAdministration>();
        var identity = new Mock<IAgentIdentity>();
        accounts.Setup(a => a.AuthenticateOperator("named")).Returns(
            new OperatorAccount(new("alice"), OperatorAccount.REVIEW) { Registration = "generation" });
        accounts.Setup(a => a.AuthenticateOperator("reader")).Returns(
            new OperatorAccount(new("bob"), OperatorAccount.READ));
        identity.Setup(a => a.Authenticate("agent")).Returns(new AgentId("bot"));
        services.AddSingleton(accounts.Object);
        services.AddSingleton(identity.Object);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var token = credential == "bootstrap" ? BOOTSTRAP : credential;
        context.Request.Headers.Authorization = "bearer " + token;
        var result = await context.AuthenticateAsync();
        Assert.True(result.Succeeded);
        context.User = result.Principal!;
        Assert.Equal(role, context.Response.Headers["X-Selur-Permission"].ToString());
        var actor = new CurrentOperator(Mock.Of<IHttpContextAccessor>(a => a.HttpContext == context));
        Assert.Equal(name, actor.Name);
        Assert.Equal(credential == "named" ? "generation" : null, actor.Registration);
        Assert.Equal(credential == "named", context.Response.Headers.ContainsKey("X-Selur-Named"));
        var policies = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        async Task<bool> AllowedAsync(string policy)
        {
            return (await policies.AuthorizeAsync(context.User, null, policy)).Succeeded;
        }
        Assert.Equal(read, await AllowedAsync(GatewayAuthentication.OPERATOR));
        Assert.Equal(review, await AllowedAsync(OperatorAccount.REVIEW));
        Assert.Equal(admin, await AllowedAsync(OperatorAccount.ADMIN));
        Assert.Equal(!read, await AllowedAsync(GatewayAuthentication.AGENT));
        if (credential != "agent")
            identity.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("Basic sample", true)]
    [InlineData("Bearer", true)]
    [InlineData("Bearer wrong", false)]
    [InlineData("Bearer " + BOOTSTRAP, false)]
    public async Task MissingAndUnrecognizedCredentialsHaveNoPermissionHeaderAsync(
        string? header, bool noResult)
    {
        var services = Configure("Operator:BootstrapEnabled", "false");
        services.AddSingleton(Mock.Of<IAccountAdministration>());
        services.AddSingleton(Mock.Of<IAgentIdentity>());
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Headers.Authorization = header;
        var result = await context.AuthenticateAsync();
        Assert.False(result.Succeeded);
        Assert.Equal(noResult, result.None);
        await context.ChallengeAsync();
        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.Equal("Bearer", context.Response.Headers.WWWAuthenticate.ToString());
        Assert.False(context.Response.Headers.ContainsKey("X-Selur-Permission"));
        var actor = new CurrentOperator(Mock.Of<IHttpContextAccessor>());
        Assert.Equal("@system", actor.Name);
        Assert.Null(actor.Registration);
    }

    [Fact]
    public void KeyRingUsesTheConfiguredAbsoluteDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        using var provider = Configure("Storage:KeyRing", path).BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<Microsoft.AspNetCore.DataProtection
            .KeyManagement.KeyManagementOptions>>();
        var repository = Assert.IsType<Microsoft.AspNetCore.DataProtection.Repositories
            .FileSystemXmlRepository>(options.Value.XmlRepository);
        Assert.Equal(path, repository.Directory.FullName);
        Assert.False(Directory.Exists(path));
    }

    private static IServiceCollection Configure(string? key = null, string? value = null)
    {
        var values = new Dictionary<string, string?> { ["Operator:Token"] = BOOTSTRAP };
        if (key != null)
            values[key] = value;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        Composition.RegisterServices(services, new TestClock());
        return services;
    }

    private const string BOOTSTRAP = "test-token-for-host-configuration-only";
}
