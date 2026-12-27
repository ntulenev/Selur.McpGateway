param([string]$MSBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$missing = @"
/// <summary>Inline type.</summary>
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
            if ($project.EndsWith('.Tests') -and $sample.Rule -in 'SEL001', 'SEL004') {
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
