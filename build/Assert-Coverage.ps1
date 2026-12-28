#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][xml]$Unit,
    [Parameter(Mandatory)][xml]$Combined
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-Rate([string]$Metric, [long]$Covered, [long]$Total, [int]$Minimum) {
    if ($Total -le 0 -or $Covered -lt 0 -or $Covered -gt $Total) {
        throw "$Metric has invalid coverage counts."
    }
    $message = '{0} | {1}/{2} | {3:P2} | minimum {4}%' -f $Metric, $Covered, $Total, ($Covered / $Total), $Minimum
    Write-Output $message
    if ($Covered * 100 -lt $Minimum * $Total) { throw "Coverage failed. $message" }
}

function Get-AssemblyReport([xml]$Report, [string]$Name) {
    $packages = $Report.SelectNodes("/coverage/packages/package[@name='$Name']")
    if ($packages.Count -ne 1) { throw "Expected one coverage entry for $Name." }
    return $packages[0]
}

$thresholds = [ordered]@{ Models = 90; Logic = 85; Transport = 80 }
foreach ($layer in $thresholds.Keys) {
    $package = Get-AssemblyReport $Unit "Selur.McpGateway.$layer"
    # Count source lines once, even when several methods share one sequence point.
    $lines = @{}
    foreach ($class in $package.SelectNodes('classes/class')) {
        foreach ($line in $class.SelectNodes('lines/line')) {
            $key = "$($class.filename)#$($line.number)"
            $lines[$key] = $lines[$key] -or ([long]$line.hits -gt 0)
        }
    }
    $covered = @($lines.Values | Where-Object { $_ }).Count
    Assert-Rate "$layer unit lines" $covered $lines.Count $thresholds[$layer]
}

foreach ($assembly in 'Selur.McpGateway', 'Selur.McpGateway.Abstractions',
    'Selur.McpGateway.Models', 'Selur.McpGateway.Logic',
    'Selur.McpGateway.Transport', 'Selur.McpGateway.Persistence') {
    $null = Get-AssemblyReport $Combined $assembly
}
Assert-Rate 'Combined branches' $Combined.coverage.'branches-covered' $Combined.coverage.'branches-valid' 85
