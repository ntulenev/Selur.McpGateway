#requires -Version 7.0
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Invoke-CoverageRun([string]$Suite, [string]$Report, [string]$Merge = '') {
    $project = "Gateway.$Suite.Tests"
    $assembly = "src/$project/bin/Release/net10.0/Selur.McpGateway.$project.dll"
    if (!(Test-Path -LiteralPath $assembly -PathType Leaf)) {
        throw "Build the solution in Release before collecting coverage. Missing $assembly."
    }

    $output = "$run/$Report"
    $null = New-Item -ItemType Directory -Path $output
    $arguments = "vstest $assembly --Logger:trx;LogFileName=$Suite.trx --ResultsDirectory:$output"
    $options = @(
        $assembly, '--target', 'dotnet', '--targetargs', $arguments,
        '--include', '[Selur.McpGateway*]*', '--exclude', '[Selur.McpGateway.Gateway.*.Tests]*',
        '--format', 'cobertura', '--output', "$output/"
    )
    if ($Merge) {
        $options += '--merge-with', $Merge
    } else {
        $options += '--format', 'json'
    }
    dotnet tool run coverlet -- @options
    if ($LASTEXITCODE -ne 0) { throw "$Suite tests or coverage collection failed." }

    $results = [xml](Get-Content -Raw -LiteralPath "$output/$Suite.trx")
    if ([int]$results.TestRun.ResultSummary.Counters.passed -lt 1) {
        throw "No $Suite tests passed."
    }
    dotnet tool run reportgenerator -- "-reports:$output/coverage.cobertura.xml" `
        "-targetdir:$output/html" '-reporttypes:Html;TextSummary' '-verbosity:Warning'
    if ($LASTEXITCODE -ne 0) { throw "Cannot generate the $Report coverage report." }
}

Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $run = 'artifacts/test/' + [guid]::NewGuid().ToString('N')
    Write-Output "Coverage reports and test results in $run"
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) { throw 'Cannot restore local coverage tools.' }

    Invoke-CoverageRun 'Unit' 'unit'
    Invoke-CoverageRun 'Integration' 'combined' "$run/unit/coverage.json"

    $unit = [xml](Get-Content -Raw -LiteralPath "$run/unit/coverage.cobertura.xml")
    $combined = [xml](Get-Content -Raw -LiteralPath "$run/combined/coverage.cobertura.xml")
    & "$PSScriptRoot/Assert-Coverage.ps1" -Unit $unit -Combined $combined |
        Tee-Object -FilePath "$run/thresholds.txt"
    if ($env:GITHUB_STEP_SUMMARY) {
        Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value '### Gateway coverage'
        Get-Content -LiteralPath "$run/thresholds.txt" | ForEach-Object {
            Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value "- $_"
        }
    }
} finally {
    Pop-Location
}
