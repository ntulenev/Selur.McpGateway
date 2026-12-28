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

function Assert-Lines([string]$Metric, [System.Xml.XmlElement]$Package, [int]$Minimum) {
    # Count source lines once, even when several methods share one sequence point.
    $lines = @{}
    foreach ($class in $package.SelectNodes('classes/class')) {
        foreach ($line in $class.SelectNodes('lines/line')) {
            $key = "$($class.filename)#$($line.number)"
            $lines[$key] = $lines[$key] -or ([long]$line.hits -gt 0)
        }
    }
    $covered = @($lines.Values | Where-Object { $_ }).Count
    Assert-Rate $Metric $covered $lines.Count $Minimum
}

$thresholds = [ordered]@{
    Abstractions = 100
    Models = 98
    Logic = 98
    Transport = 95
    Persistence = 93
    Host = 95
}
foreach ($layer in $thresholds.Keys) {
    $assembly = if ($layer -eq 'Host') { 'Selur.McpGateway' } else { "Selur.McpGateway.$layer" }
    Assert-Lines "$layer unit lines" (Get-AssemblyReport $Unit $assembly) $thresholds[$layer]
    $merged = Get-AssemblyReport $Combined $assembly
    if ($layer -eq 'Persistence') {
        Assert-Lines 'Persistence combined lines' $merged 97
    }
}
Assert-Rate 'Unit branches' $Unit.coverage.'branches-covered' $Unit.coverage.'branches-valid' 83
Assert-Rate 'Combined branches' $Combined.coverage.'branches-covered' $Combined.coverage.'branches-valid' 88
