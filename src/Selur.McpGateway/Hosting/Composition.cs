using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Logic;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;
using Selur.McpGateway.Routing;
using Selur.McpGateway.Security;
using Selur.McpGateway.Transport.Mcp;

namespace Selur.McpGateway.Hosting;

/// <summary>
/// Composes one self-hosted Selur instance.
/// </summary>
public static class Composition
{
    /// <summary>
    /// Builds the production request pipeline for the host and integration tests.
    /// </summary>
    /// <param name="args">
    /// Host command-line arguments.
    /// </param>
    public static WebApplication Build(string[] args) => Build(args, TimeProvider.System);

    /// <summary>
    /// Composes the application with an explicit policy clock.
    /// </summary>
    /// <param name="args">
    /// Host settings.
    /// </param>
    /// <param name="clock">
    /// The time source for permission and approval deadlines.
    /// </param>
    public static WebApplication Build(string[] args, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var builder = WebApplication.CreateBuilder(args);
        RegisterServices(builder.Services, clock);
        var app = builder.Build();
        _ = app.Services.GetRequiredService<IDatabase>();
        app.Use(RequestBoundary.HandleAsync);
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/health", () => Results.Ok());
        app.MapMcp("/mcp").RequireAuthorization(GatewayAuthentication.AGENT);
        app.MapAdministration();
        return app;
    }

