#requires -Version 7.4
<#
.SYNOPSIS
Start an isolated Selur gateway, two MCP servers and a single-use release agent.
.PARAMETER Live
Use OPENAI_API_KEY for three Responses API requests. The default uses offline responses.
.PARAMETER Model
Select a Responses API model with strict function calling support.
.PARAMETER NoBuild
Reuse the Release build and the published gateway in artifacts/publish.
.PARAMETER Inspect
Show the temporary backoffice credential and pause before revoking the assignment.
#>
[CmdletBinding()]
param(
    [switch]$Live,
    [ValidateNotNullOrEmpty()][string]$Model = 'gpt-4.1-mini',
    [switch]$NoBuild,
    [switch]$Inspect
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($Live -and [string]::IsNullOrWhiteSpace($env:OPENAI_API_KEY)) {
    throw 'Set OPENAI_API_KEY for -Live, or omit -Live to run offline.'
}
$root = [IO.Directory]::GetParent($PSScriptRoot).FullName
$published = Join-Path $root 'artifacts/publish'
$dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
$children = [Collections.Generic.List[Diagnostics.Process]]::new()

function New-DemoToken {
    [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
}

function Start-DemoProcess([string]$Name, [hashtable]$Settings) {
    $directory = Join-Path $root "src/Demo/$Name/bin/Release/net10.0"
    $assembly = "Selur.McpGateway.$Name.dll"
    if ($Name -eq 'Gateway') {
        $directory = $published
        $assembly = 'Selur.McpGateway.dll'
    }
    if (!(Test-Path -LiteralPath (Join-Path $directory $assembly) -PathType Leaf)) {
        throw "$Name is missing. Run without -NoBuild."
    }

    $start = [Diagnostics.ProcessStartInfo]::new($dotnet)
    $start.WorkingDirectory = $directory
    $start.ArgumentList.Add($assembly)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.Environment.Clear()
    foreach ($key in 'PATH','HOME','USERPROFILE','SystemRoot','SystemDrive','TEMP','TMP','TMPDIR',
            'DOTNET_ROOT','DOTNET_ROOT_X64','LOCALAPPDATA','LANG','LC_ALL','LD_LIBRARY_PATH') {
        $value = [Environment]::GetEnvironmentVariable($key)
        if ($value) { $start.Environment[$key] = $value }
    }
    foreach ($key in $Settings.Keys) { $start.Environment[$key] = $Settings[$key] }
    $process = [Diagnostics.Process]::Start($start)
    $children.Add($process)
    $errors = $process.StandardError.ReadToEndAsync()
    if ($Name -eq 'ReleaseAgent') {
        $output = $process.StandardOutput.ReadToEndAsync()
        if (!$process.WaitForExit(75000)) { throw 'Agent timed out.' }
        if ($process.ExitCode) { throw "Agent exited with code $($process.ExitCode). $($errors.Result.Trim())" }
        Write-Host $output.Result.Trim()
        return
    }

    $timer = [Diagnostics.Stopwatch]::StartNew()
    $deadline = [TimeSpan]::FromSeconds(30)
    while ($timer.Elapsed -lt $deadline) {
        $line = $process.StandardOutput.ReadLineAsync().WaitAsync($deadline - $timer.Elapsed).GetAwaiter().GetResult()
        if ($null -eq $line) { break }
        if ($line -match 'Now listening on: (http://127\.0\.0\.1:\d+)') {
            $null = $process.StandardOutput.ReadToEndAsync()
            return $Matches[1]
        }
    }
    throw "$Name failed to start on loopback."
}

function Get-ServiceStats([string]$Origin, [string]$Key) {
    $headers = @{ Authorization = "Bearer $Key" }
    Invoke-RestMethod "$Origin/stats" -Headers $headers -NoProxy -MaximumRedirection 0 -TimeoutSec 10
}

function Assert-Denied([string]$Tool, [string]$Project) {
    $headers = @{
        Authorization = "Bearer $agentToken"
        Accept = 'application/json, text/event-stream'
        'MCP-Protocol-Version' = '2025-11-25'
    }
    $payload = @{
        jsonrpc = '2.0'
        id = 1
        method = 'tools/call'
        params = @{ name = $Tool; arguments = @{ project = $Project } }
    }
    $request = @{
        Uri = "$gateway/mcp"
        Method = 'Post'
        Headers = $headers
        Body = ConvertTo-Json -InputObject $payload -Depth 4
        ContentType = 'application/json'
        MaximumRedirection = 0
        TimeoutSec = 10
        NoProxy = $true
    }
    $content = (Invoke-WebRequest @request).Content
    if ($content -is [byte[]]) { $content = [Text.Encoding]::UTF8.GetString($content) }
    if ($content -match '(?m)^data: *(.*)$') { $content = $Matches[1] }
    $result = ($content | ConvertFrom-Json).result
    if (!$result.isError -or $result.content[0].text -cne 'Access denied.') {
        throw "Expected a policy denial for $Tool in $Project."
    }
    Write-Host "Denied $Tool in $Project."
}

if (!$NoBuild) {
    $apiKey = $env:OPENAI_API_KEY
    try {
        $env:OPENAI_API_KEY = $null
        & $dotnet build (Join-Path $root 'src') -c Release -v:q
        if ($LASTEXITCODE) { throw 'Solution build failed.' }
        & $dotnet publish (Join-Path $root 'src/Selur.McpGateway') -o $published -c Release --no-build -v:q
        if ($LASTEXITCODE) { throw 'Gateway publish failed.' }
    } finally {
        $env:OPENAI_API_KEY = $apiKey
    }
}

$temporary = [IO.Directory]::CreateTempSubdirectory('selur-demo-')
try {
    $issuesKey = New-DemoToken
    $releasesKey = New-DemoToken
    $operatorToken = New-DemoToken
    $issues = Start-DemoProcess 'Issues' @{ DemoService__Key = $issuesKey }
    $releases = Start-DemoProcess 'Releases' @{ DemoService__Key = $releasesKey }
    $gateway = Start-DemoProcess 'Gateway' @{
        ASPNETCORE_URLS = 'http://127.0.0.1:0'
        Operator__Token = $operatorToken
        Operator__BootstrapEnabled = 'true'
        Storage__Path = Join-Path $temporary.FullName 'demo.db'
        Storage__KeyRing = Join-Path $temporary.FullName 'keys'
        Storage__ApplicationName = $temporary.Name
    }
    $version = Invoke-RestMethod "$gateway/version" -NoProxy -MaximumRedirection 0 -TimeoutSec 10
    Write-Host "Selur $version at $gateway"
    $setup = @{
        Gateway = $gateway
        OperatorToken = $operatorToken
        Issues = $issues
        IssuesKey = $issuesKey
        Releases = $releases
        ReleasesKey = $releasesKey
    }
    $agentToken = & "$PSScriptRoot/Initialize-Selur.ps1" @setup
    $agent = @{
        DemoAgent__Endpoint = "$gateway/mcp"
        DemoAgent__Token = $agentToken
        DemoAgent__Live = $Live.IsPresent.ToString()
        DemoAgent__Model = $Model
    }
    if ($Live) {
        Write-Host "Using OpenAI model $Model."
        $agent.OPENAI_API_KEY = $env:OPENAI_API_KEY
    } else {
        Write-Host 'Using offline model responses.'
    }
    Start-DemoProcess 'ReleaseAgent' $agent

    if ($Inspect) {
        Write-Host "Temporary operator token for $gateway/ (keep private): $operatorToken"
        $null = Read-Host 'Inspect the backoffice without editing, then press Enter to revoke and clean up'
    }

    $beforeIssues = Get-ServiceStats $issues $issuesKey
    $beforeReleases = Get-ServiceStats $releases $releasesKey
    if ($beforeIssues.calls -ne 1 -or $beforeReleases.calls -ne 1) { throw 'Expected one call per service.' }
    Assert-Denied 'issues__read' 'OTHER'
    $admin = @{ Authorization = "Bearer $operatorToken" }
    $revoke = @{
        Uri = "$gateway/api/revoke"
        Headers = $admin
        Method = 'Post'
        ContentType = 'application/json'
        Body = '{"agent":"reporter","role":"reporting","project":"CORE"}'
        NoProxy = $true
        MaximumRedirection = 0
        TimeoutSec = 10
    }
    $null = Invoke-RestMethod @revoke
    Assert-Denied 'releases__read' 'CORE'
    if ((Get-ServiceStats $issues $issuesKey).requests -ne $beforeIssues.requests -or
        (Get-ServiceStats $releases $releasesKey).requests -ne $beforeReleases.requests) {
        throw 'A rejected call reached an MCP server.'
    }

    $audit = Invoke-RestMethod "$gateway/api/audit" -Headers $admin -NoProxy -MaximumRedirection 0 -TimeoutSec 10
    if ($audit.Count -ne 4) { throw 'Unexpected call count in the audit log.' }
    foreach ($tool in 'issues__read','releases__read') {
        $rows = @($audit | Where-Object { $_.tool -ceq $tool -and $_.agent -ceq 'reporter' })
        if (@($rows | Where-Object { $_.allowed -and $_.outcome -ceq 'Succeeded' }).Count -ne 1 -or
            @($rows | Where-Object { !$_.allowed -and $_.outcome -ceq 'Denied' }).Count -ne 1) {
            throw "Unexpected audit history for $tool."
        }
    }
    Write-Host 'Verified two successful reads, two denials and zero upstream requests for denied calls.'
} finally {
    $children.Reverse()
    foreach ($child in $children) {
        if (!$child.HasExited) { $child.Kill($true) }
        $child.WaitForExit()
        $child.Dispose()
    }
    $target = (Resolve-Path -LiteralPath $temporary.FullName).ProviderPath
    $parent = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).ProviderPath
    if ($target -ne $temporary.FullName -or [IO.Path]::GetDirectoryName($target) -ne [IO.Path]::TrimEndingDirectorySeparator($parent) -or
        !$temporary.Name.StartsWith('selur-demo-') -or ((Get-Item -LiteralPath $target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Unexpected temporary directory. Cleanup refused.'
    }
    Remove-Item -LiteralPath $target -Recurse -Force
}
