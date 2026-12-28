#requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function New-Layer([string]$Name, [int]$Hits) {
    $lines = foreach ($number in 1..100) {
        $covered = [int]($number -le $Hits)
        "<line number='$number' hits='$covered' />"
    }
    $assembly = if ($Name -eq 'Host') { 'Selur.McpGateway' } else { "Selur.McpGateway.$Name" }
    "<package name='$assembly'><classes><class filename='$Name.cs'>" +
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
$common = (New-Layer Abstractions 100) + (New-Layer Models 98) + (New-Layer Logic 98) +
    (New-Layer Transport 95) + (New-Layer Host 95)
$unit = [xml]("<coverage branches-covered='83' branches-valid='100'>" +
    "<packages>$common$(New-Layer Persistence 93)</packages></coverage>")
$full = [xml]("<coverage branches-covered='88' branches-valid='100'>" +
    "<packages>$common$(New-Layer Persistence 97)</packages></coverage>")
$null = & $check -Unit $unit -Combined $full
foreach ($layer in 'Abstractions', 'Models', 'Logic', 'Transport', 'Persistence', 'Host') {
    $below = $unit.Clone()
    $below.SelectSingleNode("//class[@filename='$layer.cs']//line").hits = '0'
    Assert-Rejected $below $full "Coverage failed. $layer unit lines"
}
$below = $full.Clone()
$below.SelectSingleNode("//class[@filename='Persistence.cs']//line").hits = '0'
Assert-Rejected $unit $below 'Coverage failed. Persistence combined lines'
$below = $unit.Clone()
$below.coverage.'branches-covered' = '82'
Assert-Rejected $below $full 'Coverage failed. Unit branches'
$below.coverage.'branches-valid' = '0'
Assert-Rejected $below $full 'invalid coverage counts'
$below = $full.Clone()
$below.coverage.'branches-covered' = '87'
Assert-Rejected $unit $below 'Coverage failed. Combined branches'
$below.coverage.'branches-valid' = '0'
Assert-Rejected $unit $below 'invalid coverage counts'
$empty = $unit.Clone()
$empty.SelectSingleNode("//class[@filename='Host.cs']/lines").RemoveAll()
Assert-Rejected $empty $full 'invalid coverage counts'
$duplicate = $unit.Clone()
$package = $duplicate.SelectSingleNode("//package[@name='Selur.McpGateway']")
$null = $package.ParentNode.AppendChild($package.Clone())
Assert-Rejected $duplicate $full 'Expected one coverage entry'
Assert-Rejected $unit ([xml]'<coverage/>') 'Expected one coverage entry'
Assert-Rejected ([xml]'<coverage/>') $full 'Expected one coverage entry'
Write-Output 'All coverage threshold checks passed.'
