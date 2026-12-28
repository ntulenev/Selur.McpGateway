using System.Net.Http.Headers;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Hosting;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Integration.Tests;

internal sealed class GatewayHost : IAsyncDisposable
{
    internal async Task StartAsync()
    {
        _app = Composition.Build(["--Storage:ApplicationName=SelurRecoveryTests",
            $"--Storage:KeyRing={_directory.FullName}/keys","--urls=http://127.0.0.1:0",
            $"--Operator:Token={OperatorToken}", $"--Storage:Path={_directory.FullName}/state.db",
            .. Webhook == null ? Array.Empty<string>() : new[] { $"--Notifications:Endpoint={Webhook}" },
            $"--Downstream:Timeout={Deadline:c}", "--Logging:LogLevel:Default=Warning",
            "--Logging:LogLevel:Microsoft.Hosting.Lifetime=Information"], Clock);
        _app.Services.GetRequiredService<ILoggerFactory>().AddProvider(Logs);
        await _app.StartAsync();
    }

    internal async Task BackupAsync(DirectoryInfo target)
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        _app = null!;
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        CopyState(_directory, target);
    }

    internal void Restore(DirectoryInfo source) => CopyState(source, _directory);

    private static void CopyState(DirectoryInfo source, DirectoryInfo target)
    {
        foreach (var file in source.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            var path = Path.Combine(target.FullName, Path.GetRelativePath(source.FullName, file.FullName));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            file.CopyTo(path);
        }
    }

    internal async Task RestartAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        await StartAsync();
    }

    internal async Task<string> RegisterAsync(SyntheticService jira)
    {
        var assignment = new Assignment(new("reports"), new("reporting"), new("CORE"));
        var credential = Accounts.Create(assignment.Agent);
        await Catalog.ConnectAsync(new(new(jira.Name), new(jira.Endpoint)), new(jira.Key), default);
        Admin.Allow(assignment.Role, new(new(jira.Name), new("read")), []);
        Admin.Assign(assignment, true);
        return credential;
    }

    internal HttpClient Client(string token)
    {
        var client = new HttpClient { BaseAddress = Endpoint };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    internal void AssertNotPersisted(string secret)
    {
        var value = System.Text.Encoding.UTF8.GetBytes(secret);
        using var writer = Resolve<IDatabase>().Writer.EnterScope();
        foreach (var file in _directory.EnumerateFiles())
        {
            // The shared WAL index holds SQLite byte-range locks on Windows. Scan the data and WAL.
            if (file.Name == "state.db-shm")
                continue;

            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var snapshot = new MemoryStream();
            stream.CopyTo(snapshot);
            Assert.Equal(-1, snapshot.ToArray().AsSpan().IndexOf(value));
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_app != null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        _directory.Delete(true);
    }

    internal T Resolve<T>() where T : notnull => _app.Services.GetRequiredService<T>();

    internal Uri? Webhook { get; set; }
    internal TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(15);
    internal TimeProvider Clock { get; init; } = TimeProvider.System;
    internal IAdministration Admin => Resolve<IAdministration>();
    internal IAccountAdministration Accounts => Resolve<IAccountAdministration>();
    internal ICatalogAdministration Catalog => Resolve<ICatalogAdministration>();
    internal IApprovalAdministration Reviews => Resolve<IApprovalAdministration>();
    internal IAuditAdministration Audit => Resolve<IAuditAdministration>();
    internal Uri Endpoint => new(_app.Urls.Single() + "/mcp");
    internal string OperatorToken { get; } = Guid.NewGuid().ToString("N");
    internal LogCapture Logs { get; } = new();

    private WebApplication _app = null!;
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("selur-");
}
