#requires -Version 7.0
<#
.SYNOPSIS
Preview the size of bin and obj directories for the .NET projects in this checkout.
.DESCRIPTION
Reads .slnx files at the repository root and in src. Stop running builds before applying.
.PARAMETER Apply
Remove the listed directories. Without this switch the script only reports sizes.
.EXAMPLE
./build/Clean.ps1
.EXAMPLE
./build/Clean.ps1 -Apply -WhatIf
.EXAMPLE
./build/Clean.ps1 -Apply
#>
[CmdletBinding(SupportsShouldProcess)]
param([switch]$Apply)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Directory]::GetParent($PSScriptRoot).FullName
$link = [IO.FileAttributes]::ReparsePoint

function Assert-CheckoutPath([string]$Path) {
    $relative = [IO.Path]::GetRelativePath($root, $Path)
    if ([IO.Path]::IsPathRooted($relative) -or $relative -match '^\.\.([\\/]|$)') {
        throw "Path outside the checkout: $Path"
    }
    $cursor = $root
    foreach ($part in $relative.Split([IO.Path]::DirectorySeparatorChar)) {
        if ($part -eq '.git') { throw "Git metadata path: $Path" }
        $cursor = [IO.Path]::Combine($cursor, $part)
        $entry = Get-Item -LiteralPath $cursor -Force
        if ($entry.Attributes -band $link) { throw "Refusing to follow a link: $cursor" }
        if ($entry.PSIsContainer -and $cursor -ne $root -and (Test-Path -LiteralPath (Join-Path $cursor '.git'))) {
            throw "Nested repository: $cursor"
        }
    }
}

function Measure-OutputBytes([string]$Path) {
    Assert-CheckoutPath $Path
    $pending = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $pending.Push([IO.DirectoryInfo]::new($Path))
    [long]$bytes = 0
    while ($pending.Count) {
        foreach ($entry in $pending.Pop().EnumerateFileSystemInfos()) {
            if ($entry.Attributes -band $link) { throw "Output contains a link: $($entry.FullName)" }
            if ($entry.Name -eq '.git') { throw "Nested repository: $($entry.FullName)" }
            if ($entry -is [IO.DirectoryInfo]) {
                $pending.Push($entry)
            } else {
                $bytes += $entry.Length
            }
        }
    }
    return $bytes
}

function Get-SolutionProjects {
    foreach ($directory in $root, (Join-Path $root 'src')) {
        if (!(Test-Path -LiteralPath $directory -PathType Container)) { continue }
        if ($directory -ne $root) { Assert-CheckoutPath $directory }
        foreach ($solution in Get-ChildItem -LiteralPath $directory -Filter '*.slnx' -File) {
            Assert-CheckoutPath $solution.FullName
            foreach ($project in Select-Xml -LiteralPath $solution.FullName -XPath '/Solution//Project') {
                $path = $project.Node.GetAttribute('Path').Replace('\','/')
                if ([IO.Path]::IsPathRooted($path) -or $path -notmatch '\.(cs|fs|vb)proj$') {
                    throw "Unexpected project entry: $path"
                }
                $file = [IO.Path]::GetFullPath($path, $directory)
                Assert-CheckoutPath $file
                if (![IO.File]::Exists($file)) { throw "Missing project: $file" }
                [IO.Path]::GetDirectoryName($file)
            }
        }
    }
}

$projects = @(Get-SolutionProjects | Sort-Object -Unique -CaseSensitive)
if (!$projects.Count) { throw 'No .NET projects found in a root or src .slnx file.' }

# Inspect every tree before deleting anything. Never glob for bin or obj across the checkout.
$targets = @(foreach ($project in $projects) {
    foreach ($leaf in 'bin', 'obj') {
        $path = [IO.Path]::Combine($project, $leaf)
        if (!(Test-Path -LiteralPath $path -PathType Container)) { continue }
        [pscustomobject]@{
            Path = $path
            Relative = [IO.Path]::GetRelativePath($root, $path).Replace('\','/')
            Bytes = Measure-OutputBytes $path
        }
    }
})

if ($targets.Count -and (Test-Path -LiteralPath (Join-Path $root '.git'))) {
    $paths = @($targets.Relative)
    $tracked = git -C $root --literal-pathspecs ls-files -- @paths
    if ($LASTEXITCODE -or $tracked) { throw "Cannot clean tracked or unverifiable paths: $tracked" }
}

[long]$selected = 0
[long]$removed = 0
foreach ($target in $targets) {
    $selected += $target.Bytes
    Write-Output ('{0,10:N2} MiB  {1}' -f ($target.Bytes / 1MB), $target.Relative)
    if ($Apply -and $PSCmdlet.ShouldProcess($target.Path, 'Remove generated build output')) {
        if ((Measure-OutputBytes $target.Path) -ne $target.Bytes) {
            throw "Build output changed during cleanup: $($target.Path)"
        }
        Remove-Item -LiteralPath $target.Path -Recurse -Force -Confirm:$false
        $removed += $target.Bytes
    }
}
Write-Output ('{0} project directories, {1} outputs, {2:N2} MiB selected, {3:N2} MiB removed.' -f
    $projects.Count, $targets.Count, ($selected / 1MB), ($removed / 1MB))
if (!$Apply) { Write-Output 'Preview only. Run with -Apply to remove these outputs.' }
