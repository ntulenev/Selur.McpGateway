#requires -Version 7.0
<#
.SYNOPSIS
Build the two releases and rehearse a loopback upgrade, load test and rollback.
.PARAMETER FromVersion
Published baseline for upgrade and rollback. Use the previous stable tag or v1.0.0 to check cumulative upgrades.
.PARAMETER Selkie
Optional local Selkie checkout. Include the real inspector and Codex app-server protocol in the pilot.
#>
[CmdletBinding()]
param(
    [string]$Selkie,
    [ValidatePattern('^v(0\.(2\.1|9\.0)|1\.\d+\.\d+)\z', Options = 'None')]
    [string]$FromVersion = 'v0.2.1'
)

$ErrorActionPreference = 'Stop'
$root = [IO.Directory]::GetParent($PSScriptRoot).FullName
$previous = $env:SELUR_CLIENT_PROBE
Push-Location -LiteralPath $root
try {
    $pilot = Join-Path $root 'artifacts/pilot'
    $baseline = if ($FromVersion -ceq 'v0.2.1') { 'legacy' } elseif ($FromVersion -ceq 'v0.9.0') { 'v090' } else { $FromVersion }
    $null = New-Item -ItemType Directory -Force -Path "$pilot/$baseline-source"
    git archive --format=zip -o "$pilot/$baseline.zip" $FromVersion src NuGet.Config
    if ($LASTEXITCODE) { throw "Cannot archive $FromVersion. Fetch the release tag." }
    Expand-Archive -LiteralPath "$pilot/$baseline.zip" -DestinationPath "$pilot/$baseline-source" -Force
    dotnet publish "$pilot/$baseline-source/src/Selur.McpGateway" -o "$pilot/$baseline" -c Release -v:q
    if ($LASTEXITCODE) { throw 'Legacy build failed.' }
    dotnet publish src/Selur.McpGateway -o artifacts/publish -c Release -v:q
    if ($LASTEXITCODE) { throw 'Current build failed.' }
    $env:SELUR_CLIENT_PROBE = '0'
    if ($Selkie) {
        $null = Get-Command codex
        $null = New-Item -ItemType Directory -Force -Path "$pilot/selkie"
        $source = [Security.SecurityElement]::Escape((Resolve-Path -LiteralPath (Join-Path $Selkie 'src')).Path)
        Set-Content -LiteralPath "$pilot/selkie/Probe.csproj" -Value @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$source/Selkie.App/Hosting/LocalInspector.cs" Link="LocalInspector.cs"/>
    <Compile Include="$source/Selkie.Presentation/ViewModels/SavedRequest.cs" Link="SavedRequest.cs"/>
  </ItemGroup>
</Project>
"@
        Set-Content -LiteralPath "$pilot/selkie/Program.cs" -Value @'
using Selkie.Presentation;
using Selkie.App.Hosting;

var spec = new SavedRequest
{
    Method = args[0],
    Address = args[1],
    Tool = "jira__read",
    Body = """{"project":"CORE"}"""
};
var token = Environment.GetEnvironmentVariable("SELUR_AGENT_TOKEN")!;
Console.WriteLine(await LocalInspector.SendAsync(spec, token, default));
'@
        dotnet build "$pilot/selkie/Probe.csproj" -c Release -v:q
        if ($LASTEXITCODE) { throw 'Selkie harness build failed.' }
        $env:SELUR_CLIENT_PROBE = '1'
    }
    node tests/pilot.mjs $FromVersion
    if ($LASTEXITCODE) { throw 'Pilot checks failed.' }
} finally {
    $env:SELUR_CLIENT_PROBE = $previous
    Pop-Location
}
