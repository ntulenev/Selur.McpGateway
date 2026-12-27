#requires -Version 7.0
# Exercise the real cleanup script in a temporary checkout. Requires Git, with no external test modules.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$parent = [IO.DirectoryInfo]::new([IO.Path]::GetTempPath())
$name = "dotnet-clean-$([guid]::NewGuid().ToString('N'))"
$sandbox = Join-Path $parent.FullName $name
$checkout = Join-Path $sandbox 'checkout'
$clean = Join-Path $checkout 'build/Clean.ps1'

function New-FixtureFile([string]$Relative, [string]$Content = 'test') {
    $file = Join-Path $checkout $Relative
    $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
    [IO.File]::WriteAllText($file, $Content)
}

function Assert-FixturePath([string]$Relative, [bool]$Exists) {
    if ((Test-Path -LiteralPath (Join-Path $checkout $Relative)) -ne $Exists) {
        throw "Unexpected existence of $Relative. Expected $Exists."
    }
}

function Assert-CleanupBlocked([string]$Reason) {
    try { & $clean -Apply | Out-Null }
    catch {
        if ($_.Exception.Message -notmatch $Reason) { throw }
        Assert-FixturePath 'src/App/bin/Debug/app.dll' $true
        return
    }
    throw "Expected cleanup to stop for $Reason"
}

$null = New-Item -ItemType Directory -Path $sandbox
try {
    New-FixtureFile 'src/App.slnx' '<Solution><Project Path="App/App.csproj"/></Solution>'
    New-FixtureFile 'Tools.slnx' '<Solution><Folder Name="/Tests/"><Project Path="tests/Suite/Suite.csproj"/></Folder></Solution>'
    New-FixtureFile 'src/App/App.csproj'
    New-FixtureFile 'src/App/bin/Debug/app.dll'
    New-FixtureFile 'src/App/obj/Release/cache'
    New-FixtureFile 'tests/Suite/Suite.csproj'
    New-FixtureFile 'tests/Suite/obj/cache'
    New-FixtureFile 'build/bin/tool'
    New-FixtureFile 'artifacts/publish/app.dll'
    New-FixtureFile '../external/bin/keep'
    New-FixtureFile '../external/External.csproj'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Clean.ps1') -Destination $clean
    git -C $checkout init --quiet
    if ($LASTEXITCODE) { throw 'Fixture Git init failed.' }

    & $clean | Out-Null
    Assert-FixturePath 'src/App/bin/Debug/app.dll' $true
    & $clean -Apply -WhatIf | Out-Null
    Assert-FixturePath 'src/App/obj/Release/cache' $true
    Assert-FixturePath 'tests/Suite/obj/cache' $true

    New-FixtureFile 'External.slnx' '<Solution><Project Path="../external/External.csproj"/></Solution>'
    Assert-CleanupBlocked 'outside the checkout'
    Remove-Item -LiteralPath (Join-Path $checkout 'External.slnx')

    $kind = if ($IsWindows) { 'Junction' } else { 'SymbolicLink' }
    foreach ($relative in 'tests/Suite/bin', 'tests/Suite/obj/link') {
        $redirect = Join-Path $checkout $relative
        $null = New-Item -ItemType $kind -Path $redirect -Target (Join-Path $sandbox 'external')
        try { Assert-CleanupBlocked 'link' }
        finally { Remove-Item -LiteralPath $redirect -Force }
    }
    Assert-FixturePath '../external/bin/keep' $true

    git -C $checkout add --force -- tests/Suite/obj/cache
    if ($LASTEXITCODE) { throw 'Fixture Git add failed.' }
    Assert-CleanupBlocked 'tracked'
    Assert-FixturePath 'tests/Suite/obj/cache' $true
    git -C $checkout rm --cached --quiet -- tests/Suite/obj/cache
    if ($LASTEXITCODE) { throw 'Fixture Git reset failed.' }

    & $clean -Apply | Out-Null
    foreach ($path in 'src/App/bin', 'src/App/obj', 'tests/Suite/obj') { Assert-FixturePath $path $false }
    & $clean -Apply | Out-Null
    foreach ($path in 'src/App/App.csproj', 'build/bin/tool', 'artifacts/publish/app.dll', '../external/bin/keep') {
        Assert-FixturePath $path $true
    }
    Write-Output 'Cleanup checks passed.'
} finally {
    $folder = Get-Item -LiteralPath $sandbox -Force
    if ($folder.Name -cne $name -or $folder.Parent.FullName -ne $parent.FullName.TrimEnd([IO.Path]::DirectorySeparatorChar) -or
        ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected fixture path: $sandbox"
    }
    Remove-Item -LiteralPath $folder.FullName -Recurse -Force
}
