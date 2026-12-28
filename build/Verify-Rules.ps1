param([string]$MSBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$missing = @"
internal sealed class MissingDocs
{
    internal MissingDocs() { }
    public string Name => string.Empty;
    public void Run(int x) { }
    /// <summary>Inline property.</summary>
    internal int Index => 0;
    /// <summary>
    /// Tests return values.
    /// </summary>
    /// <returns>Inline return.</returns>
    public int Read() => 0;
    /// <summary>
    /// Needs a parameter description.
    /// </summary>
    /// <param name="value"></param>
    public void Empty(int value) { }
    /// <summary>Invalid inline description.</summary>
    public void Layout() { }
}
"@
$publicDocs = @"
/// <summary>Inline type.</summary>
public sealed class PublicProbe
{
    /// <summary>
    /// Accepts a documented value.
    /// </summary>
    /// <param name="value">Inline parameter.</param>
    public void Execute(string value) { }
}
"@
$logger = @"
using Microsoft.Extensions.Logging;
internal sealed class Unguarded
{
    internal Unguarded(ILogger<Unguarded>? logger = null) { }
    internal static void Run(ILogger source)
    {
        ArgumentNullException.ThrowIfNull(source);
        static void Missing(ILogger log) => log.LogInformation("Missing");
        static void Late(ILogger log)
        {
            log.LogInformation("Late");
            ArgumentNullException.ThrowIfNull(log);
        }
        static void Checked(ILogger log)
        {
            ArgumentNullException.ThrowIfNull(log);
            log.LogInformation("Checked");
        }
        Action<ILogger> missing = (ILogger log) => log.LogInformation("Missing");
        Action<ILogger> anonymous = delegate(ILogger log) { log.LogInformation("Missing"); };
        Action<ILogger> guarded = (ILogger log) =>
        {
            ArgumentNullException.ThrowIfNull(log);
            log.LogInformation("Checked");
        };
        Action<ILogger> guard = log => ArgumentNullException.ThrowIfNull(log);
        missing(source);
        anonymous(source);
        guarded(source);
        guard(source);
        Missing(source);
        Late(source);
        Checked(source);
    }
}
"@
$numbers = @"
internal sealed class Magic
{
    private int Direct() => 47;
    private int Multiply(int count)
    {
        const int offset = 23;
        var factor = 13;
        var negative = -11;
        var result = count * 47;
        return result * factor + offset + negative;
    }
}
"@
$child = @"
namespace Selur.McpGateway.Transport.Contracts.Details;
public sealed record ProbeChild(
    Selur.McpGateway.Models.Access.Usage Value, ProbeChild? Next);
"@
$contract = @"
namespace Selur.McpGateway.Transport.Contracts;
public sealed record LeakingContract(
    Selur.McpGateway.Models.Access.Usage Direct,
    IReadOnlyList<Selur.McpGateway.Models.Access.Usage[]> Nested,
    Details.ProbeChild Child);
"@
$decisions = @"
namespace Selur.McpGateway.Transport.Contracts.Policy;
public sealed record UpdateRequest(bool Approve, bool Enabled)
{
    public bool Review { get; init; }
}
"@
$required = @"
using System.Text.Json.Serialization;
namespace Selur.McpGateway.Transport.Contracts;
public sealed record GuardedRequest([property: JsonRequired] bool Approve)
{
    public required bool Enabled { get; init; }
    public bool? Review { get; init; }
}
"@
$reasons = @"
using Selur.McpGateway.Models.Audit;
namespace Selur.McpGateway.Abstractions.Application;
internal interface IReasonProbe
{
    void Decide(ApprovalId id, bool approve, string reason);
    void Decide(ApprovalId id, bool approve, object label);
    void Decide(ApprovalId id, bool approve, ApprovalReason reason);
    void Decide(string unrelated, bool approve, string reason);
}
"@
$history = @"
namespace Selur.McpGateway.Models.Audit;
internal sealed record Timeline(string? Reason);
"@
$findings = @"
using Selur.McpGateway.Models.Audit;
using System.Threading.Tasks;
namespace Selur.McpGateway.Abstractions.Ports.Probes;
internal interface IToolServer
{
    void RecordFinding(string correlation, string result, string evidence);
    void RecordFinding(string correlation, FindingOutcome result, EvidenceReference evidence);
    void RecordNote(string correlation, string result, string evidence);
    Task<string> LookupAsync(string correlation);
    Task<FindingOutcome> LookupAsync(string correlation, bool current);
}
"@
$findingRecord = @"
namespace Selur.McpGateway.Models.Audit;
internal sealed record Finding(string Result, string Evidence);
"@
$ids = @"
using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
internal static class MixedIdentifiers
{
    private static void Wrong(IApprovalAdministration reviews, IAccountAdministration accounts,
        AgentId agent, ApprovalId approval, CredentialId credential)
    {
        reviews.Decide(credential, true, new ApprovalReason("Verified"));
        accounts.CloseHandover(agent, approval, true);
    }
}
"@
$response = @"
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Selur.McpGateway.Abstractions.Application;
internal static class LeakingResponse
{
    private static void Map(WebApplication app)
    {
        Func<IAdministration, Selur.McpGateway.Models.Access.DirectorySnapshot> read =
            admin => admin.Read();
        app.MapGet("/delegate", read);
        Delegate indirect = read;
        app.MapGet("/indirect", indirect);
        app.MapGet("/local", (IAdministration admin) =>
        {
            object response = admin.Read();
            object alias = response;
            return Results.Ok(alias);
        });
        app.MapGet("/erased", (IAdministration admin) =>
        {
            object current = admin.Read();
            object alias = current;
            return alias;
        });
        app.MapGet("/async", async (IAdministration admin) =>
        {
            await Task.Yield();
            object current = admin.Read();
            return current;
        });
        app.MapGet("/conditional", (IAdministration admin) =>
        {
            object current = admin.Read();
            return admin.Read().Revision == 0 ? current : "ready";
        });
        app.MapGet("/fallback", (IAdministration admin, string? name) =>
        {
            object current = admin.Read();
            return (object?)name ?? current;
        });
        app.MapGet("/switch", (IAdministration admin) =>
        {
            object current = admin.Read();
            return admin.Read().Revision switch { 0 => "ready", _ => current };
        });
        app.MapGet("/nested-expression", (IAdministration admin) =>
        {
            object current = admin.Read();
            return Results.Ok(admin.Read().Revision == 0 ? current : "ready");
        });
        app.MapGet("/boxed-member", (IAdministration admin) =>
        {
            object current = admin.Read();
            return new { data = current };
        });
        app.MapGet("/boxed-array", (IAdministration admin) =>
            Results.Ok(new object[] { admin.Read(), "ready" }));
        app.MapGet("/boxed-task", (IAdministration admin) =>
            Task.FromResult<object>(admin.Read()));
        app.MapGet("/boxed-collection", (IAdministration admin) =>
        {
            object[] items = [admin.Read(), "ready"];
            return items;
        });
        app.MapGet("/list-initializer", (IAdministration admin) =>
            Results.Ok(new List<object> { admin.Read() }));
        app.MapGet("/local-list", (IAdministration admin) =>
        {
            List<object> data = [admin.Read()];
            return data;
        });
        app.MapGet("/local-interface", (IAdministration admin) =>
        {
            IReadOnlyList<object> data = new List<object> { admin.Read() };
            return Results.Ok(data);
        });
        app.MapGet("/scalar-list", (IAdministration admin) =>
            Results.Ok(new List<object> { admin.Read().Revision }));
        app.MapGet("/scalar-local-list", (IAdministration admin) =>
        {
            List<object> data = [admin.Read().Revision];
            return data;
        });
        app.MapGet("/scalar-collection", (IAdministration admin) =>
        {
            object[] items = [admin.Read().Revision, "ready"];
            return items;
        });
        app.MapGet("/nested-payload", (IAdministration admin) =>
        {
            object current = admin.Read();
            var items = new object[] { new { data = current } };
            return ValueTask.FromResult<object>(items);
        });
        app.MapGet("/scalar-member", (IAdministration admin) =>
        {
            object current = admin.Read().Revision;
            return new { data = current };
        });
        app.MapGet("/scalar-array", (IAdministration admin) =>
            Results.Ok(new object[] { admin.Read().Revision, "ready" }));
        app.MapGet("/scalar-task", (IAdministration admin) =>
            Task.FromResult<object>(admin.Read().Revision));
        app.MapGet("/nested-scalar", (IAdministration admin) =>
        {
            object current = admin.Read().Revision;
            var items = new object[] { new { data = current } };
            return ValueTask.FromResult<object>(items);
        });
        app.MapGet("/async-scalar", async (IAdministration admin) =>
        {
            await Task.Yield();
            object current = admin.Read().Revision;
            return current;
        });
        app.MapGet("/conditional-scalar", (IAdministration admin) =>
        {
            object current = admin.Read().Revision;
            return admin.Read().Revision == 0 ? current : "ready";
        });
        app.MapGet("/scalar", (IAdministration admin) =>
        {
            object Nested() => admin.Read();
            _ = (Func<object>)Nested;
            object scalar = admin.Read().Revision;
            return scalar;
        });
        app.MapGet("/reassigned", (IAdministration admin) =>
        {
            object response = admin.Read();
            response = "done";
            return Results.Ok(response);
        });
        Func<IAdministration, long> revision = admin => admin.Read().Revision;
        Delegate safe = revision;
        app.MapGet("/revision", safe);
        app.MapGet("/named", () => new Selur.McpGateway.Transport.Contracts.Details.ProbeChild(
            new Selur.McpGateway.Models.Access.Usage("example", 1, 0), null));
        app.MapGet("/raw", (IAdministration admin) => admin.Read());
        app.MapGet("/nested", (IAuditAdministration admin) => Task.FromResult(admin.Metrics()));
        app.MapGet("/wrapped", (IAdministration admin) => Results.Ok(new { state = admin.Read() }));
    }
}
"@
$route = @"
using Microsoft.AspNetCore.Builder;
using Selur.McpGateway.Abstractions.Ports;
internal static class LeakingRoute
{
    private static void Map(WebApplication app)
    {
        Func<IRegistry, long> handler = registry => registry.Read().Revision;
        app.MapGet("/local", handler);
        app.MapGet("/probe", (IRegistry registry) => registry.Read());
        app.MapGet("/many", ([Microsoft.AspNetCore.Mvc.FromServices] IEnumerable<IRegistry> repositories) => repositories.Count());
        app.MapGet("/array", ([Microsoft.AspNetCore.Mvc.FromServices] IRegistry[] repositories) => repositories.Length);
        app.MapGet("/nested", ([Microsoft.AspNetCore.Mvc.FromServices] IReadOnlyList<IRegistry[]> stores) => stores.Count);
    }
}
"@
foreach ($project in 'src/Selur.McpGateway', 'src/Gateway.Integration.Tests') {
    $directory = Join-Path $root $project
    $path = Join-Path $directory "Probe_$([guid]::NewGuid().ToString('N')).cs"
    $childPath = Join-Path $directory "Child_$([guid]::NewGuid().ToString('N')).cs"
    $configuration = @"
/// <summary>
/// Raw configuration must stay in the composition root.
/// </summary>
internal class MisplacedConfiguration
{
    private string? Read() => System.Environment.GetEnvironmentVariable("EXAMPLE");
}
"@
    foreach ($sample in @(
        @{ Source = $configuration; Rule = 'SEL004'; Count = 1 }
        @{ Source = $missing; Rule = 'SEL001'; Count = 9 }
        @{ Source = $publicDocs; Rule = 'SEL001'; Count = 2 }
        @{ Source = $logger; Rule = 'SEL003'; Count = 6; Exact = $true }
        @{ Source = $route; Rule = 'SEL007'; Count = 5 }
        @{ Source = $contract; Rule = 'SEL008'; Count = 4; Child = $child }
        @{ Source = $decisions; Rule = 'SEL010'; Count = 3; Exact = $true; Child = $required }
        @{ Source = $reasons; Rule = 'SEL011'; Count = 3; Exact = $true; Child = $history }
        @{ Source = $findings; Rule = 'SEL012'; Count = 5; Exact = $true; Child = $findingRecord }
        @{ Source = $ids; Rule = 'CS1503'; Count = 2; Exact = $true }
        @{ Source = $response; Rule = 'SEL009'; Count = 21; Exact = $true; Child = $child }
        @{ Source = 'internal class Late { private int _x; private int Read() => ++_x; }'; Rule = 'SEL002'; Count = 1 }
        @{ Source = $numbers; Rule = 'SEL005'; Count = 2; Exact = $true }
        @{ Source = 'internal interface IFirst { } internal interface ISecond { }'; Rule = 'SEL006'; Count = 1 }
        @{ Source = 'internal class Outer { private class Inner { } }'; Rule = 'SEL006'; Count = 1 }
    )) {
        try {
            if ($sample.Child) { Set-Content -LiteralPath $childPath -Value $sample.Child }
            Set-Content -LiteralPath $path -Value $sample.Source
            if ($MSBuild) {
                $file = Get-ChildItem -LiteralPath $directory -Filter '*.csproj'
                $result = & $MSBuild $file.FullName -m:1 -v:q -nologo 2>&1
            } else {
                $result = dotnet build $directory --no-restore -m:1 -v:q 2>&1
            }
            $status = $LASTEXITCODE
            if ($project.EndsWith('.Tests') -and $sample.Rule -in 'SEL001', 'SEL004', 'SEL005', 'SEL007', 'SEL008', 'SEL009', 'SEL010', 'SEL011', 'SEL012') {
                if ($status -ne 0) { throw "Test exemption failed. $result" }
            } else {
                $diagnostics = @($result -match "error $($sample.Rule)" | Sort-Object -Unique)
                if ($status -eq 0 -or $diagnostics.Count -lt $sample.Count -or
                    ($sample['Exact'] -and $diagnostics.Count -ne $sample.Count)) {
                    throw "Expected $($sample.Count) diagnostics for $($sample.Rule). $result"
                }
            }
        } finally {
            if ($sample.Child) { Remove-Item -LiteralPath $childPath }
            Remove-Item -LiteralPath $path
        }
    }
    Write-Output "$project passed"
}

# The final negative compiler probe is expected to return a nonzero process code.
exit 0
