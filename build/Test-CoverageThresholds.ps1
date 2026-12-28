#requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function New-Layer([string]$Name, [int]$Hits) {
    $lines = foreach ($number in 1..100) {
        $covered = [int]($number -le $Hits)
        "<line number='$number' hits='$covered' />"
    }
    "<package name='Selur.McpGateway.$Name'><classes><class filename='$Name.cs'>" +
        "<lines>$lines</lines></class></classes></package>"
}

function Assert-Rejected([xml]$Report, [xml]$Merged, [string]$Expected) {
    try {
        $null = & $check -Unit $Report -Combined $Merged
    } catch {
        if (!$_.Exception.Message.Contains($Expected)) { throw }
        return
    }
    throw "Expected a coverage failure for $Expected."
}

$check = Join-Path $PSScriptRoot 'Assert-Coverage.ps1'
$layers = (New-Layer Models 90) + (New-Layer Logic 85) + (New-Layer Transport 80)
$unit = [xml]"<coverage><packages>$layers</packages></coverage>"
$others = "<package name='Selur.McpGateway'/><package name='Selur.McpGateway.Persistence'/>" +
    "<package name='Selur.McpGateway.Abstractions'/>"
$full = [xml]("<coverage branches-covered='85' branches-valid='100'>" +
    "<packages>$layers$others</packages></coverage>")
$null = & $check -Unit $unit -Combined $full
foreach ($layer in 'Models', 'Logic', 'Transport') {
    $below = $unit.Clone()
    $below.SelectSingleNode("//package[@name='Selur.McpGateway.$layer']//line").hits = '0'
    Assert-Rejected $below $full "Coverage failed. $layer"
}
$below = $full.Clone()
$below.coverage.'branches-covered' = '84'
Assert-Rejected $unit $below 'Coverage failed. Combined branches'
$below.coverage.'branches-valid' = '0'
Assert-Rejected $unit $below 'invalid coverage counts'
Assert-Rejected $unit $unit 'Expected one coverage entry'
Assert-Rejected ([xml]'<coverage/>') $full 'Expected one coverage entry'
Write-Output 'All coverage threshold checks passed.'
