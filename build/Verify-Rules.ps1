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
}
"@
$contract = @"
namespace Selur.McpGateway.Transport.Contracts;
public sealed record LeakingContract(
    Selur.McpGateway.Models.Access.Usage Direct,
    IReadOnlyList<Selur.McpGateway.Models.Access.Usage[]> Nested);
"@
$response = @"
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Selur.McpGateway.Abstractions.Application;
internal static class LeakingResponse
{
    private static void Map(WebApplication app)
    {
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
        app.MapGet("/probe", (IRegistry registry) => registry.Read());
        app.MapGet("/many", ([Microsoft.AspNetCore.Mvc.FromServices] IEnumerable<IRegistry> repositories) => repositories.Count());
        app.MapGet("/array", ([Microsoft.AspNetCore.Mvc.FromServices] IRegistry[] repositories) => repositories.Length);
        app.MapGet("/nested", ([Microsoft.AspNetCore.Mvc.FromServices] IReadOnlyList<IRegistry[]> stores) => stores.Count);
    }
}
"@
foreach ($project in 'src/Selur.McpGateway', 'src/Gateway.Tests') {
    $directory = Join-Path $root $project
    $path = Join-Path $directory "Probe_$([guid]::NewGuid().ToString('N')).cs"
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
        @{ Source = $logger; Rule = 'SEL003'; Count = 2 }
        @{ Source = $route; Rule = 'SEL007'; Count = 4 }
        @{ Source = $contract; Rule = 'SEL008'; Count = 2 }
        @{ Source = $response; Rule = 'SEL009'; Count = 3 }
        @{ Source = 'internal class Late { private int _x; private int Read() => ++_x; }'; Rule = 'SEL002'; Count = 1 }
        @{ Source = 'internal class Magic { private int Read() => 47; }'; Rule = 'SEL005'; Count = 1 }
        @{ Source = 'internal interface IFirst { } internal interface ISecond { }'; Rule = 'SEL006'; Count = 1 }
        @{ Source = 'internal class Outer { private class Inner { } }'; Rule = 'SEL006'; Count = 1 }
    )) {
        try {
            Set-Content -LiteralPath $path -Value $sample.Source
            if ($MSBuild) {
                $file = Get-ChildItem -LiteralPath $directory -Filter '*.csproj'
                $result = & $MSBuild $file.FullName -m:1 -v:q -nologo 2>&1
            } else {
                $result = dotnet build $directory --no-restore -m:1 -v:q 2>&1
            }
            $status = $LASTEXITCODE
            if ($project.EndsWith('.Tests') -and $sample.Rule -in 'SEL001', 'SEL004', 'SEL005', 'SEL007', 'SEL008', 'SEL009') {
                if ($status -ne 0) { throw "Test exemption failed. $result" }
            } else {
                $diagnostics = @($result -match "error $($sample.Rule)" | Sort-Object -Unique)
                if ($status -eq 0 -or $diagnostics.Count -lt $sample.Count) {
                    throw "Expected $($sample.Count) diagnostics for $($sample.Rule). $result"
                }
            }
        } finally {
            Remove-Item -LiteralPath $path
        }
    }
    Write-Output "$project passed"
}

# The final negative compiler probe is expected to return a nonzero process code.
exit 0
