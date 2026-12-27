#requires -Version 7.4
<#
.SYNOPSIS
Configure the fresh loopback gateway created by Start-Demo.ps1.
.DESCRIPTION
Registers the two read tools, grants a project role and returns the private agent token
to the runner. All three origins must belong to this temporary demo.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^http://127\.0\.0\.1:[0-9]+\z')][string]$Gateway,
    [Parameter(Mandatory)][string]$OperatorToken,
    [Parameter(Mandatory)][ValidatePattern('^http://127\.0\.0\.1:[0-9]+\z')][string]$Issues,
    [Parameter(Mandatory)][string]$IssuesKey,
    [Parameter(Mandatory)][ValidatePattern('^http://127\.0\.0\.1:[0-9]+\z')][string]$Releases,
    [Parameter(Mandatory)][string]$ReleasesKey
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
function Invoke-SetupStep([string]$Operation, [hashtable]$Payload) {
    $request = @{
        Uri = "$Gateway/api/$Operation"
        Method = 'Post'
        Headers = @{ Authorization = "Bearer $OperatorToken" }
        ContentType = 'application/json'
        Body = ConvertTo-Json -InputObject $Payload
        MaximumRedirection = 0
        TimeoutSec = 20
        NoProxy = $true
    }
    Invoke-RestMethod @request
}

$null = Invoke-SetupStep 'services' @{ source = 'issues'; endpoint = "$Issues/mcp"; key = $IssuesKey }
$null = Invoke-SetupStep 'services' @{ source = 'releases'; endpoint = "$Releases/mcp"; key = $ReleasesKey }
foreach ($source in 'issues', 'releases') {
    $null = Invoke-SetupStep 'grant' @{ role = 'reporting'; source = $source; tool = 'read'; rules = @() }
}
$credential = Invoke-SetupStep 'agents' @{ agent = 'reporter' }
$null = Invoke-SetupStep 'assign' @{ agent = 'reporter'; project = 'CORE'; role = 'reporting' }
return $credential.token