    /// <summary>
    /// Registers the gateway components without starting workers or opening storage.
    /// </summary>
    /// <param name="services">
    /// The host service collection.
    /// </param>
    /// <param name="clock">
    /// The time source shared by the gateway and its stores.
    /// </param>
    internal static void RegisterServices(IServiceCollection services, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(clock);
        services.AddOptions<OperatorOptions>().BindConfiguration(OperatorOptions.SECTION)
            .Validate(o => !o.BootstrapEnabled || o.Token.Length >= OperatorOptions
                .MIN_LENGTH && o.Token.All(c => c > ' ' && c <= '~'),
                "Set Operator__Token to a random token of" +
                " at least 32 printable characters.")
                .ValidateOnStart();
        const int retentionLimit = 36500;
        services.AddHostedService<AuditMaintenance>();
        services.AddHostedService<CatalogWorker>();
        services.AddOptions<NotificationOptions>()
            .BindConfiguration(NotificationOptions.SECTION)
            .Validate(o => o.IsValid(),
                "Use HTTPS or loopback HTTP without credentials, query or fragment.")
            .ValidateOnStart();
        services.AddSingleton<NotificationQueue>();
        services.AddSingleton<INotificationQueue>(s =>
            s.GetRequiredService<NotificationQueue>());
        services.AddSingleton<IDeliveryMonitor>(s =>
            s.GetRequiredService<NotificationQueue>());
        const int webhookTimeoutSeconds = 5;
        services.AddHttpClient(WebhookWorker.CLIENT,
            c => c.Timeout = TimeSpan.FromSeconds(webhookTimeoutSeconds))
            .RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(
                () => new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    UseCookies = false
                });
        services.AddHostedService<WebhookWorker>();
        services.AddOptions<StorageOptions>().BindConfiguration(StorageOptions.SECTION)
            .Validate(o => o.RetentionDays is >= 0 and <= retentionLimit,
                "Invalid retention period.")
            .Validate(o => o.KeyRing == null || Path.IsPathFullyQualified(o.KeyRing),
                "Set an absolute key ring path.")
            .Validate(o => o.ApplicationName == null ||
                !string.IsNullOrWhiteSpace(o.ApplicationName),
                "Set a stable application name.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Path),
                "Set Storage__Path.").ValidateOnStart();
        services.AddOptions<McpOptions>().BindConfiguration(McpOptions.SECTION)
            .Validate(o => o.Timeout > TimeSpan.Zero &&
                o.Timeout <= TimeSpan.FromMinutes(1),
                "Set a positive downstream timeout up to one minute.").ValidateOnStart();
        services.AddDataProtection();
        services.AddOptions<DataProtectionOptions>()
            .Configure<IOptions<StorageOptions>>((options, storage) =>
        {
            if (storage.Value.ApplicationName is { Length: > 0 } name)
            {
                options.ApplicationDiscriminator = name;
            }
        });
        services.AddOptions<Microsoft.AspNetCore.DataProtection
            .KeyManagement.KeyManagementOptions>()
            .Configure<IOptions<StorageOptions>,
                ILoggerFactory>((options, storage, servicesLogger) =>
            {
                if (storage.Value.KeyRing is { Length: > 0 } directory)
                {
                    options.XmlRepository = new Microsoft.AspNetCore
                        .DataProtection.Repositories.FileSystemXmlRepository(
                        new DirectoryInfo(directory), servicesLogger);
                }
            });
        services.AddSingleton(clock);
        services.AddHttpContextAccessor();
        services.AddSingleton<ICurrentOperator, CurrentOperator>();
        services.AddSingleton<IDatabase, Database>();
        services.AddSingleton<IRegistryWriter, RegistryWriter>();
        services.AddSingleton<Registry>();
        services.AddSingleton<IRegistry>(s => s.GetRequiredService<Registry>());
        services.AddSingleton<IPolicyStore>(s => s.GetRequiredService<Registry>());
        services.AddSingleton<ISuiteReader>(s => s.GetRequiredService<Registry>());
        services.AddSingleton<IBaselineStore>(s => s.GetRequiredService<Registry>());
        services.AddSingleton<IAccountStore, AccountStore>();
        services.AddSingleton<IApprovalStore, ApprovalStore>();
        services.AddSingleton<IAccessReportReader, AccessReportReader>();
        services.AddSingleton<CatalogStore>();
        services.AddSingleton<ICatalogStore>(s => s.GetRequiredService<CatalogStore>());
        services.AddSingleton<IProposalStore, ProposalStore>();
        services.AddSingleton<ISecretStore>(s => s.GetRequiredService<CatalogStore>());
        services.AddSingleton<IAuditTrail, AuditTrail>();
        services.AddSingleton<IPolicyEditor, PolicyEditor>();
        services.AddSingleton<IAdministration, Administration>();
        services.AddSingleton<AccountAdministration>();
        services.AddSingleton<IAccountAdministration>(s =>
            s.GetRequiredService<AccountAdministration>());
        services.AddSingleton<IAgentIdentity>(s =>
            s.GetRequiredService<AccountAdministration>());
        services.AddSingleton<ICatalogAdministration, CatalogAdministration>();
        services.AddSingleton<IApprovalAdministration, ApprovalAdministration>();
        services.AddSingleton<IAuditAdministration, AuditAdministration>();
        services.AddSingleton<IGateway, Gateway>();
        services.AddSingleton<IToolCodec, ToolCodec>();
        services.AddSingleton<Transport.OpenApi.RestAdapter>();
        services.AddSingleton<IToolServer, ToolServer>();
        services.AddTransient<ResponseLimitHandler>();
        services.AddHttpClient(ToolServer.CLIENT).RemoveAllLoggers()
            .AddHttpMessageHandler<ResponseLimitHandler>()
            .ConfigurePrimaryHttpMessageHandler(
            () => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false
            });
        services.AddAuthentication(GatewayAuthentication.BEARER)
            .AddScheme<AuthenticationSchemeOptions,
                GatewayAuthentication>(GatewayAuthentication.BEARER, null);
        services.AddAuthorizationBuilder()
            .AddPolicy(GatewayAuthentication.AGENT,
                p => p.RequireRole(GatewayAuthentication.AGENT))
            .AddPolicy(GatewayAuthentication.OPERATOR, p => p.RequireRole(
                OperatorAccount.ADMIN, OperatorAccount.READ, OperatorAccount.REVIEW))
            .AddPolicy(OperatorAccount.ADMIN, p => p.RequireRole(OperatorAccount.ADMIN))
            .AddPolicy(OperatorAccount.REVIEW,
                p => p.RequireRole(OperatorAccount.REVIEW, OperatorAccount.ADMIN));
        services.AddMcpServer().WithHttpTransport(o => o.Stateless = true)
            .WithListToolsHandler(McpHandlers.ListAsync)
            .WithCallToolHandler(McpHandlers.CallAsync);
    }
}
